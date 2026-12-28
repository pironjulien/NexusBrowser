// MCP over stdio through the stable launcher, with the engine changed in place (18/12/2026). An AI session keeps its MCP
// server for days: a Claude conversation opened on 16/12 was still running the 2.40.18 engine on 18/12, after six
// releases, so its agent missed every fix. The launcher now relays the session's JSON-RPC lines (one per line, the MCP
// stdio framing) to the engine instead of handing it its own standard streams. When current.json names another build
// and the session is idle (no request awaiting its answer, nothing received for a few seconds), the launcher starts the
// new engine, replays the session's initialize request and initialized notification to it (its answer is not passed
// on), then ends the old engine and tells the client that the tool list may have changed. The session keeps its
// identity across the change: the launcher gives every engine it starts the same client suffix and its own process id
// (NEXUS_BROWSER_CLIENT_SUFFIX, NEXUS_BROWSER_SESSION_PID), so its tabs stay its own and are never seen as orphans.
// Every engine also gets NEXUS_BROWSER_RELAYED=1 (it then announces tools.listChanged), and one started by a change
// NEXUS_BROWSER_SWAPPED=1 (same identity: its first heartbeat reclaims nothing).
// A client on MCP 2026-07-28 never sends initialize: the new engine is asked server/discover with that client's _meta
// instead, and no list_changed is sent (that revision only sends it to a subscriber; the tool list's ttlMs renews it).
// A change never blocks the session: the client's lines keep going to the current engine while the new one starts, and
// the old one is ended outside the lock. A build that does not answer is not tried again until current.json names
// another one or for 30 minutes, one that did not start (its exe briefly locked by an antivirus scan) for 2; an outward gesture held for the user's accord keeps the engine (the accord lives in its memory)
// for 10 minutes. Each attempt is one line of ~\.nexus\nexus-browser\relay.log.
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace NexusBrowser.Launcher;

/// <summary>An engine the relay talks to: its standard input and output, its end.</summary>
internal interface IRelayEngine : IDisposable
{
    int Id { get; }
    TextWriter Input { get; }
    TextReader Output { get; }
    /// <summary>Completes with the exit code once the engine has ended.</summary>
    Task<int> Exited { get; }
    void Kill();
}

/// <summary>An engine process started with redirected stdin and stdout.</summary>
internal sealed class ProcessEngine : IRelayEngine
{
    private readonly Process _process;

    public ProcessEngine(Process process)
    {
        _process = process;
        Id = process.Id;
        Exited = Task.Run(async () =>
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
            try { return process.ExitCode; }
            catch (InvalidOperationException) { return -1; }  // disposed meanwhile
        });
    }

    public int Id { get; }
    public TextWriter Input => _process.StandardInput;
    public TextReader Output => _process.StandardOutput;
    public Task<int> Exited { get; }

    public void Kill()
    {
        try { _process.Kill(); }
        catch (InvalidOperationException) { /* already ended */ }
        catch (System.ComponentModel.Win32Exception) { /* ending already */ }
    }

    public void Dispose() => _process.Dispose();
}

internal sealed class McpRelay : IDisposable
{
    public const string SuffixVariable = "NEXUS_BROWSER_CLIENT_SUFFIX";
    public const string SessionPidVariable = "NEXUS_BROWSER_SESSION_PID";
    public const string RelayedVariable = "NEXUS_BROWSER_RELAYED";
    public const string SwappedVariable = "NEXUS_BROWSER_SWAPPED";
    private const string SwapIdPrefix = "nexus-launcher-swap-";
    private static readonly string SwapKeyPrefix = Key(SwapIdPrefix);
    private const string MetaPrefix = "io.modelcontextprotocol/";
    private const long LogLimit = 256 * 1024;

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly Func<string> _resolve;
    private readonly Func<string, bool, IRelayEngine> _start;
    private readonly TextReader _input;
    private readonly Stream _output;
    private readonly TimeSpan _quiet;
    private static readonly TimeSpan LastAnswerWait = TimeSpan.FromSeconds(5);
    private readonly Dictionary<IRelayEngine, Thread> _pumps = []; // under _state
    /// <summary>The engines whose output is still read: the current one, and a replaced one until its last line.</summary>
    internal int Pumps { get { lock (_state) return _pumps.Count; } }
    private readonly string? _log;
    private readonly object _toEngine = new();   // held while a line goes to the engine, and while the engine is exchanged
    private readonly object _toClient = new();
    private readonly object _state = new();
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TaskCompletionSource<bool>> _swapAnswers = new(StringComparer.Ordinal);
    private string? _initialize, _initialized;
    private string? _discover;   // server/discover with the _meta of a client that names its revision in each request
    private string? _unknownClientLogged;  // the build a change to was skipped for, without any handshake to replay
    private long _lastClientTicks = Environment.TickCount64;
    private long _accordUntilTicks = long.MinValue;
    private bool _heldLogged;
    private string? _failedBuild;
    private long _failedTicks;
    private bool _failedToStart;
    /// <summary>How long a build that started but did not answer is left alone.</summary>
    internal long FailedRetryMs { get; set; } = 30 * 60 * 1000;
    /// <summary>How long a build that did not even start is left alone: an antivirus scan locks a new exe for seconds.</summary>
    internal long StartFailedRetryMs { get; set; } = 2 * 60 * 1000;
    private IRelayEngine _engine;
    private string _enginePath;
    private int _swaps, _swapping;
    private volatile bool _closed;

    public int Swaps => _swaps;
    public string EnginePath => _enginePath;
    /// <summary>How long an engine holding an outward gesture for the user's accord is kept.</summary>
    internal TimeSpan AccordHold { get; set; } = TimeSpan.FromMinutes(10);
    internal TimeSpan InitializeWait { get; set; } = TimeSpan.FromSeconds(20);
    internal TimeSpan OldEngineGrace { get; set; } = TimeSpan.FromSeconds(5);

    /// <param name="resolve">The engine current.json names now.</param>
    /// <param name="start">Starts an engine (the session's arguments and variables; true: started by a change).</param>
    /// <param name="log">relay.log, one line per change attempt (null: none).</param>
    public McpRelay(Func<string> resolve, Func<string, bool, IRelayEngine> start, TextReader input, Stream output, TimeSpan quiet, string? log = null)
    {
        _resolve = resolve;
        _start = start;
        _input = input;
        _output = output;
        _quiet = quiet;
        _log = log;
        _enginePath = resolve();
        _engine = start(_enginePath, false);
        Pump(_engine);
    }

    /// <summary>~\.nexus\nexus-browser\relay.log (USERPROFILE first, as the engine reads its home).</summary>
    public static string DefaultLog()
    {
        string home = Environment.GetEnvironmentVariable("USERPROFILE") is { Length: > 0 } profile
            ? profile : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Join(home, ".nexus", "nexus-browser", "relay.log");
    }

    /// <summary>Relays until the client closes its side, or the engine ends by itself; returns the engine's exit code.</summary>
    public int Run(TimeSpan checkEvery, CancellationToken stop = default)
    {
        int code = RunSession(checkEvery, stop, out var last);
        // The engine has ended, its last answer may still be on its way to the client: ending now cut it (a `tools/list`
        // read as 4,096 bytes, 28/12/2026). Bounded: a client that no longer reads does not keep the launcher.
        Thread? pump;
        lock (_state) _pumps.TryGetValue(last, out pump);
        pump?.Join(LastAnswerWait);
        return code;
    }

    private int RunSession(TimeSpan checkEvery, CancellationToken stop, out IRelayEngine last)
    {
        using var watch = new Timer(_ => { try { SwapIfIdle(); } catch (Exception) { /* the next check retries; the session goes on */ } },
            null, checkEvery, checkEvery);
        // The client's lines are read on their own task: an engine that ends by itself (a crash) ends the session at
        // once, instead of leaving the launcher waiting on a client that has nothing more to say.
        var reading = Task.Factory.StartNew(() =>
        {
            string? line;
            while (!stop.IsCancellationRequested && (line = _input.ReadLine()) is not null)
            {
                Note(line);
                lock (_toEngine)
                {
                    try { Write(_engine.Input, line); }
                    catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException)
                    {
                        // The engine has ended: its exit ends the session below.
                    }
                }
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var stopped = Task.Delay(Timeout.Infinite, stop);
        while (true)
        {
            IRelayEngine current;
            lock (_toEngine) current = _engine;
            int done = Task.WaitAny([reading, current.Exited, stopped], CancellationToken.None);
            if (done != 1) break;
            lock (_toEngine)
            {
                // The old engine of a change ends on purpose: the session goes on with the new one.
                if (!ReferenceEquals(current, _engine)) continue;
                _closed = true;
            }
            last = current;
            return current.Exited.Result;
        }
        _closed = true;
        lock (_toEngine) { last = _engine; try { last.Input.Close(); } catch (IOException) { } }
        return last.Exited.GetAwaiter().GetResult();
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
            else if (DiscoverFor(line) is { } discover) _discover = discover;
            if (method is not null && id is not null && !answer) _pending.Add(id);
        }
    }

    /// <summary>Changes the engine when current.json names another build and the session is idle. True when it did.</summary>
    public bool SwapIfIdle()
    {
        if (_closed) return false;
        // The timer fires every few seconds and a change may last 25 s: one change at a time.
        if (Interlocked.CompareExchange(ref _swapping, 1, 0) != 0) return false;
        try { return Swap(); }
        finally { Volatile.Write(ref _swapping, 0); }
    }

    private bool Swap()
    {
        string next;
        try { next = _resolve(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { return false; }
        string old = _enginePath;
        if (Same(next, old)) { _failedBuild = null; return false; }
        // A build that did not start or answer is tried again once current.json names another one, or after its delay
        // (2 min after a start refused, 30 min after no answer): a cold start slower than the 20 s allowed on a busy PC
        // must not keep the session on its old engine for days.
        if (_failedBuild is not null && Same(next, _failedBuild) && Environment.TickCount64 - _failedTicks < (_failedToStart ? StartFailedRetryMs : FailedRetryMs)) return false;
        _failedBuild = null;
        string handshake;
        string? initialized;
        bool modern;
        lock (_state)
        {
            if (Environment.TickCount64 < _accordUntilTicks)
            {
                if (!_heldLogged) Log(old, next, "held-for-accord");
                _heldLogged = true;
                return false;
            }
            bool quiet = Environment.TickCount64 - Interlocked.Read(ref _lastClientTicks) >= _quiet.TotalMilliseconds;
            if (_pending.Count > 0 || !quiet || _closed) return false;
            if ((_initialize ?? _discover) is not { } replayed)
            {
                if (_unknownClientLogged is null || !Same(next, _unknownClientLogged)) Log(old, next, "no-handshake");
                _unknownClientLogged = next;
                return false;
            }
            handshake = replayed;
            modern = _initialize is null;
            initialized = _initialized;
        }
        string swapId = SwapIdPrefix + (_swaps + 1).ToString(CultureInfo.InvariantCulture);
        string swapKey = Key(swapId);
        var answered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_state) _swapAnswers[swapKey] = answered;
        IRelayEngine fresh;
        try { fresh = _start(next, true); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            lock (_state) _swapAnswers.Remove(swapKey);
            Failed(next, toStart: true);
            Log(old, next, "start-failed", error.Message);
            return false;
        }
        Pump(fresh);
        // The session keeps using the current engine while the new one starts: nothing is held here.
        bool ready;
        try { Write(fresh.Input, WithId(handshake, swapId)); ready = answered.Task.Wait(InitializeWait) && answered.Task.Result; }
        catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException) { ready = false; }
        if (!ready)
        {
            // The new build does not answer, or refuses the client's revision: the session stays on the engine it has.
            lock (_state) _swapAnswers.Remove(swapKey);
            End(fresh, TimeSpan.Zero);
            Failed(next, toStart: false);
            Log(old, next, "no-answer", null, fresh.Id);
            return false;
        }
        IRelayEngine previous;
        lock (_toEngine)
        {
            string? why = null;
            lock (_state)
            {
                if (_closed) why = "session-closed";
                else if (_pending.Count > 0) why = "session-busy";
                else if (Environment.TickCount64 < _accordUntilTicks) why = "held-for-accord";
            }
            // current.json read again under the lock: a newer build named meanwhile is the next check's.
            if (why is null)
            {
                try { if (!Same(_resolve(), next)) why = "superseded"; }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { why = "superseded"; }
            }
            if (why is null)
            {
                try { if (initialized is not null) Write(fresh.Input, initialized); }
                catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException) { why = "no-answer"; }
            }
            if (why is not null)
            {
                End(fresh, TimeSpan.Zero);
                if (why == "no-answer") Failed(next, toStart: false);
                Log(old, next, why, null, fresh.Id);
                return false;
            }
            previous = _engine;
            _engine = fresh;
            _enginePath = next;
            _swaps++;
        }
        // The old engine is ended outside the lock: the client's requests already go to the new one.
        End(previous, OldEngineGrace);
        Log(old, next, "swapped", null, fresh.Id, previous.Id);
        if (modern) return true;
        lock (_toClient)
        {
            try { Write(_output, """{"jsonrpc":"2.0","method":"notifications/tools/list_changed"}"""); }
            catch (Exception error) when (error is IOException or ObjectDisposedException) { /* the client has gone */ }
        }
        return true;
    }

    /// <summary>Leaves a build that failed alone for a while (read on the next checks, never concurrently).</summary>
    private void Failed(string build, bool toStart)
    {
        _failedBuild = build;
        _failedTicks = Environment.TickCount64;
        _failedToStart = toStart;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Closes an engine's input, gives it the grace to end, then kills it.</summary>
    private static void End(IRelayEngine engine, TimeSpan grace)
    {
        try { engine.Input.Close(); } catch (Exception error) when (error is IOException or ObjectDisposedException) { }
        bool ended;
        try { ended = grace > TimeSpan.Zero && engine.Exited.Wait(grace); }
        catch (AggregateException) { ended = true; }
        if (!ended) engine.Kill();
        try { engine.Exited.Wait(TimeSpan.FromSeconds(5)); } catch (AggregateException) { }
        engine.Dispose();
    }

    /// <summary>The engine's lines to the client; answers clear the pending request, a replayed handshake's answer is
    /// kept back, an outward gesture held for the user's accord keeps the engine.</summary>
    private void Pump(IRelayEngine engine)
    {
        var reader = engine.Output;
        var thread = new Thread(() =>
        {
            string? line;
            try
            {
                while ((line = reader.ReadLine()) is not null)
                {
                    if (TryRead(line, out _, out string? id, out bool answer) && answer && id is not null)
                    {
                        TaskCompletionSource<bool>? swap = null;
                        lock (_state)
                        {
                            if (_swapAnswers.Remove(id, out swap)) { }
                            else if (id.StartsWith(SwapKeyPrefix, StringComparison.Ordinal))
                            {
                                // A replayed handshake answered after the change gave up on it (or twice): the client
                                // never sent that id, it must never see the answer.
                                continue;
                            }
                            else _pending.Remove(id);
                            if (swap is null && AsksForAccord(line))
                            {
                                _accordUntilTicks = Environment.TickCount64 + (long)AccordHold.TotalMilliseconds;
                                _heldLogged = false;
                            }
                        }
                        if (swap is not null) { swap.TrySetResult(HasResult(line)); continue; }
                    }
                    lock (_toClient) Write(_output, line);
                }
            }
            catch (IOException) { /* the engine or the client ended */ }
            catch (ObjectDisposedException) { /* the engine ended */ }
            finally { lock (_state) _pumps.Remove(engine); } // nothing left to wait for; each replaced engine stayed referenced
        }) { IsBackground = true, Name = "engine stdout" };
        lock (_state) _pumps[engine] = thread;
        thread.Start();
    }

    /// <summary>A tool answer refused for the user's accord (accord_required, McpServer.HandleToolsCallAsync), alone or
    /// in a batch step: its token lives in this engine's memory only.</summary>
    internal static bool AsksForAccord(string line)
    {
        if (!line.Contains("accord_required", StringComparison.Ordinal)) return false;
        try
        {
            using var document = JsonDocument.Parse(line);
            if (!document.RootElement.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Object ||
                !result.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) return false;
            foreach (var block in content.EnumerateArray())
            {
                if (block.ValueKind != JsonValueKind.Object || !block.TryGetProperty("text", out var text) || text.ValueKind != JsonValueKind.String) continue;
                try
                {
                    using var payload = JsonDocument.Parse(text.GetString()!);
                    if (Held(payload.RootElement)) return true;
                    if (payload.RootElement.ValueKind == JsonValueKind.Object && payload.RootElement.TryGetProperty("steps", out var steps) && steps.ValueKind == JsonValueKind.Array)
                        foreach (var step in steps.EnumerateArray())
                            if (step.ValueKind == JsonValueKind.Object && step.TryGetProperty("result", out var stepResult) && Held(stepResult)) return true;
                }
                catch (JsonException) { /* a text that is not JSON holds no accord */ }
            }
            return false;
        }
        catch (JsonException) { return false; }

        static bool Held(JsonElement answer) => answer.ValueKind == JsonValueKind.Object &&
            answer.TryGetProperty("accord_required", out var held) && held.ValueKind == JsonValueKind.True;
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
            if (root.TryGetProperty("id", out var i) && i.ValueKind is JsonValueKind.String or JsonValueKind.Number) id = Key(i);
            answer = method is null && (root.TryGetProperty("result", out _) || root.TryGetProperty("error", out _));
            return true;
        }
        catch (JsonException) { return false; }
    }

    private static bool HasResult(string line)
    {
        using var document = JsonDocument.Parse(line);
        return document.RootElement.TryGetProperty("result", out _);
    }

    /// <summary>server/discover on behalf of a client that names its revision in each request (MCP 2026-07-28), with
    /// that request's protocol _meta; null when the line names none.</summary>
    private static string? DiscoverFor(string line)
    {
        using var document = JsonDocument.Parse(line);
        if (!document.RootElement.TryGetProperty("params", out var given) || given.ValueKind != JsonValueKind.Object ||
            !given.TryGetProperty("_meta", out var meta) || meta.ValueKind != JsonValueKind.Object ||
            !meta.TryGetProperty(MetaPrefix + "protocolVersion", out var version) || version.ValueKind != JsonValueKind.String) return null;
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("jsonrpc", "2.0");
            writer.WriteString("method", "server/discover");
            writer.WriteStartObject("params");
            writer.WriteStartObject("_meta");
            foreach (var property in meta.EnumerateObject().Where(p => p.Name.StartsWith(MetaPrefix, StringComparison.Ordinal))) property.WriteTo(writer);
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();
        }
        return Utf8.GetString(buffer.ToArray());
    }

    /// <summary>A JSON-RPC id compared by value: the string "1" is not the number 1, the number 1 is 1.0 and 1e0.</summary>
    internal static string Key(JsonElement id)
    {
        if (id.ValueKind == JsonValueKind.String) return Key(id.GetString()!);
        if (id.TryGetDecimal(out decimal exact))
            return "n:" + (exact / 1.000000000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);
        return id.TryGetDouble(out double number) ? "n:" + number.ToString("R", CultureInfo.InvariantCulture) : "r:" + id.GetRawText();
    }

    private static string Key(string id) => "s:" + id;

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

    /// <summary>One line per change attempt; the file is bounded (the previous one kept as relay.log.1).</summary>
    private void Log(string old, string next, string outcome, string? detail = null, int? freshPid = null, int? oldPid = null)
    {
        if (_log is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_log)!);
            var info = new FileInfo(_log);
            if (info.Exists && info.Length > LogLimit) File.Move(_log, _log + ".1", overwrite: true);
            string line = string.Join(' ',
                DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture),
                "launcher=" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
                "old=" + old + (oldPid is int o ? $" (pid {o.ToString(CultureInfo.InvariantCulture)})" : ""),
                "new=" + next + (freshPid is int f ? $" (pid {f.ToString(CultureInfo.InvariantCulture)})" : ""),
                "outcome=" + outcome) + (detail is null ? "" : " detail=" + detail.ReplaceLineEndings(" ")) + Environment.NewLine;
            using var stream = new FileStream(_log, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            stream.Write(Utf8.GetBytes(line));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Another session's launcher rotating the file at the same time: this line is lost, the session goes on.
        }
    }

    private static void Write(TextWriter writer, string line)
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
        IRelayEngine engine;
        lock (_toEngine) engine = _engine;
        if (!engine.Exited.IsCompleted) engine.Kill();
        engine.Dispose();
    }
}
