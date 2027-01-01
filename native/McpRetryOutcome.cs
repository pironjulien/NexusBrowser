using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace NexusBrowser.Native;

/// <summary>
/// Whether a failed call is safe to resend: an agent reads retry_safe and outcome instead of guessing from the error
/// text (like agent-browser's outcome_unknown).
/// </summary>
public sealed partial class McpServer
{
    // A failure before anything reached the page: resending once fixed is safe (outcome "not_done").
    internal static readonly Regex NotDoneError = new(
        @"nothing was (sent|done)|no (mouse )?(action|command) (was )?sent|element not found|no element (matches|registered|with text|has focus)|ambiguous locator|out of range|frame of mark #\d+ is gone|mark #\d+ is stale|is covered by|no option matches|nothing typed|is not reachable|refused|^(invalid tool arguments|unknown tool)|no chrome browser extension connected|cannot reach the nexusbrowser bridge",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // A failure after the command left: it may have acted, so it is never resent blindly (outcome "unknown").
    internal static readonly Regex UnknownOutcomeError = new(
        @"timed out after|no response after|may have run|outcome unknown|disconnected while processing|cancelled while running|inspected target navigated or closed|detached while handling command",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Chrome's raw answer when it drops the debugger of a tab while a command runs there.
    private const string DetachedError = "Detached while handling command";

    // A key-by-key typing the extension stopped at its time limit: the characters it names were typed, nothing after
    // them (outcome "partial": send only the rest).
    internal static readonly Regex PartialTypingError = new(
        @"^Typing stopped at its time limit \(timeout\) after \d+ of \d+ characters were typed",
        RegexOptions.Compiled);

    /// <summary>
    /// Adds to a failed answer retry_safe and, for a tool that changes the page, outcome: "not_done" (nothing reached
    /// the page), "unknown" (it may have acted: check the page before resending) or "partial" (a batch stopped after
    /// earlier steps ran; "unknown" when the step that stopped it may have acted). A tool its descriptor marks idempotent is always safe to resend. An error matching neither
    /// list is left as it is: no guess.
    /// </summary>
    internal static string WithOutcome(string answer, bool idempotent)
    {
        if (JsonNode.Parse(answer) is not JsonObject failure || GetString(failure, "status") != "error") return answer;
        if (DidYouMean(GetString(failure, "error")) is { } suggestions) failure["did_you_mean"] = suggestions;
        // An answer that states its own outcome (browser_batch whose until could not be read, or stopped at its time
        // limit) knows better than a guess from its error text.
        if (failure["outcome"] is not null) return failure.ToJsonString(CompactJson);
        if (failure["steps"] is JsonArray steps && TryGetInt(failure, "stopped_at") is int stoppedAt)
        {
            var last = steps.Count > 0 ? steps[^1]?["result"] as JsonObject : null;
            string? stepOutcome = last is null ? null : GetString(last, "outcome");
            int pass = TryGetInt(failure, "pass") ?? 1;
            if (stoppedAt > 0 || pass > 1)
            {
                // The step that stopped it may have acted: the batch is unknown too, never "resend from that step".
                failure["outcome"] = stepOutcome == "unknown" ? "unknown" : "partial";
                failure["retry_safe"] = false;
                failure["note"] = $"{RanText(stoppedAt, pass)}: " + (last is not null && GetBool(last, "retry_safe", false)
                    ? $"resend only the steps from {stoppedAt}{(pass > 1 ? " of that pass" : "")} once fixed."
                    : $"step {stoppedAt} {(stepOutcome == "partial" ? "ran in part" : "may have run")}. Read the page, never resend it blindly.");
            }
            else if (stepOutcome is not null)
            {
                failure["outcome"] = stepOutcome;
                failure["retry_safe"] = last!["retry_safe"]?.DeepClone();
            }
            return failure.ToJsonString(CompactJson);
        }
        if (idempotent)
        {
            failure["retry_safe"] = true;
            return failure.ToJsonString(CompactJson);
        }
        string error = GetString(failure, "error") ?? "";
        // Thrown by the browser_eval script itself (extension, scriptErrorMessage): it ran, and its text is the page's.
        if (error.StartsWith("script error", StringComparison.Ordinal))
        {
            failure["outcome"] = "unknown";
            failure["retry_safe"] = false;
        }
        else if (PartialTypingError.IsMatch(error))
        {
            failure["outcome"] = "partial";
            failure["retry_safe"] = false;
        }
        else if (UnknownOutcomeError.IsMatch(error))
        {
            if (error.StartsWith(DetachedError, StringComparison.OrdinalIgnoreCase))
                failure["error"] = $"Chrome cut the control of the tab while the command ran ({DetachedError}): it may have run. Read the page before resending anything.";
            failure["outcome"] = "unknown";
            failure["retry_safe"] = false;
        }
        else if (NotDoneError.IsMatch(error) || GetBool(failure, "accord_required", false) || GetBool(failure, "confirm_required", false))
        {
            failure["outcome"] = "not_done";
            failure["retry_safe"] = true;
        }
        else return failure["did_you_mean"] is null ? answer : failure.ToJsonString(CompactJson);
        return failure.ToJsonString(CompactJson);
    }

    /// <summary>What a batch ran before the step where it stopped (pass: 1 for the first).</summary>
    private static string RanText(int stoppedAt, int pass)
    {
        if (pass <= 1) return $"Steps 0 to {stoppedAt - 1} ran";
        return $"{pass - 1} full pass(es) of the steps ran" + (stoppedAt > 0 ? $", then steps 0 to {stoppedAt - 1} of pass {pass}" : "");
    }

    private const string DidYouMeanMarker = "Did you mean: [";

    /// <summary>
    /// Selectors the extension proposes after a CSS selector found nothing ("Did you mean: [...]" in the error, elements
    /// of the page carrying the same value in id, name, aria-label, label...), as an array the agent resends as is.
    /// </summary>
    internal static JsonArray? DidYouMean(string? error)
    {
        int start = error?.IndexOf(DidYouMeanMarker, StringComparison.Ordinal) ?? -1;
        if (start < 0) return null;
        start += DidYouMeanMarker.Length - 1;
        // The array ends at one of the following "]" (a selector may hold "]" itself): the first that parses.
        for (int end = error!.IndexOf(']', start); end >= 0; end = error.IndexOf(']', end + 1))
        {
            try
            {
                if (JsonNode.Parse(error[start..(end + 1)]) is JsonArray list && list.Count > 0 &&
                    list.All(n => n is JsonValue v && v.GetValueKind() == JsonValueKind.String))
                    return list;
            }
            catch (JsonException) { /* "]" inside a selector: the array goes on */ }
        }
        return null;
    }

    private static bool IsIdempotentTool(string name) =>
        EmbeddedTools.Value.ToolsArray.OfType<JsonObject>().FirstOrDefault(t => GetString(t, "name") == name)
            ?["annotations"]?["idempotentHint"] is JsonValue v && v.GetValueKind() == JsonValueKind.True;
}
