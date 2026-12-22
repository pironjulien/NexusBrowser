using System.Text.Json.Nodes;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>The policy file of the guards: a section it lacks is refused by name, and only the gestures stop.</summary>
public sealed class GuardPolicyTests
{
    private static JsonObject Shipped() => (JsonObject)JsonNode.Parse(File.ReadAllText(Repo.File("native", "resources", "garde-fous.json")))!;

    [Theory]
    [InlineData("confirmation", "motifs_ecritures")]
    [InlineData("confirmation", "suppression_definitive")]
    [InlineData("accord", "motifs_locaux")]
    public async Task APolicyWithoutASectionIsRefusedWithoutStoppingTheSession(string parent, string section)
    {
        var old = Shipped();
        old[parent]!.AsObject().Remove(section);
        string text = old.ToJsonString();
        string refusal = Assert.Throws<InvalidDataException>(() => GardeFous.ParsePolicy(text)).Message;
        Assert.Contains($"section {parent}.{section}", refusal, StringComparison.Ordinal);
        GardeFous.PolicyForTest.Value = new(() => GardeFous.ParsePolicy(text));
        using var session = new EngineSession((action, _) => action == "cdp-send"
            ? JsonNode.Parse("""{"result":{"value":{"success":true,"clickable":true,"label":"Next"}}}""") : new JsonObject { ["text"] = "Hello" });
        var click = await session.CallAsync("browser_click", (JsonObject)JsonNode.Parse("""{"tab_id":7,"selector":"#b"}""")!);
        var answer = JsonNode.Parse((string)click["content"]![0]!["text"]!)!;
        Assert.Contains(refusal, (string)answer["error"]!, StringComparison.Ordinal);
        Assert.Equal("not_done", (string?)answer["outcome"]);
        Assert.DoesNotContain("click", session.Actions);
        // The session answers on: a read, whose note says what is missing, and a key that activates nothing.
        var read = JsonNode.Parse((string)(await session.CallAsync("browser_content", (JsonObject)JsonNode.Parse("""{"tab_id":7}""")!))["content"]![0]!["text"]!)!;
        Assert.Equal("success", (string?)read["status"]);
        Assert.Contains("was not checked", (string)read["untrusted_note"]!, StringComparison.Ordinal);
        await session.CallAsync("browser_press_key", (JsonObject)JsonNode.Parse("""{"tab_id":7,"key":"Escape"}""")!);
        Assert.Contains("press-key", session.Actions);
    }

    [Fact]
    public void AnInvalidPatternIsNamedAndTheShippedPolicyIsWhole()
    {
        Assert.Equal(600, GardeFous.ParsePolicy(Shipped().ToJsonString()).AccordTtlSeconds);
        var broken = Shipped();
        broken["confirmation"]!["suppression_definitive"]!["verbe"] = "(";
        Assert.Contains("confirmation.suppression_definitive.verbe", Assert.Throws<InvalidDataException>(() => GardeFous.ParsePolicy(broken.ToJsonString())).Message, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => GardeFous.ParsePolicy("[]"));
    }

    [Theory]
    [InlineData("confirmation.contextes", "{\"titre\":\"paiement\"}")]
    [InlineData("confirmation.contextes", "[\"paiement\"]")]
    [InlineData("confirmation.contextes", "[]")]
    [InlineData("confirmation.contextes", "[{\"titre\":\"a\",\"verbes\":\"b\"}]")]
    [InlineData("confirmation.contextes", "[{\"titre\":\"a\",\"verbes\":\"b\",\"quoi\":\"c\",\"ecritures\":\"d\"}]")]
    [InlineData("confirmation.motifs", "[]")]
    [InlineData("confirmation.motifs", "[\"send\",3]")]
    [InlineData("accord.motifs_locaux", "[]")]
    [InlineData("confirmation.motifs_ecritures.sortants", "[]")]
    [InlineData("confirmation.motifs_ecritures.phrases", "[\"(\"]")]
    [InlineData("confirmation.suppression_definitive.ecritures.refus", "3")]
    [InlineData("injection.motifs", "[]")]
    [InlineData("injection.motifs", "[\"(\"]")]
    [InlineData("accord.duree_s", "\"600\"")]
    public void ASectionOfTheWrongShapeIsRefusedByName(string path, string value)
    {
        var policy = Shipped();
        string[] parts = path.Split('.');
        JsonNode parent = policy;
        foreach (string part in parts[..^1]) parent = parent[part]!;
        parent[parts[^1]] = JsonNode.Parse(value);
        Assert.Contains(path, Assert.Throws<InvalidDataException>(() => GardeFous.ParsePolicy(policy.ToJsonString())).Message, StringComparison.Ordinal);
    }
}
