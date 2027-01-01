using System.Text.Json.Nodes;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>A failed call says whether resending it is safe: retry_safe, and outcome "not_done" (nothing reached the
/// page), "unknown" (it may have acted) or "partial" (a batch stopped after earlier steps). No real Chrome.</summary>
public sealed class RetryOutcomeTests
{
    private static JsonObject Outcome(JsonObject answer, bool idempotent) =>
        (JsonObject)JsonNode.Parse(McpServer.WithOutcome(answer.ToJsonString(), idempotent))!;

    private static JsonObject Error(string message) => new() { ["status"] = "error", ["error"] = message };

    [Theory]
    [InlineData("<button> is covered by <div.cookie-banner>: no point of the element is reachable, no mouse action sent. Nothing was sent.")]
    [InlineData("Mark #4 is stale: the page replaced its element and no button \"Pay\" is left: run browser_interactive_map or browser_axtree again. Nothing was sent.")]
    [InlineData("No element matches the locator {\"role\":\"button\",\"name\":\"Next\"}")]
    [InlineData("Invalid tool arguments: arguments.tab_id: integer expected")]
    [InlineData("No Chrome browser extension connected to the NexusBrowser bridge. Make sure the extension is active in Chrome.")]
    [InlineData("URL refused: file:///C:/x (http, https, data: or about:blank only; never file://, chrome://, javascript:).")]
    // Refusal of the extension while it drains its commands for a reload (extension/background.js, RELOADING_MESSAGE,
    // the same text as BridgeServer.ReloadingMessage).
    [InlineData(BridgeServer.ReloadingMessage)]
    // A tab closed meanwhile (extension/background.js, refusalOfGoneTab), and a wait longer than the AI apps allow.
    [InlineData("Tab 5 no longer exists (closed): nothing was done. browser_list_tabs lists the open tabs; browser_new_tab opens a new one.")]
    [InlineData("timeout_ms=90000 refused: at most 50000 ms (the AI apps stop waiting for a tool after 60 s). Nothing was sent. Split the wait into several calls.")]
    // Chrome closed, its extension not connected, the bridge draining for its update (McpServer.cs, BridgeServer.cs).
    [InlineData("Chrome is closed. browser_new_tab opens the installed Chrome on its Default profile when a tab is needed; no action was sent.")]
    [InlineData("Chrome is running, but its NexusBrowser extension has not connected to the bridge. Check the extension on Chrome's Default profile; no action was sent.")]
    [InlineData("Bridge update in progress; no command sent.")]
    [InlineData("Bridge update in progress: no command was sent; retry after reconnecting.")]
    public void AFailureBeforeThePageIsNotDoneAndSafeToResend(string message)
    {
        var answer = Outcome(Error(message), idempotent: false);
        Assert.Equal("not_done", (string?)answer["outcome"]);
        Assert.True((bool)answer["retry_safe"]!);
        Assert.Equal(message, (string?)answer["error"]);
    }

    [Fact]
    public void ASelectorNotFoundGivesTheExtensionsSuggestionsAsAnArrayAndStaysNotDone()
    {
        const string message = "Element not found for {\"selector\":\"textarea[name=releaseNotes]\",\"index\":0}. Did you mean: " +
            "[\"textarea#releaseNotes\",\"input[placeholder=\\\"releaseNotes\\\"]\"]? Nothing was sent.";
        var answer = Outcome(Error(message), idempotent: false);
        Assert.Equal("not_done", (string?)answer["outcome"]);
        Assert.True((bool)answer["retry_safe"]!);
        var list = Assert.IsType<JsonArray>(answer["did_you_mean"]);
        Assert.Equal(["textarea#releaseNotes", "input[placeholder=\"releaseNotes\"]"], list.Select(n => (string)n!));
        Assert.Null(Outcome(Error("Element not found for {\"selector\":\"#x\",\"index\":0}."), idempotent: false)["did_you_mean"]);
    }

    [Theory]
    [InlineData("Command 'click' timed out after 15s.")]
    // A file the page saw before its size was found wrong (extension/background.js, checkUploadedSizes).
    [InlineData("Upload failed, outcome unknown: Chrome could not read the file (C:/a.zip: 0 bytes in the page, 5 on the disk). The input was emptied, but the page saw the file and may have started sending it: check what the page lists and remove it first.")]
    [InlineData("No response from the NexusBrowser bridge for 'click': the command may have run. It is not resent automatically; check the page state before running it again.")]
    [InlineData("Chrome Extension disconnected while processing request")]
    // A page frozen after the click left (extension/background.js, dispatchMouse).
    [InlineData("Input.dispatchMouseEvent mousePressed: no response after 10000 ms")]
    [InlineData("Command 'type-keys' cancelled while running: emergency stop")]
    // Chrome's raw answer when the page navigates under a running command (browser_cdp_send, an older extension).
    [InlineData("{\"code\":-32000,\"message\":\"Inspected target navigated or closed\"}")]
    [InlineData("Detached while handling command.")]
    // browser_eval during a reload, as the extension now says it.
    [InlineData("The page navigated, reloaded or closed while browser_eval ran (often the script's own doing: a location change, a form submitted): its result is lost and the script may have run in part. Read the page (browser_content, browser_wait_load) before resending anything.")]
    [InlineData("The tab is back on https://a.example/ after opening https://b.example/: Chrome refused it, or the site loaded it and redirected back (the navigation may have run). Read the page before resending.")]
    public void AFailureAfterTheCommandLeftIsUnknownAndNeverSafe(string message)
    {
        var answer = Outcome(Error(message), idempotent: false);
        Assert.Equal("unknown", (string?)answer["outcome"]);
        Assert.False((bool)answer["retry_safe"]!);
    }

    [Theory]
    [InlineData("script error Error: Element not found: .next\n    at <anonymous>:1:1")]
    [InlineData("script error: Connection refused")]
    public void AnErrorThrownByTheScriptIsUnknownWhateverItsText(string message)
    {
        var answer = Outcome(Error(message), idempotent: false);
        Assert.Equal("unknown", (string?)answer["outcome"]);
        Assert.False((bool)answer["retry_safe"]!);
    }

    [Fact]
    public void AnIdempotentToolIsAlwaysSafeAndAnUnrecognizedErrorIsNotGuessed()
    {
        var read = Outcome(Error("Command 'axtree' timed out after 20s."), idempotent: true);
        Assert.True((bool)read["retry_safe"]!);
        Assert.Null(read["outcome"]);
        var odd = Outcome(Error("Something unexpected"), idempotent: false);
        Assert.Null(odd["outcome"]);
        Assert.Null(odd["retry_safe"]);
        var success = new JsonObject { ["status"] = "success", ["data"] = new JsonObject() };
        Assert.Equal(success.ToJsonString(), McpServer.WithOutcome(success.ToJsonString(), idempotent: false));
    }

    [Fact]
    public void ABatchStoppedAfterEarlierStepsIsPartialAndAtItsFirstStepTakesThatStepsOutcome()
    {
        JsonObject Batch(int stoppedAt, JsonObject last) => new()
        {
            ["status"] = "error", ["stopped_at"] = stoppedAt,
            ["steps"] = new JsonArray(new JsonObject { ["tool"] = "browser_click", ["status"] = "error", ["result"] = last }),
        };
        var late = Outcome(Batch(2, Error("x")), idempotent: false);
        Assert.Equal("partial", (string?)late["outcome"]);
        Assert.False((bool)late["retry_safe"]!);
        Assert.Contains("Steps 0 to 1 ran", (string?)late["note"]);
        var first = Outcome(Batch(0, new JsonObject { ["status"] = "error", ["outcome"] = "not_done", ["retry_safe"] = true }), idempotent: false);
        Assert.Equal("not_done", (string?)first["outcome"]);
        Assert.True((bool)first["retry_safe"]!);
    }

    [Theory]
    [InlineData("unknown", false, "unknown", "step 1 may have run")]
    [InlineData("partial", false, "partial", "step 1 ran in part")]
    [InlineData("not_done", true, "partial", "resend only the steps from 1 once fixed")]
    [InlineData(null, true, "partial", "resend only the steps from 1 once fixed")]
    [InlineData(null, null, "partial", "never resend it blindly")]
    public void ABatchNeverAsksToResendAStepThatMayHaveRun(string? stepOutcome, bool? stepSafe, string outcome, string note)
    {
        var step = Error("x");
        if (stepOutcome is not null) step["outcome"] = stepOutcome;
        if (stepSafe is not null) step["retry_safe"] = stepSafe;
        var batch = Outcome(new JsonObject
        {
            ["status"] = "error", ["stopped_at"] = 1,
            ["steps"] = new JsonArray(new JsonObject(), new JsonObject { ["result"] = step }),
        }, idempotent: false);
        Assert.Equal(outcome, (string?)batch["outcome"]);
        Assert.False((bool)batch["retry_safe"]!);
        Assert.StartsWith("Steps 0 to 0 ran: ", (string?)batch["note"], StringComparison.Ordinal);
        Assert.Contains(note, (string?)batch["note"]);
        if (stepSafe != true) Assert.DoesNotContain("resend only", (string?)batch["note"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(3, "Element not found for {\"selector\":\"#b\"}. Nothing was sent.", "partial", "1 full pass(es) of the steps ran: resend only the steps from 0 of that pass")]
    [InlineData(4, "Element not found for {\"selector\":\"#b\"}. Nothing was sent.", "partial", "1 full pass(es) of the steps ran, then steps 0 to 0 of pass 2: resend only the steps from 1 of that pass")]
    [InlineData(4, "Command 'scroll' timed out after 20s.", "unknown", "step 1 may have run")]
    public async Task ALoopedBatchThatFailsOnALaterPassIsNeverNotDone(int failsAt, string error, string outcome, string note)
    {
        int scrolls = 0;
        using var session = new EngineSession((action, _) => action == "scroll" && ++scrolls == failsAt
            ? throw new InvalidOperationException(error) : new JsonObject { ["success"] = true });
        var result = await session.CallAsync("browser_batch", (JsonObject)JsonNode.Parse(
            """{"tab_id":5,"repeat":3,"steps":[{"tool":"browser_scroll","args":{}},{"tool":"browser_scroll","args":{}}]}""")!);
        var answer = (JsonObject)JsonNode.Parse((string)result["content"]![0]!["text"]!)!;
        Assert.Equal(2, (int)answer["pass"]!);
        Assert.Equal(outcome, (string?)answer["outcome"]);
        Assert.False((bool)answer["retry_safe"]!);
        Assert.Contains(note, (string?)answer["note"]);
    }

    [Fact]
    public async Task AScriptCutByADetachedDebuggerIsUnknownAloneAndAsTheFirstStepOfABatch()
    {
        using var session = new EngineSession((action, _) => action == "eval"
            ? throw new InvalidOperationException("Detached while handling command.") : new JsonObject());
        foreach (var (tool, args) in new[] { ("browser_eval", """{"tab_id":5,"script":"1"}"""),
            ("browser_batch", """{"tab_id":5,"steps":[{"tool":"browser_eval","args":{"script":"1"}}]}""") })
        {
            var result = await session.CallAsync(tool, (JsonObject)JsonNode.Parse(args)!);
            var answer = (JsonObject)JsonNode.Parse((string)result["content"]![0]!["text"]!)!;
            Assert.Equal("unknown", (string?)answer["outcome"]);
            Assert.False((bool)answer["retry_safe"]!);
            var failed = tool == "browser_batch" ? answer["steps"]![0]!["result"]! : answer;
            Assert.Contains("it may have run. Read the page before resending", (string?)failed["error"], StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ToolCallsCarryTheOutcomeAndTheSnapshotOptionsReachTheBridge()
    {
        using var bridge = new FakeBridge((action, p) => action switch
        {
            "navigate" => throw new InvalidOperationException("Command 'navigate' timed out after 20s."),
            "axtree" => new JsonObject { ["echo"] = p.DeepClone() },
            "cdp-send" => new JsonObject { ["result"] = new JsonObject { ["value"] = new JsonObject
                { ["notFound"] = true, ["reason"] = "No element matches the locator" } } },
            _ => new JsonObject(),
        });
        using var server = new McpServer("Codex", bridge.Port, bridge.TokenFile);
        async Task<JsonObject> Call(string tool, JsonObject args)
        {
            string line = new JsonObject
            {
                ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = "tools/call",
                ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = args },
            }.ToJsonString();
            var response = await server.HandleJsonRpcLineAsync(line, ("Codex", "codex-retry"), null);
            return (JsonObject)JsonNode.Parse((string)response!["result"]!["content"]![0]!["text"]!)!;
        }
        var navigate = await Call("browser_navigate", new JsonObject { ["tab_id"] = 3, ["url"] = "https://example.com/" });
        Assert.Equal("unknown", (string?)navigate["outcome"]);
        Assert.False((bool)navigate["retry_safe"]!);
        var invalid = await Call("browser_navigate", new JsonObject { ["tab_id"] = "three", ["url"] = "https://example.com/" });
        Assert.Equal("not_done", (string?)invalid["outcome"]);
        // A click whose target is missing fails in the outward-gesture check, before the bridge call: same outcome.
        var missing = await Call("browser_click", new JsonObject
        {
            ["tab_id"] = 3, ["locator"] = new JsonObject { ["role"] = "button", ["name"] = "Absent" }, ["timeout_ms"] = 100,
        });
        Assert.Equal("error", (string?)missing["status"]);
        Assert.Equal("not_done", (string?)missing["outcome"]);
        Assert.True((bool)missing["retry_safe"]!);
        var snapshot = await Call("browser_axtree", new JsonObject
        {
            ["tab_id"] = 3, ["mode"] = "snapshot", ["selector"] = "form#checkout", ["changes_only"] = true,
        });
        var sent = (JsonObject)snapshot["data"]!["echo"]!;
        Assert.Equal("form#checkout", (string?)sent["selector"]);
        Assert.True((bool)sent["changesOnly"]!);
    }
}
