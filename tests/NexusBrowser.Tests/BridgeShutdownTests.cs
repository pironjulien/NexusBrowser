using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

public sealed class BridgeShutdownTests : IDisposable
{
    private readonly TempDir _dir = new();
    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task ShutdownRequiresAuthenticationExactInstanceAndUnownedTabsInEveryProfile()
    {
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        await using var bridge = new BridgeServer(port: 0, tokenFile: tokenFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        using var ws = await FakeExtension.ConnectAsync(bridge.WsPort);
        var (_, _, channel) = await FakeExtension.HandshakeAsync(ws, token, "native", "service_worker");
        int ownership = 0;
        var received = new List<JsonObject>();
        using var stop = new CancellationTokenSource();
        var responder = FakeExtension.RespondAsync(ws, channel, received, _ => ownership == 1 ? new JsonArray(new JsonObject()) :
            new JsonArray(new JsonObject { ["id"] = 17, ["owner"] = ownership == 0 ? "Codex" : null, ["state"] = ownership == 0 ? "other" : "user" }), stop.Token);
        // A newer profile with no owned tab becomes SelectTarget: the earlier profile must still be checked.
        using var otherProfile = await FakeExtension.ConnectAsync(bridge.WsPort);
        var (_, _, otherChannel) = await FakeExtension.HandshakeAsync(otherProfile, token, "native", "service_worker");
        var otherResponder = FakeExtension.RespondAsync(otherProfile, otherChannel, [], _ => new JsonArray(), stop.Token);
        using var http = new HttpClient();
        string url = $"http://127.0.0.1:{bridge.HttpPort}";
        using (var empty = new StringContent("{}"))
        using (var anonymous = await http.PostAsync(url + "/api/shutdown", empty, TestContext.Current.CancellationToken))
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        http.DefaultRequestHeaders.Add(BridgeSecurity.TokenHeader, token);
        var state = JsonNode.Parse(await http.GetStringAsync(url + "/api/status", TestContext.Current.CancellationToken))!;
        async Task<HttpResponseMessage> Shutdown(string instance)
        {
            using var body = new StringContent(new JsonObject { ["pid"] = Environment.ProcessId, ["instance_id"] = instance }.ToJsonString(), Encoding.UTF8, "application/json");
            return await http.PostAsync(url + "/api/shutdown", body, TestContext.Current.CancellationToken);
        }
        foreach (var body in new[] { "[]", "{}", "{\"instance_id\":4,\"pid\":\"x\"}" }.Select(malformed => new StringContent(malformed)))
        {
            using (body)
            {
                using var refused = await http.PostAsync(url + "/api/shutdown", body, TestContext.Current.CancellationToken);
                Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            }
        }
        using (var wrong = await Shutdown("another-instance")) Assert.Equal(HttpStatusCode.Conflict, wrong.StatusCode);
        using (var busy = await Shutdown(state["instance_id"]!.ToString())) Assert.Equal(HttpStatusCode.Conflict, busy.StatusCode);
        Assert.False(bridge.ShutdownRequested.IsCompleted);
        Assert.Equal("list_tabs", Assert.Single(received)["action"]!.ToString()); // ownership read only, no tab closed
        ownership = 1;
        using (var malformedOwnership = await Shutdown(state["instance_id"]!.ToString())) Assert.Equal(HttpStatusCode.Conflict, malformedOwnership.StatusCode);
        Assert.False(bridge.ShutdownRequested.IsCompleted);
        ownership = 2;
        using (var accepted = await Shutdown(state["instance_id"]!.ToString())) Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        await bridge.ShutdownRequested.WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<InvalidOperationException>(() => bridge.SendCommandToChromeAsync("create_tab"));
        Assert.All(received, command => Assert.Equal("list_tabs", command["action"]!.ToString()));
        stop.Cancel();
        await Task.WhenAll(responder, otherResponder);
    }

    [Fact]
    public async Task AnIdleAgentsTabsNoLongerHoldTheUpgradeAndTheInstallerSaysWhyItWaits()
    {
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        await using var bridge = new BridgeServer(port: 0, tokenFile: tokenFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        using var ws = await FakeExtension.ConnectAsync(bridge.WsPort);
        var (_, _, channel) = await FakeExtension.HandshakeAsync(ws, token, "native", "service_worker");
        var received = new List<JsonObject>();
        using var stop = new CancellationTokenSource();
        var responder = FakeExtension.RespondAsync(ws, channel, received,
            _ => new JsonArray(new JsonObject { ["id"] = 23, ["owner"] = "Antigravity", ["state"] = "other" }), stop.Token);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        // An agent that has just worked keeps the bridge, and the installer's report names why.
        var (code, report) = await BridgeShutdown.RunAsync(http, bridge.HttpPort, tokenFile, Environment.ProcessId, 2, ct: TestContext.Current.CancellationToken);
        Assert.Equal(3, code);
        Assert.Contains("An agent is working in its Chrome tabs (23 (Antigravity)", report["message"]!.ToString());
        Assert.False(bridge.ShutdownRequested.IsCompleted);
        // Idle past the threshold: its tab stays its own (nothing is closed) and the upgrade goes ahead.
        bridge.AgentIdleBeforeUpgrade = TimeSpan.Zero;
        var (accepted, _) = await BridgeShutdown.RunAsync(http, bridge.HttpPort, tokenFile, Environment.ProcessId, 0.2,
            processRunning: _ => !bridge.ShutdownRequested.IsCompleted, ct: TestContext.Current.CancellationToken);
        Assert.Equal(0, accepted);
        Assert.All(received, command => Assert.Equal("list_tabs", command["action"]!.ToString()));
        stop.Cancel();
        await responder;
    }

    [Fact]
    public async Task HeartbeatsAloneNeverKeepAnIdleAgentsTabsHoldingTheBridge()
    {
        // 18/12/2026: every live MCP session beats every few tens of seconds; counted as agent work, they kept the
        // 2.42.2 bridge for hours although its agents had stopped working.
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        await using var bridge = new BridgeServer(port: 0, tokenFile: tokenFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        using var ws = await FakeExtension.ConnectAsync(bridge.WsPort);
        var (_, _, channel) = await FakeExtension.HandshakeAsync(ws, token, "native", "service_worker");
        using var stop = new CancellationTokenSource();
        var responder = FakeExtension.RespondAsync(ws, channel, [], command => command["action"]!.ToString() == "list_tabs"
            ? new JsonArray(new JsonObject { ["id"] = 31, ["owner"] = "Codex", ["state"] = "other" })
            : new JsonObject(), stop.Token);
        bridge.AgentIdleBeforeUpgrade = TimeSpan.FromMilliseconds(800);
        var agent = ("Codex", "codex-worker");
        await bridge.SendCommandToChromeAsync("eval", new JsonObject(), 5, agent);  // the agent's last real command
        // Its session keeps beating (and an installer refresh pings) all along: none of it is the agent working.
        using var beating = new CancellationTokenSource();
        var beats = Task.Run(async () =>
        {
            while (!beating.IsCancellationRequested)
            {
                try
                {
                    await bridge.SendCommandToChromeAsync("heartbeat", new JsonObject { ["reclaim"] = false }, 5, agent);
                    await bridge.SendCommandToChromeAsync("ping", new JsonObject(), 5, (ExtensionRefresh.InstallerAgent, "installer-refresh"));
                }
                catch (InvalidOperationException) { return; }  // the bridge stopped
                await Task.Delay(50);
            }
        }, TestContext.Current.CancellationToken);
        await Task.Delay(1200, TestContext.Current.CancellationToken);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var (code, report) = await BridgeShutdown.RunAsync(http, bridge.HttpPort, tokenFile, Environment.ProcessId, 0.5,
            processRunning: _ => !bridge.ShutdownRequested.IsCompleted, ct: TestContext.Current.CancellationToken);
        beating.Cancel();
        await beats;
        Assert.True(code == 0, report.ToJsonString());
        Assert.True(bridge.ShutdownRequested.IsCompleted);
        stop.Cancel();
        await responder;
    }

    [Fact]
    public async Task ABridgeReloadsAnOlderExtensionOnceAndNeverANewerOne()
    {
        // Since 2.43.2 a kept bridge keeps its extension's version too: the bridge that replaces it brings it along.
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        await using var bridge = new BridgeServer(port: 0, tokenFile: tokenFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        async Task<List<JsonObject>> Connect(string version)
        {
            var ws = await FakeExtension.ConnectAsync(bridge.WsPort);
            var received = new List<JsonObject>();
            var (_, _, channel) = await FakeExtension.HandshakeAsync(ws, token, "native", "service_worker", version: version);
            _ = FakeExtension.RespondAsync(ws, channel, received, _ => new JsonObject { ["ok"] = true }, TestContext.Current.CancellationToken);
            return received;
        }
        List<string> Actions(List<JsonObject> received) { lock (received) return [.. received.Select(c => c["action"]!.ToString())]; }
        var older = await Connect("2.0.0");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!Actions(older).Contains("reload_extension") && clock.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(50, TestContext.Current.CancellationToken);
        var reload = older.First(c => c["action"]!.ToString() == "reload_extension");
        Assert.Equal("Installer", reload["client"]!["agent"]!.ToString());  // the extension accepts a reload from the installer only
        Assert.Equal(20, (int)reload["params"]!["drain_s"]!);
        var newer = await Connect(BridgeSecurity.Version.Split('+', '-')[0]);
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("reload_extension", Actions(newer));
    }

    // Copy of the extension signed by the Chrome Web Store (its ID is not the unpacked one of this install).
    private const string StoreId = "fjapmaccbgdfneoccclmlpgknbbfkaco";
    private const string StoreOrigin = "chrome-extension://" + StoreId;

    private static List<string> ActionsOf(List<JsonObject> received) { lock (received) return [.. received.Select(c => c["action"]!.ToString())]; }

    private static async Task Until(Func<bool> done, double seconds = 10)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!done() && clock.Elapsed < TimeSpan.FromSeconds(seconds)) await Task.Delay(50, TestContext.Current.CancellationToken);
    }

    /// <summary>A fake extension that answers each command with the reply built for it (success, data, error).</summary>
    private static async Task<List<JsonObject>> ConnectExtension(BridgeServer bridge, string token, string version,
        Func<JsonObject, JsonObject> reply, string extensionId = FakeExtension.Id)
    {
        var ct = TestContext.Current.CancellationToken;
        var ws = await FakeExtension.ConnectAsync(bridge.WsPort, "chrome-extension://" + extensionId);
        var (_, _, channel) = await FakeExtension.HandshakeAsync(ws, token, "native", "service_worker", extensionId, version);
        var received = new List<JsonObject>();
        _ = Task.Run(async () =>
        {
            while (ws.State == System.Net.WebSockets.WebSocketState.Open)
            {
                string? raw;
                try { raw = await FakeExtension.ReceiveAsync(ws, ct); }
                catch (Exception ex) when (ex is System.Net.WebSockets.WebSocketException or OperationCanceledException) { return; }
                if (raw is null) return;
                var command = (JsonObject)JsonNode.Parse(channel.Open(JsonNode.Parse(raw)))!;
                lock (received) received.Add(command);
                var answer = reply(command);
                answer["requestId"] = command["requestId"]!.DeepClone();
                try { await FakeExtension.SendAsync(ws, channel.Seal(answer.ToJsonString()), ct); }
                catch (Exception ex) when (ex is System.Net.WebSockets.WebSocketException or OperationCanceledException) { return; }
            }
        }, ct);
        return received;
    }

    private static JsonObject Ok(JsonNode? data) => new() { ["success"] = true, ["data"] = data };
    private static JsonObject Refused(string error) => new() { ["success"] = false, ["error"] = error };

    [Fact]
    public async Task AnUnacceptedBridgeReloadIsRetriedByALaterConnectionButNeverChurns()
    {
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        await using var bridge = new BridgeServer(port: 0, tokenFile: tokenFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        bool accept = false;
        JsonObject Reply(JsonObject command) => command["action"]!.ToString() != "reload_extension" ? Ok(new JsonObject()) : accept
            ? Ok(new JsonObject { ["reloading"] = true })
            : Refused("reload_extension deferred: 1 command(s) still running after 20 s. Nothing was reloaded; agents keep working.");
        var first = await ConnectExtension(bridge, token, "2.0.0", Reply);
        await Until(() => ActionsOf(first).Contains("reload_extension"));
        Assert.Contains("reload_extension", ActionsOf(first));
        await Task.Delay(300, TestContext.Current.CancellationToken);
        // Reconnecting at once retries nothing (at most one reload per 2 minutes per extension and version).
        var churn = await ConnectExtension(bridge, token, "2.0.0", Reply);
        await Task.Delay(1000, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("reload_extension", ActionsOf(churn));
        // Past that interval, the next connection of the same extension tries again: the deferred reload was not final.
        bridge.ReloadRetryInterval = TimeSpan.Zero;
        accept = true;
        var retry = await ConnectExtension(bridge, token, "2.0.0", Reply);
        await Until(() => ActionsOf(retry).Contains("reload_extension"));
        Assert.Contains("reload_extension", ActionsOf(retry));
        await Task.Delay(300, TestContext.Current.CancellationToken);
        // Accepted: never asked again for that version.
        var after = await ConnectExtension(bridge, token, "2.0.0", Reply);
        await Task.Delay(1000, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("reload_extension", ActionsOf(after));
    }

    /// <summary>A version that changes only the engine keeps the extension's own version: reloading it would bring back the same
    /// one, and interrupt the commands under way (CI of 2.47.4: extension 2.47.3, up to date, reloaded in the middle of a call).</summary>
    [Fact]
    public async Task AnExtensionAtItsShippedVersionIsNotReloadedByANewerEngine()
    {
        Assert.Equal((string?)JsonNode.Parse(File.ReadAllText(Repo.File("extension", "manifest.json")))!["version"], new BridgeServer(port: 0, tokenFile: _dir["other"]).ShippedExtension);
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        await using var bridge = new BridgeServer(port: 0, tokenFile: tokenFile, allowedOrigins: [FakeExtension.Origin]) { ShippedExtension = "2.40.0" };
        bridge.Start();
        JsonObject Reply(JsonObject command) => Ok(new JsonObject { ["reloading"] = true });
        var current = await ConnectExtension(bridge, token, "2.40.0", Reply);
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("reload_extension", ActionsOf(current));
        var older = await ConnectExtension(bridge, token, "2.39.9", Reply);
        await Until(() => ActionsOf(older).Contains("reload_extension"));
        Assert.Contains("reload_extension", ActionsOf(older));
    }

    [Fact]
    public async Task TheBridgeNeverReloadsTheChromeWebStoreCopy()
    {
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        await using var bridge = new BridgeServer(port: 0, tokenFile: tokenFile, allowedOrigins: [FakeExtension.Origin, StoreOrigin]);
        bridge.Start();
        var store = await ConnectExtension(bridge, token, "2.0.0", _ => Ok(new JsonObject { ["reloading"] = true }), StoreId);
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("reload_extension", ActionsOf(store));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnOlderExtensionKnownByItsPingIsReloadedOnlyWhenItKeepsAgentTabs(bool keepsTabs)
    {
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        await using var bridge = new BridgeServer(port: 0, tokenFile: tokenFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        // Before 2.43.2 the hello carries no version: the bridge pings it.
        var features = new JsonArray(keepsTabs ? ["tab-ownership", ExtensionRefresh.ReloadDrainFeature] : (JsonNode?[])["tab-ownership"]);
        var older = await ConnectExtension(bridge, token, "", command => command["action"]!.ToString() == "ping"
            ? Ok(new JsonObject { ["version"] = "2.35.7", ["features"] = features.DeepClone() })
            : Ok(new JsonObject { ["reloading"] = true }));
        await Until(() => ActionsOf(older).Contains("ping"));
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Assert.Equal(keepsTabs, ActionsOf(older).Contains("reload_extension"));
    }

    [Fact]
    public async Task AnUnreadableProbeLetsALaterConnectionAskThatExtensionAgain()
    {
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        await using var bridge = new BridgeServer(port: 0, tokenFile: tokenFile, allowedOrigins: [FakeExtension.Origin, StoreOrigin]);
        bridge.Start();
        int pings = 0;
        var unpacked = await ConnectExtension(bridge, token, "", command => command["action"]!.ToString() != "ping" ? Ok(new JsonObject())
            : Ok(new JsonObject { ["version"] = Interlocked.Increment(ref pings) == 1 ? "?" : BridgeSecurity.Version.Split('+', '-')[0] }));
        await Until(() => ActionsOf(unpacked).Contains("ping"));
        await Task.Delay(300, TestContext.Current.CancellationToken);
        // A second extension connects: both are asked their version, the first one again since its answer was unreadable.
        var store = await ConnectExtension(bridge, token, "", _ => Ok(new JsonObject { ["version"] = "2.0.0" }), StoreId);
        await Until(() => ActionsOf(unpacked).Count(a => a == "ping") >= 2 && ActionsOf(store).Contains("ping"));  // two probes, in any order
        Assert.Equal(2, ActionsOf(unpacked).Count(a => a == "ping"));
        Assert.Contains("ping", ActionsOf(store));
    }

    [Fact]
    public async Task AStrictCommandNeverFallsBackToAnotherConnection()
    {
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        await using var bridge = new BridgeServer(port: 0, tokenFile: tokenFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        var other = await ConnectExtension(bridge, token, BridgeSecurity.Version.Split('+', '-')[0], _ => Ok(new JsonObject { ["reloading"] = true }));
        // The connection the bridge meant to reload is gone (reconnected, or another copy): nothing goes elsewhere.
        using var stream = new MemoryStream();
        using var socket = System.Net.WebSockets.WebSocket.CreateFromStream(stream, new System.Net.WebSockets.WebSocketCreationOptions { IsServer = true });
        var gone = new BridgeServer.BridgeClientConnection(socket, "service_worker", FakeExtension.Id, new byte[32], 0);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => bridge.SendCommandToChromeAsync("reload_extension",
            new JsonObject { ["drain_s"] = 20 }, 5, (ExtensionRefresh.InstallerAgent, "bridge-reload-test"), target: gone, strictTarget: true));
        Assert.Equal(BridgeServer.TargetGoneMessage, error.Message);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("reload_extension", ActionsOf(other));
    }

    [Fact]
    public async Task RunningCommandFinishesBeforeShutdownCanBeAccepted()
    {
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        await using var bridge = new BridgeServer(port: 0, tokenFile: tokenFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        using var ws = await FakeExtension.ConnectAsync(bridge.WsPort);
        var (_, _, channel) = await FakeExtension.HandshakeAsync(ws, token, "native", "service_worker");
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        using var stop = new CancellationTokenSource();
        var responder = FakeExtension.RespondAsync(ws, channel, [], command =>
        {
            if (command["action"]!.ToString() == "eval") { arrived.TrySetResult(); Assert.True(release.Wait(TimeSpan.FromSeconds(10))); return new JsonObject { ["finished"] = true }; }
            return new JsonArray();
        }, stop.Token);
        using var http = new HttpClient();
        http.DefaultRequestHeaders.Add(BridgeSecurity.TokenHeader, token);
        string url = $"http://127.0.0.1:{bridge.HttpPort}";
        var state = JsonNode.Parse(await http.GetStringAsync(url + "/api/status", TestContext.Current.CancellationToken))!;
        var running = bridge.SendCommandToChromeAsync("eval", new JsonObject(), 10, ("Codex", "codex-active-call"));
        try
        {
            await arrived.Task.WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
            using var body = new StringContent(new JsonObject { ["pid"] = Environment.ProcessId, ["instance_id"] = state["instance_id"]!.ToString() }.ToJsonString(), Encoding.UTF8, "application/json");
            using var refusal = await http.PostAsync(url + "/api/shutdown", body, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Conflict, refusal.StatusCode);
            Assert.False(bridge.ShutdownRequested.IsCompleted);
        }
        finally { release.Set(); }
        Assert.True((bool)(await running)!["finished"]!);
        stop.Cancel();
        await responder;
    }

    [Fact]
    public async Task AnExtensionThatDisconnectsDuringTheOwnershipProbeStillGetsTheBridgeKeptAnswer()
    {
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        await using var bridge = new BridgeServer(port: 0, tokenFile: tokenFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        using var ws = await FakeExtension.ConnectAsync(bridge.WsPort);
        await FakeExtension.HandshakeAsync(ws, token, "native", "service_worker");
        // The extension goes away as soon as the probe reaches it (Chrome closing, service worker reloaded).
        var leaves = Task.Run(async () => { await FakeExtension.ReceiveAsync(ws, TestContext.Current.CancellationToken); ws.Abort(); }, TestContext.Current.CancellationToken);
        using var http = new HttpClient();
        http.DefaultRequestHeaders.Add(BridgeSecurity.TokenHeader, token);
        string url = $"http://127.0.0.1:{bridge.HttpPort}";
        var state = JsonNode.Parse(await http.GetStringAsync(url + "/api/status", TestContext.Current.CancellationToken))!;
        using var body = new StringContent(new JsonObject { ["pid"] = Environment.ProcessId, ["instance_id"] = state["instance_id"]!.ToString() }.ToJsonString(), Encoding.UTF8, "application/json");
        using var kept = await http.PostAsync(url + "/api/shutdown", body, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, kept.StatusCode);
        var answer = JsonNode.Parse(await kept.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;
        Assert.True((bool)answer["deferred"]!);
        Assert.False(bridge.ShutdownRequested.IsCompleted);
        await leaves;
    }

    [Fact]
    public void InstallerNeverTerminatesAnExistingBridgeOrDaemon()
    {
        string install = File.ReadAllText(Repo.File("native", "Installer.cs")) + File.ReadAllText(Repo.File("get.ps1")) + File.ReadAllText(Repo.File("install.ps1"));
        Assert.DoesNotContain("Stop-Process", install);
        Assert.DoesNotContain("Stop-ScheduledTask", install);
        Assert.Contains("\"--shutdown-bridge\", \"--expected-pid\"", install);
    }

    [Fact]
    public async Task TargetedBridgeProcessExitsNormallyOnlyAfterItsOwnershipIsFree()
    {
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        using var bridge = new ChildProcess(NativeExe.Path, ["--bridge", "--port", "0", "--token-file", tokenFile]);
        async Task<string> Line() => await bridge.Process.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken).AsTask()
            .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken) ?? throw new InvalidOperationException(bridge.Stderr);
        await Line(); await Line();
        int wsPort = new Uri((await Line()).Trim()["WebSocket: ".Length..]).Port;
        int httpPort = new Uri((await Line()).Trim()["HTTP REST: ".Length..]).Port;
        using var ws = await FakeExtension.ConnectAsync(wsPort);
        var (_, _, channel) = await FakeExtension.HandshakeAsync(ws, token, "native", "service_worker");
        bool owned = true;
        using var stop = new CancellationTokenSource();
        var responder = FakeExtension.RespondAsync(ws, channel, [], _ => new JsonArray(new JsonObject { ["id"] = 17, ["owner"] = owned ? "Codex" : null, ["state"] = owned ? "other" : "user" }), stop.Token);
        using var http = new HttpClient();
        var refusal = await BridgeShutdown.RunAsync(http, httpPort, tokenFile, bridge.Process.Id, 3, ct: TestContext.Current.CancellationToken);
        Assert.Equal(3, refusal.Code);
        Assert.False(bridge.Process.HasExited);
        owned = false;
        var accepted = await BridgeShutdown.RunAsync(http, httpPort, tokenFile, bridge.Process.Id, 3, ct: TestContext.Current.CancellationToken);
        Assert.Equal(0, accepted.Code);
        Assert.True(bridge.Process.HasExited);
        Assert.Equal(0, bridge.Process.ExitCode);
        stop.Cancel();
        await responder;
    }

    private sealed class LegacyBridge : HttpMessageHandler
    {
        public int Posts;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post) Posts++;
            return Task.FromResult(Online());
        }

        // The caller (HttpClient) owns and disposes the response.
        private static HttpResponseMessage Online() => new(HttpStatusCode.OK) { Content = new StringContent("""{"status":"online","version":"2.33.0"}""") };
    }

    [Fact]
    public async Task OlderBridgeWithoutCooperativeProtocolIsDeferredWithoutAStopRequest()
    {
        string tokenFile = _dir["token"];
        BridgeSecurity.LoadOrCreateToken(tokenFile);
        using var handler = new LegacyBridge();
        using var http = new HttpClient(handler);
        var result = await BridgeShutdown.RunAsync(http, 9225, tokenFile, 123, 1, _ => true, TestContext.Current.CancellationToken);
        Assert.Equal(3, result.Code);
        Assert.False((bool)result.Report["stopped"]!);
        Assert.Equal(0, handler.Posts);
    }
}
