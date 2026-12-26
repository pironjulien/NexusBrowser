using System.Text;
using System.Text.Json.Nodes;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>browser_new_tab(auto_close=True): the bridge closes the tab once its agent is done with it, never one the user has or
/// is expected in.</summary>
public sealed class AutoCloseTests : IDisposable
{
    private readonly TempDir _dir = new();
    public void Dispose() => _dir.Dispose();

    private sealed class Rig : IAsyncDisposable
    {
        public required BridgeServer Bridge;
        public required System.Net.WebSockets.WebSocket Ws;
        public required Task Responder;
        public required HttpClient Http;
        public readonly CancellationTokenSource Stop = new();
        public readonly List<JsonObject> Received = [];
        public readonly Dictionary<int, bool> Tabs = [];  // id -> in front
        public bool AsksBeforeClosing;
        public string[] Reclaimed = [];
        private int _next = 100;

        public JsonNode? Answer(JsonObject command)
        {
            var p = command["params"] as JsonObject;
            lock (Tabs)
                switch ((string)command["action"]!)
                {
                    case "create_tab": Tabs[++_next] = false; return new JsonObject { ["id"] = _next };
                    case "list_tabs": return new JsonArray([.. Tabs.Select(t => (JsonNode)new JsonObject { ["id"] = t.Key, ["active"] = t.Value, ["owner"] = "Codex", ["state"] = "mine" })]);
                    case "close_tab" when AsksBeforeClosing: return new JsonObject { ["success"] = false, ["dialogOpened"] = true };
                    case "close_tab": Tabs.Remove((int)p!["tab_id"]!); return new JsonObject { ["success"] = true };
                    case "heartbeat": return new JsonObject { ["alive"] = true, ["reclaimed"] = new JsonArray([.. Reclaimed.Select(id => (JsonNode)int.Parse(id, System.Globalization.CultureInfo.InvariantCulture))]) };
                    default: return new JsonObject();
                }
        }

        public async Task<JsonObject> SendAsync(string action, JsonObject parameters, string client = "codex-first")
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{Bridge.HttpPort}/api/command")
            {
                Content = new StringContent(new JsonObject { ["action"] = action, ["params"] = parameters, ["timeout"] = 5 }.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            request.Headers.Add(BridgeSecurity.AgentHeader, "Codex");
            request.Headers.Add(BridgeSecurity.ClientHeader, client);
            using var response = await Http.SendAsync(request, TestContext.Current.CancellationToken);
            return (JsonObject)JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;
        }

        public async Task<int> OpenAsync(bool autoClose = true) =>
            (int)(await SendAsync("create-tab", new JsonObject { ["url"] = "https://a.example", ["autoClose"] = autoClose }))["data"]!["id"]!;

        public List<string> Actions { get { lock (Received) return [.. Received.Select(c => (string)c["action"]!)]; } }
        public JsonObject Last(string action) { lock (Received) return Received.Last(c => (string)c["action"]! == action); }
        public bool Open(int tab) { lock (Tabs) return Tabs.ContainsKey(tab); }

        public async Task UntilAsync(Func<bool> done, string what)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!done())
            {
                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), what + "; seen: " + string.Join(", ", Actions));
                await Task.Delay(20, TestContext.Current.CancellationToken);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await Stop.CancelAsync();
            await Responder;
            Ws.Dispose();
            Http.Dispose();
            await Bridge.DisposeAsync();
            Stop.Dispose();
        }
    }

    private async Task<Rig> StartAsync(int idleMs)
    {
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        var bridge = new BridgeServer(port: 0, tokenFile: tokenFile, allowedOrigins: [FakeExtension.Origin]) { AutoCloseAfter = TimeSpan.FromMilliseconds(idleMs) };
        bridge.Start();
        var ws = await FakeExtension.ConnectAsync(bridge.WsPort);
        var (_, _, channel) = await FakeExtension.HandshakeAsync(ws, token, "native", "service_worker");
        var http = new HttpClient();
        http.DefaultRequestHeaders.Add(BridgeSecurity.TokenHeader, token);
        var rig = new Rig { Bridge = bridge, Ws = ws, Http = http, Responder = Task.CompletedTask };
        rig.Responder = FakeExtension.RespondAsync(ws, channel, rig.Received, rig.Answer, rig.Stop.Token);
        return rig;
    }

    [Fact]
    public async Task ATabClosesByItselfWithItsAgentsIdentityAndALaterCommandSaysWhy()
    {
        await using var rig = await StartAsync(400);
        var opened = await rig.SendAsync("create-tab", new JsonObject { ["url"] = "https://a.example", ["autoClose"] = true });
        int tab = (int)opened["data"]!["id"]!;
        Assert.True((bool)opened["data"]!["auto_close"]!);
        Assert.Null(rig.Last("create_tab")["params"]!["autoClose"]);  // the bridge's own affair: the extension never sees it
        int kept = await rig.OpenAsync(autoClose: false);
        await rig.UntilAsync(() => !rig.Open(tab), "the tab never closed");
        Assert.Equal("codex-first", (string)rig.Last("close_tab")["client"]!["id"]!);
        Assert.Equal(tab, (int)rig.Last("close_tab")["params"]!["tab_id"]!);
        await Task.Delay(900, TestContext.Current.CancellationToken);
        Assert.True(rig.Open(kept));
        Assert.Single(rig.Actions, "close_tab");
    }

    [Fact]
    public async Task ACommandStartsItsTimeAgain()
    {
        await using var rig = await StartAsync(1500);
        int tab = await rig.OpenAsync();
        for (int i = 0; i < 5; i++)
        {
            await Task.Delay(500, TestContext.Current.CancellationToken);
            await rig.SendAsync("axtree", new JsonObject { ["tab_id"] = tab });
        }
        Assert.True(rig.Open(tab));
        await rig.UntilAsync(() => !rig.Open(tab), "the tab never closed");
    }

    [Fact]
    public async Task ATabInFrontOfTheUserOrWaitingForThemStays()
    {
        await using var rig = await StartAsync(300);
        int inFront = await rig.OpenAsync();
        lock (rig.Tabs) rig.Tabs[inFront] = true;
        int waiting = await rig.OpenAsync();
        await rig.SendAsync(BridgeServer.HoldTabAction, new JsonObject { ["tab_id"] = waiting });
        int stranger = await rig.OpenAsync();
        await rig.SendAsync(BridgeServer.HoldTabAction, new JsonObject { ["tab_id"] = stranger }, client: "codex-other");  // not its owner: no effect
        await rig.UntilAsync(() => !rig.Open(stranger), "the third tab never closed");
        await Task.Delay(900, TestContext.Current.CancellationToken);
        Assert.True(rig.Open(inFront));
        Assert.True(rig.Open(waiting));
        Assert.DoesNotContain("hold_tab", rig.Actions);
        // The agent goes on there: the hold ends with its command.
        await rig.SendAsync("click", new JsonObject { ["tab_id"] = waiting });
        await rig.UntilAsync(() => !rig.Open(waiting), "the tab stayed held after the agent went on");
        // The one the user had in front is left to them, even once they look elsewhere.
        lock (rig.Tabs) rig.Tabs[inFront] = false;
        await Task.Delay(700, TestContext.Current.CancellationToken);
        Assert.True(rig.Open(inFront));
    }

    [Fact]
    public async Task APageThatAsksBeforeClosingIsAnsweredStay()
    {
        await using var rig = await StartAsync(300);
        rig.AsksBeforeClosing = true;
        int tab = await rig.OpenAsync();
        await rig.UntilAsync(() => rig.Actions.Contains("handle_dialog"), "the page's question was never answered");
        Assert.False((bool)rig.Last("handle_dialog")["params"]!["accept"]!);
        await Task.Delay(700, TestContext.Current.CancellationToken);
        Assert.True(rig.Open(tab));
        Assert.Single(rig.Actions, "close_tab");
    }

    [Fact]
    public async Task ATabTakenOverByTheNextConversationClosesAsItsOwn()
    {
        await using var rig = await StartAsync(900);
        int tab = await rig.OpenAsync();
        rig.Reclaimed = [tab.ToString(System.Globalization.CultureInfo.InvariantCulture)];
        await rig.SendAsync("heartbeat", new JsonObject { ["reclaim"] = true }, client: "codex-second");
        await rig.UntilAsync(() => !rig.Open(tab), "the tab never closed");
        Assert.Equal("codex-second", (string)rig.Last("close_tab")["client"]!["id"]!);
    }

    [Theory]
    [InlineData("release-tab")]
    [InlineData("close-tab")]
    public async Task ATabGivenBackOrClosedIsNoLongerWatched(string action)
    {
        await using var rig = await StartAsync(400);
        int tab = await rig.OpenAsync();
        await rig.SendAsync(action, new JsonObject { ["tab_id"] = tab });
        int closings = rig.Actions.Count(a => a == "close_tab");
        await Task.Delay(1000, TestContext.Current.CancellationToken);
        Assert.Equal(closings, rig.Actions.Count(a => a == "close_tab"));
    }

    [Fact]
    public async Task TheEngineHoldsATabThatWaitsForTheUsersAgreement()
    {
        static JsonObject Args(string json) => (JsonObject)JsonNode.Parse(json)!;
        using var session = new EngineSession((action, _) => action switch
        {
            "create-tab" => new JsonObject { ["id"] = 7, ["auto_close"] = true },
            "check-handoff" => new JsonObject { ["handoffRequired"] = true, ["type"] = "captcha" },
            _ => new JsonObject(),
        });
        await session.CallAsync("browser_new_tab", Args("""{"url":"https://a.example","auto_close":true}"""));
        Assert.True((bool)session.Commands[0]["params"]!["autoClose"]!);
        await session.CallAsync("browser_check_handoff", Args("""{"tab_id":7}"""));
        Assert.Equal(7, (int)Assert.Single(session.Commands, c => (string)c["action"]! == BridgeServer.HoldTabAction)["params"]!["tab_id"]!);
        // Another tab, opened without the option: nothing to hold.
        await session.CallAsync("browser_check_handoff", Args("""{"tab_id":8}"""));
        Assert.Single(session.Actions, BridgeServer.HoldTabAction);
        await session.CallAsync("browser_new_tab", Args("""{"url":"https://a.example"}"""));
        Assert.Null(session.Commands[^1]["params"]!["autoClose"]);
    }
}
