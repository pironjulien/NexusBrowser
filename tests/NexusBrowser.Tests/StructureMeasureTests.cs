using System.Text.Json.Nodes;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>The silent measurement of a structure-based guard: what it reads, what it writes in the journal, and that it
/// changes no answer.</summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class StructureMeasureTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly EnvScope _env;

    public StructureMeasureTests() => _env = new EnvScope(("NEXUS_JOURNAL_HOME", Path.Join(_dir.Path, "journal")));

    public void Dispose()
    {
        _env.Dispose();
        _dir.Dispose();
    }

    private static JsonObject Json(string json) => (JsonObject)JsonNode.Parse(json)!;

    private async Task<(JsonObject Answer, JsonObject Line)> ClickAsync(string read, string tool = "browser_click", string args = """{"tab_id":7,"selector":"#b"}""", string? candidate = null)
    {
        using var session = new EngineSession((action, _) => action switch
        {
            "cdp-send" => new JsonObject { ["result"] = new JsonObject { ["value"] = Json(read) } },
            "find" => new JsonObject { ["count"] = 1, ["candidates"] = new JsonArray(Json(candidate!)) },
            _ => new JsonObject(),
        });
        var result = await session.CallAsync(tool, Json(args));
        string file = Assert.Single(Directory.GetFiles(Path.Join(_dir.Path, "journal", "browser", "codex"), "*.jsonl"));
        return (Json((string)result["content"]![0]!["text"]!), Json(File.ReadAllLines(file)[^1]));
    }

    private static string Page(string name, string more, string kind = "button", string control = "") =>
        $$"""{"success":true,"clickable":true,"label":"{{name}}","controls":[{"name":"{{name}}","kind":"{{kind}}"{{control}}}],{{more}}}""";

    private const string Shape = """ "shape":{"form":true,"submit":true,"post":true,"search":false,"card":false} """;
    private const string Filled = """ "form":true,"fields":[{"label":"Notes","type":"textarea","value":"Bonjour Zorglub"}], """;

    [Theory]
    [InlineData("Zorglub", Filled + Shape, "structure", "text,post")]
    [InlineData("Envoyer", Filled + Shape, "both", "text,post")]
    [InlineData("Envoyer", """ "form":false, """ + Shape, "words", "")]
    [InlineData("Zorglub", """ "form":false, """ + Shape, "none", "")]
    [InlineData("Zorglub", """ "form":false """, "none", "unread")]
    [InlineData("Annuler", Filled + Shape, "none", "")]
    // Another button of the form, a sign-in, a search, an empty form.
    [InlineData("Emoji", Filled + """ "shape":{"form":true,"submit":false,"post":true} """, "none", "")]
    [InlineData("Go", """ "form":true,"fields":[{"type":"email","value":"a"},{"type":"password","masked":true}], """ + Shape, "none", "")]
    [InlineData("Go", Filled + """ "shape":{"form":true,"submit":true,"search":true} """, "none", "")]
    [InlineData("Go", """ "form":true,"fields":[{"type":"text","value":""}], """ + Shape, "none", "")]
    [InlineData("Go", """ "form":true,"fields":[],"shape":{"form":true,"submit":true,"card":true} """, "structure", "card")]
    [InlineData("Go", """ "form":true,"recipients":["bob@example.com"],"attachments":["a.pdf"],"shape":{"form":false} """, "structure", "recipient,file")]
    public async Task TheJournalSaysWhichJudgementAsks(string name, string more, string guard, string signals)
    {
        var (answer, line) = await ClickAsync(Page(name, more));
        Assert.Equal((guard, signals), ((string?)line["garde"], (string?)line["signaux"]));
        // The words alone still decide.
        Assert.Equal(guard is "words" or "both", (bool?)answer["accord_required"] == true);
        Assert.DoesNotContain("Zorglub", line.ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain("example", line.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALocatorIsMeasuredLikeASelector()
    {
        var (_, line) = await ClickAsync(Page("Zorglub", Filled + Shape), args: """{"tab_id":7,"locator":{"role":"button","name":"Zorglub"}}""",
            candidate: """{"role":"button","tag":"button","name":"Zorglub","id":"b","box":{"x":1,"y":1,"width":9,"height":9}}""");
        Assert.Equal(("structure", "text,post"), ((string?)line["garde"], (string?)line["signaux"]));
    }

    [Fact]
    public async Task ATextTypedByTheCallAndAComposerNearTheButtonCount()
    {
        const string Field = """{"success":true,"field":true,"label":"Ville","controls":[{"name":"Ville","kind":"field"}],"enter":{"name":"Zorglub","kind":"button"},"submits":["Zorglub"],"form":true,"fields":[{"label":"Ville","type":"text","value":""}],""";
        var (_, typed) = await ClickAsync(Field + Shape + "}", "browser_fill", """{"tab_id":7,"selector":"#b","value":"bonjour","keys":["Enter"]}""");
        Assert.Equal(("structure", "post"), ((string?)typed["garde"], (string?)typed["signaux"]));
        const string Near = """ "form":false,"near":{"label":"","type":"textarea","value":"Bonjour","between":[],"tall":false}, """;
        Assert.Equal(("structure", "near"), await Of("Zorglub"));
        Assert.Equal(("both", "near"), await Of("Submit"));
        async Task<(string?, string?)> Of(string name)
        {
            var (_, line) = await ClickAsync(Page(name, Near + """ "shape":{"form":false,"submit":true} """));
            return ((string?)line["garde"], (string?)line["signaux"]);
        }
    }

    [Theory]
    [InlineData("text,post", "", "text,post")]
    [InlineData("unread", "text", "text")]
    [InlineData("unread", "unread", "unread")]
    [InlineData("text", "text,file", "text,file")]
    public void TwoElementsOfOneCallAreMeasuredTogether(string one, string other, string both) => Assert.Equal(both, StructureMeasure.Merge(one, other));

    [Fact]
    public async Task ADialogWithAnAmountAndTwoAnswersIsNoted()
    {
        string Dialog(string text) => $$""","dialog":{"texts":["{{text}}"],"buttons":["Zorglub","Annuler"],"options":[]}""";
        Assert.Equal("amount", (string?)(await ClickAsync(Page("Zorglub", Shape, control: Dialog("Total 49 €")))).Line["signaux"]);
        Assert.Equal("", (string?)(await ClickAsync(Page("Zorglub", Shape, control: Dialog("Changer de langue")))).Line["signaux"]);
        Assert.Equal("", (string?)(await ClickAsync(Page("Annuler", Shape, control: Dialog("Total 49 €")))).Line["signaux"]);
        Assert.Equal("", (string?)(await ClickAsync(Page("Zorglub", Shape, "link", Dialog("Total 49 €")))).Line["signaux"]);
    }

    [Fact]
    public async Task ABatchStepHasItsOwnMeasureAndAnActionWithoutAGestureHasNone()
    {
        const string Batch = """{"tab_id":7,"steps":[{"tool":"browser_click","args":{"selector":"#b"}},{"tool":"browser_wait_load","args":{"timeout_ms":1000}}]}""";
        await ClickAsync(Page("Zorglub", Filled + Shape), "browser_batch", Batch);
        string file = Assert.Single(Directory.GetFiles(Path.Join(_dir.Path, "journal", "browser", "codex"), "*.jsonl"));
        var lines = File.ReadAllLines(file).Select(Json).ToList();
        Assert.Equal("structure", (string?)lines.Single(l => (string?)l["action"] == "click")["garde"]);
        Assert.All(lines.Where(l => (string?)l["action"] != "click"), l => Assert.False(l.ContainsKey("garde")));
    }
}
