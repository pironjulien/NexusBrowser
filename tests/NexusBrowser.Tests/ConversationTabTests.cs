using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>Which conversation holds which tab, for the three AI apps, each with what it really sends: the daemon learns it from the
/// calls it serves, refuses a command that acts on the tab of another conversation in its turn, and offers the tabs at its end.</summary>
public sealed class ConversationTabTests : IDisposable
{
    private readonly TempDir _dir = new();
    public void Dispose() => _dir.Dispose();

    private static JsonNode? Chrome(string action, JsonObject parameters) => action switch
    {
        "create-tab" => new JsonObject { ["id"] = ((string)parameters["url"]!).EndsWith('2') ? 22 : 11, ["url"] = "https://example.org/" },
        "list-tabs" => new JsonArray(Tab(11), Tab(22)),
        "adopt-tab" => new JsonObject { ["tabId"] = parameters["tab_id"]!.DeepClone(), ["adopted"] = false, ["already"] = true },
        _ => new JsonObject { ["ok"] = true },
    };

    private static JsonObject Tab(int id) => new()
    {
        ["id"] = id, ["index"] = 0, ["windowId"] = 1, ["active"] = false, ["pinned"] = false, ["groupId"] = -1, ["title"] = "T", ["url"] = "https://example.org/",
        ["owner"] = "x", ["mine"] = true, ["adopted"] = false, ["state"] = "mine",
    };

    private int _calls;

    /// <summary>One tool call of a conversation ("one", "two"), or of a sub-agent of it ("one/helper"), as its app sends it.</summary>
    private async Task<JsonObject> CallAsync(Daemon daemon, string agent, string who, string tool, JsonObject args, string? session = null)
    {
        int id = Interlocked.Increment(ref _calls);
        string conversation = who.Split('/')[0];
        string? helper = who.Contains('/') ? who.Split('/')[1] : null;
        var meta = new JsonObject();
        if (agent == "claude")
        {
            var hook = new JsonObject { ["hook_event_name"] = "PreToolUse", ["session_id"] = conversation, ["tool_use_id"] = $"toolu_{id}", ["tool_name"] = "mcp__nexus-browser__" + tool };
            if (helper is not null) hook["agent_id"] = helper;
            await HookAsync(daemon, agent, hook);
            meta["claudecode/toolUseId"] = $"toolu_{id}";
        }
        else if (agent == "codex") { meta["threadId"] = helper ?? conversation; meta["sessionId"] = conversation; }
        else meta["antigravity.google/root_conversation_id"] = conversation;
        return await RpcAsync(daemon, agent, id, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = args, ["_meta"] = meta }, session);
    }

    private static async Task<JsonObject> RpcAsync(Daemon daemon, string agent, int id, string method, JsonObject parameters, string? session = null)
    {
        using var response = await daemon.SendAsync(HttpMethod.Post, agent, new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters }.ToJsonString(), session);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!["result"]!.AsObject();
    }

    private static JsonObject Payload(JsonObject result) => JsonNode.Parse((string)result["content"]![0]!["text"]!)!.AsObject();

    private static async Task HookAsync(Daemon daemon, string agent, JsonObject input)
    {
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{daemon.Base}/hook?agent={agent}") { Content = new StringContent(input.ToJsonString(), Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", daemon.Token);
        using var answer = await http.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
    }

    private async Task EndTurnAsync(Daemon daemon, string agent, string conversation, string happened = "Stop")
    {
        if (agent == "claude") await HookAsync(daemon, agent, new JsonObject { ["hook_event_name"] = happened, ["session_id"] = conversation });
        else if (agent == "codex")
        {
            var answer = await RpcAsync(daemon, agent, Interlocked.Increment(ref _calls), "tools/call", new JsonObject
            { ["name"] = "turn_ended", ["arguments"] = new JsonObject { ["event"] = happened }, ["_meta"] = new JsonObject { ["threadId"] = conversation } });
            Assert.Equal("", (string?)Assert.Single(answer["content"]!.AsArray())!["text"]);  // anything else is an invalid hook output
            Assert.False((bool)answer["isError"]!);
        }
        else await HookAsync(daemon, agent, new JsonObject { ["conversationId"] = conversation, ["rootConversationId"] = conversation, ["fullyIdle"] = true, ["terminationReason"] = "NO_TOOL_CALL" });
    }

    private static JsonObject On(int tab) => new() { ["tab_id"] = tab };
    private static JsonObject Open(int n) => new() { ["url"] = $"https://example.org/{n}" };

    private static string? Offered(BridgeRequest request) =>
        request.Body["params"]?["idleTabs"] is JsonArray ids ? string.Join(",", ids.Select(i => (int)i!).Order()) : null;

    [Theory]
    [InlineData("claude")]
    [InlineData("codex")]
    [InlineData("antigravity")]
    public async Task ATabInUseIsRefusedToAnotherConversationUntilTheTurnEnds(string agent)
    {
        using var bridge = new FakeBridge(Chrome);
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        await CallAsync(daemon, agent, "one", "browser_new_tab", Open(1));
        await CallAsync(daemon, agent, "two", "browser_new_tab", Open(2));

        // Another conversation: what acts is refused before anything leaves, what reads is not.
        foreach (string tool in new[] { "browser_reload", "browser_close_tab", "browser_release_tab" })
        {
            var refused = Payload(await CallAsync(daemon, agent, "two", tool, On(11)));
            Assert.Equal("error", (string?)refused["status"]);
            Assert.Contains("another", (string?)refused["error"]);
            Assert.Contains("browser_new_tab", (string?)refused["error"]);
        }
        Assert.Equal("error", (string?)Payload(await CallAsync(daemon, agent, "two", "browser_group_tabs", new JsonObject { ["tab_ids"] = new JsonArray(22, 11) }))["status"]);
        var batch = Payload(await CallAsync(daemon, agent, "two", "browser_batch", new JsonObject
        { ["steps"] = new JsonArray(new JsonObject { ["tool"] = "browser_reload", ["args"] = On(22) }, new JsonObject { ["tool"] = "browser_reload", ["args"] = On(11) }) }));
        Assert.Equal(1, (int)batch["stopped_at"]!);
        Assert.Equal("not_done", (string?)batch["steps"]![1]!["result"]!["outcome"]);
        Assert.DoesNotContain(bridge.Commands, c => (string?)c["action"] is "reload" or "close-tab" or "release-tab" or "group-tabs" && (int?)c["params"]!["tab_id"] != 22);
        Assert.Equal("success", (string?)Payload(await CallAsync(daemon, agent, "two", "browser_content", On(11)))["status"]);

        var listed = Payload(await CallAsync(daemon, agent, "two", "browser_list_tabs", []))["data"]!.AsArray();
        Assert.Equal(["False other True", "True mine "], listed.Select(t => $"{t!["mine"]} {t["state"]} {t["other_conversation"]}").Select(s => s.Replace("false", "False", StringComparison.Ordinal).Replace("true", "True", StringComparison.Ordinal)));

        // Its own conversation, a sub-agent of it, and a caller nobody can name.
        Assert.Equal("success", (string?)Payload(await CallAsync(daemon, agent, "one", "browser_reload", On(11)))["status"]);
        Assert.Equal("success", (string?)Payload(await CallAsync(daemon, agent, "one/helper", "browser_reload", On(11)))["status"]);
        Assert.Equal("success", (string?)Payload(await CallAsync(daemon, agent, "one", "browser_reload", On(11)))["status"]);
        var unknown = await RpcAsync(daemon, agent, 9001, "tools/call", new JsonObject { ["name"] = "browser_reload", ["arguments"] = On(11) });
        Assert.Equal("success", (string?)Payload(unknown)["status"]);

        await EndTurnAsync(daemon, agent, "one");
        await bridge.WaitForAsync(r => Offered(r) == "11", TimeSpan.FromSeconds(10));
        Assert.Equal("success", (string?)Payload(await CallAsync(daemon, agent, "two", "browser_reload", On(11)))["status"]);
        // Taken by the second one, now in its turn.
        Assert.Equal("error", (string?)Payload(await CallAsync(daemon, agent, "one", "browser_reload", On(11)))["status"]);
    }

    /// <summary>A window the page opened itself: the extension gives it to the identity all the conversations share, and no call told
    /// the daemon whose it is. Reading it does not take it from the one that works there.</summary>
    [Theory]
    [InlineData("claude")]
    [InlineData("codex")]
    [InlineData("antigravity")]
    public async Task AReadDoesNotTakeATabNobodyIsKnownToUse(string agent)
    {
        using var bridge = new FakeBridge(Chrome);
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        await CallAsync(daemon, agent, "two", "browser_content", On(11));
        Assert.Equal(["true", "true"], Payload(await CallAsync(daemon, agent, "one", "browser_list_tabs", []))["data"]!.AsArray().Select(t => t!["mine"]!.ToJsonString()));
        Assert.Equal("success", (string?)Payload(await CallAsync(daemon, agent, "one", "browser_reload", On(11)))["status"]);
        // Acting there holds it, and reading it afterwards does not let go of it.
        await CallAsync(daemon, agent, "one", "browser_content", On(11));
        await CallAsync(daemon, agent, "two", "browser_content", On(11));
        Assert.Equal("error", (string?)Payload(await CallAsync(daemon, agent, "two", "browser_reload", On(11)))["status"]);
    }

    [Fact]
    public async Task AfterARestartAReadTakesNoTabButItsEndOfTurnStillOffersIt()
    {
        using var bridge = new FakeBridge(Chrome);
        string session;
        using (var before = await Daemon.StartAsync(bridge, _dir))
        {
            session = await before.OpenSessionAsync("antigravity");
            await CallAsync(before, "antigravity", "one", "browser_new_tab", Open(1), session);
        }
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        await CallAsync(daemon, "antigravity", "two", "browser_content", On(11), session);
        Assert.Equal("success", (string?)Payload(await CallAsync(daemon, "antigravity", "one", "browser_reload", On(11), session))["status"]);
        // The user's own tab, only read since the restart: still to be freed.
        await CallAsync(daemon, "antigravity", "two", "browser_content", On(22), session);
        await EndTurnAsync(daemon, "antigravity", "two");
        await bridge.WaitForAsync(r => Offered(r) == "22", TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task ATabTheUserAskedForChangesHandsAndAnUnaskedAdoptionDoesNot()
    {
        using var bridge = new FakeBridge(Chrome);
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        await CallAsync(daemon, "codex", "one", "browser_new_tab", Open(1));
        await CallAsync(daemon, "codex", "two", "browser_adopt_tab", On(11));
        Assert.Equal("error", (string?)Payload(await CallAsync(daemon, "codex", "two", "browser_reload", On(11)))["status"]);
        await CallAsync(daemon, "codex", "two", "browser_adopt_tab", new JsonObject { ["tab_id"] = 11, ["user_asked"] = true });
        Assert.Equal("success", (string?)Payload(await CallAsync(daemon, "codex", "two", "browser_reload", On(11)))["status"]);
        Assert.Equal("error", (string?)Payload(await CallAsync(daemon, "codex", "one", "browser_reload", On(11)))["status"]);
    }

    [Fact]
    public async Task AConversationThatFallsSilentHoldsNothingForEver()
    {
        using var bridge = new FakeBridge(Chrome);
        using var daemon = await Daemon.StartAsync(bridge, _dir, idleSeconds: "1");
        await CallAsync(daemon, "codex", "one", "browser_new_tab", Open(1));  // then cut by an error: Codex says nothing
        Assert.Equal("error", (string?)Payload(await CallAsync(daemon, "codex", "two", "browser_reload", On(11)))["status"]);
        await Task.Delay(1300, TestContext.Current.CancellationToken);
        Assert.Equal("success", (string?)Payload(await CallAsync(daemon, "codex", "two", "browser_reload", On(11)))["status"]);
    }

    /// <summary>Codex started by Relay opens an MCP session per conversation: the extension refuses the other's tab by itself, and the
    /// end of the refused conversation's turn says nothing of it.</summary>
    [Fact]
    public async Task ATabOfAnotherSessionIsNotOfferedByTheConversationThatWasRefusedIt()
    {
        using var bridge = new FakeBridge(Chrome);
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        string first = await daemon.OpenSessionAsync("codex"), second = await daemon.OpenSessionAsync("codex");
        await CallAsync(daemon, "codex", "one", "browser_new_tab", Open(1), first);
        await CallAsync(daemon, "codex", "two", "browser_reload", On(11), second);
        Assert.Contains("reload", bridge.Actions);  // left to the extension, which also knows an orphan
        await CallAsync(daemon, "codex", "two", "browser_new_tab", Open(2), second);
        await EndTurnAsync(daemon, "codex", "two");
        await bridge.WaitForAsync(r => Offered(r) is not null, TimeSpan.FromSeconds(10));
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Assert.All(bridge.Requests.Select(Offered).OfType<string>(), offered => Assert.Equal("22", offered));
    }

    [Fact]
    public async Task ACodexSubAgentOffersItsOwnTabsAtItsOwnEnd()
    {
        using var bridge = new FakeBridge(Chrome);
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        await CallAsync(daemon, "codex", "one", "browser_new_tab", Open(1));
        await CallAsync(daemon, "codex", "one/child", "browser_new_tab", Open(2));
        await EndTurnAsync(daemon, "codex", "one", "Interrupt");
        await bridge.WaitForAsync(r => Offered(r) == "11", TimeSpan.FromSeconds(10));
        await EndTurnAsync(daemon, "codex", "child", "SubagentStop");
        await bridge.WaitForAsync(r => Offered(r) == "22", TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task ATabOpenedWhileTheTurnWasInterruptedIsOfferedToo()
    {
        using var opening = new ManualResetEventSlim();
        using var asked = new ManualResetEventSlim();
        using var bridge = new FakeBridge((action, parameters) =>
        {
            if (action == "create-tab") { asked.Set(); opening.Wait(TimeSpan.FromSeconds(10)); }
            return Chrome(action, parameters);
        });
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        var call = CallAsync(daemon, "codex", "one", "browser_new_tab", Open(1));
        Assert.True(asked.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        await EndTurnAsync(daemon, "codex", "one", "Interrupt");
        opening.Set();
        await call;
        await bridge.WaitForAsync(r => Offered(r) == "11", TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task ATabReadByAnotherConversationAfterTheTurnIsStillOffered()
    {
        using var bridge = new FakeBridge(Chrome);
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        await CallAsync(daemon, "codex", "one", "browser_new_tab", Open(1));
        await EndTurnAsync(daemon, "codex", "one");
        await bridge.WaitForAsync(r => Offered(r) == "11", TimeSpan.FromSeconds(10));
        int before = bridge.Requests.Count;
        await CallAsync(daemon, "codex", "two", "browser_content", On(11));
        await Task.Delay(2500, TestContext.Current.CancellationToken);
        Assert.Contains(bridge.Requests.Skip(before), r => Offered(r) == "11");  // the extension took the offer back at the read
    }

    [Theory]
    [InlineData("child", "root", true)]   // a sub-agent's end
    [InlineData("root", "root", false)]   // something still runs in the background
    [InlineData("root", null, true)]
    public async Task AntigravitysOtherStopsSayNothing(string conversation, string? root, bool idle)
    {
        using var bridge = new FakeBridge(Chrome);
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        await CallAsync(daemon, "antigravity", "root", "browser_new_tab", Open(1));
        await HookAsync(daemon, "antigravity", new JsonObject { ["conversationId"] = conversation, ["rootConversationId"] = root, ["fullyIdle"] = idle });
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(bridge.Requests, r => Offered(r) is not null);
    }

    [Fact]
    public async Task OnlyCodexOnTheServiceSeesAndCallsTheToolOfItsHooks()
    {
        using var bridge = new FakeBridge(Chrome);
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        foreach (string agent in new[] { "claude", "antigravity", "codex" })
        {
            var tools = (await RpcAsync(daemon, agent, 1, "tools/list", []))["tools"]!.AsArray();
            var hidden = tools.Where(t => (string?)t!["name"] == "turn_ended").ToList();
            Assert.Equal(49, tools.Count - hidden.Count);
            if (agent == "codex")
            {
                // codex-rs, tool_is_model_visible: a visibility without "model" keeps the tool out of the model's list.
                Assert.Equal("""["app"]""", Assert.Single(hidden)!["_meta"]!["ui"]!["visibility"]!.ToJsonString());
                continue;
            }
            Assert.Empty(hidden);
            var refused = await RpcAsync(daemon, agent, 2, "tools/call", new JsonObject { ["name"] = "turn_ended", ["arguments"] = new JsonObject { ["event"] = "Stop" } });
            Assert.Contains("Unknown tool", (string?)Payload(refused)["error"]);
        }
        using var http = new HttpClient();
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync(daemon.Base + "/health", TestContext.Current.CancellationToken)).StatusCode);
        using var stdio = new EngineSession(Chrome);
        var own = await stdio.Server.HandleJsonRpcLineAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", ("Claude", "claude-abcdef"), 1, TestContext.Current.CancellationToken);
        Assert.Equal(49, own!["result"]!["tools"]!.AsArray().Count);
    }

    [Fact]
    public void TheCodexPluginCallsThatToolAtEachEndOfTurn()
    {
        var hooks = JsonNode.Parse(File.ReadAllText(Repo.File("plugin", ".codex-plugin", "plugin.json")))!["hooks"]!["hooks"]!.AsObject();
        Assert.Equal(["Interrupt", "Stop", "SubagentStop"], hooks.Select(p => p.Key).Order(StringComparer.Ordinal));
        foreach (var (name, groups) in hooks)
        {
            var hook = Assert.Single(Assert.Single(groups!.AsArray())!["hooks"]!.AsArray())!;
            // A placeholder the event does not have would fail the hook: the event's name is written out.
            Assert.Equal($$"""{"type":"mcp_tool","server":"nexus-browser","tool":"turn_ended","input":{"event":"{{name}}"},"timeout":3}""", hook.ToJsonString());
        }
    }

    // -------------------------------------------------------------------------
    // --turn-ended antigravity
    // -------------------------------------------------------------------------

    private const string StopInput = """
        {"executionNum":0,"terminationReason":"USER_CANCELED","error":"","fullyIdle":true,"hookEventName":"Stop","cwd":"C:/private",
         "conversationId":"c1","rootConversationId":"c1","workspacePaths":["C:/private"],"transcriptPath":"C:/private/t.jsonl","lastUserInput":"private words"}
        """;

    private sealed class Recorder : HttpMessageHandler
    {
        public string? Body, Auth;
        public bool Silent;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Body = await request.Content!.ReadAsStringAsync(ct);
            Auth = request.Headers.Authorization?.ToString();
            if (Silent) await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        }
    }

    [Fact]
    public async Task TheAntigravityHookTellsTheTurnAndNothingPrivate()
    {
        using var service = new Recorder();
        using var output = new StringWriter();
        Assert.Equal(0, await AntigravityStop.RunAsync(new StringReader(StopInput), output, new Uri(AntigravityStop.DefaultUrl), "secret", service));
        Assert.Equal("{}", output.ToString());
        Assert.Equal("Bearer secret", service.Auth);
        Assert.Equal("""{"conversationId":"c1","rootConversationId":"c1","terminationReason":"USER_CANCELED","fullyIdle":true}""", service.Body);
    }

    [Theory]
    [InlineData("not json", false)]
    [InlineData("", false)]
    [InlineData(StopInput, true)]
    public async Task TheAntigravityHookNeverFailsNorLasts(string input, bool silent)
    {
        using var service = new Recorder { Silent = silent };
        using var output = new StringWriter();
        var clock = Stopwatch.StartNew();
        Assert.Equal(0, await AntigravityStop.RunAsync(new StringReader(input), output, new Uri(AntigravityStop.DefaultUrl), "secret", service));
        Assert.Equal("{}", output.ToString());
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 2.5);
    }

    /// <summary>The command line of hooks.json as Antigravity runs it: cmd.exe, in the plugin's folder.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheAntigravityHookLineAnswersWithOrWithoutTheEngine(bool installed)
    {
        string hooks = File.ReadAllText(Repo.File("plugin", "antigravity", "hooks.json"));
        var handler = Assert.Single(JsonNode.Parse(hooks)!["nexus-browser"]!["Stop"]!.AsArray())!;
        Assert.InRange((int)handler["timeout"]!, 2, 5);
        string local = _dir["Jean Dupont"];
        Directory.CreateDirectory(Path.Join(local, "NexusBrowser"));
        if (installed)
        {
            // The engine as the legacy fixed folder has it: every file it needs beside it.
            foreach (string file in Directory.EnumerateFiles(AppContext.BaseDirectory)) { Directory.CreateDirectory(Path.Join(local, "NexusBrowser", "native")); File.Copy(file, Path.Join(local, "NexusBrowser", "native", Path.GetFileName(file))); }
        }
        var start = new ProcessStartInfo("cmd.exe", "/c " + (string)handler["command"]!)
        { WorkingDirectory = Repo.File("plugin", "antigravity"), UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment["LOCALAPPDATA"] = local;
        // No token here: the program stops before the real service.
        start.Environment.Remove("NEXUS_MCP_TOKEN");
        start.Environment["NEXUS_MCP_TOKEN_FILE"] = _dir["none"];
        using var process = Process.Start(start)!;
        await process.StandardInput.WriteAsync(StopInput);
        process.StandardInput.Close();
        string output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.Equal("{}", output.Trim());
        Assert.Equal(0, process.ExitCode);
    }
}
