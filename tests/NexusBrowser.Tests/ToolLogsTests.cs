using System.Text;
using System.Text.Json.Nodes;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>
/// Logs an AI can read to find a failure by itself: the erreur field keeps the exception type and the start of a
/// cleaned message (never an address, a value or a secret), an agent outside the three still gets its line, a batch
/// has its own line, and browser_logs(scope="tool") reads the tool's logs without a tab.
/// </summary>
public sealed class ErreurFieldTests
{
    [Theory]
    [InlineData("Command 'click' timed out after 20s.", "TimeoutException", "TimeoutException: Command … timed out after 20s.")]
    [InlineData("Navigation failed: net::ERR_NAME_NOT_RESOLVED at https://x.example/p?token=abc", null, "Navigation failed net::ERR_NAME_NOT_RESOLVED")]
    [InlineData("Tab 5 isn't yours: it belongs to another session", null, "Tab 5 isn't yours")]
    [InlineData("Value \"hunter2\" was refused by the field", null, "Value … was refused by the field")]
    [InlineData("Element not found (selector #pay)", null, "Element not found")]
    [InlineData(null, "IOException", "IOException")]
    public void ErreurKeepsTheTypeAndTheStartOfACleanedMessage(string? message, string? type, string expected)
    {
        Assert.Equal(expected, Journal.ErreurPropre(message, type));
    }

    [Fact]
    public void ErreurNeverCarriesAnAddressAPathAValueOrASecret()
    {
        string[] leaks =
        [
            "Request to https://bank.example/account?iban=FR7630006000011234567890189 failed",
            "Cannot read C:\\Users\\alice\\Documents\\taxes.pdf now",
            "Token sk-ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 rejected",
            "Mail bob.smith@example.org bounced",
            "Typed 'my secret phrase' into the field",
            "Unterminated \"text from the page goes on and on",
        ];
        foreach (string leak in leaks)
        {
            string erreur = Journal.ErreurPropre(leak, "InvalidOperationException")!;
            Assert.True(erreur.Length <= Journal.ErreurChars, erreur);
            foreach (string secret in new[] { "bank.example", "iban", "FR763", "alice", "taxes", "sk-ABC", "bob.smith", "secret phrase", "text from the page" })
                Assert.DoesNotContain(secret, erreur, StringComparison.OrdinalIgnoreCase);
            Assert.StartsWith("InvalidOperationException", erreur, StringComparison.Ordinal);
        }
        Assert.True(Journal.ErreurPropre(new string('x', 500))!.Length <= Journal.ErreurChars);
        Assert.Null(Journal.ErreurPropre(null));
        Assert.Null(Journal.ErreurPropre("   "));
    }
}

[Collection(ProcessEnvironmentCollection.Name)]
public sealed class JournalCoverageTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly EnvScope _env;
    private string JournalDir(string agent) => Path.Join(_dir.Path, "journal", "browser", agent);

    public JournalCoverageTests() => _env = new EnvScope(("NEXUS_JOURNAL_HOME", Path.Join(_dir.Path, "journal")));

    public void Dispose()
    {
        _env.Dispose();
        _dir.Dispose();
    }

    private List<JsonObject> Lines(string agent) => Directory.GetFiles(JournalDir(agent), "*.jsonl")
        .SelectMany(File.ReadAllLines).Select(l => (JsonObject)JsonNode.Parse(l)!).ToList();

    private static JsonObject Payload(JsonObject result) => (JsonObject)JsonNode.Parse((string)result["content"]![0]!["text"]!)!;

    [Fact]
    public void AnAgentOutsideTheThreeIsWrittenUnderUnknown()
    {
        Journal.Ecrire("Cursor", new JsonObject { ["action"] = "navigate", ["issue"] = "✓" });
        Journal.Ecrire(null, new JsonObject { ["action"] = "click", ["issue"] = "✗" });
        var lines = Lines(Journal.UnknownAgent);
        Assert.Equal(["navigate", "click"], lines.Select(l => (string?)l["action"]));
        Assert.All(lines, l => Assert.Equal(Journal.UnknownAgent, (string?)l["agent"]));
    }

    [Fact]
    public async Task ABatchHasItsOwnLineSayingTheStepThatStoppedIt()
    {
        using var session = new EngineSession((action, _) => action == "scroll"
            ? throw new InvalidOperationException("Command 'scroll' timed out after 20s.")
            : new JsonObject { ["ok"] = true });

        // A nested batch stops at step 1 before any bridge call: only the batch line can say so.
        var nested = Payload(await session.CallAsync("browser_batch", (JsonObject)JsonNode.Parse(
            """{"tab_id":1,"steps":[{"tool":"browser_wait_load","args":{"timeout_ms":1000}},{"tool":"browser_batch","args":{}}]}""")!));
        Assert.Equal(1, (int)nested["stopped_at"]!);
        // A step failing at the bridge.
        await session.CallAsync("browser_batch", (JsonObject)JsonNode.Parse(
            """{"tab_id":1,"steps":[{"tool":"browser_scroll","args":{"direction":"down"}}]}""")!);
        // A step naming an unknown tool, and a batch without steps.
        await session.CallAsync("browser_batch", (JsonObject)JsonNode.Parse("""{"tab_id":1,"steps":[{"args":{}}]}""")!);
        await session.CallAsync("browser_batch", (JsonObject)JsonNode.Parse("""{"tab_id":1,"steps":[]}""")!);

        var batches = Lines("codex").Where(l => (string?)l["action"] == "batch").ToList();
        Assert.Equal(4, batches.Count);
        Assert.All(batches, b => Assert.Equal("✗", (string?)b["issue"]));
        Assert.Equal("step 1 batch: browser_batch cannot nest", (string?)batches[0]["erreur"]);
        Assert.StartsWith("step 0 scroll: ", (string?)batches[1]["erreur"], StringComparison.Ordinal);
        Assert.Contains("timed out after 20s", (string?)batches[1]["erreur"], StringComparison.Ordinal);
        Assert.DoesNotContain("'scroll'", (string?)batches[1]["erreur"], StringComparison.Ordinal);
        Assert.StartsWith("step 0 ?: Step 0", (string?)batches[2]["erreur"], StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty((string?)batches[3]["erreur"]));
        // The steps that ran keep their own lines, tied to their batch by the same appel.
        var scroll = Lines("codex").Single(l => (string?)l["action"] == "scroll");
        Assert.Equal((string?)batches[1]["appel"], (string?)scroll["appel"]);
    }

    [Fact]
    public async Task ASuccessfulBatchIsJournaledToo()
    {
        using var session = new EngineSession((_, _) => new JsonObject { ["ok"] = true });
        await session.CallAsync("browser_batch", (JsonObject)JsonNode.Parse(
            """{"tab_id":1,"steps":[{"tool":"browser_wait_load","args":{"timeout_ms":1000}}]}""")!);
        var batch = Lines("codex").Single(l => (string?)l["action"] == "batch");
        Assert.Equal("✓", (string?)batch["issue"]);
        Assert.Null(batch["erreur"]);
    }
}

[Collection(ProcessEnvironmentCollection.Name)]
public sealed class ToolLogsTests : IDisposable
{
    private readonly TempDir _dir = new();
    private string DataDir => Path.Join(_dir.Path, "home", ".nexus", "nexus-browser");
    private string JournalRoot => Path.Join(_dir.Path, "journal", "browser");
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    public void Dispose() => _dir.Dispose();

    private static string Local(DateTimeOffset at, string format) => at.ToLocalTime().ToString(format, System.Globalization.CultureInfo.InvariantCulture);

    private void WriteFixtures()
    {
        Assert.StartsWith(Path.GetTempPath(), _dir.Path, StringComparison.OrdinalIgnoreCase);
        Directory.CreateDirectory(DataDir);
        File.WriteAllText(Path.Join(DataDir, "bridge.log"),
            $"{Local(Now.AddMinutes(-50), "yyyy-MM-dd HH:mm:ss")},120 INFO Chrome Extension authenticated: role=service_worker\n" +
            $"{Local(Now.AddMinutes(-40), "yyyy-MM-dd HH:mm:ss")},000 WARNING Command timeout: action=click agent=codex after=20s\n");
        File.WriteAllText(Path.Join(DataDir, "engine.log"),
            $"{Now.AddMinutes(-30).ToLocalTime():o} pid=42 System.Net.Sockets.SocketException: address in use\n   at NexusBrowser.Native.BridgeServer.Start()\n");
        File.WriteAllText(Path.Join(DataDir, "install.log"),
            $"{Local(Now.AddMinutes(-20), "yyyy-MM-dd HH:mm:ss")} Installation started\n" +
            $"{Local(Now.AddMinutes(-10), "yyyy-MM-dd HH:mm:ss")} The update failed; the previous version is restored\n");
        Directory.CreateDirectory(Path.Join(JournalRoot, "codex"));
        Directory.CreateDirectory(Path.Join(JournalRoot, "claude"));
        string Line(DateTimeOffset at, string action, string issue) =>
            new JsonObject { ["v"] = 1, ["ts"] = at.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture), ["action"] = action, ["issue"] = issue }.ToJsonString() + "\n";
        File.WriteAllText(Path.Join(JournalRoot, "codex", "2026-12.jsonl"), Line(Now.AddMinutes(-5), "navigate", "✓") + Line(Now.AddMinutes(-4), "click", "✗") + "{broken\n");
        File.WriteAllText(Path.Join(JournalRoot, "codex", "2026-11.jsonl"), Line(Now.AddDays(-2), "fill", "~"));
        File.WriteAllText(Path.Join(JournalRoot, "claude", "2026-12.jsonl"), Line(Now.AddMinutes(-3), "scroll", "✗"));
    }

    private JsonObject Answer(string args) =>
        (JsonObject)JsonNode.Parse(ToolLogs.Answer("Codex", (JsonObject)JsonNode.Parse(args)!, DataDir, JournalRoot, Now))!;

    [Fact]
    public void AllSourcesAreMergedByTimeWithTheirLevel()
    {
        WriteFixtures();
        var answer = Answer("{}");
        Assert.Equal("success", (string?)answer["status"]);
        var data = answer["data"]!.AsArray().Select(e => (JsonObject)e!).ToList();
        Assert.Equal(["journal", "bridge", "bridge", "engine", "install", "install", "journal", "journal"], data.Select(e => (string?)e["source"]));
        Assert.Equal(["warning", "info", "warning", "error", "info", "error", "info", "error"], data.Select(e => (string?)e["level"]));
        var stamps = data.Select(e => (long)e["timestamp"]!).ToList();
        Assert.Equal(stamps.Order(), stamps);
        Assert.Contains("at NexusBrowser.Native.BridgeServer.Start()", (string?)data[3]["text"]);  // stack kept with its error
        Assert.Equal("click", (string?)data[7]["entry"]!["action"]);
        Assert.DoesNotContain(data, e => (string?)e["entry"]?["action"] == "scroll");  // another agent's journal
        // The files read: two journal months, bridge.log, engine.log and install.log (no bridge.log.1 yet).
        Assert.Equal(["journal", "journal", "bridge", "engine", "install"], answer["sources"]!.AsArray().Select(s => (string?)s!["source"]));
    }

    [Fact]
    public void ErrorsOnlySinceAndLimitBoundTheAnswer()
    {
        WriteFixtures();
        var errors = Answer("""{"level":"error"}""")["data"]!.AsArray();
        Assert.Equal(["engine", "install", "journal"], errors.Select(e => (string?)e!["source"]));
        long since = Now.AddMinutes(-15).ToUnixTimeMilliseconds();
        Assert.Equal(["install", "journal", "journal"], Answer($$"""{"since_ms":{{since}}}""")["data"]!.AsArray().Select(e => (string?)e!["source"]));
        Assert.Equal(2, Answer("""{"limit":2}""")["data"]!.AsArray().Count);
        Assert.Equal("error", (string?)Answer("""{"level":"loud"}""")["status"]);
        Assert.Equal("error", (string?)Answer("""{"limit":0}""")["status"]);
    }

    [Fact]
    public void NothingWrittenYetIsAnEmptyAnswer()
    {
        var answer = Answer("{}");
        Assert.Equal("success", (string?)answer["status"]);
        Assert.Empty(answer["data"]!.AsArray());
        Assert.Empty(answer["sources"]!.AsArray());
    }

    [Fact]
    public async Task BrowserLogsWithScopeToolNeedsNoTabAndNoBridge()
    {
        WriteFixtures();
        using var env = new EnvScope(("USERPROFILE", Path.Join(_dir.Path, "home")), ("NEXUS_JOURNAL_HOME", Path.Join(_dir.Path, "journal")));
        Assert.Equal(DataDir, BridgeSecurity.DefaultDataDir());
        using var session = new EngineSession((_, _) => throw new InvalidOperationException("the bridge must not be called"));
        var result = await session.CallAsync("browser_logs", (JsonObject)JsonNode.Parse("""{"scope":"tool","level":"error"}""")!);
        Assert.False((bool)result["isError"]!, result.ToJsonString());
        var payload = (JsonObject)JsonNode.Parse((string)result["content"]![0]!["text"]!)!;
        Assert.Contains(payload["data"]!.AsArray(), e => (string?)e!["source"] == "install");
        Assert.All(payload["data"]!.AsArray(), e => Assert.Equal("error", (string?)e!["level"]));
        Assert.Empty(session.Commands);
        // Written to a file, like the console.
        string output = Path.Join(_dir.Path, "tool-logs.json");
        var written = (JsonObject)JsonNode.Parse((string)(await session.CallAsync("browser_logs",
            new JsonObject { ["scope"] = "tool", ["output_path"] = output }))["content"]![0]!["text"]!)!;
        Assert.Equal(output, (string?)written["data"]!["output_path"]);
        Assert.Contains("install", File.ReadAllText(output), StringComparison.Ordinal);
        // The page console still needs its tab.
        var noTab = (JsonObject)JsonNode.Parse((string)(await session.CallAsync("browser_logs", new JsonObject()))["content"]![0]!["text"]!)!;
        Assert.Equal("error", (string?)noTab["status"]);
        Assert.Empty(session.Commands);
    }
}
