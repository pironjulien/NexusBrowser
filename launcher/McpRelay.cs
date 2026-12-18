// MCP over stdio through the stable launcher, with the engine changed in place (18/12/2026). An AI session keeps its MCP
// server for days: a Claude conversation opened on 16/12 was still running the 2.40.18 engine on 18/12, after six
// releases, so its agent missed every fix. The launcher now relays the session's JSON-RPC lines (one per line, the MCP
// stdio framing) to the engine instead of handing it its own standard streams. When current.json names another build
// and the session is idle (no request awaiting its answer, nothing received for a few seconds), the launcher starts the
// new engine, replays the session's initialize request and initialized notification to it (its answer is not passed
// on), then ends the old engine and tells the client that the tool list may have changed. The session keeps its
// identity across the change: the launcher gives every engine it starts the same client suffix and its own process id
// (NEXUS_BROWSER_CLIENT_SUFFIX, NEXUS_BROWSER_SESSION_PID), so its tabs stay its own and are never seen as orphans.
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace NexusBrowser.Launcher;

internal sealed class McpRelay : IDisposable
{
    public const string SuffixVariable = "NEXUS_BROWSER_CLIENT_SUFFIX";
    public const string SessionPidVariable = "NEXUS_BROWSER_SESSION_PID";
    private const string SwapIdPrefix = "nexus-launcher-swap-";

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly Func<string> _resolve;
    private readonly Func<string, Process> _start;
    private readonly TextReader _input;
    private readonly Stream _output;
    private readonly TimeSpan _quiet;
    private readonly object _toEngine = new();   // held while a line goes to the engine, and for a whole change
    private readonly object _toClient = new();
    private readonly object _state = new();
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TaskCompletionSource> _swapAnswers = new(StringComparer.Ordinal);
    private string? _initialize, _initialized;
    private long _lastClientTicks = Environment.TickCount64;
    private Process _engine;
    private string _enginePath;
    private int _swaps;
    private volatile bool _closed;

    public int Swaps => _swaps;
    public string EnginePath => _enginePath;

    /// <param name="resolve">The engine current.json names now.</param>
    /// <param name="start">Starts an engine with redirected stdin and stdout, the session's arguments and variables.</param>
    public McpRelay(Func<string> resolve, Func<string, Process> start, TextReader input, Stream output, TimeSpan quiet)
    {
        _resolve = resolve;
        _start = start;
        _input = input;
        _output = output;
        _quiet = quiet;
        _enginePath = resolve();
        _engine = start(_enginePath);
        Pump(_engine);
    }

    /// <summary>Relays until the client closes its side; returns the engine's exit code.</summary>
    public int Run(TimeSpan checkEvery, CancellationToken stop = default)
    {
        using var watch = new Timer(_ => { try { SwapIfIdle(); } catch (Exception) { /* the next check retries; the session goes on */ } },
            null, checkEvery, checkEvery);
        string? line;
        while (!stop.IsCancellationRequested && (line = _input.ReadLine()) is not null)
        {
            Note(line);
            lock (_toEngine) Write(_engine.StandardInput, line);
        }
        _closed = true;
        Process last;
        lock (_toEngine) { last = _engine; try { last.StandardInput.Close(); } catch (IOException) { } }
        last.WaitForExit();
        return last.ExitCode;
    }

    /// <summary>A line from the client: requests awaiting an answer, and the handshake to replay to a new engine.</summary>
    private void Note(string line)
    {
        Interlocked.Exchange(ref _lastClientTicks, Environment.TickCount64);
        if (!TryRead(line, out string? method, out string? id, out bool answer)) return;
        lock (_state)
        {
            if (method == "initialize") _initialize = line;
            else if (method == "notifications/initialized") _initialized = line;
            if (method is not null && id is not null && !answer) _pending.Add(id);
        }
    }

    /// <summary>Changes the engine when current.json names another build and the session is idle. True when it did.</summary>
    public bool SwapIfIdle()
    {
        if (_closed) return false;
        string next;
        try { next = _resolve(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { return false; }
        if (string.Equals(next, _enginePath, StringComparison.OrdinalIgnoreCase)) return false;
        lock (_toEngine)
        {
            string? initialize, initialized;
            lock (_state)
            {
                bool quiet = Environment.TickCount64 - Interlocked.Read(ref _lastClientTicks) >= _quiet.TotalMilliseconds;
                if (_pending.Count > 0 || !quiet || _initialize is null || _closed) return false;
                initialize = _initialize;
                initialized = _initialized;
            }
            string swapId = SwapIdPrefix + (_swaps + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            string swapKey = "\"" + swapId + "\"";  // ids are compared as raw JSON
            var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_state) _swapAnswers[swapKey] = answered;
            Process fresh;
            try { fresh = _start(next); }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
            {
                lock (_state) _swapAnswers.Remove(swapKey);
                return false;
            }
            Pump(fresh);
            Write(fresh.StandardInput, WithId(initialize, swapId));
            if (!answered.Task.Wait(TimeSpan.FromSeconds(20)))
            {
                // The new build does not answer: the session stays on the engine it has.
                lock (_state) _swapAnswers.Remove(swapKey);
                try { fresh.Kill(); } catch (InvalidOperationException) { }
                fresh.Dispose();
                return false;
            }
            if (initialized is not null) Write(fresh.StandardInput, initialized);
            var old = _engine;
            _engine = fresh;
            _enginePath = next;
            _swaps++;
            try { old.StandardInput.Close(); } catch (IOException) { }
            if (!old.WaitForExit(5000)) { try { old.Kill(); } catch (InvalidOperationException) { } }
            old.Dispose();
        }
        lock (_toClient) Write(_output, """{"jsonrpc":"2.0","method":"notifications/tools/list_changed"}""");
        return true;
    }

    /// <summary>The engine's lines to the client; answers clear the pending request, a replayed handshake's answer is kept back.</summary>
    private void Pump(Process engine)
    {
        var reader = engine.StandardOutput;
        var thread = new Thread(() =>
        {
            string? line;
            try
            {
                while ((line = reader.ReadLine()) is not null)
                {
                    if (TryRead(line, out _, out string? id, out bool answer) && answer && id is not null)
                    {
                        TaskCompletionSource? swap = null;
                        lock (_state)
                        {
                            if (_swapAnswers.Remove(id, out swap)) { }
                            else _pending.Remove(id);
                        }
                        if (swap is not null) { swap.TrySetResult(); continue; }
                    }
                    lock (_toClient) Write(_output, line);
                }
            }
            catch (IOException) { /* the engine ended */ }
            catch (ObjectDisposedException) { /* the engine ended */ }
        }) { IsBackground = true, Name = "engine stdout" };
        thread.Start();
    }

    private static bool TryRead(string line, out string? method, out string? id, out bool answer)
    {
        method = null; id = null; answer = false;
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            if (root.TryGetProperty("method", out var m) && m.ValueKind == JsonValueKind.String) method = m.GetString();
            if (root.TryGetProperty("id", out var i) && i.ValueKind is JsonValueKind.String or JsonValueKind.Number) id = i.GetRawText();
            answer = method is null && (root.TryGetProperty("result", out _) || root.TryGetProperty("error", out _));
            return true;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>The same JSON-RPC message with another id (a JSON string).</summary>
    private static string WithId(string line, string id)
    {
        using var document = JsonDocument.Parse(line);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.NameEquals("id")) continue;
                property.WriteTo(writer);
            }
            writer.WriteString("id", id);
            writer.WriteEndObject();
        }
        return Utf8.GetString(buffer.ToArray());
    }

    private static void Write(StreamWriter writer, string line)
    {
        writer.Write(line);
        writer.Write('\n');
        writer.Flush();
    }

    private static void Write(Stream output, string line)
    {
        byte[] bytes = Utf8.GetBytes(line + "\n");
        output.Write(bytes);
        output.Flush();
    }

    public void Dispose()
    {
        try { if (!_engine.HasExited) _engine.Kill(); } catch (InvalidOperationException) { }
        _engine.Dispose();
    }
}
