using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NexusBrowser.Launcher;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>An engine of the relay in memory: it reads the relay's lines through a pipe and answers through another.</summary>
internal sealed class FakeRelayEngine : IRelayEngine
{
    private static int _ids = 50_000;
    private readonly MemoryPipe _toEngine = new();
    private readonly MemoryPipe _fromEngine = new();
    private readonly StreamWriter _engineOut;
    private readonly TaskCompletionSource<int> _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _write = new();

    /// <param name="answer">The engine's answer to a line (null: none); the default answers every request with its name.</param>
    public FakeRelayEngine(string name, Func<FakeRelayEngine, string, string?>? answer = null, bool endsWhenInputCloses = true)
    {
        Name = name;
        Input = new StreamWriter(_toEngine.Writer, new UTF8Encoding(false));
        Output = new StreamReader(_fromEngine.Reader, new UTF8Encoding(false));
        _engineOut = new StreamWriter(_fromEngine.Writer, new UTF8Encoding(false));
        answer ??= (_, line) => Answer(line, new JsonObject { ["engine"] = name });
        var thread = new Thread(() =>
        {
            using var reader = new StreamReader(_toEngine.Reader, new UTF8Encoding(false));
            try
            {
                string? line;
                while ((line = reader.ReadLine()) is not null)
                {
                    lock (Received) Received.Add(line);
                    if (answer(this, line) is { } reply) Send(reply);
                }
            }
            catch (IOException) { /* ended */ }
            catch (ObjectDisposedException) { /* ended */ }
            if (endsWhenInputCloses) Exit(0);
        }) { IsBackground = true, Name = "fake engine " + name };
        thread.Start();
    }

    public string Name { get; }
    public List<string> Received { get; } = [];
    public int Id { get; } = Interlocked.Increment(ref _ids);
    public TextWriter Input { get; }
    public TextReader Output { get; }
    public Task<int> Exited => _exited.Task;

    /// <summary>The JSON-RPC answer to a request line (its id as it came), or null for a notification.</summary>
    public static string? Answer(string line, JsonNode result)
    {
        using var document = JsonDocument.Parse(line);
        if (!document.RootElement.TryGetProperty("id", out var id) || !document.RootElement.TryGetProperty("method", out _)) return null;
        return $$"""{"jsonrpc":"2.0","id":{{id.GetRawText()}},"result":{{result.ToJsonString()}}}""";
    }

    public void Send(string line)
    {
        lock (_write)
        {
            try { _engineOut.Write(line + "\n"); _engineOut.Flush(); }
            catch (Exception error) when (error is IOException or ObjectDisposedException) { /* ended */ }
        }
    }

    public void Exit(int code)
    {
        if (!_exited.TrySetResult(code)) return;
        lock (_write) { try { _engineOut.Dispose(); } catch (IOException) { } }
        _toEngine.Reader.Dispose();  // what the relay writes next fails, as with a dead process
    }

    public void Kill() => Exit(-1);

    public void Dispose()
    {
        Exit(-1);
        try { Input.Dispose(); } catch (IOException) { }
        Output.Dispose();
        _toEngine.Dispose();
        _fromEngine.Dispose();
    }
}

/// <summary>A one-way pipe in memory: a read waits for data and gives 0 once the writer closed; a write after the reader
/// closed fails (IOException), as on a broken OS pipe.</summary>
internal sealed class MemoryPipe : IDisposable
{
    private readonly BlockingCollection<byte[]> _chunks = new();
    private volatile bool _readerGone;

    public MemoryPipe()
    {
        Writer = new End(this, writer: true);
        Reader = new End(this, writer: false);
    }

    public Stream Writer { get; }
    public Stream Reader { get; }

    public void Dispose()
    {
        Writer.Dispose();
        Reader.Dispose();
    }

    private sealed class End(MemoryPipe pipe, bool writer) : Stream
    {
        private byte[] _chunk = [];
        private int _offset;

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (!writer || pipe._readerGone) throw new IOException("The pipe has been ended.");
            try { pipe._chunks.Add(buffer.AsSpan(offset, count).ToArray()); }
            catch (InvalidOperationException) { throw new IOException("The pipe has been ended."); }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (writer) throw new NotSupportedException();
            if (_offset == _chunk.Length)
            {
                if (!pipe._chunks.TryTake(out byte[]? next, Timeout.Infinite)) return 0;
                _chunk = next;
                _offset = 0;
            }
            int n = Math.Min(count, _chunk.Length - _offset);
            Array.Copy(_chunk, _offset, buffer, offset, n);
            _offset += n;
            return n;
        }

        protected override void Dispose(bool disposing)
        {
            if (!writer) pipe._readerGone = true;
            try { pipe._chunks.CompleteAdding(); } catch (ObjectDisposedException) { }
            base.Dispose(disposing);
        }

        public override void Flush() { }
        public override bool CanRead => !writer;
        public override bool CanSeek => false;
        public override bool CanWrite => writer;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}

/// <summary>The client's standard input: lines given one by one, null ends it.</summary>
internal sealed class LineQueue : TextReader
{
    private readonly BlockingCollection<string?> _lines = new();
    public void Add(string? line) => _lines.Add(line);
    public override string? ReadLine() => _lines.Take();
}

/// <summary>The client's standard output, split in lines.</summary>
internal sealed class LineSink : Stream
{
    private readonly BlockingCollection<string> _lines = new();
    private readonly StringBuilder _partial = new();

    public JsonObject Next(TimeSpan within) =>
        _lines.TryTake(out string? line, within) ? (JsonObject)JsonNode.Parse(line)! : throw new TimeoutException("no line from the relay");

    public bool Any(TimeSpan within, out string? line) => _lines.TryTake(out line, within);

    public override void Write(byte[] buffer, int offset, int count)
    {
        lock (_partial)
        {
            _partial.Append(Encoding.UTF8.GetString(buffer, offset, count));
            string text = _partial.ToString();
            int end;
            while ((end = text.IndexOf('\n', StringComparison.Ordinal)) >= 0)
            {
                _lines.Add(text[..end]);
                text = text[(end + 1)..];
            }
            _partial.Clear().Append(text);
        }
    }

    public override void Flush() { }
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}

/// <summary>
/// The stable launcher's relay (launcher\McpRelay.cs) with engines in memory: one change at a time, a client never held
/// while an engine ends, a session that ends with a crashed engine, ids compared by value, a build that failed not
/// retried, an engine holding an accord kept, and one relay.log line per attempt.
/// </summary>
public sealed class RelayTests : IDisposable
{
    /// <summary>A client that takes its time to read.</summary>
    private sealed class SlowClient : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) { Thread.Sleep(400); base.Write(buffer, offset, count); }
        public override void Write(ReadOnlySpan<byte> buffer) { Thread.Sleep(400); base.Write(buffer); }
    }

    /// <summary>A client that asks, then closes its input at once: the launcher ended with the engine while the answer was
    /// still being written, and the client read a cut line (28/12/2026).</summary>
    [Fact]
    public void TheLastAnswerIsWholeWhenTheClientClosesAtOnce()
    {
        var input = new LineQueue();
        input.Add("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""");
        input.Add(null);
        using var client = new SlowClient();
        using var relay = new McpRelay(() => @"C:\engine.exe", (_, _) => new FakeRelayEngine("one"), input, client, TimeSpan.FromSeconds(5), null);
        Assert.Equal(0, relay.Run(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken));
        Assert.Equal("""{"jsonrpc":"2.0","id":1,"result":{"engine":"one"}}""" + "\n", Encoding.UTF8.GetString(client.ToArray()));
    }

    private const string Initialize = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""";
    private const string Initialized = """{"jsonrpc":"2.0","method":"notifications/initialized"}""";
    private static readonly TimeSpan Within = TimeSpan.FromSeconds(10);

    private readonly TempDir _dir = new();
    private readonly LineQueue _input = new();
    private readonly LineSink _output = new();
    private readonly ConcurrentQueue<(string Build, bool Swapped)> _starts = new();
    private readonly List<FakeRelayEngine> _engines = [];
    private volatile string _current = "A";
    private McpRelay? _relay;
    private Task<int>? _running;

    public void Dispose()
    {
        _input.Add(null);
        try { _running?.Wait(TimeSpan.FromSeconds(5)); } catch (AggregateException) { }
        _relay?.Dispose();
        lock (_engines) foreach (var engine in _engines) engine.Dispose();
        _dir.Dispose();
    }

    private string Log => _dir["relay.log"];
    private string LogText => File.Exists(Log) ? File.ReadAllText(Log) : "";

    /// <summary>A relay on engine A, initialized by its client, its periodic check left to the test.</summary>
    private McpRelay Start(Func<string, FakeRelayEngine>? make = null, bool handshake = true)
    {
        make ??= build => new FakeRelayEngine(build);
        _relay = new McpRelay(() => _current, (build, swapped) =>
        {
            _starts.Enqueue((build, swapped));
            var engine = make(build);
            lock (_engines) _engines.Add(engine);
            return engine;
        }, _input, _output, TimeSpan.Zero, Log);
        var relay = _relay;
        _running = Task.Factory.StartNew(() => relay.Run(Timeout.InfiniteTimeSpan), TaskCreationOptions.LongRunning);
        if (!handshake) return relay;
        _input.Add(Initialize);
        Assert.Equal(1, (int)_output.Next(Within)["id"]!);
        _input.Add(Initialized);
        return relay;
    }

    private FakeRelayEngine Engine(string name) { lock (_engines) return _engines.Last(e => e.Name == name); }

    private static void Until(Func<bool> condition)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(clock.Elapsed < Within, "condition not reached");
            Thread.Sleep(10);
        }
    }

    [Fact]
    public void ASwapStartsTheNewEngineAsSwappedAndLogsIt()
    {
        var relay = Start();
        Until(() => Engine("A").Received.Count == 2);
        _current = "B";
        Assert.True(relay.SwapIfIdle());
        Assert.Equal("notifications/tools/list_changed", (string)_output.Next(Within)["method"]!);
        Assert.Equal([("A", false), ("B", true)], _starts.ToArray());
        // The handshake replayed to B, its answer kept back; the old engine ended.
        Assert.Contains(Engine("B").Received, line => line.Contains("\"initialize\"", StringComparison.Ordinal));
        Assert.Contains(Initialized, Engine("B").Received);
        Assert.True(Engine("A").Exited.IsCompleted);
        Until(() => relay.Pumps == 1);  // A is no longer kept, B is read
        _input.Add("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        Assert.Equal("B", (string)_output.Next(Within)["result"]!["engine"]!);
        Assert.Contains($"old=A (pid {Engine("A").Id}) new=B (pid {Engine("B").Id}) outcome=swapped", LogText);
        Assert.Contains($"launcher={Environment.ProcessId}", LogText);
    }

    [Fact]
    public void AClientThatNeverInitializesGetsTheNewEngineToo()
    {
        // MCP 2026-07-28: each request names its revision, there is no handshake to replay.
        var relay = Start(build => new FakeRelayEngine(build, (_, line) =>
            build == "OLD" && line.Contains("server/discover", StringComparison.Ordinal)
                ? FakeRelayEngine.Answer(line, new JsonObject())!.Replace("\"result\"", "\"error\"", StringComparison.Ordinal)
                : FakeRelayEngine.Answer(line, new JsonObject { ["engine"] = build })), handshake: false);
        _current = "B";
        Assert.False(relay.SwapIfIdle());  // nothing said yet: nothing to replay, said once in relay.log
        Assert.False(relay.SwapIfIdle());
        Assert.Single(LogText.Split('\n'), l => l.Contains("new=B outcome=no-handshake", StringComparison.Ordinal));
        _input.Add("""{"jsonrpc":"2.0","id":1,"method":"tools/list","params":{"_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28","progressToken":4}}}""");
        Assert.Equal("A", (string)_output.Next(Within)["result"]!["engine"]!);

        Assert.True(relay.SwapIfIdle());
        var probe = (JsonObject)JsonNode.Parse(Assert.Single(Engine("B").Received))!;
        Assert.Equal("server/discover", (string?)probe["method"]);
        Assert.Equal("""{"io.modelcontextprotocol/protocolVersion":"2026-07-28"}""", probe["params"]!["_meta"]!.ToJsonString());
        _input.Add("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        var next = _output.Next(Within);  // no list_changed before it: this revision only sends it to a subscriber
        Assert.Equal(2, (int)next["id"]!);
        Assert.Equal("B", (string)next["result"]!["engine"]!);

        _current = "OLD";  // a build that refuses the client's revision is not taken
        Assert.False(relay.SwapIfIdle());
        Assert.Equal("B", relay.EnginePath);
    }

    [Fact]
    public async Task ACheckDuringASwapStartsNoOtherEngine()
    {
        // The timer fires every 10 s, a change may last 25 s.
        using var release = new ManualResetEventSlim();
        var relay = Start(build => new FakeRelayEngine(build, (_, line) =>
        {
            if (build == "B" && line.Contains("\"initialize\"", StringComparison.Ordinal)) release.Wait(Within);
            return FakeRelayEngine.Answer(line, new JsonObject { ["engine"] = build });
        }));
        _current = "B";
        var first = Task.Run(relay.SwapIfIdle, TestContext.Current.CancellationToken);
        Until(() => _starts.Count == 2);
        Assert.False(relay.SwapIfIdle());
        Assert.False(relay.SwapIfIdle());
        release.Set();
        Assert.True(await first.WaitAsync(Within, TestContext.Current.CancellationToken));
        Assert.Equal(2, _starts.Count);
        Assert.Equal(1, relay.Swaps);
    }

    [Fact]
    public void ABuildThatFailedIsNotRetriedUntilCurrentJsonNamesAnother()
    {
        var relay = Start(build => build switch
        {
            "B" => throw new System.ComponentModel.Win32Exception("access denied"),
            "C" => new FakeRelayEngine(build, (_, _) => null),  // never answers
            _ => new FakeRelayEngine(build),
        });
        relay.InitializeWait = TimeSpan.FromMilliseconds(300);
        _current = "B";
        Assert.False(relay.SwapIfIdle());
        Assert.False(relay.SwapIfIdle());
        Assert.Single(_starts, s => s.Build == "B");
        Assert.Single(LogText.Split('\n'), l => l.Contains("new=B outcome=start-failed detail=access denied", StringComparison.Ordinal));
        _current = "C";
        Assert.False(relay.SwapIfIdle());
        Assert.False(relay.SwapIfIdle());
        Assert.Single(_starts, s => s.Build == "C");
        Assert.True(Engine("C").Exited.IsCompleted);  // killed, not left behind
        Assert.Contains("outcome=no-answer", LogText);
        _current = "D";
        Assert.True(relay.SwapIfIdle());
        Assert.Equal("D", relay.EnginePath);
    }

    [Fact]
    public void AFailedBuildIsTriedAgainLaterOrAfterCurrentJsonCameBack()
    {
        // One slow cold start must not keep a session on its old engine for days.
        bool slow = true;
        var relay = Start(build => build == "B" && slow ? new FakeRelayEngine(build, (_, _) => null) : new FakeRelayEngine(build));
        relay.InitializeWait = TimeSpan.FromMilliseconds(300);
        _current = "B";
        Assert.False(relay.SwapIfIdle());
        slow = false;
        Assert.False(relay.SwapIfIdle());           // within the retry delay: not tried again
        relay.FailedRetryMs = 0;
        Assert.True(relay.SwapIfIdle());            // after it: tried again, and it answers
        Assert.Equal("B", relay.EnginePath);
    }

    [Fact]
    public void AFailedBuildIsTriedAgainAtOnceWhenCurrentJsonCameBackThenNamesItAgain()
    {
        bool slow = true;
        var relay = Start(build => build == "B" && slow ? new FakeRelayEngine(build, (_, _) => null) : new FakeRelayEngine(build));
        relay.InitializeWait = TimeSpan.FromMilliseconds(300);
        _current = "B";
        Assert.False(relay.SwapIfIdle());           // no answer: B left alone for 30 min
        slow = false;
        Assert.False(relay.SwapIfIdle());
        _current = "A";                             // rolled back to the running build
        Assert.False(relay.SwapIfIdle());
        _current = "B";                             // then B named again: tried at once
        Assert.True(relay.SwapIfIdle());
        Assert.Equal("B", relay.EnginePath);
        Assert.Equal(2, _starts.Count(s => s.Build == "B"));
    }

    [Fact]
    public void ABuildThatDidNotStartIsTriedAgainSoonerThanOneThatDidNotAnswer()
    {
        // An antivirus scan locks a fresh exe for seconds: 30 min on the old engine was far too long for that.
        bool locked = true;
        var relay = Start(build => build == "B" && locked ? throw new System.ComponentModel.Win32Exception("access denied") : new FakeRelayEngine(build));
        _current = "B";
        Assert.False(relay.SwapIfIdle());
        locked = false;
        Assert.False(relay.SwapIfIdle());           // within its delay: not tried again
        Assert.Equal(30 * 60 * 1000, relay.FailedRetryMs);
        Assert.Equal(2 * 60 * 1000, relay.StartFailedRetryMs);
        relay.StartFailedRetryMs = 0;               // the no-answer delay stays 30 min
        Assert.True(relay.SwapIfIdle());
        Assert.Equal("B", relay.EnginePath);
    }

    [Fact]
    public void AHandshakeAnswerWithNoOneWaitingNeverReachesTheClient()
    {
        // The replayed initialize answered twice (or late, after the 20 s give-up): its swap id is not the client's.
        var relay = Start(build => new FakeRelayEngine(build, (engine, line) =>
        {
            string? reply = FakeRelayEngine.Answer(line, new JsonObject { ["engine"] = build });
            if (build == "B" && reply is not null && line.Contains("\"initialize\"", StringComparison.Ordinal)) engine.Send(reply);
            return reply;
        }));
        Until(() => Engine("A").Received.Count == 2);
        _current = "B";
        Assert.True(relay.SwapIfIdle());
        _input.Add("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        var lines = new List<JsonObject>();
        while (true)
        {
            var line = _output.Next(Within);
            lines.Add(line);
            if (line["id"] is JsonValue id && id.TryGetValue(out int n) && n == 2) break;
        }
        Assert.DoesNotContain(lines, l => l.ToJsonString().Contains("nexus-launcher-swap-", StringComparison.Ordinal));
        Assert.Contains(lines, l => (string?)l["method"] == "notifications/tools/list_changed");
    }

    [Fact]
    public async Task TheClientIsNotHeldWhileTheOldEngineEnds()
    {
        // An old engine slow to end held the lock for up to 5 s: the client's requests waited behind it.
        var relay = Start(build => new FakeRelayEngine(build, endsWhenInputCloses: build != "A"));
        relay.OldEngineGrace = TimeSpan.FromSeconds(3);
        _current = "B";
        var swap = Task.Run(relay.SwapIfIdle, TestContext.Current.CancellationToken);
        Until(() => relay.EnginePath == "B");
        _input.Add("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        var answer = _output.Next(TimeSpan.FromSeconds(2));
        Assert.Equal("B", (string)answer["result"]!["engine"]!);
        Assert.False(swap.IsCompleted);  // the old engine still has its grace
        Assert.True(await swap.WaitAsync(Within, TestContext.Current.CancellationToken));
        Assert.Equal(-1, await Engine("A").Exited.WaitAsync(Within, TestContext.Current.CancellationToken));  // killed after its grace
    }

    [Fact]
    public async Task AnEngineThatEndsByItselfEndsTheSession()
    {
        // The engine crashed while the client stayed connected: the launcher hung on stdin.
        var relay = Start(build => new FakeRelayEngine(build, (engine, line) =>
        {
            if (line.Contains("\"crash\"", StringComparison.Ordinal)) { engine.Exit(7); return null; }
            return FakeRelayEngine.Answer(line, new JsonObject());
        }));
        _input.Add("""{"jsonrpc":"2.0","id":2,"method":"crash"}""");
        _input.Add("""{"jsonrpc":"2.0","id":3,"method":"tools/list"}""");  // written to an engine already gone
        // Within the limit, or the launcher outlived its engine (TimeoutException).
        Assert.Equal(7, await _running!.WaitAsync(Within, TestContext.Current.CancellationToken));
        Assert.False(relay.SwapIfIdle());
    }

    [Fact]
    public void IdsAreComparedByValue()
    {
        static string Key(string json) { using var document = JsonDocument.Parse(json); return McpRelay.Key(document.RootElement); }
        Assert.Equal(Key("1"), Key("1.0"));
        Assert.Equal(Key("1"), Key("1e0"));
        Assert.NotEqual(Key("1"), Key("\"1\""));
        Assert.NotEqual(Key("1"), Key("2"));
        // An engine that writes the id back as 1.0: the request is answered, the session idle, the change happens.
        var relay = Start(build => new FakeRelayEngine(build, (_, line) =>
            FakeRelayEngine.Answer(line, new JsonObject { ["engine"] = build })?.Replace("\"id\":5,", "\"id\":5.0,", StringComparison.Ordinal)));
        _input.Add("""{"jsonrpc":"2.0","id":5,"method":"tools/list"}""");
        Assert.Equal(5, (double)_output.Next(Within)["id"]!);
        _current = "B";
        Assert.True(relay.SwapIfIdle());
    }

    [Fact]
    public void AnEngineHoldingAnAccordIsKept()
    {
        // The accord token lives in the engine's memory: a change lost it between the refusal and the user's yes.
        string refusal = new JsonObject { ["status"] = "error", ["error"] = "Outward gesture: accord=\"abc\"", ["accord_required"] = true }.ToJsonString();
        var relay = Start(build => new FakeRelayEngine(build, (_, line) => FakeRelayEngine.Answer(line, line.Contains("tools/call", StringComparison.Ordinal)
            ? new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = refusal }), ["isError"] = false }
            : new JsonObject { ["engine"] = build })));
        relay.AccordHold = TimeSpan.FromSeconds(1);
        _input.Add("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"browser_click","arguments":{}}}""");
        _output.Next(Within);
        _current = "B";
        Assert.False(relay.SwapIfIdle());
        Assert.False(relay.SwapIfIdle());
        Assert.Single(LogText.Split('\n'), l => l.Contains("outcome=held-for-accord", StringComparison.Ordinal));
        Assert.Single(_starts);
        Thread.Sleep(1200);
        Assert.True(relay.SwapIfIdle());

        string batch = new JsonObject { ["status"] = "error", ["steps"] = new JsonArray(new JsonObject { ["result"] = JsonNode.Parse(refusal) }) }.ToJsonString();
        string Line(string text) => new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 9, ["result"] = new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }) } }.ToJsonString();
        Assert.True(McpRelay.AsksForAccord(Line(batch)));
        // A page that merely shows the words is no accord.
        Assert.False(McpRelay.AsksForAccord(Line(new JsonObject { ["status"] = "success", ["data"] = "\"accord_required\":true" }.ToJsonString())));
    }
}
