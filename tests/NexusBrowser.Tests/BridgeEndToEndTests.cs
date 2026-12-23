using System.Diagnostics;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>
/// In-process BridgeServer + simulated extension WebSockets + McpServer (former --selftest, suites 4 and 5). Runs in the
/// process-environment collection because it points the journal at its own folder to prove a line was written.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class BridgeEndToEndTests : IDisposable
{
    private const string ExtensionId = FakeExtension.Id;
    private readonly TempDir _dir = new();
    private readonly EnvScope _env;
    private readonly string _tokenFile;
    private readonly string _token;

    public BridgeEndToEndTests()
    {
        _env = new EnvScope(("NEXUS_JOURNAL_HOME", Path.Join(_dir.Path, "journal")), ("NEXUS_SHARED_HOME", Path.Join(_dir.Path, "shared")));
        _tokenFile = _dir["bridge-token"];
        _token = BridgeSecurity.LoadOrCreateToken(_tokenFile);
    }

    public void Dispose()
    {
        _env.Dispose();
        _dir.Dispose();
    }

    private BridgeServer StartBridge()
    {
        var bridge = new BridgeServer(port: 0, httpPort: 0, tokenFile: _tokenFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        return bridge;
    }

    private HttpClient Http()
    {
        var http = new HttpClient();
        http.DefaultRequestHeaders.Add(BridgeSecurity.TokenHeader, _token);
        return http;
    }

    [Fact]
    public async Task DisallowedOriginIsClosedWithPolicyViolation()
    {
        await using var bridge = StartBridge();
        using var ws = await FakeExtension.ConnectAsync(bridge.WsPort, "https://evil.example");
        var result = await ws.ReceiveAsync(new byte[1024], TestContext.Current.CancellationToken);
        Assert.Equal(WebSocketMessageType.Close, result.MessageType);
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, result.CloseStatus); // 1008
    }

    [Fact]
    public async Task StatusNeedsTheTokenAndDescribesTheBridge()
    {
        await using var bridge = StartBridge();
        using var anonymous = new HttpClient();
        using (var refused = await anonymous.GetAsync($"http://127.0.0.1:{bridge.HttpPort}/api/status", TestContext.Current.CancellationToken))
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        using var http = Http();
        var status = JsonNode.Parse(await http.GetStringAsync($"http://127.0.0.1:{bridge.HttpPort}/api/status", TestContext.Current.CancellationToken))!;
        Assert.Equal("online", (string?)status["status"]);
        Assert.Equal(BridgeSecurity.Version, (string?)status["version"]);
        Assert.Equal(RestartRequest.RuntimeFingerprint, (string?)status["fingerprint"]);
        Assert.Equal(0, (int)status["connected_clients"]!);
        Assert.Equal(bridge.WsPort, (int)status["port"]!);
        Assert.IsType<bool>(status["chrome_running"]!.GetValue<bool>());
    }

    [Fact]
    public async Task PairingThenServiceWorkerWinsAndMcpCallsReachTheExtension()
    {
        await using var bridge = StartBridge();
        using var http = Http();
        var ct = TestContext.Current.CancellationToken;

        // Pairing over HTTP, then the WebSocket "pair" handshake derives the paired key.
        using var pairBody = new StringContent("{}", Encoding.UTF8, "application/json");
        using var pairResponse = await http.PostAsync($"http://127.0.0.1:{bridge.HttpPort}/api/pair", pairBody, ct);
        Assert.Equal(HttpStatusCode.OK, pairResponse.StatusCode);
        string pairSecret = (string)JsonNode.Parse(await pairResponse.Content.ReadAsStringAsync(ct))!["secret"]!;
        string pairedKey;
        using (var pairWs = await FakeExtension.ConnectAsync(bridge.WsPort))
        {
            var (c, s, _) = await FakeExtension.HandshakeAsync(pairWs, pairSecret, "pair", PairingStore.PairingRole);
            pairedKey = PairingStore.PairedKey(pairSecret, c, s, ExtensionId);
        }

        // An offscreen document on the paired key, then the service worker on the native token.
        using var offscreenWs = await FakeExtension.ConnectAsync(bridge.WsPort);
        await FakeExtension.HandshakeAsync(offscreenWs, pairedKey, "paired", "offscreen");
        using var workerWs = await FakeExtension.ConnectAsync(bridge.WsPort);
        var (_, _, workerChannel) = await FakeExtension.HandshakeAsync(workerWs, _token, "native", "service_worker");

        var status = JsonNode.Parse(await http.GetStringAsync($"http://127.0.0.1:{bridge.HttpPort}/api/status", ct))!;
        Assert.Equal(2, (int)status["connected_clients"]!);
        Assert.Equal("service_worker", (string?)status["target"]?["role"]);

        var received = new List<JsonObject>();
        using var responder = new CancellationTokenSource();
        var responderTask = FakeExtension.RespondAsync(workerWs, workerChannel, received, command => (string?)command["action"] switch
        {
            "list_tabs" => new JsonArray(new JsonObject
            {
                ["id"] = 42, ["url"] = "https://example.com", ["title"] = "Example", ["active"] = true, ["mine"] = true, ["state"] = "mine",
            }),
            "create_tab" => new JsonObject
            {
                ["id"] = 43,
                ["url"] = (string?)command["params"]?["url"] ?? "about:blank",
                ["group"] = (string?)command["params"]?["group"],
            },
            _ => new JsonObject { ["ok"] = true },
        }, responder.Token);

        // A session of the same agent whose process is gone is reported to the extension.
        int deadPid;
        using (var process = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { CreateNoWindow = true, UseShellExecute = false })!)
        {
            deadPid = process.Id;
            process.WaitForExit(5000);
        }
        bridge.NoteSession(("Claude", "claude-oldsession"), deadPid);

        using var mcp = new McpServer(agent: "Claude", bridgeHttpPort: bridge.HttpPort, tokenFile: _tokenFile);
        var identity = ("Claude", "claude-newsession");

        var discover = await mcp.HandleJsonRpcLineAsync("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"server/discover\"}", identity, Environment.ProcessId, ct);
        Assert.Equal("2026-07-28", (string?)discover?["result"]?["supportedVersions"]?[0]);

        var list = await mcp.HandleJsonRpcLineAsync("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}", identity, Environment.ProcessId, ct);
        Assert.Equal(49, (list?["result"]?["tools"] as JsonArray)?.Count);

        var tabs = await mcp.HandleJsonRpcLineAsync(
            "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"browser_list_tabs\",\"arguments\":{}}}", identity, Environment.ProcessId, ct);
        Assert.False((bool)tabs!["result"]!["isError"]!);
        Assert.Equal("success", (string?)tabs["result"]!["structuredContent"]?["status"]);
        Assert.Equal(42, (int)tabs["result"]!["structuredContent"]!["data"]![0]!["id"]!);

        JsonObject first;
        lock (received)
        {
            Assert.NotEmpty(received);
            first = received[0];
        }
        Assert.Equal("list_tabs", (string?)first["action"]);
        Assert.Contains("claude-oldsession", (first["gone"] as JsonArray ?? []).Select(x => (string?)x));

        // A full address with a private path and query: the journal keeps the registrable domain only.
        const string privateUrl = "https://www.example.com/private-folder/report?q=secret-term";
        var newTab = await mcp.HandleJsonRpcLineAsync(
            "{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"browser_new_tab\",\"arguments\":{\"url\":\"" + privateUrl + "\"}}}", identity, Environment.ProcessId, ct);
        Assert.False((bool)newTab!["result"]!["isError"]!, newTab.ToJsonString());
        lock (received)
            Assert.Contains(received, c => (string?)c["action"] == "create_tab" && (string?)c["params"]?["url"] == privateUrl);

        // Shared journal FORMAT.md v1: one complete line per tool call, so a journal that goes silent or loses a field
        // fails here (NexusRelay's journal stopped for 9 days after an engine rewrite without any test noticing).
        string journal = Path.Join(_dir.Path, "journal", "browser", "claude");
        string[] files = Directory.Exists(journal) ? Directory.GetFiles(journal, "*.jsonl") : [];
        string file = Assert.Single(files);
        Assert.Matches(@"^\d{4}-\d{2}\.jsonl$", Path.GetFileName(file));
        string raw = File.ReadAllText(file);
        Assert.DoesNotContain("private-folder", raw);
        Assert.DoesNotContain("secret-term", raw);
        Assert.DoesNotContain("www.example.com", raw);
        Assert.DoesNotContain("https://", raw);
        var lines = raw.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => (JsonObject)JsonNode.Parse(l)!).ToList();
        Assert.Equal(["list_tabs", "new_tab"], lines.Select(l => (string?)l["action"]));
        string[] validIssues = ["✓", "=", "~", "✗", "refus", "différé", "arrêt"];
        foreach (var line in lines)
        {
            foreach (var key in new[] { "v", "ts", "agent", "outil", "appel", "app", "cadre", "action", "technique", "issue", "ms", "premier_plan", "erreur" })
                Assert.True(line.ContainsKey(key), $"journal line without {key}: {line.ToJsonString()}");
            Assert.Equal(1, line["v"]!.GetValue<int>());
            Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$", (string?)line["ts"]);
            Assert.Equal("claude", (string?)line["agent"]);
            Assert.Equal(BridgeSecurity.Version, (string?)line["outil"]);
            Assert.False(string.IsNullOrEmpty((string?)line["appel"]));
            Assert.Contains((string?)line["issue"], validIssues);
            Assert.Equal(JsonValueKind.Number, line["ms"]!.GetValueKind());
            Assert.True(line["ms"]!.AsValue().TryGetValue(out int ms) && ms >= 0, $"ms must be a non-negative integer: {line["ms"]}");
            Assert.Equal(JsonValueKind.False, line["premier_plan"]!.GetValueKind());
            Assert.Null(line["erreur"]);
        }
        Assert.Equal("✓", (string?)lines[1]["issue"]);
        Assert.Equal("example.com", (string?)lines[1]["app"]);

        responder.Cancel();
        try { await responderTask; } catch (OperationCanceledException) { /* stopped on purpose */ }
    }

    private static async Task<JsonObject> CommandAsync(HttpClient http, int port, string action, JsonObject parameters, string agent, string clientId, double timeout = 10)
    {
        var ct = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/api/command")
        {
            Content = new StringContent(new JsonObject { ["action"] = action, ["params"] = parameters, ["timeout"] = timeout }.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(BridgeSecurity.AgentHeader, agent);
        request.Headers.Add(BridgeSecurity.ClientHeader, clientId);
        using var response = await http.SendAsync(request, ct);
        return (JsonObject)JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;
    }

    [Fact]
    public async Task ACommandMeetingTheExtensionReloadIsAnsweredNotDoneNeverLeftWaiting()
    {
        await using var bridge = StartBridge();
        using var http = Http();
        var ct = TestContext.Current.CancellationToken;
        using var workerWs = await FakeExtension.ConnectAsync(bridge.WsPort);
        var (_, _, channel) = await FakeExtension.HandshakeAsync(workerWs, _token, "native", "service_worker");

        // Simulated extension: an agent command lost in transit (never answered), then the installer's reload accepted,
        // then the service worker goes away as chrome.runtime.reload() does.
        var agentCommandSeen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reloadAnswered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closeNow = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var extension = Task.Run(async () =>
        {
            while (true)
            {
                string? raw = await FakeExtension.ReceiveAsync(workerWs, ct);
                if (raw is null) return;
                var command = (JsonObject)JsonNode.Parse(channel.Open(JsonNode.Parse(raw)))!;
                if ((string?)command["action"] == "navigate") { agentCommandSeen.TrySetResult(); continue; }
                Assert.Equal("reload_extension", (string?)command["action"]);
                var reply = new JsonObject { ["requestId"] = command["requestId"]!.DeepClone(), ["success"] = true, ["data"] = new JsonObject { ["reloading"] = true } };
                await FakeExtension.SendAsync(workerWs, channel.Seal(reply.ToJsonString()), ct);
                reloadAnswered.TrySetResult();
                await closeNow.Task;
                workerWs.Abort();  // chrome.runtime.reload(): the service worker vanishes without a close handshake
                return;
            }
        }, ct);

        var lost = CommandAsync(http, bridge.HttpPort, "navigate", new JsonObject { ["tab_id"] = 42, ["url"] = "https://example.com" }, "Claude", "claude-session1");
        await agentCommandSeen.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        var reload = await CommandAsync(http, bridge.HttpPort, "reload_extension", new JsonObject { ["drain_s"] = 20 }, ExtensionRefresh.InstallerAgent, "installer-0123456789ab", 25);
        Assert.True((bool)reload["success"]!, reload.ToJsonString());
        await reloadAnswered.Task;

        // Sent after the reload was accepted: refused at once, nothing reaches the extension.
        var stopwatch = Stopwatch.StartNew();
        var refused = await CommandAsync(http, bridge.HttpPort, "click", new JsonObject { ["tab_id"] = 42, ["selector"] = "#go" }, "Codex", "codex-session1");
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5));
        Assert.False((bool)refused["success"]!);
        Assert.Equal(BridgeServer.ReloadingMessage, (string?)refused["error"]);

        // The command still waiting when the extension reloads gets its answer too: never run, safe to resend.
        closeNow.TrySetResult();
        var lostAnswer = await lost.WaitAsync(TimeSpan.FromSeconds(8), ct);
        Assert.False((bool)lostAnswer["success"]!);
        Assert.Equal(BridgeServer.ReloadingMessage, (string?)lostAnswer["error"]);
        foreach (var answer in new[] { refused, lostAnswer })
        {
            var outcome = (JsonObject)JsonNode.Parse(McpServer.WithOutcome(new JsonObject { ["status"] = "error", ["error"] = answer["error"]!.DeepClone() }.ToJsonString(), idempotent: false))!;
            Assert.Equal("not_done", (string?)outcome["outcome"]);
            Assert.True((bool)outcome["retry_safe"]!);
        }
        await extension;
    }

    private static async Task<string> LogLineAsync(string logFile, string marker)
    {
        var ct = TestContext.Current.CancellationToken;
        for (int i = 0; i < 100; i++)
        {
            if (File.Exists(logFile))
            {
                using var stream = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                string text = await new StreamReader(stream).ReadToEndAsync(ct);
                if (text.Contains(marker, StringComparison.Ordinal)) return text;
            }
            await Task.Delay(100, ct);
        }
        Assert.Fail($"bridge.log has no line with {marker}");
        return "";
    }

    [Fact]
    public async Task AnExtensionLinkCycleIsTwoLinesInBridgeLog()
    {
        // 06-13/12: four INFO lines per Chrome session (each role authenticated, then disconnected), 63 cycles a week.
        string logFile = _dir["bridge.log"];
        await using var bridge = new BridgeServer(port: 0, httpPort: 0, tokenFile: _tokenFile, logFile: logFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        var worker = await FakeExtension.ConnectAsync(bridge.WsPort);
        await FakeExtension.HandshakeAsync(worker, _token, "native", "service_worker");
        var offscreen = await FakeExtension.ConnectAsync(bridge.WsPort);
        await FakeExtension.HandshakeAsync(offscreen, _token, "native", "offscreen");
        await LogLineAsync(logFile, "Chrome Extension connected: role=service_worker");
        // The offscreen document lost alone, then back: one line when it comes back.
        offscreen.Abort();
        offscreen.Dispose();
        await Task.Delay(300, TestContext.Current.CancellationToken);
        offscreen = await FakeExtension.ConnectAsync(bridge.WsPort);
        await FakeExtension.HandshakeAsync(offscreen, _token, "native", "offscreen");
        await LogLineAsync(logFile, "Chrome Extension link back: role=offscreen");
        // Chrome closed: both roles go, one line.
        worker.Abort();
        offscreen.Abort();
        string log = await LogLineAsync(logFile, "Chrome Extension disconnected:");
        await Task.Delay(300, TestContext.Current.CancellationToken);
        using (var stream = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            log = await new StreamReader(stream).ReadToEndAsync(TestContext.Current.CancellationToken);
        var lines = log.Split('\n').Where(l => l.Contains("Chrome Extension", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, lines.Count);
        Assert.Matches(@"Chrome Extension disconnected: extension=\S+ after \d+ s$", lines[2].TrimEnd('\r'));
        Assert.DoesNotContain("lost earlier", lines[2], StringComparison.Ordinal);
        worker.Dispose();
        offscreen.Dispose();
    }

    [Theory]
    [InlineData(0, "0 s")]
    [InlineData(59, "59 s")]
    [InlineData(28 * 60 + 42, "28 min")]
    [InlineData(2 * 3600 + 5 * 60, "2 h 05 min")]
    public void ALinkDurationIsShort(int seconds, string expected) => Assert.Equal(expected, BridgeServer.LinkDuration(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public async Task ACommandTimeoutIsWrittenToBridgeLogWithoutItsParameters()
    {
        string logFile = _dir["bridge.log"];
        await using var bridge = new BridgeServer(port: 0, httpPort: 0, tokenFile: _tokenFile, logFile: logFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        using var http = Http();
        using var workerWs = await FakeExtension.ConnectAsync(bridge.WsPort);
        await FakeExtension.HandshakeAsync(workerWs, _token, "native", "service_worker");
        // The extension takes the command and never answers.
        var answer = await CommandAsync(http, bridge.HttpPort, "navigate", new JsonObject { ["tab_id"] = 42, ["url"] = "https://example.com/private?q=secret-term" }, "Claude", "claude-session1", timeout: 1);
        Assert.False((bool)answer["success"]!);
        Assert.Contains("timed out", (string?)answer["error"]);
        string log = await LogLineAsync(logFile, "Command timeout:");
        string line = log.Split('\n').Single(l => l.Contains("Command timeout:", StringComparison.Ordinal));
        Assert.Contains(" WARNING ", line, StringComparison.Ordinal);
        Assert.Contains("action=navigate agent=Claude", line, StringComparison.Ordinal);
        Assert.Contains("no answer", line, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-term", log, StringComparison.Ordinal);
        Assert.DoesNotContain("example.com", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATimeoutSaysItsDelayPlainlyAndWhatTheExtensionStillHolds()
    {
        // "timed out after 11,479692900000373s" (French culture, every decimal), and nothing said about the commands the
        // extension held while it stayed silent for about 20 minutes (02/12, 03/12, 6 or 7 sessions at work).
        // The bridge started under a French culture, as on the user's PC.
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("fr-FR");
        try { await TimeoutUnderTheCurrentCultureAsync(); }
        finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
    }

    private async Task TimeoutUnderTheCurrentCultureAsync()
    {
        string logFile = _dir["bridge.log"];
        await using var bridge = new BridgeServer(port: 0, httpPort: 0, tokenFile: _tokenFile, logFile: logFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        var ct = TestContext.Current.CancellationToken;
        using var workerWs = await FakeExtension.ConnectAsync(bridge.WsPort);
        await FakeExtension.HandshakeAsync(workerWs, _token, "native", "service_worker");
        int received = 0;
        var twoSeen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var extension = Task.Run(async () =>
        {
            // Takes every command and never answers.
            while (await FakeExtension.ReceiveAsync(workerWs, ct) is not null)
                if (Interlocked.Increment(ref received) == 2) twoSeen.TrySetResult();
        }, ct);
        {
            using var waiting = Http();
            var held = new[]
            {
                CommandAsync(waiting, bridge.HttpPort, "wait_for", new JsonObject { ["tab_id"] = 41, ["text"] = "x" }, "Codex", "codex-session1", timeout: 30),
                CommandAsync(waiting, bridge.HttpPort, "wait_for", new JsonObject { ["tab_id"] = 43, ["text"] = "y" }, "Claude", "claude-session2", timeout: 30),
            };
            await twoSeen.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
            using var http = Http();
            var answer = await CommandAsync(http, bridge.HttpPort, "click", new JsonObject { ["tab_id"] = 42, ["selector"] = "#go" }, "Claude", "claude-session1", timeout: 1.479692900000373);
            Assert.False((bool)answer["success"]!);
            string error = (string)answer["error"]!;
            Assert.StartsWith("Command 'click' timed out after 1.5s (2 other command(s) pending in the extension: wait_for x2; oldest sent ", error, StringComparison.Ordinal);
            Assert.Matches(@"oldest sent \d+(\.\d)?s ago\)\.$", error);
            string log = await LogLineAsync(logFile, "action=click");
            string line = log.Split('\n').Single(l => l.Contains("action=click", StringComparison.Ordinal));
            Assert.Contains("after=1.5s (sent, no answer from the extension; 2 other command(s) pending in the extension: wait_for x2;", line, StringComparison.Ordinal);
            waiting.CancelPendingRequests();
            foreach (var task in held) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        }
        workerWs.Abort();
        try { await extension; } catch (Exception e) when (e is WebSocketException or OperationCanceledException) { /* aborted on purpose */ }
    }

    [Fact]
    public async Task FailuresTheExtensionSetAsideReachBridgeLogCleaned()
    {
        string logFile = _dir["bridge.log"];
        await using var bridge = new BridgeServer(port: 0, httpPort: 0, tokenFile: _tokenFile, logFile: logFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        var ct = TestContext.Current.CancellationToken;
        using var workerWs = await FakeExtension.ConnectAsync(bridge.WsPort);
        var (_, _, channel) = await FakeExtension.HandshakeAsync(workerWs, _token, "native", "service_worker");
        var keepalive = new JsonObject
        {
            ["event"] = "keepalive",
            ["timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            ["version"] = "2.40.4",
            ["swallowed"] = new JsonArray(
                new JsonObject { ["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), ["where"] = "debugger detach", ["type"] = "Error", ["error"] = "Debugger is not attached to the tab with id: 7.", ["count"] = 3 },
                // An older or foreign extension sending raw text: cleaned by the engine too.
                new JsonObject { ["where"] = "tab address", ["error"] = "Cannot access https://bank.example/a?token=abc and \"typed value\"" }),
        };
        await FakeExtension.SendAsync(workerWs, channel.Seal(keepalive.ToJsonString()), ct);
        string log = await LogLineAsync(logFile, "where=tab address");
        var lines = log.Split('\n').Where(l => l.Contains("Extension set aside:", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, lines.Count);
        Assert.All(lines, l => Assert.Contains(" WARNING ", l, StringComparison.Ordinal));
        Assert.Contains("version=2.40.4", lines[0], StringComparison.Ordinal);
        Assert.Contains("where=debugger detach error=Error: Debugger is not attached to the tab with id: 7. (x3)", lines[0], StringComparison.Ordinal);
        Assert.DoesNotContain("bank.example", log, StringComparison.Ordinal);
        Assert.DoesNotContain("token=abc", log, StringComparison.Ordinal);
        Assert.DoesNotContain("typed value", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UploadFromASecretsFolderIsRefusedBeforeReachingTheExtension()
    {
        await using var bridge = StartBridge();
        using var http = Http();
        var ct = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{bridge.HttpPort}/api/command")
        {
            Content = new StringContent(new JsonObject
            {
                ["action"] = "upload",
                ["params"] = new JsonObject { ["files"] = new JsonArray(Path.Join(BridgeSecurity.HomeDir(), ".ssh", "id_ed25519")), ["tab_id"] = 7 },
                ["timeout"] = 5.0,
            }.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(BridgeSecurity.AgentHeader, "Claude");
        request.Headers.Add(BridgeSecurity.ClientHeader, "claude-test1234");
        using var response = await http.SendAsync(request, ct);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}

/// <summary>Self-update routes of the native bridge (test_update.py, bridge part): token required, a developer checkout
/// is refused honestly with 409 and its state stays idle.</summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class BridgeUpdateTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly EnvScope _env;
    private readonly string _tokenFile;
    private readonly string _token;
    private string StatusFile => Path.Join(_dir.Path, "status", "browser.json");

    public BridgeUpdateTests()
    {
        _env = new EnvScope(("NEXUS_STATUS_DIR", Path.Join(_dir.Path, "status")));
        _tokenFile = _dir["bridge-token"];
        _token = BridgeSecurity.LoadOrCreateToken(_tokenFile);
    }

    public void Dispose()
    {
        _env.Dispose();
        _dir.Dispose();
    }

    private static async Task<(HttpStatusCode Code, JsonObject Body)> UpdateAsync(BridgeServer bridge, HttpMethod method, string? token)
    {
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(method, $"http://127.0.0.1:{bridge.HttpPort}/api/update");
        if (method == HttpMethod.Post) request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        if (token is not null) request.Headers.Add(BridgeSecurity.TokenHeader, token);
        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, (JsonObject)JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!);
    }

    private BridgeServer StartBridge()
    {
        var bridge = new BridgeServer(port: 0, httpPort: 0, tokenFile: _tokenFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        return bridge;
    }

    [Fact]
    public async Task GetReportsTheStoredStatus()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StatusFile)!);
        File.WriteAllText(StatusFile, new JsonObject { ["version"] = BridgeSecurity.Version, ["latest"] = "99.0.0" }.ToJsonString());
        await using var bridge = StartBridge();
        var (code, body) = await UpdateAsync(bridge, HttpMethod.Get, _token);
        Assert.Equal(HttpStatusCode.OK, code);
        Assert.Equal("browser", (string?)body["product"]);
        Assert.Equal("99.0.0", (string?)body["latest"]);
        Assert.Equal(BridgeSecurity.Version, (string?)body["version"]);
        Assert.Equal("idle", (string?)body["state"]);
        Assert.True((bool)body["success"]!);
    }

    [Fact]
    public async Task GetWithoutStatusFileDefaultsToTheRunningVersion()
    {
        await using var bridge = StartBridge();
        var (code, body) = await UpdateAsync(bridge, HttpMethod.Get, _token);
        Assert.Equal(HttpStatusCode.OK, code);
        Assert.Equal("browser", (string?)body["product"]);
        Assert.Equal(BridgeSecurity.Version, (string?)body["version"]);
        Assert.Equal("idle", (string?)body["state"]);
    }

    [Theory]
    [InlineData(true, "idle")]
    [InlineData(false, "deferred")]
    public async Task ADeferredUpdateEndsOnceTheRunningVersionIsTheLatest(bool installed, string state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StatusFile)!);
        // Checked just now: the bridge reads the stored version, without the network.
        File.WriteAllText(StatusFile, new JsonObject
        {
            ["latest"] = installed ? BridgeSecurity.Version : "99.0.0",
            ["state"] = "deferred",
            ["message"] = "NexusSystem maintenance requested",
            ["checked_at"] = DateTimeOffset.UtcNow.ToString("O"),
        }.ToJsonString());
        await using var bridge = StartBridge();
        await bridge.CheckUpdateAsync(TestContext.Current.CancellationToken);
        var (_, body) = await UpdateAsync(bridge, HttpMethod.Get, _token);
        Assert.Equal(state, (string?)body["state"]);
        Assert.Equal(installed ? null : "NexusSystem maintenance requested", (string?)body["message"]);
    }

    /// <summary>Answered before any hand-over: neither NexusSystem's maintenance (which would leave "deferred" for good)
    /// nor the refusal of a developer checkout, which comes after it.</summary>
    [Fact]
    public async Task PostWhenTheRunningVersionIsTheLatestEndsIdleWithoutAHandOver()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StatusFile)!);
        File.WriteAllText(StatusFile, new JsonObject
        {
            ["latest"] = BridgeSecurity.Version,
            ["state"] = "deferred",
            ["message"] = "NexusSystem maintenance requested",
            ["checked_at"] = DateTimeOffset.UtcNow.ToString("O"),
        }.ToJsonString());
        await using var bridge = StartBridge();
        var (code, posted) = await UpdateAsync(bridge, HttpMethod.Post, _token);
        Assert.Equal(HttpStatusCode.OK, code);
        Assert.Equal("idle", (string?)posted["state"]);
        var (_, read) = await UpdateAsync(bridge, HttpMethod.Get, _token);
        Assert.Equal("idle", (string?)read["state"]);
        Assert.Contains("is the latest version", (string?)read["message"]);
    }

    [Fact]
    public async Task PostOnADeveloperCheckoutIsRefusedWithConflict()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StatusFile)!);
        File.WriteAllText(StatusFile, new JsonObject { ["version"] = BridgeSecurity.Version, ["latest"] = "99.0.0" }.ToJsonString());
        await using var bridge = StartBridge();
        var (code, body) = await UpdateAsync(bridge, HttpMethod.Post, _token);
        Assert.Equal(HttpStatusCode.Conflict, code);
        Assert.False((bool)body["success"]!);
        Assert.Contains("Developer checkout", (string?)body["message"]);
        Assert.Contains("git", (string?)body["message"]);
        Assert.Equal("idle", (string?)JsonNode.Parse(File.ReadAllText(StatusFile))!["state"]);
    }

    [Fact]
    public async Task UpdateRoutesNeedTheToken()
    {
        await using var bridge = StartBridge();
        Assert.Equal(HttpStatusCode.Unauthorized, (await UpdateAsync(bridge, HttpMethod.Get, "faux")).Code);
        Assert.Equal(HttpStatusCode.Unauthorized, (await UpdateAsync(bridge, HttpMethod.Post, null)).Code);
        Assert.False(File.Exists(StatusFile));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("NexusMaintenance.exe", true)]
    [InlineData("get-nexus.ps1", true)]
    public void NexusSystemMaintenanceIsFoundByItsEngineOrItsOlderWorker(string? file, bool expected)
    {
        var home = _dir["home"];
        var root = Directory.CreateDirectory(Path.Join(home, ".nexus", "nexussystem", "maintenance")).FullName;
        if (file is not null) File.WriteAllText(Path.Join(root, file), "");
        Assert.Equal(expected, BridgeServer.NexusSystemMaintenanceInstalled(home));
    }

    [Fact]
    public async Task OtherMethodsAreNotAllowed()
    {
        await using var bridge = StartBridge();
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await UpdateAsync(bridge, HttpMethod.Put, _token)).Code);
    }
}
