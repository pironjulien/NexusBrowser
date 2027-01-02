using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>The end of a Claude turn or session, told by the plugin's hooks: which tabs the daemon then offers, or has put
/// back. What the extension does with them is in browser.test.cjs.</summary>
public sealed class TurnHookTests : IDisposable
{
    private readonly TempDir _dir = new();
    public void Dispose() => _dir.Dispose();

    private const string Prefix = "mcp__plugin_nexus-browser_nexus-browser__";

    private static JsonObject Used(string conversation, int tab, string tool = "browser_click") => new()
    { ["hook_event_name"] = "PostToolUse", ["session_id"] = conversation, ["tool_name"] = Prefix + tool, ["tool_input"] = new JsonObject { ["tab_id"] = tab } };

    private static JsonObject Event(string name, string conversation, string? background = null)
    {
        var input = new JsonObject { ["hook_event_name"] = name, ["session_id"] = conversation };
        if (background is not null) input["background_tasks"] = new JsonArray(new JsonObject { ["type"] = background, ["status"] = "running" });
        return input;
    }

    [Fact]
    public async Task EachConversationOffersItsOwnTabsAtTheEndOfItsTurnAndOfItsSession()
    {
        using var bridge = new FakeBridge((action, _) => action == "list-tabs" ? new JsonArray() : new JsonObject());
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        string identity = await IdentityAsync(daemon, bridge);

        await HookAsync(daemon, Used("one", 11));
        await HookAsync(daemon, Used("two", 22));
        await HookAsync(daemon, Used("two", 23));
        await HookAsync(daemon, Used("two", 23, "browser_close_tab"));
        var child = Used("one", 12); child["agent_id"] = "helper";
        await HookAsync(daemon, child);

        await HookAsync(daemon, Event("Stop", "one", "subagent"));  // a sub-agent still works: nothing offered
        await HookAsync(daemon, Event("Interrupt", "one"));         // does not say whether one does: its tab is left out
        await SaidAsync(bridge, "idleTabs", "11", identity);
        await HookAsync(daemon, Event("Stop", "two", "shell"));
        await SaidAsync(bridge, "idleTabs", "22", identity);
        await HookAsync(daemon, Event("Stop", "one"));
        await SaidAsync(bridge, "idleTabs", "11,12", identity);
        await HookAsync(daemon, Event("SessionEnd", "nobody"));
        await HookAsync(daemon, Event("SessionEnd", "one"));
        await SaidAsync(bridge, "endedTabs", "11,12", identity);
        Assert.Equal(4, bridge.Requests.Count(r => (Tabs(r, "idleTabs") ?? Tabs(r, "endedTabs")) is not null));
    }

    [Fact]
    public async Task ATurnCutByAnErrorWaitsForItsSubAgentsOwnEnd()
    {
        using var bridge = new FakeBridge((action, _) => action == "list-tabs" ? new JsonArray() : new JsonObject());
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        string identity = await IdentityAsync(daemon, bridge);
        await HookAsync(daemon, Used("one", 11));
        var child = Used("one", 12); child["agent_id"] = "helper";
        await HookAsync(daemon, child);
        var itsEnd = Event("StopFailure", "one"); itsEnd["agent_id"] = "helper";
        await HookAsync(daemon, itsEnd);                       // the sub-agent's own: the conversation works on
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(bridge.Requests, r => Tabs(r, "idleTabs") is not null);
        await HookAsync(daemon, Event("StopFailure", "one"));  // does not say whether the sub-agent still works
        await SaidAsync(bridge, "idleTabs", "11", identity);
        var done = Event("SubagentStop", "one", "subagent"); done["agent_id"] = "helper";  // the list still has itself
        await HookAsync(daemon, done);
        await SaidAsync(bridge, "idleTabs", "12", identity);
    }

    [Fact]
    public async Task ASubAgentDoneDuringTheTurnLeavesItsTabToTheConversation()
    {
        using var bridge = new FakeBridge((action, _) => action == "list-tabs" ? new JsonArray() : new JsonObject());
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        string identity = await IdentityAsync(daemon, bridge);
        var child = Used("one", 12); child["agent_id"] = "helper";
        await HookAsync(daemon, child);
        var done = Event("SubagentStop", "one", "subagent"); done["agent_id"] = "helper";
        await HookAsync(daemon, done);
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(bridge.Requests, r => Tabs(r, "idleTabs") is not null);
        await HookAsync(daemon, Event("Interrupt", "one"));
        await SaidAsync(bridge, "idleTabs", "12", identity);
    }

    [Theory]
    [InlineData("plugin:nexus-relay:nexus-relay", true)]
    [InlineData("plugin:nexus-browser:nexus-browser", false)]
    [InlineData(null, false)]
    public async Task ALongCallToAnotherServerDoesNotKeepTheTabs(string? server, bool offered)
    {
        using var bridge = new FakeBridge((action, _) => action == "list-tabs" ? new JsonArray() : new JsonObject());
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        string identity = await IdentityAsync(daemon, bridge);
        await HookAsync(daemon, Used("one", 11));
        var stop = Event("Stop", "one", "MCP task");
        if (server is not null) stop["background_tasks"]![0]!["server"] = server;
        await HookAsync(daemon, stop);
        if (offered) { await SaidAsync(bridge, "idleTabs", "11", identity); return; }
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(bridge.Requests, r => Tabs(r, "idleTabs") is not null);
    }

    /// <summary>A conversation opened before the plugin had PreToolUse, which reads a tab another one works in.</summary>
    [Fact]
    public async Task ATabOnlyReadIsNotHeldByAnOlderConversationEither()
    {
        using var bridge = new FakeBridge((_, _) => new JsonObject { ["ok"] = true });
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        async Task<string> ReloadAsync(string id)
        {
            await HookAsync(daemon, new JsonObject { ["hook_event_name"] = "PreToolUse", ["session_id"] = "new", ["tool_use_id"] = id });
            var call = JsonNode.Parse(EngineSession.Request(2, "browser_reload", new JsonObject { ["tab_id"] = 11 }))!;
            call["params"]!["_meta"] = new JsonObject { ["claudecode/toolUseId"] = id };
            using var answer = await daemon.SendAsync(HttpMethod.Post, "claude", call.ToJsonString());
            return await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        }
        await HookAsync(daemon, Used("old", 11, "browser_content"));
        Assert.DoesNotContain("another Claude conversation", await ReloadAsync("toolu_1"));
        await HookAsync(daemon, Event("Stop", "new"));
        await HookAsync(daemon, Used("old", 11));  // a click
        Assert.Contains("another Claude conversation", await ReloadAsync("toolu_2"));
    }

    [Fact]
    public async Task WhatTheExtensionDidNotHearIsSaidAgainUnlessTheTabIsUsedMeanwhile()
    {
        bool away = true;
        using var bridge = new FakeBridge((action, _) => action == "list-tabs" ? new JsonArray() : new JsonObject()) { FailHeartbeat = _ => Volatile.Read(ref away) };
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        string identity = await IdentityAsync(daemon, bridge);
        foreach (int tab in new[] { 11, 12, 13 }) await HookAsync(daemon, Used("one", tab));
        await HookAsync(daemon, Event("SessionEnd", "one"));
        await SaidAsync(bridge, "endedTabs", "11,12,13", identity);  // refused: the extension is reloading
        await HookAsync(daemon, Used("one", 12));                    // the conversation is back, on two of its tabs
        using (await daemon.SendAsync(HttpMethod.Post, "claude", EngineSession.Request(2, "browser_reload", new JsonObject { ["tab_id"] = 13 }))) { }
        await SaidAsync(bridge, "endedTabs", "11", identity);
        Volatile.Write(ref away, false);
        int before = bridge.Requests.Count;
        await Task.Delay(3000, TestContext.Current.CancellationToken);
        // Said once more, heard, and never again.
        Assert.Equal(["11"], bridge.Requests.Skip(before).Select(r => Tabs(r, "endedTabs")).OfType<string>());
    }

    /// <summary>Claude Code as it runs: no MCP session, one identity for all its conversations.</summary>
    private static async Task<string> IdentityAsync(Daemon daemon, FakeBridge bridge)
    {
        using (await daemon.SendAsync(HttpMethod.Post, "claude", EngineSession.Request(1, "browser_list_tabs", new JsonObject()))) { }
        return bridge.Requests.Last(r => r.Action == "list-tabs").Header(BridgeSecurity.ClientHeader)!;
    }

    private static async Task SaidAsync(FakeBridge bridge, string list, string tabs, string identity)
    {
        var said = await bridge.WaitForAsync(r => Tabs(r, list) == tabs, TimeSpan.FromSeconds(10));
        Assert.Equal(("heartbeat", identity), (said.Action, said.Header(BridgeSecurity.ClientHeader)));
    }

    [Fact]
    public async Task TheHookAnswersAtOnceWithoutChromeAndOnlyWithTheToken()
    {
        using var bridge = new FakeBridge((_, _) => new JsonObject()) { FailHeartbeat = _ => true };
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        await HookAsync(daemon, Used("one", 11));
        await HookAsync(daemon, Event("SessionEnd", "one"));
        await HookAsync(daemon, new JsonObject { ["hook_event_name"] = 3, ["session_id"] = new JsonObject() });
        using var http = new HttpClient();
        using var content = new StringContent(Event("Stop", "one").ToJsonString(), Encoding.UTF8, "application/json");
        using var refused = await http.PostAsync(daemon.Base + "/hook?agent=claude", content, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        using var read = new HttpRequestMessage(HttpMethod.Get, daemon.Base + "/hook?agent=claude");
        read.Headers.Authorization = new AuthenticationHeaderValue("Bearer", daemon.Token);
        using var wrong = await http.SendAsync(read, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, wrong.StatusCode);
    }

    [Fact]
    public void ATabIsReadFromTheCallAndFromWhatBrowserNewTabAnswered()
    {
        const string opened = """{"status":"success","data":{"id":41,"url":"https://example.org/"}}""";
        const string batch = """{"status":"error","steps":[{"tool":"browser_new_tab","result":{"data":{"id":42}}},{"tool":"browser_find","result":{"data":{"id":9}}}]}""";
        JsonObject Call(string input, string key, JsonNode answer) => new() { ["tool_input"] = JsonNode.Parse(input), [key] = answer };
        JsonArray Blocks(string text) => [new JsonObject { ["type"] = "text", ["text"] = text }];
        foreach (var answer in new JsonNode[] { opened, Blocks(opened), new JsonObject { ["content"] = Blocks(opened) }, JsonNode.Parse(opened)! })
            Assert.Equal([41], McpServer.TabsOfCall(Prefix + "browser_new_tab", Call("{}", "tool_response", answer)));
        Assert.Equal([5, 6, 42], McpServer.TabsOfCall(Prefix + "browser_batch",
            Call("""{"tab_id":5,"steps":[{"tool":"browser_click","args":{"tab_id":6}},{"tool":"browser_new_tab"}]}""", "error", "Error: " + batch)).Order());
        // Another tool's answer holds page content: never read for a tab.
        Assert.Equal([7], McpServer.TabsOfCall(Prefix + "browser_eval", Call("""{"tab_id":7}""", "tool_response", opened)));
        Assert.Empty(McpServer.TabsOfCall(Prefix + "browser_new_tab", Call("[]", "tool_response", "{broken")));
    }

    [Fact]
    public void TheClaudePluginTellsEveryEndOfTurnWithoutStartingAProcess()
    {
        var manifest = JsonNode.Parse(File.ReadAllText(Repo.File("plugin", ".claude-plugin", "plugin.json")))!;
        var hooks = manifest["hooks"]!.AsObject();
        Assert.Equal(["Interrupt", "PreToolUse", "SessionEnd", "Stop", "StopFailure", "SubagentStop"], hooks.Select(p => p.Key).Order(StringComparer.Ordinal));
        var server = JsonNode.Parse(File.ReadAllText(Repo.File("plugin", ".mcp.json")))!["mcpServers"]!["nexus-browser"]!;
        foreach (var (name, groups) in hooks)
        {
            var group = Assert.Single(groups!.AsArray())!;
            if (name == "PreToolUse")
            {
                // Exact names only: with any other sign, the Claude app takes the hook for one that may cover every tool, and asks
                // before each session Claude opens, even in Bypass permissions.
                string matcher = (string)group["matcher"]!;
                Assert.Matches("^[a-zA-Z0-9_|, -]+$", matcher);
                var tools = JsonNode.Parse(File.ReadAllText(Repo.File("native", "tools.json")))!.AsArray().Select(t => (string)t!["name"]!);
                Assert.Equal(tools.SelectMany(t => new[] { Prefix + t, "mcp__nexus-browser__" + t }).Order(StringComparer.Ordinal), matcher.Split('|').Order(StringComparer.Ordinal));
            }
            var hook = Assert.Single(group["hooks"]!.AsArray())!;
            Assert.Equal("http", (string?)hook["type"]);
            Assert.Equal(((string)server["url"]!).Replace("/mcp?", "/hook?", StringComparison.Ordinal), (string?)hook["url"]);
            Assert.Equal((string?)server["headers"]!["Authorization"], (string?)hook["headers"]!["Authorization"]);
            Assert.Equal("NEXUS_MCP_TOKEN", (string?)Assert.Single(hook["allowedEnvVars"]!.AsArray()));
            Assert.InRange((int)hook["timeout"]!, 1, 5);
        }
        // Codex reads the same folder and has its own events: this file would be taken for its own.
        Assert.False(Directory.Exists(Repo.File("plugin", "hooks")));
    }

    private static string? Tabs(BridgeRequest request, string list) =>
        request.Body["params"]?[list] is JsonArray ids ? string.Join(",", ids.Select(i => (int)i!).Order()) : null;

    private static async Task HookAsync(Daemon daemon, JsonObject input)
    {
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, daemon.Base + "/hook?agent=claude") { Content = new StringContent(input.ToJsonString(), Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", daemon.Token);
        using var answer = await http.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal("", await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }
}
