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
        public bool Verification;     // the page is a verification page
        public bool UsersOwn;         // the site was open in the user's tab: taken over
        public JsonNode? Touched = false;  // navigator.userActivation.hasBeenActive
        public Action? BeforeClosing;
        public Action? BeforeListing;
        public string[] Reclaimed = [];
        private int _next = 100;

        public JsonNode? Answer(JsonObject command)
        {
            var p = command["params"] as JsonObject;
            lock (Tabs)
                switch ((string)command["action"]!)
                {
                    case "check_handoff": return new JsonObject { ["handoffRequired"] = Verification, ["type"] = "captcha" };
                    case "navigate" when Verification: return new JsonObject { ["id"] = 0, ["handoff"] = new JsonObject { ["type"] = "captcha" } };
                    case "cdp_send": return new JsonObject { ["result"] = new JsonObject { ["type"] = "boolean", ["value"] = Touched?.DeepClone() } };
                    case "create_tab" when UsersOwn: Tabs[++_next] = false; return new JsonObject { ["id"] = _next, ["adopted"] = true, ["reused_user_tab"] = true };
                    case "create_tab": Tabs[++_next] = false; return new JsonObject { ["id"] = _next };
                    case "list_tabs": BeforeListing?.Invoke(); return new JsonArray([.. Tabs.Select(t => (JsonNode)new JsonObject { ["id"] = t.Key, ["active"] = t.Value, ["owner"] = "Codex", ["state"] = "mine" })]);
                    case "close_tab" when AsksBeforeClosing: return new JsonObject { ["success"] = false, ["dialogOpened"] = true };
                    case "close_tab": BeforeClosing?.Invoke(); Tabs.Remove((int)p!["tab_id"]!); return new JsonObject { ["success"] = true };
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

    [Fact]
    public async Task AnExtensionLostDuringTheClosingDoesNotEndTheWatch()
    {
        await using var rig = await StartAsync(400);
        rig.BeforeListing = () => { rig.BeforeListing = null; rig.Ws.Abort(); };
        int tab = await rig.OpenAsync();
        await rig.Responder.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        rig.Ws.Dispose();
        rig.Ws = await FakeExtension.ConnectAsync(rig.Bridge.WsPort);
        var (_, _, channel) = await FakeExtension.HandshakeAsync(rig.Ws, BridgeSecurity.LoadOrCreateToken(_dir["token"]), "native", "service_worker");
        rig.Responder = FakeExtension.RespondAsync(rig.Ws, channel, rig.Received, rig.Answer, rig.Stop.Token);
        await rig.UntilAsync(() => !rig.Open(tab), "the tab never closed");
    }

    [Fact]
    public async Task AVerificationPageThatNoAnswerMentionedStays()
    {
        await using var rig = await StartAsync(300);
        rig.Verification = true;
        int tab = await rig.OpenAsync();
        await rig.SendAsync("content", new JsonObject { ["tab_id"] = tab });
        await rig.UntilAsync(() => rig.Actions.Contains("check_handoff"), "the page was never asked");
        await Task.Delay(700, TestContext.Current.CancellationToken);
        Assert.True(rig.Open(tab));
        Assert.DoesNotContain("close_tab", rig.Actions);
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
        // Refused until the user agrees: the engine only read what the click does. The agent then shows them what will be sent, or
        // reads the page's changes: their agreement is still awaited.
        await rig.SendAsync("cdp-send", new JsonObject { ["tab_id"] = waiting, ["method"] = "Runtime.evaluate", ["commandParams"] = new JsonObject { ["expression"] = "(trigger probe)" } });
        foreach (string read in new[] { "wait-network-idle", "axtree", "screenshot" }) await rig.SendAsync(read, new JsonObject { ["tab_id"] = waiting });
        await rig.UntilAsync(() => rig.Actions.Contains("list_tabs"), "nothing was due");
        await Task.Delay(900, TestContext.Current.CancellationToken);
        Assert.True(rig.Open(inFront));
        Assert.True(rig.Open(waiting));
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
    [InlineData("fill")]
    [InlineData("click")]
    [InlineData("check")]
    [InlineData("select-option")]
    [InlineData("type-keys")]
    [InlineData("press-key")]
    [InlineData("eval")]
    [InlineData("cdp-send")]
    [InlineData("handle-dialog")]
    [InlineData("a-command-added-later")]
    public async Task ATabWhereMoreThanAReadRanStaysEvenAfterReads(string action)
    {
        await using var rig = await StartAsync(300);
        int filled = await rig.OpenAsync();
        await rig.SendAsync(action, new JsonObject { ["tab_id"] = filled, ["method"] = "Runtime.evaluate", ["commandParams"] = new JsonObject { ["expression"] = "document.forms[0].elements[0].value = 'a'" } });
        await rig.SendAsync("axtree", new JsonObject { ["tab_id"] = filled });
        int read = await rig.OpenAsync();
        await rig.UntilAsync(() => !rig.Open(read), "the tab only read never closed");
        await Task.Delay(600, TestContext.Current.CancellationToken);
        Assert.True(rig.Open(filled));
    }

    [Fact]
    public async Task ReadsAndTheEnginesOwnProbeLetTheTabClose()
    {
        await using var rig = await StartAsync(400);
        int tab = await rig.OpenAsync();
        foreach (string action in new[] { "navigate", "wait-load", "check-handoff", "find", "screenshot", "scroll", "export-content" })
            await rig.SendAsync(action, new JsonObject { ["tab_id"] = tab });
        await rig.SendAsync("cdp-send", new JsonObject { ["tab_id"] = tab, ["method"] = "Runtime.evaluate", ["commandParams"] = new JsonObject { ["expression"] = McpServer.PageAgeExpression, ["returnByValue"] = true } });
        await rig.UntilAsync(() => !rig.Open(tab), "the tab only read never closed");
    }

    [Theory]
    [InlineData("true")]
    [InlineData("null")]  // unreadable: it stays
    public async Task ATabTheUserClickedOrTypedInStays(string touched)
    {
        await using var rig = await StartAsync(300);
        rig.Touched = JsonNode.Parse(touched);
        int tab = await rig.OpenAsync();
        await rig.UntilAsync(() => rig.Actions.Contains("cdp_send"), "the page was never asked");
        await Task.Delay(800, TestContext.Current.CancellationToken);
        Assert.True(rig.Open(tab));
        Assert.DoesNotContain("close_tab", rig.Actions);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AUsersTabTakenOverOrATabOpenedInFrontIsNotWatched(bool usersOwn)
    {
        await using var rig = await StartAsync(300);
        rig.UsersOwn = usersOwn;
        var opened = await rig.SendAsync("create-tab", new JsonObject { ["url"] = "https://a.example", ["autoClose"] = true, ["active"] = !usersOwn });
        Assert.Null(opened["data"]!["auto_close"]);  // so its agent hands it back or closes it itself
        await Task.Delay(900, TestContext.Current.CancellationToken);
        Assert.True(rig.Open((int)opened["data"]!["id"]!));
        Assert.DoesNotContain("close_tab", rig.Actions);
    }

    [Fact]
    public async Task ACommandThatArrivesDuringTheClosingIsRefusedNotRun()
    {
        await using var rig = await StartAsync(300);
        Task<JsonObject>? late = null;
        int tab = 0;
        rig.BeforeClosing = () =>
        {
            late = rig.SendAsync("fill", new JsonObject { ["tab_id"] = tab });
            Assert.True(late.Wait(TimeSpan.FromSeconds(10)));
        };
        tab = await rig.OpenAsync();
        await rig.UntilAsync(() => !rig.Open(tab), "the tab never closed");
        Assert.Contains("Nothing was done", (await late!)["error"]!.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("fill", rig.Actions);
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

    [Theory]
    [InlineData("navigate")]
    [InlineData("check-handoff")]
    public async Task AVerificationPageStaysForTheUser(string action)
    {
        await using var rig = await StartAsync(300);
        int tab = await rig.OpenAsync();
        rig.Verification = true;
        await rig.SendAsync(action, new JsonObject { ["tab_id"] = tab });
        rig.Verification = false;
        await rig.SendAsync("screenshot", new JsonObject { ["tab_id"] = tab });
        await Task.Delay(1000, TestContext.Current.CancellationToken);
        Assert.True(rig.Open(tab));
        Assert.DoesNotContain("close_tab", rig.Actions);
    }

    [Theory]
    [InlineData("browser_click", """{"tab_id":7,"selector":"#b"}""")]
    [InlineData("browser_press_key", """{"tab_id":7,"key":"Enter"}""")]
    [InlineData("browser_check", """{"tab_id":7,"selector":"#b"}""")]
    [InlineData("browser_handle_dialog", """{"tab_id":7,"accept":true}""")]
    [InlineData("browser_batch", """{"tab_id":7,"include_changes":true,"steps":[{"tool":"browser_scroll","args":{"direction":"down"}},{"tool":"browser_click","args":{"selector":"#b"}}]}""")]
    public async Task AnAgreementIsNeverAskedWithoutACommandThatHoldsTheTab(string tool, string args)
    {
        using var session = new EngineSession((action, _) => action switch
        {
            "cdp-send" => new JsonObject { ["result"] = new JsonObject { ["value"] = new JsonObject { ["success"] = true, ["label"] = "Send", ["clickable"] = true,
                ["controls"] = new JsonArray(new JsonObject { ["name"] = "Send", ["kind"] = "button" }) } } },
            "pending-dialog" => new JsonObject { ["dialog"] = new JsonObject { ["type"] = "confirm", ["message"] = "Send the message?" } },
            _ => new JsonObject(),
        });
        var answer = await session.CallAsync(tool, (JsonObject)JsonNode.Parse(args)!);
        Assert.Contains("accord_required", (string)answer["content"]![0]!["text"]!, StringComparison.Ordinal);
        Assert.Contains(session.Commands, c => !BridgeServer.LeavesNothing(BridgeServer.NormalizeAction((string)c["action"]!), (JsonObject)c["params"]!));
    }

    [Fact]
    public async Task TheEngineAsksTheBridgeOnlyWithTheOption()
    {
        using var session = new EngineSession((_, _) => new JsonObject { ["id"] = 7 });
        await session.CallAsync("browser_new_tab", (JsonObject)JsonNode.Parse("""{"url":"https://a.example","auto_close":true}""")!);
        Assert.True((bool)session.Commands[^1]["params"]!["autoClose"]!);
        await session.CallAsync("browser_new_tab", (JsonObject)JsonNode.Parse("""{"url":"https://a.example"}""")!);
        Assert.Null(session.Commands[^1]["params"]!["autoClose"]);
    }
}
