using System.Text.Json;
using System.Text.Json.Nodes;

namespace NexusBrowser.Native;

/// <summary>
/// A silent measurement, for a few weeks (2.46.0): what a guard judging the STRUCTURE of the page (the form, what was
/// entered, the dialog) would have asked, beside what the word lists asked. It decides nothing, refuses nothing and
/// only adds two fixed-word fields to the local journal line of the gesture, never page text.
/// </summary>
public static class StructureMeasure
{
    private static readonly HashSet<string> NoDataTypes = new(StringComparer.Ordinal) { "checkbox", "radio", "button", "submit", "reset", "image", "hidden", "search", "range", "color", "select-one",
        "date", "month", "week", "time", "datetime-local" };

    /// <summary>What the structure says is leaving, as fixed words joined by commas; "" when nothing is, "unread" when the
    /// page's structure could not be read (a cross-origin frame).</summary>
    public static string Signals(JsonObject data, IReadOnlyList<JsonObject> pressed, bool enterMaySend, bool typed)
    {
        var signals = new List<string>();
        if (enterMaySend) signals.Add("composer");
        // A filled composer just before the button, whatever the button says (the words adopt it only for the labels they know).
        if (pressed.Count > 0 && data["near"] is JsonObject) signals.Add("near");
        if (pressed.Any(AsksWithAnAmount)) signals.Add("amount");
        if (data["shape"] is not JsonObject shape) return signals.Count > 0 ? string.Join(',', signals) : "unread";
        if (pressed.Count > 0 && Is(data["form"]) && (!Is(shape["form"]) || Is(shape["submit"])) && !Is(shape["search"]))
        {
            var fields = (data["fields"] as JsonArray ?? []).OfType<JsonObject>().ToList();
            if (Is(shape["card"])) signals.Add("card");
            // A password makes it a sign-in, whatever else it carries.
            if (!fields.Any(f => GardeFous.Text(f["type"]) == "password"))
            {
                bool recipients = (data["recipients"] as JsonArray)?.Count > 0;
                var entered = fields.Where(f => !Is(f["masked"]) && f["near"] is null && GardeFous.Text(f["value"]).Trim().Length > 0).Select(f => GardeFous.Text(f["type"])).ToList();
                // What this very call types is not in the page yet.
                if (typed) entered.Add(data["composer"] is JsonObject ? "textarea" : "text");
                if (entered.Any(t => t is "textarea" or "contenteditable")) signals.Add("text");
                if (recipients) signals.Add("recipient");
                if ((data["attachments"] as JsonArray)?.Count > 0) signals.Add("file");
                if (Is(shape["post"]) && (recipients || entered.Any(t => !NoDataTypes.Contains(t)))) signals.Add("post");
            }
        }
        return string.Join(',', signals);
    }

    private static bool AsksWithAnAmount(JsonObject control)
    {
        if (control["dialog"] is not JsonObject dialog) return false;
        var texts = Strings(dialog["texts"]);
        return Strings(dialog["buttons"]).Distinct(StringComparer.Ordinal).Count() > 1 && texts.Any(GardeFous.NamesAmount) && !GardeFous.AsksForConsent(texts);
    }

    /// <summary>The signals of two elements of one call together.</summary>
    public static string Merge(string one, string other)
    {
        var all = $"{one},{other}".Split(',', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToList();
        if (all.Count > 1) all.Remove("unread");
        return string.Join(',', all);
    }

    /// <summary>The journal's garde field: which of the two judgements would ask.</summary>
    public static string Verdict(bool words, string signals) => (words, signals is not ("" or "unread")) switch
    {
        (true, true) => "both",
        (true, false) => "words",
        (false, true) => "structure",
        _ => "none",
    };

    private static bool Is(JsonNode? node) => node is JsonValue v && v.GetValueKind() == JsonValueKind.True;
    private static List<string> Strings(JsonNode? node) => [.. (node as JsonArray ?? []).Select(v => v?.ToString() ?? "")];
}
