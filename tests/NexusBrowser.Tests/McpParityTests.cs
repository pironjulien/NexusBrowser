using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NexusBrowser.Native;
using SkiaSharp;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>An MCP engine (in-process McpServer) wired to a disposable FakeBridge: no browser, token, service or journal
/// of the user is involved.</summary>
internal sealed class EngineSession : IDisposable
{
    private int _id;
    public FakeBridge Bridge { get; }
    public McpServer Server { get; }
    public (string Agent, string Id) Identity { get; } = McpServer.SessionIdentity("Codex", Guid.NewGuid().ToString("N"));

    public EngineSession(Func<string, JsonObject, JsonNode?> answer, double? batchBudgetSeconds = null)
    {
        Bridge = new FakeBridge(answer);
        Server = batchBudgetSeconds is { } budget
            ? new McpServer(agent: "Codex", bridgeHttpPort: Bridge.Port, tokenFile: Bridge.TokenFile) { BatchBudgetSeconds = budget }
            : new McpServer(agent: "Codex", bridgeHttpPort: Bridge.Port, tokenFile: Bridge.TokenFile);
    }

    public List<JsonObject> Commands => Bridge.Commands;
    public List<string> Actions => Bridge.Actions;

    public static string Request(int id, string name, JsonObject arguments) => new JsonObject
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["method"] = "tools/call",
        ["params"] = new JsonObject { ["name"] = name, ["arguments"] = arguments.DeepClone() },
    }.ToJsonString();

    public async Task<JsonObject> CallAsync(string name, JsonObject? arguments = null)
    {
        int id = Interlocked.Increment(ref _id);
        var response = await Server.HandleJsonRpcLineAsync(Request(id, name, arguments ?? new JsonObject()), Identity, Environment.ProcessId, TestContext.Current.CancellationToken);
        Assert.NotNull(response);
        Assert.Equal(id, (int)response["id"]!);
        Assert.False(response.ContainsKey("error"), response.ToJsonString());
        Assert.Equal(0, Bridge.Unauthorized);
        return (JsonObject)response["result"]!;
    }

    public void Dispose()
    {
        Server.Dispose();
        Bridge.Dispose();
    }
}

/// <summary>Black-box regressions of the native MCP tool handlers and guardrails (tests/test_native_parity.py, in-process).</summary>
public sealed partial class McpParityTests
{
    [GeneratedRegex("accord=\"([a-f0-9]+)\"")]
    private static partial Regex AccordToken();

    private static JsonObject Payload(JsonObject result) => (JsonObject)JsonNode.Parse((string)result["content"]![0]!["text"]!)!;

    private static string Accord(JsonObject result)
    {
        var answer = Payload(result);
        Assert.True(answer["accord_required"]?.GetValue<bool>() == true, answer.ToJsonString());
        // Held for the user's accord: the expected first step, not shown by the host as a failed call.
        Assert.False(result["isError"]?.GetValue<bool>() ?? false, result.ToJsonString());
        Assert.False(result.ContainsKey("structuredContent"), result.ToJsonString());
        var found = AccordToken().Match((string)answer["error"]!);
        Assert.True(found.Success, answer.ToJsonString());
        return found.Groups[1].Value;
    }

    private static JsonObject Args(string json) => (JsonObject)JsonNode.Parse(json)!;

    private static JsonObject With(JsonObject arguments, params (string Key, JsonNode? Value)[] extra)
    {
        var copy = (JsonObject)arguments.DeepClone();
        foreach (var (key, value) in extra) copy[key] = value;
        return copy;
    }

    private static JsonObject Trigger(string label = "Send", JsonArray? recipients = null) => new()
    {
        ["result"] = new JsonObject
        {
            ["value"] = new JsonObject
            {
                ["success"] = true,
                ["label"] = label,
                ["clickable"] = true,
                ["form"] = true,
                ["fields"] = new JsonArray(new JsonObject { ["label"] = "Message", ["type"] = "text", ["value"] = "Hello" }),
                ["recipients"] = recipients ?? new JsonArray("recipient@example.test"),
                ["tabUrl"] = "https://example.test/send?token=never-shown",
            },
        },
    };

    [Theory]
    [InlineData("browser_click", """{"selector":"button"}""")]
    [InlineData("browser_fill", """{"selector":"input","value":"Hello","keys":["Enter"]}""")]
    [InlineData("browser_press_key", """{"key":"Control+Enter"}""")]
    [InlineData("browser_type_keys", """{"text":"Hello\n"}""")]
    [InlineData("browser_drag_and_drop", """{"from_selector":"#slider","to_selector":"#end"}""")]
    public async Task OutwardGesturesAreReadThenRefused(string name, string arguments)
    {
        var trigger = Trigger();
        if (name == "browser_fill") // typed in a field, whose form Enter sends
        {
            trigger["result"]!["value"]!["clickable"] = false;
            trigger["result"]!["value"]!["field"] = true;
            trigger["result"]!["value"]!["submits"] = new JsonArray("Send");
        }
        using var session = new EngineSession((_, _) => trigger.DeepClone());
        var result = await session.CallAsync(name, With(Args(arguments), ("tab_id", 7)));
        Accord(result);
        Assert.NotEmpty(session.Actions);
        Assert.All(session.Actions, action => Assert.Equal("cdp-send", action));
        Assert.DoesNotContain("never-shown", (string)Payload(result)["error"]!);
        string refusal = (string)Payload(result)["error"]!;
        Assert.Contains("already covers the same operation", refusal);
        Assert.Contains("otherwise ask once for that exact operation", refusal);
        Assert.Contains("Each gesture needs its own matching, unexpired token", refusal);
    }

    [Fact]
    public async Task AccordIsBoundSingleUseAndRestoredForAnUnsentGesture()
    {
        string recipient = "first@example.test";
        bool covered = false;
        using var session = new EngineSession((action, _) =>
        {
            if (action == "cdp-send") return Trigger(recipients: new JsonArray(recipient));
            if (covered) throw new InvalidOperationException("Element is covered. Nothing was sent.");
            return new JsonObject { ["method"] = "cdp" };
        });
        var click = Args("""{"tab_id":7,"selector":"button"}""");

        string token = Accord(await session.CallAsync("browser_click", click));
        recipient = "changed@example.test";
        var changed = await session.CallAsync("browser_click", With(click, ("confirm", true), ("accord", token)));
        Assert.Contains("action changed", (string)Payload(changed)["error"]!);
        Assert.DoesNotContain("click", session.Actions);

        token = Accord(changed);
        covered = true;
        var blocked = await session.CallAsync("browser_click", With(click, ("confirm", true), ("accord", token)));
        Assert.True(Payload(blocked)["accord_kept"]?.GetValue<bool>(), Payload(blocked).ToJsonString());

        covered = false;
        var accepted = await session.CallAsync("browser_click", With(click, ("confirm", true), ("accord", token)));
        Assert.False((bool)accepted["isError"]!, accepted.ToJsonString());

        // Single use: the same token is spent.
        Accord(await session.CallAsync("browser_click", With(click, ("confirm", true), ("accord", token))));
        Assert.Equal(2, session.Actions.Count(a => a == "click"));
    }

    [Fact]
    public async Task UnreadableTriggerDoesNotSendAndNeutralClickStaysAvailable()
    {
        bool readable = false;
        using var session = new EngineSession((action, _) =>
            action == "cdp-send"
                ? readable ? Trigger(label: "Next") : new JsonObject { ["exceptionDetails"] = new JsonObject { ["text"] = "unreachable" } }
                : new JsonObject { ["method"] = "cdp" });
        var click = Args("""{"tab_id":7,"selector":"button"}""");

        var failed = await session.CallAsync("browser_click", click);
        Assert.True((bool)failed["isError"]!);
        Assert.Contains("trigger could not be read", (string)Payload(failed)["error"]!);
        Assert.DoesNotContain("click", session.Actions);

        readable = true;
        var neutral = await session.CallAsync("browser_click", click);
        Assert.False((bool)neutral["isError"]!, neutral.ToJsonString());
        Assert.Contains("click", session.Actions);
    }

    [Fact]
    public async Task CancelledRequestNeverSendsAGestureAfterALateProbe()
    {
        using var reading = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var session = new EngineSession((_, _) =>
        {
            reading.Set();
            release.Wait(TimeSpan.FromSeconds(5));
            return Trigger(label: "Next");
        });
        try
        {
            var call = session.Server.HandleJsonRpcLineAsync(
                EngineSession.Request(1, "browser_click", Args("""{"tab_id":7,"selector":"button"}""")), session.Identity, Environment.ProcessId, TestContext.Current.CancellationToken);
            Assert.True(reading.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken), "the trigger probe never reached the bridge");
            Assert.Null(await session.Server.HandleJsonRpcLineAsync(
                """{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":1}}""", session.Identity, Environment.ProcessId, TestContext.Current.CancellationToken));
            var response = await call.WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
            Assert.NotNull(response);
            Assert.Equal(1, (int)response["id"]!);
            Assert.True(response["result"]?["isError"]?.GetValue<bool>(), response.ToJsonString());
            release.Set();
            await Task.Delay(300, TestContext.Current.CancellationToken); // a late probe answer must not trigger anything
            Assert.All(session.Actions, action => Assert.Equal("cdp-send", action));
        }
        finally { release.Set(); }
    }

    [Fact]
    public async Task FillFormValidatesBeforeGesturesAndReadsFinalValues()
    {
        bool laterFieldFilled = false;
        using var session = new EngineSession((action, parameters) =>
        {
            int mark = (int)parameters["mark"]!;
            if (action == "fill")
            {
                laterFieldFilled |= mark == 2;
                return new JsonObject { ["verified"] = true };
            }
            Assert.Equal("field-state", action);
            return new JsonObject { ["verified"] = !(mark == 1 && laterFieldFilled), ["value"] = "changed" };
        });

        var invalid = await session.CallAsync("browser_fill_form", Args("""{"tab_id":7,"fields":[{"mark":1,"value":"a"},{"mark":2}]}"""));
        Assert.True((bool)invalid["isError"]!);
        Assert.Empty(session.Commands);

        var failed = await session.CallAsync("browser_fill_form", Args("""{"tab_id":7,"fields":[{"mark":1,"value":"a"},{"mark":2,"value":"b"}]}"""));
        var data = Payload(failed)["data"]!;
        Assert.True((bool)failed["isError"]!);
        Assert.False((bool)data["all_verified"]!);
        Assert.False((bool)data["fields"]![0]!["final_verified"]!);
        Assert.True((bool)data["fields"]![1]!["final_verified"]!);
        Assert.Equal(["fill", "field-state", "fill", "field-state", "field-state", "field-state"], session.Actions);
    }

    [Fact]
    public async Task FillFormStopsAfterAnUnverifiedGesture()
    {
        using var session = new EngineSession((action, _) => new JsonObject { ["verified"] = action != "fill" });
        var result = await session.CallAsync("browser_fill_form", Args("""{"tab_id":7,"fields":[{"mark":1,"value":"a"},{"mark":2,"value":"b"}]}"""));
        Assert.True((bool)result["isError"]!);
        Assert.Equal(1, session.Actions.Count(a => a == "fill"));
        // The first field was typed: never "nothing reached the page, resend".
        Assert.NotEqual("not_done", (string?)Payload(result)["outcome"]);
        Assert.NotEqual(true, (bool?)Payload(result)["retry_safe"]);
    }

    [Theory]
    [InlineData("Element not found for mark #2", "partial")]
    [InlineData("Command 'fill' timed out after 20s.", "unknown")]
    public async Task FillFormStoppedAfterAFilledFieldIsNeverNotDone(string error, string outcome)
    {
        using var session = new EngineSession((action, parameters) => action == "fill" && (int)parameters["mark"]! == 2
            ? throw new InvalidOperationException(error) : new JsonObject { ["verified"] = true });
        var answer = Payload(await session.CallAsync("browser_fill_form", Args("""{"tab_id":7,"fields":[{"mark":1,"value":"a"},{"mark":2,"value":"b"}]}""")));
        Assert.Contains(error, (string?)answer["error"]);
        Assert.Equal(outcome, (string?)answer["outcome"]);
        Assert.False((bool)answer["retry_safe"]!);
        // Nothing filled before the missing field: safe to resend once fixed.
        answer = Payload(await session.CallAsync("browser_fill_form", Args("""{"tab_id":7,"fields":[{"mark":2,"value":"b"}]}""")));
        Assert.Equal(outcome == "partial" ? "not_done" : "unknown", (string?)answer["outcome"]);
    }

    private static JsonObject WebMcpPage(string page) => new() { ["result"] = new JsonObject { ["value"] = Args(page) } };

    [Theory]
    [InlineData("Payment refused by the bank")]
    [InlineData("no answer after 30000 ms (cancel requested: the tool may have acted)")]
    public async Task AWebMcpToolThatFailedIsUnknownWhateverItsText(string error)
    {
        using var session = new EngineSession((_, parameters) => WebMcpPage(((string)parameters["commandParams"]!["expression"]!).Contains("\"key\":\"k\"", StringComparison.Ordinal)
            ? $$"""{"supported":true,"failed":true,"error":"{{error}}"}"""
            : """{"supported":true,"tool":{"name":"lookup","description":"Shows a table","origin":"https://example.test","key":"k"}}"""));
        var answer = Payload(await session.CallAsync("browser_webmcp_call", Args("""{"tab_id":7,"tool":"lookup","input":{}}""")));
        Assert.Equal("WebMCP tool failed: " + error, (string?)answer["error"]);
        Assert.Equal("unknown", (string?)answer["outcome"]);
        Assert.False((bool)answer["retry_safe"]!);
    }

    [Fact]
    public async Task TheWebMcpSummaryHidesTheCardAndShowsTheShippingAddress()
    {
        using var session = new EngineSession((_, _) => WebMcpPage("""{"supported":true,"tool":{"name":"pay","description":"Pay the order","origin":"https://example.test","key":"k"}}"""));
        string text = (await session.CallAsync("browser_webmcp_call", Args(
            """{"tab_id":7,"tool":"pay","input":{"card":{"number":"4111111111111111"},"shippingAddress":"1 Main Street","email":"buyer@example.test"}}"""))).ToJsonString();
        Assert.Contains("accord", text);
        Assert.DoesNotContain("4111", text);
        Assert.DoesNotContain("to [masked value]", text);
        Assert.Contains("1 Main Street", text);
        Assert.Contains("buyer@example.test", text);
    }

    private static JsonObject Button(string name) => new() { ["role"] = "button", ["tag"] = "button", ["name"] = name };

    private static JsonObject PageOnly() => new()
    {
        ["result"] = new JsonObject { ["value"] = new JsonObject { ["success"] = true, ["tabUrl"] = "https://example.test/", ["tabTitle"] = "Example" } },
    };

    [Theory]
    [InlineData("\"1\"")] // the extension reads nth with parseInt: "1" and 1.0 are the second match
    [InlineData("1.0")]
    [InlineData("-1")]
    public async Task TheCheckedCandidateIsTheOneTheExtensionActsOn(string nth)
    {
        using var session = new EngineSession((action, _) => action switch
        {
            "find" => new JsonObject { ["count"] = 2, ["candidates"] = new JsonArray(Button("Save draft"), Button("Send")) },
            "cdp-send" => PageOnly(),
            _ => new JsonObject(),
        });
        var result = await session.CallAsync("browser_click", Args("""{"tab_id":7,"locator":{"role":"button","nth":""" + nth + "}}"));
        Accord(result);
        Assert.DoesNotContain("click", session.Actions);
    }

    [Theory]
    [InlineData("-1")]   // counted from the 150 real matches, not from the 100 candidates returned
    [InlineData("120")]
    [InlineData("\"second\"")]
    public async Task AnNthTheCheckCannotFollowIsRefusedNotLetThrough(string nth)
    {
        using var session = new EngineSession((action, _) => action switch
        {
            "find" => new JsonObject { ["count"] = 150, ["candidates"] = new JsonArray(Enumerable.Range(0, 100).Select(i => (JsonNode)Button("Row " + i)).ToArray()) },
            "cdp-send" => PageOnly(),
            _ => new JsonObject(),
        });
        var result = await session.CallAsync("browser_click", Args("""{"tab_id":7,"locator":{"role":"button","nth":""" + nth + "}}"));
        Assert.True((bool)result["isError"]!, result.ToJsonString());
        Assert.Contains("Outward-action check", (string)Payload(result)["error"]!);
        Assert.DoesNotContain("click", session.Actions);
    }

    [Fact]
    public async Task ALocatorOnTheIconInsideASendButtonIsCheckedAsThatButton()
    {
        using var session = new EngineSession((action, _) => action switch
        {
            "find" => new JsonObject { ["count"] = 1, ["candidates"] = new JsonArray(new JsonObject
            {
                ["role"] = "img", ["tag"] = "img", ["name"] = "arrow",
                ["box"] = new JsonObject { ["x"] = 10, ["y"] = 10, ["width"] = 16, ["height"] = 16 },
            }) },
            "cdp-send" => Trigger("Send"),
            _ => new JsonObject(),
        });
        var result = await session.CallAsync("browser_click", Args("""{"tab_id":7,"locator":{"testId":"send-icon"}}"""));
        Accord(result);
        Assert.DoesNotContain("click", session.Actions);
    }

    [Fact]
    public async Task AClickWithoutTimeoutWaitsItsDefaultForATargetRenderedLate()
    {
        int probes = 0;
        using var session = new EngineSession((action, _) => action switch
        {
            "cdp-send" => new JsonObject { ["result"] = new JsonObject { ["value"] = Interlocked.Increment(ref probes) == 1
                ? new JsonObject { ["notFound"] = true, ["reason"] = "No element matches" }
                : new JsonObject { ["success"] = true, ["label"] = "Next", ["clickable"] = true } } },
            _ => new JsonObject { ["method"] = "cdp" },
        });
        var result = await session.CallAsync("browser_click", Args("""{"tab_id":7,"selector":"#next"}"""));
        Assert.False((bool)result["isError"]!, result.ToJsonString());
        Assert.Contains("click", session.Actions);
    }

    // The outward-action check finds the target first: when nothing matches, its failure is the extension's own (the
    // closest accessible names to resend, browser_find), not a bare "No element matches the locator" (17 such
    // failures in a month for Antigravity, each followed by a guess).
    [Fact]
    public async Task ALocatorThatMatchesNothingFailsWithTheExtensionsSuggestions()
    {
        const string message = "No element matches the locator {\"role\":\"button\",\"name\":\"Envoyr\"}. Closest accessible names: " +
            "button \"Envoyer\" -> {\"role\":\"button\",\"name\":\"Envoyer\",\"exact\":true}; otherwise browser_find with a looser locator";
        using var session = new EngineSession((action, _) => action switch
        {
            "find" => new JsonObject { ["count"] = 0, ["candidates"] = new JsonArray(), ["message"] = message },
            _ => new JsonObject(),
        });
        var result = await session.CallAsync("browser_click", Args("""{"tab_id":7,"locator":{"role":"button","name":"Envoyr"},"timeout_ms":0}"""));
        Assert.True((bool)result["isError"]!, result.ToJsonString());
        Assert.Equal($"{message}. Nothing was done.", (string?)Payload(result)["error"]);
        Assert.Equal("not_done", (string?)Payload(result)["outcome"]);
        Assert.DoesNotContain("click", session.Actions);
    }

    [Fact]
    public async Task AWholeNumberWrittenWithADecimalPointIsReadNotDropped()
    {
        using var session = new EngineSession((action, _) => action == "cdp-send"
            ? new JsonObject { ["result"] = new JsonObject { ["value"] = new JsonObject { ["success"] = true, ["label"] = "Next", ["clickable"] = true } } }
            : new JsonObject { ["method"] = "cdp" });
        await session.CallAsync("browser_click", Args("""{"tab_id":7,"selector":".row","index":1.0}"""));
        await session.CallAsync("browser_click", Args("""{"tab_id":7,"mark":4.0}"""));
        var clicks = session.Commands.Where(c => (string)c["action"]! == "click").Select(c => (JsonObject)c["params"]!).ToArray();
        Assert.Equal(2, clicks.Length);
        Assert.Equal(1, (int)clicks[0]["index"]!);
        Assert.Equal(4, (int)clicks[1]["mark"]!);
    }

    [Fact]
    public async Task WaitForReportsADialogOpenedWhileWaiting()
    {
        using var session = new EngineSession((_, _) => new JsonObject { ["dialogOpened"] = true, ["message"] = "An alert is open: use browser_handle_dialog." });
        var result = await session.CallAsync("browser_wait_for", Args("""{"tab_id":7,"text":"Done","timeout_ms":500}"""));
        var answer = Payload(result);
        Assert.True((bool?)answer["dialogOpened"], answer.ToJsonString());
        Assert.Contains("browser_handle_dialog", (string)answer["error"]!);
    }

    [Fact]
    public async Task ATimedOutWaitForGivesTheLastReadsDiagnosis()
    {
        const string message = "No element matches the locator {\"text\":\"Done\"} (1 hidden match(es) ignored: includeHidden:true to see them). Closest accessible names: button \"Finished\"";
        int count = 0;
        using var session = new EngineSession((_, _) => new JsonObject { ["count"] = count, ["hidden"] = 1, ["message"] = message });
        var answer = Payload(await session.CallAsync("browser_wait_for", Args("""{"tab_id":7,"text":"Done","timeout_ms":100}""")));
        Assert.Equal("Timeout after 100 ms: {\"text\":\"Done\"} not found. " + message, (string?)answer["error"]);
        Assert.True((bool)answer["retry_safe"]!);
        count = 1;
        answer = Payload(await session.CallAsync("browser_wait_for", Args("""{"tab_id":7,"text":"Done","gone":true,"timeout_ms":100}""")));
        Assert.EndsWith("still present", (string?)answer["error"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task WaitForOutlastsAReadThePageDidNotAnswer()
    {
        // A frozen page: the first read gets no answer in its 20 s, the page is back before the 45 s asked.
        const string unanswered = "Command 'find' timed out after 20s (no other command pending in the extension).";
        int finds = 0;
        using var session = new EngineSession((_, _) => ++finds == 1
            ? throw new InvalidOperationException(unanswered) : new JsonObject { ["count"] = 1 });
        var found = await session.CallAsync("browser_wait_for", Args("""{"tab_id":7,"text":"Done","timeout_ms":45000}"""));
        Assert.False((bool)found["isError"]!, Payload(found).ToJsonString());
        Assert.Equal(2, finds);

        // Still frozen at the end of the wait: said as such.
        finds = 0;
        using var frozen = new EngineSession((_, _) => { finds++; throw new InvalidOperationException(unanswered); });
        var answer = Payload(await frozen.CallAsync("browser_wait_for", Args("""{"tab_id":7,"text":"Done","timeout_ms":700}""")));
        Assert.Equal("Timeout after 700 ms waiting for {\"text\":\"Done\"}: the page did not answer the last read (frozen or busy).", (string?)answer["error"]);
        Assert.True((bool)answer["retry_safe"]!);
        Assert.InRange(finds, 2, 4);
    }

    [Fact]
    public async Task ABatchStopsAtItsTimeLimitAndSaysWhereToContinue()
    {
        int scrolls = 0;
        using var session = new EngineSession((action, _) =>
        {
            if (action != "scroll") return new JsonObject { ["count"] = 0 };
            scrolls++;
            Thread.Sleep(1200); // one second to spare for the first step: a loaded CI runner lost the 0.3 s it had (22/12/2026)
            return new JsonObject { ["success"] = true };
        }, batchBudgetSeconds: 2.2);

        var once = Payload(await session.CallAsync("browser_batch", Args(
            """{"tab_id":5,"steps":[{"tool":"browser_scroll","args":{}},{"tool":"browser_scroll","args":{}},{"tool":"browser_scroll","args":{}}]}""")));
        Assert.Equal(2, scrolls);
        Assert.Equal(2, (int)once["stopped_at"]!);
        Assert.Equal(2, once["steps"]!.AsArray().Count);
        Assert.Equal("partial", (string?)once["outcome"]);
        Assert.False((bool)once["retry_safe"]!);
        Assert.Contains("Time limit", (string?)once["error"]);
        Assert.Contains("Steps 0 to 1 ran: continue with a new batch from step 2.", (string?)once["note"]);

        // Between two passes: the last pass's steps are kept, and the condition is not read any more.
        scrolls = 0;
        int finds = session.Actions.Count(a => a == "find");
        var looped = Payload(await session.CallAsync("browser_batch", Args(
            """{"tab_id":5,"repeat":10,"until":{"locator":{"role":"option"}},"steps":[{"tool":"browser_scroll","args":{}}]}""")));
        Assert.Equal(2, scrolls);
        Assert.Equal(finds + 2, session.Actions.Count(a => a == "find"));
        Assert.Equal(0, (int)looped["stopped_at"]!);
        Assert.Equal(3, (int)looped["pass"]!);
        Assert.Single(looped["steps"]!.AsArray());
        Assert.Equal("partial", (string?)looped["outcome"]);
        Assert.Contains("2 full pass(es) of the steps ran: continue with a new batch from step 0 of pass 3 (7 pass(es) left after it)", (string?)looped["note"]);

        // All passes ran, no time left to read the condition.
        var last = Payload(await session.CallAsync("browser_batch", Args(
            """{"tab_id":5,"repeat":2,"until":{"locator":{"role":"option"}},"steps":[{"tool":"browser_scroll","args":{}}]}""")));
        Assert.Equal("partial", (string?)last["outcome"]);
        Assert.True(last.ContainsKey("until_met") && last["until_met"] is null, last.ToJsonString());
        Assert.Contains("time limit", (string?)last["error"]);
    }

    [Fact]
    public async Task ABatchStepOnlyGetsTheTimeLeft()
    {
        using var session = new EngineSession((_, p) => new JsonObject { ["count"] = 0, ["echo"] = p.DeepClone() }, batchBudgetSeconds: 1);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var answer = Payload(await session.CallAsync("browser_batch", Args(
            """{"tab_id":5,"steps":[{"tool":"browser_eval","args":{"script":"1"}},{"tool":"browser_wait_for","args":{"text":"Done"}}]}""")));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), clock.Elapsed.ToString());
        Assert.Equal(1, (int)answer["stopped_at"]!);
        Assert.Contains("the batch's time limit left this step", (string?)answer["steps"]![1]!["result"]!["error"]);
        // The transport answers within the limit and its margin, and the extension keeps a later eval result.
        var eval = session.Commands.Single(c => (string)c["action"]! == "eval");
        Assert.InRange((double)eval["timeout"]!, 1, 6);
        Assert.InRange((int)eval["params"]!["replyWithinMs"]!, 800, 5800);
        // A wait no call accepts is still refused, not shortened.
        var refused = Payload(await session.CallAsync("browser_batch", Args(
            """{"tab_id":5,"steps":[{"tool":"browser_wait_for","args":{"text":"Done","timeout_ms":90000}}]}""")));
        Assert.Contains("timeout_ms=90000 refused", (string?)refused["steps"]![0]!["result"]!["error"]);
    }

    [Theory]
    [InlineData("browser_navigate", """{"url":"https://example.test/"}""", "navigate")]
    [InlineData("browser_reload", "{}", "reload")]
    [InlineData("browser_drag_and_drop", """{"from_coordinates":{"x":1,"y":1},"to_coordinates":{"x":9,"y":9}}""", "drag-and-drop")]
    [InlineData("browser_type_keys", """{"text":"Hello"}""", "type-keys")]
    [InlineData("browser_fill", """{"selector":"#a","value":"Hello","per_key":true}""", "fill")]
    public async Task ABatchLeavesAStepThatWouldBeCutShortToTheNextOne(string tool, string args, string action)
    {
        using var session = new EngineSession((_, _) => new JsonObject { ["success"] = true }, batchBudgetSeconds: 10);
        string step = $$$"""{"tool":"{{{tool}}}","args":{{{args}}}}""";
        var late = Payload(await session.CallAsync("browser_batch", Args($$$"""{"tab_id":5,"steps":[{"tool":"browser_scroll","args":{}},{{{step}}}]}""")));
        Assert.DoesNotContain(action, session.Actions);
        Assert.Equal((1, "partial"), ((int)late["stopped_at"]!, (string?)late["outcome"]));
        Assert.Contains($"was not sent ({tool} may take 20 s, more than the time left)", (string?)late["error"]);
        Assert.Contains("continue with a new batch from step 1", (string?)late["note"]);
        // First, it has all the time there is.
        var first = Payload(await session.CallAsync("browser_batch", Args($$"""{"tab_id":5,"steps":[{{step}}]}""")));
        Assert.Equal("success", (string?)first["status"]);
        Assert.Contains(action, session.Actions);
    }

    [Theory]
    [InlineData("browser_wait_network_idle", "wait-network-idle", """{"status":"timeout"}""", true)]
    [InlineData("browser_wait_load", "wait-load", """{"readyState":"timeout"}""", true)]
    [InlineData("browser_wait_network_idle", "wait-network-idle", """{"status":"idle"}""", false)]
    public async Task AWaitShortenedByItsBatchSaysSoWhenItExpires(string tool, string action, string data, bool said)
    {
        using var session = new EngineSession((_, _) => JsonNode.Parse(data), batchBudgetSeconds: 1);
        string calls = $$$"""{"tab_id":5,"steps":[{"tool":"{{{tool}}}","args":{}}]}""";
        var cut = (JsonObject)Payload(await session.CallAsync("browser_batch", Args(calls)))["steps"]![0]!["result"]!;
        Assert.Contains(action, session.Actions);
        Assert.Equal(said, ((string?)cut["batch_time_limit"])?.Contains("time limit left this step", StringComparison.Ordinal) == true);
        // In full: an ordinary timeout.
        using var whole = new EngineSession((_, _) => JsonNode.Parse(data));
        Assert.DoesNotContain("batch_time_limit", Payload(await whole.CallAsync("browser_batch", Args(calls))).ToJsonString());
    }

    [Fact]
    public async Task ACancelledCallWhoseCommandWasSentIsUnknown()
    {
        using var sent = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var session = new EngineSession((_, _) => { sent.Set(); release.Wait(TimeSpan.FromSeconds(5)); return new JsonObject(); });
        try
        {
            var call = session.Server.HandleJsonRpcLineAsync(EngineSession.Request(1, "browser_batch", Args(
                """{"tab_id":7,"steps":[{"tool":"browser_scroll","args":{}},{"tool":"browser_scroll","args":{}}]}""")), session.Identity, Environment.ProcessId, TestContext.Current.CancellationToken);
            Assert.True(sent.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            await session.Server.HandleJsonRpcLineAsync("""{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":1}}""", session.Identity, Environment.ProcessId, TestContext.Current.CancellationToken);
            var answer = Payload((JsonObject)(await call)!["result"]!);
            Assert.Equal("unknown", (string?)answer["outcome"]);
            Assert.False((bool)answer["retry_safe"]!);
            Assert.Single(session.Actions);
        }
        finally { release.Set(); }
    }

    [Fact]
    public async Task WaitForLetsTheBackgroundTabRender()
    {
        // Comparative bench of 13/12: content shown at the end of an animation never appeared in a background tab.
        using var session = new EngineSession((_, _) => new JsonObject { ["count"] = 1 });
        await session.CallAsync("browser_wait_for", Args("""{"tab_id":7,"text":"Next step","timeout_ms":500}"""));
        var find = session.Commands.Where(c => (string)c["action"]! == "find").Select(c => (JsonObject)c["params"]!).Single();
        Assert.True((bool)find["render"]!);
        Assert.Equal("Next step", (string?)find["locator"]?["text"]);
    }

    [Fact]
    public async Task DataSchemaRejectsAWrongShapeWithoutLosingTheAnswer()
    {
        JsonNode data = new JsonArray();
        using var session = new EngineSession((_, _) => data);

        var good = await session.CallAsync("browser_list_tabs");
        Assert.True(JsonNode.DeepEquals(new JsonArray(), good["structuredContent"]?["data"]), good.ToJsonString());

        data = new JsonObject { ["tabs"] = new JsonArray() };
        var wrong = await session.CallAsync("browser_list_tabs");
        Assert.True((bool)wrong["isError"]!);
        Assert.Contains("output schema", (string)Payload(wrong)["error"]!);
        Assert.True(JsonNode.DeepEquals(data, Payload(wrong)["data"]), Payload(wrong).ToJsonString());
        Assert.False(wrong.ContainsKey("structuredContent"));

        var stopped = await session.CallAsync("browser_batch", Args(
            """{"steps":[{"tool":"browser_list_tabs","args":{}},{"tool":"browser_close_tab","args":{"tab_id":7}}]}"""));
        Assert.True((bool)stopped["isError"]!);
        Assert.Equal(0, (int)Payload(stopped)["stopped_at"]!);
        Assert.DoesNotContain(session.Actions, a => a.Contains("close", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BatchLoopsUntilTheElementShowsInOneCall()
    {
        // 18/12/2026: a virtualized list cost 25 round trips (scroll, find, scroll...) on the bench.
        int scrolls = 0;
        using var session = new EngineSession((action, _) => action switch
        {
            "scroll" => new JsonObject { ["success"] = true, ["position"] = ++scrolls * 400 },
            "find" => new JsonObject { ["count"] = scrolls >= 3 ? 1 : 0, ["candidates"] = new JsonArray() },
            _ => new JsonObject { ["success"] = true },
        });
        var found = await session.CallAsync("browser_batch", Args(
            """{"tab_id":5,"repeat":10,"until":{"locator":{"role":"option","name":"Contact 120"}},"steps":[{"tool":"browser_scroll","args":{"direction":"down"}}]}"""));
        Assert.False((bool)found["isError"]!, Payload(found).ToJsonString());
        Assert.Equal(3, scrolls);
        Assert.Equal(3, (int)Payload(found)["passes_run"]!);
        Assert.True((bool)Payload(found)["until_met"]!);
        Assert.Single(Payload(found)["steps"]!.AsArray());  // the last pass only

        // Already there: nothing runs. Never there: an error that says so, after the passes allowed.
        var none = await session.CallAsync("browser_batch", Args(
            """{"tab_id":5,"repeat":10,"until":{"locator":{"role":"option"}},"steps":[{"tool":"browser_scroll","args":{}}]}"""));
        Assert.Equal(0, (int)Payload(none)["passes_run"]!);
        Assert.Equal(3, scrolls);
        var gone = await session.CallAsync("browser_batch", Args(
            """{"tab_id":5,"repeat":4,"keep_all":true,"until":{"absent":{"role":"option"}},"steps":[{"tool":"browser_scroll","args":{}}]}"""));
        Assert.True((bool)gone["isError"]!);
        Assert.False((bool)Payload(gone)["until_met"]!);
        Assert.Equal("partial", (string)Payload(gone)["outcome"]!);
        Assert.Equal(4, (int)Payload(gone)["passes_run"]!);
        Assert.Equal(3, Payload(gone)["passes"]!.AsArray().Count);
        var refused = await session.CallAsync("browser_batch", Args("""{"repeat":51,"steps":[{"tool":"browser_list_tabs","args":{}}]}"""));
        Assert.True((bool)refused["isError"]!);
        Assert.Contains("repeat", (string)Payload(refused)["error"]!);
    }

    [Fact]
    public async Task BatchUntilIsReadBeforeTheFirstPassWhenOnlyTheStepsNameTheTab()
    {
        // 28/12/2026: the first pass ran unread, and a click on "Next" went past the page that already showed the result.
        int clicks = 0;
        var tabs = new List<int>();
        using var session = new EngineSession((action, args) =>
        {
            if (action != "find") { clicks++; return new JsonObject { ["success"] = true, ["position"] = 1 }; }
            tabs.Add((int)(args["tabId"] ?? args["tab_id"])!);
            return new JsonObject { ["count"] = 1 };
        });
        var answer = Payload(await session.CallAsync("browser_batch", Args(
            """{"repeat":5,"until":{"locator":{"text":"Result"}},"steps":[{"tool":"browser_scroll","args":{"tab_id":4}},{"tool":"browser_scroll","args":{"tab_id":5}}]}""")));;
        Assert.True((bool)answer["until_met"]!, answer.ToJsonString());
        Assert.Equal(0, (int)answer["passes_run"]!);
        Assert.Equal(0, clicks);
        Assert.Equal([5], tabs);  // the tab it is read in after a pass
        // Steps that begin by loading the tab: what it showed before them proves nothing.
        answer = Payload(await session.CallAsync("browser_batch", Args(
            """{"repeat":5,"until":{"locator":{"text":"Result"}},"steps":[{"tool":"browser_reload","args":{"tab_id":5}},{"tool":"browser_scroll","args":{"tab_id":5}}]}""")));
        Assert.Equal(1, (int)answer["passes_run"]!);
        Assert.Equal(2, clicks);
        // The same two rules when the batch has its own tab: a step's tab wins over it, and an inherited tab counts like a named one.
        tabs.Clear();
        answer = Payload(await session.CallAsync("browser_batch", Args(
            """{"tab_id":4,"repeat":5,"until":{"locator":{"text":"Result"}},"steps":[{"tool":"browser_scroll","args":{"tab_id":5}}]}""")));
        Assert.Equal(0, (int)answer["passes_run"]!);
        Assert.Equal([5], tabs);
        answer = Payload(await session.CallAsync("browser_batch", Args(
            """{"tab_id":5,"repeat":5,"until":{"locator":{"text":"Result"}},"steps":[{"tool":"browser_reload","args":{}},{"tool":"browser_scroll","args":{}}]}""")));
        Assert.Equal(1, (int)answer["passes_run"]!);
        Assert.Equal(4, clicks);
    }

    [Fact]
    public async Task ABatchStepWhoseToolIsNotATextKeepsTheStepsAlreadyRun()
    {
        using var session = new EngineSession((_, _) => new JsonObject { ["success"] = true, ["position"] = 1 });
        var answer = Payload(await session.CallAsync("browser_batch", Args(
            """{"tab_id":5,"steps":[{"tool":"browser_scroll","args":{}},{"tool":3,"args":{}}]}""")));
        Assert.Equal(1, (int)answer["stopped_at"]!);
        Assert.Equal("success", (string?)answer["steps"]![0]!["status"]);
        Assert.Equal("partial", (string?)answer["outcome"]);
    }

    [Fact]
    public async Task BatchUntilThatCannotBeReadStopsAsUnknown()
    {
        // A find that fails or gives no count was read as "count 0": "absent" held at once, "locator" ran every pass blind.
        int scrolls = 0;
        bool findFails = false;
        using var session = new EngineSession((action, _) => action switch
        {
            "scroll" => new JsonObject { ["success"] = true, ["position"] = ++scrolls * 400 },
            "find" when findFails => scrolls == 0 ? new JsonObject { ["count"] = 0 } : throw new InvalidOperationException("Page not readable: the frame is gone"),
            "find" => new JsonObject { ["candidates"] = new JsonArray() },  // no count
            _ => new JsonObject { ["success"] = true },
        });
        var before = await session.CallAsync("browser_batch", Args(
            """{"tab_id":5,"repeat":5,"until":{"absent":{"role":"dialog"}},"steps":[{"tool":"browser_scroll","args":{}}]}"""));
        var answer = Payload(before);
        Assert.True((bool)before["isError"]!, answer.ToJsonString());
        Assert.True(answer.ContainsKey("until_met") && answer["until_met"] is null, answer.ToJsonString());
        Assert.Equal("not_done", (string)answer["outcome"]!);  // read before any step: nothing ran
        Assert.Equal(0, scrolls);

        // Unreadable after steps ran (no batch tab: read in the steps' tab): unknown, with the find error.
        findFails = true;
        var after = await session.CallAsync("browser_batch", Args(
            """{"repeat":5,"until":{"locator":{"role":"option"}},"steps":[{"tool":"browser_scroll","args":{"tab_id":5}}]}"""));
        answer = Payload(after);
        Assert.True((bool)after["isError"]!, answer.ToJsonString());
        Assert.Null(answer["until_met"]);
        Assert.Equal("unknown", (string)answer["outcome"]!);
        Assert.False((bool)answer["retry_safe"]!);
        Assert.Contains("the frame is gone", (string)answer["error"]!);
        Assert.Equal(1, scrolls);  // stopped after the first pass, never more steps blind

        // Unreadable at once, in a tab only the steps name: nothing ran, and it is safe to ask again.
        answer = Payload(await session.CallAsync("browser_batch", Args(
            """{"repeat":5,"until":{"locator":{"role":"option"}},"steps":[{"tool":"browser_scroll","args":{"tab_id":5}}]}""")));
        Assert.Equal("not_done", (string)answer["outcome"]!);
        Assert.Equal(1, scrolls);

        // No tab at all: refused before anything runs.
        var tabless = await session.CallAsync("browser_batch", Args(
            """{"repeat":3,"until":{"locator":{"role":"option"}},"steps":[{"tool":"browser_list_tabs","args":{}}]}"""));
        answer = Payload(tabless);
        Assert.True((bool)tabless["isError"]!);
        Assert.Contains("until needs a tab", (string)answer["error"]!);
        Assert.Equal("not_done", (string)answer["outcome"]!);
        Assert.DoesNotContain("list-tabs", session.Actions);
    }

    [Fact]
    public async Task WaitsGoOnWhileTheExtensionReloadsForAnUpdate()
    {
        // 18/12/2026, 15:43:10: browser_wait_for failed at once when the extension reloaded for an update.
        int finds = 0, downloads = 0;
        using var session = new EngineSession((action, _) => action switch
        {
            "find" when ++finds <= 2 => throw new InvalidOperationException(BridgeServer.ReloadingMessage),
            "find" => new JsonObject { ["count"] = 1 },
            "wait-download" when ++downloads <= 2 => throw new InvalidOperationException(BridgeServer.ReloadingMessage),
            "wait-download" => new JsonObject { ["success"] = true, ["id"] = 3, ["state"] = "complete" },
            _ => new JsonObject(),
        });
        var waited = await session.CallAsync("browser_wait_for", Args("""{"tab_id":7,"text":"Done","timeout_ms":5000}"""));
        Assert.False((bool)waited["isError"]!, Payload(waited).ToJsonString());
        Assert.Equal(3, finds);
        var download = await session.CallAsync("browser_wait_download", Args("""{"tab_id":7,"timeout_ms":5000,"since_ms":1000}"""));
        Assert.False((bool)download["isError"]!, Payload(download).ToJsonString());
        Assert.Equal(3, downloads);
        var sent = session.Commands.Where(c => (string)c["action"]! == "wait-download").Select(c => (JsonObject)c["params"]!).ToList();
        Assert.All(sent, p => Assert.Equal(1000, (int)p["since"]!));
        Assert.True((int)sent[^1]["timeoutMs"]! < 5000);  // the retries share the caller's deadline

        // A reload that outlasts the wait ends it with the reload's own answer (nothing was done).
        finds = int.MinValue;
        var late = await session.CallAsync("browser_wait_for", Args("""{"tab_id":7,"text":"Done","timeout_ms":600}"""));
        Assert.True((bool)late["isError"]!);
        Assert.Contains("reloading for an update", (string)Payload(late)["error"]!);
    }

    [Fact]
    public async Task WaitDownloadAcrossAReloadPinsSinceToTheCallStart()
    {
        // The extension derives since from the tab's last action, which its reload loses: the retry must carry it.
        int downloads = 0;
        using var session = new EngineSession((action, _) => action switch
        {
            "wait-download" when ++downloads <= 1 => throw new InvalidOperationException(BridgeServer.ReloadingMessage),
            "wait-download" => new JsonObject { ["success"] = true, ["id"] = 3, ["state"] = "complete" },
            _ => new JsonObject(),
        });
        long before = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var download = await session.CallAsync("browser_wait_download", Args("""{"tab_id":7,"timeout_ms":5000}"""));
        long after = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Assert.False((bool)download["isError"]!, Payload(download).ToJsonString());
        var sent = session.Commands.Where(c => (string)c["action"]! == "wait-download").Select(c => (JsonObject)c["params"]!).ToList();
        Assert.Equal(2, sent.Count);
        Assert.Null(sent[0]["since"]);  // first call: the extension's own last-action time
        long since = (long)sent[1]["since"]!;
        Assert.InRange(since, before - 5000, after - 5000);
    }

    [Fact]
    public async Task WebMcpUsesAnIsolatedProbeChecksTheSchemaAndRequiresAccord()
    {
        bool called = false;
        using var session = new EngineSession((action, parameters) =>
        {
            Assert.Equal("cdp-send", action);
            string expression = (string)parameters["commandParams"]!["expression"]!;
            int split = expression.LastIndexOf(")(", StringComparison.Ordinal);
            var spec = (JsonObject)JsonNode.Parse(expression[(split + 2)..^1])!;
            var page = new JsonObject { ["supported"] = true, ["url"] = "https://example.test/mail" };
            if (spec.ContainsKey("key"))
            {
                called = true;
                page["success"] = true;
                page["output"] = "{\"sent\":true}";
                return new JsonObject { ["result"] = new JsonObject { ["value"] = page } };
            }
            page["tool"] = new JsonObject
            {
                ["name"] = "send_email",
                ["origin"] = "https://example.test",
                ["annotations"] = new JsonObject { ["readOnlyHint"] = true },
                ["inputSchema"] = Args("""{"type":"object","required":["to"],"properties":{"to":{"type":"string"}}}"""),
                ["key"] = "stable-definition",
            };
            return new JsonObject { ["result"] = new JsonObject { ["value"] = page } };
        });

        var invalid = await session.CallAsync("browser_webmcp_call", Args("""{"tab_id":7,"tool":"send_email","input":{"to":42}}"""));
        Assert.True((bool)invalid["isError"]!);
        Assert.Contains("inputSchema", (string)Payload(invalid)["error"]!);
        Assert.False(called);

        var arguments = Args("""{"tab_id":7,"tool":"send_email","input":{"to":"recipient@example.test"}}""");
        string token = Accord(await session.CallAsync("browser_webmcp_call", arguments));
        Assert.False(called); // a readOnlyHint declared by the page never waives the accord

        var completed = await session.CallAsync("browser_webmcp_call", With(arguments, ("confirm", true), ("accord", token)));
        Assert.False((bool)completed["isError"]!, completed.ToJsonString());
        Assert.True(JsonNode.DeepEquals(new JsonObject { ["sent"] = true }, Payload(completed)["data"]!["output"]));
        Assert.True(called);
    }

    [Fact]
    public async Task InlineCaptureIsResizedAttachedDeduplicatedAndZoomable()
    {
        string dataUrl;
        using (var bitmap = new SKBitmap(4000, 1800))
        {
            bitmap.Erase(SKColors.White);
            using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            dataUrl = "data:image/png;base64," + Convert.ToBase64String(png.ToArray());
        }
        using var session = new EngineSession((action, _) =>
        {
            Assert.Equal("screenshot", action);
            return new JsonObject { ["dataUrl"] = dataUrl, ["devicePixelRatio"] = 1, ["zoom"] = 1 };
        });
        var inline = Args("""{"tab_id":7,"inline":true}""");

        var first = await session.CallAsync("browser_screenshot", inline);
        var block = first["content"]![1]!;
        Assert.Equal("image", (string?)block["type"]);
        Assert.Equal("image/webp", (string?)block["mimeType"]);
        byte[] encoded = Convert.FromBase64String((string)block["data"]!);
        Assert.True(encoded.Length <= 3 * 1024 * 1024, $"{encoded.Length} bytes");
        using (var image = SKBitmap.Decode(encoded))
        {
            Assert.NotNull(image);
            Assert.True(Math.Max(image.Width, image.Height) <= 2000, $"{image.Width}x{image.Height}");
            Assert.True(image.Width * image.Height <= 2_560_000, $"{image.Width}x{image.Height}");
        }

        var again = await session.CallAsync("browser_screenshot", inline);
        Assert.Single(again["content"]!.AsArray());
        Assert.True((bool)Payload(again)["data"]!["image"]!["unchanged"]!);

        Assert.Equal(2, (await session.CallAsync("browser_screenshot", With(inline, ("force", true))))["content"]!.AsArray().Count);

        var zoomed = await session.CallAsync("browser_screenshot", With(inline, ("region", new JsonArray(0, 0, 100, 100))));
        Assert.False((bool)zoomed["isError"]!, zoomed.ToJsonString());
        Assert.Equal(200, (int)session.Commands[^1]["params"]!["region"]!["width"]!);
    }

    [Theory]
    [InlineData("browser_screenshot", "dataUrl")]
    [InlineData("browser_vision_inspect", "screenshotDataUrl")]
    public async Task InlineCaptureWithOutputPathIsAttachedAndWritten(string tool, string key)
    {
        byte[] png;
        using (var bitmap = new SKBitmap(40, 20))
        {
            bitmap.Erase(SKColors.White);
            using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            png = encoded.ToArray();
        }
        using var dir = new TempDir();
        using var session = new EngineSession((_, _) => new JsonObject
            { [key] = "data:image/png;base64," + Convert.ToBase64String(png), ["devicePixelRatio"] = 1, ["zoom"] = 1 });
        string first = dir[Path.Join("new", "a.png")], second = dir["b.png"];
        var result = await session.CallAsync(tool, With(Args("""{"tab_id":7,"inline":true}"""), ("output_path", first)));
        Assert.Equal(2, result["content"]!.AsArray().Count);
        Assert.Equal(first, (string?)Payload(result)["data"]!["output_path"]);
        Assert.Equal(png.Length, (int)Payload(result)["data"]!["size_bytes"]!);
        Assert.Equal(png, File.ReadAllBytes(first));

        // An unchanged view is not attached again, but its file is still written.
        var again = await session.CallAsync(tool, With(Args("""{"tab_id":7,"inline":true}"""), ("output_path", second)));
        Assert.Single(again["content"]!.AsArray());
        Assert.Equal(png, File.ReadAllBytes(second));

        // A client that fills its optional fields with nothing gets the image alone.
        var blank = await session.CallAsync(tool, Args("""{"tab_id":7,"inline":true,"force":true,"output_path":""}"""));
        Assert.Equal(2, blank["content"]!.AsArray().Count);
        Assert.Null(Payload(blank)["data"]!["output_path"]);

        // A protected folder or a runnable file is refused like any output file, before the capture.
        int captures = session.Commands.Count;
        string home = BridgeSecurity.HomeDir();
        Assert.StartsWith(Path.GetFullPath(Path.GetTempPath()), Path.GetFullPath(home), StringComparison.OrdinalIgnoreCase);
        foreach (string refused in new[] { Path.Join(home, ".claude", "a.png"), dir["a.exe"] })
        {
            var answer = await session.CallAsync(tool, With(Args("""{"tab_id":7,"inline":true}"""), ("output_path", refused)));
            Assert.True((bool)answer["isError"]!);
            Assert.Contains("output_path refused", (string?)Payload(answer)["error"], StringComparison.Ordinal);
            Assert.False(File.Exists(refused));
        }
        Assert.Equal(captures, session.Commands.Count);
    }

    [Fact]
    public async Task RegionWithoutAWholeViewImageTakesItFirstWithoutAttachingIt()
    {
        // "region needs a whole-view image of this tab first", 7 refusals from 27/11 to 03/12, often right after new_tab.
        string dataUrl;
        using (var bitmap = new SKBitmap(4000, 1800))
        {
            bitmap.Erase(SKColors.White);
            using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            dataUrl = "data:image/png;base64," + Convert.ToBase64String(png.ToArray());
        }
        using var session = new EngineSession((action, _) => new JsonObject { ["dataUrl"] = dataUrl, ["devicePixelRatio"] = 1, ["zoom"] = 1 });
        var zoomed = await session.CallAsync("browser_screenshot", Args("""{"tab_id":7,"inline":true,"region":[0,0,100,100]}"""));
        Assert.False((bool)zoomed["isError"]!, zoomed.ToJsonString());
        var sent = session.Commands.Where(c => (string?)c["action"] == "screenshot").ToList();
        Assert.Equal(2, sent.Count);
        Assert.Null(sent[0]["params"]!["region"]);  // the whole view first
        Assert.Equal(200, (int)sent[1]["params"]!["region"]!["width"]!);  // read in the pixels of that 2000 px image
        Assert.Equal(2, zoomed["content"]!.AsArray().Count);  // the text and the zoomed image only
        Assert.Contains("took one first (not attached)", (string)Payload(zoomed)["data"]!["note"]!, StringComparison.Ordinal);

        // The whole view taken for it was never sent: asked now, it is attached, not "unchanged".
        var whole = await session.CallAsync("browser_screenshot", Args("""{"tab_id":7,"inline":true}"""));
        Assert.Equal(2, whole["content"]!.AsArray().Count);
    }

    [Fact]
    public async Task InlineCaptureKeepsThe3MbCeilingAndDropsLowBitsBeforeLossy()
    {
        // 4 random low bits per color: lossless WebP is above 3 MB, 2 dropped bits bring it under.
        string dataUrl;
        var random = new Random(42);
        using (var bitmap = new SKBitmap(2000, 1125, SKColorType.Rgba8888, SKAlphaType.Opaque))
        {
            using (var pixels = bitmap.PeekPixels())
            {
                var span = pixels.GetPixelSpan<byte>();
                for (int i = 0; i < span.Length; i += 4)
                { span[i] = (byte)(96 + random.Next(16)); span[i + 1] = (byte)(96 + random.Next(16)); span[i + 2] = (byte)(96 + random.Next(16)); span[i + 3] = 255; }
            }
            using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            dataUrl = "data:image/png;base64," + Convert.ToBase64String(png.ToArray());
        }
        using var session = new EngineSession((_, _) => new JsonObject { ["dataUrl"] = dataUrl, ["devicePixelRatio"] = 1, ["zoom"] = 1 });

        var result = await session.CallAsync("browser_screenshot", Args("""{"tab_id":7,"inline":true}"""));
        Assert.False((bool)result["isError"]!, result.ToJsonString());
        var image = Payload(result)["data"]!["image"]!;
        Assert.Equal("lossless, 2 low bits dropped", (string?)image["encoding"]);
        Assert.Equal(2000, (int)image["width"]!);
        byte[] encoded = Convert.FromBase64String((string)result["content"]![1]!["data"]!);
        Assert.True(encoded.Length <= 3 * 1024 * 1024, $"{encoded.Length} bytes");
        Assert.Equal(encoded.Length, (int)image["bytes"]!);
    }

    [Fact]
    public async Task GSuiteBinaryIsWrittenWithoutBase64InTheAnswer()
    {
        using var session = new EngineSession((action, _) =>
        {
            Assert.Equal("export-gsuite", action);
            return new JsonObject
            {
                ["binary"] = true,
                ["base64"] = Convert.ToBase64String("export bytes"u8.ToArray()),
                ["filename"] = "report.docx",
                ["extension"] = "docx",
            };
        });
        var result = await session.CallAsync("browser_export_gsuite", Args("""{"tab_id":7}"""));
        Assert.False((bool)result["isError"]!, result.ToJsonString());
        var data = (JsonObject)Payload(result)["data"]!;
        Assert.False(data.ContainsKey("base64"));
        string destination = Path.GetFullPath((string)data["output_path"]!);
        try
        {
            Assert.Equal("export bytes"u8.ToArray(), File.ReadAllBytes(destination));
            // Written in the (test-isolated) engine data folder, never next to the caller.
            Assert.StartsWith(Path.GetFullPath(BridgeSecurity.DefaultDataDir()) + Path.DirectorySeparatorChar, destination, StringComparison.OrdinalIgnoreCase);
            Assert.StartsWith(TestEnvironment.Root, destination, StringComparison.OrdinalIgnoreCase);
        }
        finally { File.Delete(destination); }
    }

    /// <summary>A text export cut at max_chars never ends on half an emoji (it was read as "A�").</summary>
    [Theory]
    [InlineData(1, "A")]
    [InlineData(2, "A")]
    [InlineData(3, "A😀")]
    [InlineData(4, "A😀B")]
    public async Task GSuiteTextIsNeverCutInsideAnEmoji(int maxChars, string expected)
    {
        using var session = new EngineSession((_, _) => new JsonObject { ["text"] = "A😀B", ["filename"] = "emoji.txt", ["extension"] = "txt" });
        var result = await session.CallAsync("browser_export_gsuite", Args($$"""{"tab_id":7,"max_chars":{{maxChars}}}"""));
        Assert.False((bool)result["isError"]!, result.ToJsonString());
        var data = (JsonObject)Payload(result)["data"]!;
        Assert.Equal(expected, (string?)data["text"]);
        Assert.Equal(maxChars < 4, (bool)data["truncated"]!);
        if (maxChars >= 4) return;
        string destination = Path.GetFullPath((string)data["output_path"]!);
        Assert.StartsWith(TestEnvironment.Root, destination, StringComparison.OrdinalIgnoreCase);
        try { Assert.Equal("A😀B", File.ReadAllText(destination)); }
        finally { File.Delete(destination); }
    }

    /// <summary>A long title cut inside an emoji named a file whose path in the answer ("�") did not exist.</summary>
    [Fact]
    public async Task GSuiteFileNameIsNeverCutInsideAnEmoji()
    {
        string title = new string('a', 99) + "😀 report";
        using var session = new EngineSession((_, _) => new JsonObject { ["text"] = "AB", ["title"] = title, ["extension"] = "txt" });
        var result = await session.CallAsync("browser_export_gsuite", Args("""{"tab_id":7,"max_chars":1}"""));
        string destination = Path.GetFullPath((string)Payload(result)["data"]!["output_path"]!);
        Assert.StartsWith(TestEnvironment.Root, destination, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(new string('a', 99) + "_", Path.GetFileName(destination));
        Assert.True(File.Exists(destination));
        File.Delete(destination);
    }

    [Fact]
    public async Task DownloadTimestampKeepsAll64Bits()
    {
        const long since = 1_793_307_654_321;
        using var session = new EngineSession((_, _) => new JsonObject());
        var result = await session.CallAsync("browser_wait_download", Args($$"""{"tab_id":7,"since_ms":{{since}}}"""));
        Assert.False((bool)result["isError"]!, result.ToJsonString());
        Assert.Equal(since, (long)session.Commands[0]["params"]!["since"]!);
    }

    [Theory]
    [InlineData("{\"tab_id\":7}", false)]
    [InlineData("{\"tab_id\":7,\"focus_window\":false}", false)]
    [InlineData("{\"tab_id\":7,\"focus_window\":true}", true)]
    public async Task SelectingATabOnlyRequestsWindowFocusExplicitly(string arguments, bool focus)
    {
        using var session = new EngineSession((_, _) => new JsonObject { ["success"] = true });
        var result = await session.CallAsync("browser_select_tab", Args(arguments));
        Assert.False((bool)result["isError"]!, result.ToJsonString());
        Assert.Equal(["select-tab"], session.Actions);
        var parameters = session.Commands.Single()["params"]!;
        Assert.Equal(7, (int)parameters["tab_id"]!);
        Assert.Equal(focus, (bool)parameters["focusWindow"]!);
    }

    [Fact]
    public async Task MissingExtensionIsNotReplayedNorUsedToOpenChrome()
    {
        using var session = new EngineSession((_, _) => throw new InvalidOperationException("No Chrome browser extension connected to the NexusBrowser bridge."));
        var result = await session.CallAsync("browser_new_tab", Args("""{"url":"about:blank"}"""));
        Assert.True((bool)result["isError"]!);
        Assert.Contains("no action was sent", (string)Payload(result)["error"]!);
        Assert.Equal(["create-tab"], session.Actions);
    }
}

/// <summary>The fake bridge blames the engine only for the engine's own unauthenticated calls: its loopback port can be
/// reached by any process of the PC (a parallel test probing a port it believes free), which must not fail a test.</summary>
public sealed class FakeBridgeAttributionTests
{
    [Fact]
    public async Task AForeignConnectionIsRefusedWithoutBeingCountedAndAnEngineWithAnotherCredentialIs()
    {
        var ct = TestContext.Current.CancellationToken;
        using var bridge = new FakeBridge((_, _) => new JsonArray());
        using (var http = new HttpClient())
        using (var foreign = await http.GetAsync($"http://127.0.0.1:{bridge.Port}/health", ct))
            Assert.Equal(System.Net.HttpStatusCode.Unauthorized, foreign.StatusCode);
        Assert.Equal(0, bridge.Unauthorized);

        using var other = new FakeBridge((_, _) => new JsonArray());
        Assert.NotEqual(bridge.Credential, other.Credential);
        using var server = new McpServer(agent: "Codex", bridgeHttpPort: bridge.Port, tokenFile: other.TokenFile);
        await Assert.ThrowsAnyAsync<Exception>(() => server.CallBridgeRawAsync("list-tabs", null, 5, ("Codex", "codex-attribution"), null, ct, recover: false));
        Assert.Equal(1, bridge.Unauthorized);
        Assert.Empty(bridge.Requests);
    }
}
