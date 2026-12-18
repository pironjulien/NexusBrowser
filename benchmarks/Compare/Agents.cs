// The adapters: one per tool, each playing the agent with that tool's own tools, the way its own descriptions tell an
// agent to work. The scenarios are written once against this small set of verbs (open, click, fill...). Every call
// counts (time, response tokens); the bench's own checks never go through a tool.
using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.ML.Tokenizers;

namespace NexusBrowserCompare;

/// <summary>An element as the task names it: its ARIA role and accessible name.</summary>
internal sealed record El(string Role, string Name, bool Exact = true)
{
    public override string ToString() => $"{Role.Split('|')[0]} \"{Name}\"";
    public string AriaRole => Role.Split('|')[0];
}

internal sealed class ToolError(string message) : Exception(message);
internal sealed class Unsupported(string message) : Exception(message);

internal sealed record CallRecord(string Tool, double Ms, int Tokens, bool Error, bool Image);

internal abstract partial class Agent
{
    static readonly Tokenizer Encoder = TiktokenTokenizer.CreateForEncoding("o200k_base");
    public Rig Rig { get; }
    public List<CallRecord> Calls { get; } = [];
    public List<string> Transcript { get; } = [];
    public string Key { get; }
    protected Agent(string key, Rig rig) { Key = key; Rig = rig; }

    public static Agent For(string key, Rig rig) => key switch
    {
        "nexus" => new NexusAgent(rig),
        "playwright" => new PlaywrightAgent(rig),
        "devtools" => new DevToolsAgent(rig),
        "agent" => new AgentBrowserAgent(rig),
        "playwriter" => new PlaywriterAgent(rig),
        "browseruse" => new BrowserUseAgent(rig),
        _ => throw new ArgumentException(key),
    };

    public void ResetCounters() { Calls.Clear(); Transcript.Clear(); snapshot = null; preferFull = false; triedFull = false; }

    /// <summary>One counted tool call. Throws ToolError when the tool reports an error (the adapter decides what an
    /// agent would do next).</summary>
    protected async Task<ToolResult> Call(string tool, JsonObject args, bool counted = true, double timeout = 90)
    {
        var watch = Stopwatch.StartNew();
        var result = await Rig.Mcp.CallAsync(tool, args, timeout);
        watch.Stop();
        bool error = result.IsError || LooksLikeError(result);
        int tokens = Encoder.CountTokens(result.Text);
        if (counted)
        {
            Calls.Add(new CallRecord(tool, watch.Elapsed.TotalMilliseconds, tokens, error, result.HasImage));
            Transcript.Add($"> {tool} ({watch.Elapsed.TotalMilliseconds:0} ms) {Shorten(args.ToJsonString(), 300)}\n< {(error ? "ERROR " : "")}{Shorten(result.Text, 1500)}"
                + (result.Structured is { } st && result.Text.Length < 400 ? "\n<structured> " + Shorten(st.ToJsonString(), 1500) : ""));
        }
        else Rig.Mcp.Calls--;
        if (error) throw new ToolError(result.Text.Length > 0 ? result.Text : "error without text");
        return result;
    }

    protected virtual bool LooksLikeError(ToolResult result) => false;

    static string Shorten(string text, int max) => text.Length <= max ? text : text[..max] + $"… (+{text.Length - max})";

    // ---- the verbs ---------------------------------------------------------------------------------------------------
    public abstract Task OpenAsync(string url);
    /// <summary>Reloads the current page, as an agent does to check that its change stayed.</summary>
    public abstract Task ReloadAsync();
    /// <summary>Closes the current tab with the tool's own close tool, as an agent does once its task is done.</summary>
    public abstract Task CloseAsync();
    public abstract Task ClickAsync(El target);
    public abstract Task RightClickAsync(El target);
    public abstract Task DoubleClickAsync(El target);
    public abstract Task FillAsync(El target, string value);
    public abstract Task SelectAsync(El target, string option);
    public abstract Task CheckAsync(El target);
    public abstract Task HoverAsync(El target);
    public abstract Task PressAsync(string key);
    public abstract Task UploadAsync(El target, string file);
    public abstract Task DragAsync(El from, El to);
    public abstract Task DialogAsync(bool accept, string? text = null);
    /// <summary>The task says a dialog will open and how to answer it: a tool whose documented flow registers the answer
    /// before the gesture (Playwriter's page.on('dialog')) prepares it here; the others answer after (no-op).</summary>
    public virtual void ExpectDialog(bool accept, string? text) { }
    public abstract Task WaitTextAsync(string text);
    /// <summary>The page's text as the tool reads it for an agent (the answer is searched for the nonce).</summary>
    public abstract Task<string> ReadTextAsync();
    /// <summary>Prepares network capture where the tool needs it before the requests (no-op otherwise).</summary>
    public virtual Task StartNetworkAsync() => Task.CompletedTask;
    /// <summary>The response body of the latest request whose URL contains this part.</summary>
    public abstract Task<string> ResponseBodyAsync(string urlPart);
    public abstract Task<string> ConsoleAsync();
    public abstract Task<string> PdfAsync(string path);
    public abstract Task<string> ScreenshotAsync(El target, string path);
    /// <summary>Works in the newest tab the page opened (popup, target=_blank).</summary>
    public abstract Task SwitchToNewTabAsync();
    /// <summary>Clicks a link that downloads a file and returns what the tool says about the saved file.</summary>
    public abstract Task<string> DownloadAsync(El link, string folder);
    /// <summary>Scrolls a scrollable element (a list, a panel) one step down.</summary>
    public abstract Task ScrollAsync(El container);
    /// <summary>Whether the element is currently in the tool's view of the page (used to scroll until it is).</summary>
    public abstract Task<bool> SeesAsync(El target);
    public abstract Task<string> ValueAsync(El target);

    /// <summary>Uncounted housekeeping between trials: closes the tool's extra tabs.</summary>
    public abstract Task CleanupAsync();

    /// <summary>The first call that brings the tool's browser up (uncounted).</summary>
    public abstract Task WarmUpAsync(string url);

    // ---- snapshot helpers for the reference-based tools ------------------------------------------------------------
    protected string? snapshot;
    protected abstract Task<string> TakeSnapshotAsync();
    protected virtual Task<string?> FullSnapshotAsync() => Task.FromResult<string?>(null);
    protected abstract string? RefIn(string line);
    protected void Invalidate() => snapshot = null;

    /// <summary>The tool's reference of an element: from the latest snapshot, refreshed once if it is not there.</summary>
    protected async Task<string> RefAsync(El target)
    {
        bool fresh = false;
        if (snapshot is null) { snapshot = await SnapshotAsync(); fresh = true; }
        string? found = Find(snapshot, target);
        if (found is null && !fresh)
        {
            snapshot = await SnapshotAsync();
            found = Find(snapshot, target);
        }
        if (found is null && !preferFull && !triedFull && (triedFull = true) && await FullSnapshotAsync() is { } full)
        {
            // A tool whose default snapshot leaves elements out (interactive only, or pruned): the agent asks for the
            // full tree, and keeps asking for it for the rest of the task.
            found = Find(full, target);
            if (found is not null || RefCount(full) > RefCount(snapshot)) { preferFull = true; snapshot = full; }
        }
        return found ?? throw new ToolError($"{target} not found in the snapshot");
    }

    protected async Task<bool> InSnapshotAsync(El target)
    {
        snapshot = await SnapshotAsync();
        if (Find(snapshot, target) is not null) return true;
        if (preferFull || triedFull) return false;
        triedFull = true; // asked once per task
        if (await FullSnapshotAsync() is not { } full) return false;
        // The full tree shows more than the default one: the agent keeps asking for it for the rest of the task.
        if (RefCount(full) > RefCount(snapshot)) { preferFull = true; snapshot = full; }
        return Find(full, target) is not null;
    }

    /// <summary>The snapshot the agent asks for: the full tree once it learned the default one leaves elements out.</summary>
    protected async Task<string> SnapshotAsync() => preferFull && await FullSnapshotAsync() is { } full ? full : await TakeSnapshotAsync();
    protected bool preferFull, triedFull;
    int RefCount(string? text) => text is null ? 0 : text.Split('\n').Count(l => RefIn(l) is not null);

    string? Find(string text, El target)
    {
        // A role may list the names different trees give the same control ("textbox|Date"): any of them.
        string role = "(?:" + string.Join('|', target.Role.Split('|').Select(Regex.Escape)) + ")";
        string name = Regex.Escape(target.Name);
        // Accessible names keep a label's trailing space in some trees ("Comment "): compared trimmed.
        var exact = new Regex($@"\b{role}\s+""\s*{name}\s*""", RegexOptions.IgnoreCase);
        var loose = new Regex($@"\b{role}\s+""[^""]*{name}[^""]*""", RegexOptions.IgnoreCase);
        foreach (var pattern in target.Exact ? new[] { exact } : new[] { exact, loose })
            foreach (var line in text.Split('\n'))
                if (pattern.IsMatch(line) && RefIn(line) is { } r) return r;
        return null;
    }
}
