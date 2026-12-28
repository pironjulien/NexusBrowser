using System.Text.Json;
using System.Text.Json.Nodes;

namespace NexusBrowser.Native;

/// <summary>
/// Tabs opened with auto_close: closed by the bridge once their agent has sent them no command for a while, so an agent whose
/// work ends with a reading does not spend a whole model turn on closing its tab. The bridge does it, not the engine: it outlives
/// the conversation and an engine change. It closes the way browser_close_tab does, with the same agent's identity: the
/// extension's ownership check applies.
/// Only a tab that its agent has just read closes. Anything else keeps it open for good, and its agent closes it: a command that is
/// not a known read (a click, a field filled, a script, the check that asks for an agreement...), a verification page, a click or a key of the user in the page. Kept too: a tab in front, one whose page asks before closing or shows a dialog, one whose
/// state cannot be read. A user's tab taken over is never watched. A bridge that restarts forgets the list: its tabs stay.
/// </summary>
public sealed partial class BridgeServer
{
    /// <summary>Time without a command before an auto_close tab is closed: an agent that works elsewhere finds it again.</summary>
    internal TimeSpan AutoCloseAfter { get; set; } = TimeSpan.FromMinutes(10);

    private sealed class TemporaryTab((string Agent, string Id) owner)
    {
        public (string Agent, string Id) Owner { get; } = owner;
        public long LastUsed = Environment.TickCount64;
        public int Running;
        public bool Held;     // for good: nothing says when what was filled or asked there is over
        public bool Closing;
    }

    // Commands that leave nothing in the page: any other one holds the tab, one added later included.
    private static readonly HashSet<string> TabReads = new(
        BridgeSecurity.ReadOnlyActions.Concat(["navigate", "reload", "scroll", "hover", "wait-saved", "get-cookies", "export-youtube-transcript"]).Select(NormalizeAction),
        StringComparer.Ordinal);

    /// <summary>The engine's own probe of the page's age (snapshot=True) is a read; any other DevTools command may write. The one that
    /// reads a gesture's trigger holds the tab too: an agreement is never asked without it, or without pending-dialog.</summary>
    internal static bool LeavesNothing(string normalized, JsonObject @params) => TabReads.Contains(normalized) ||
        (normalized == "cdp_send" && @params["method"] is JsonValue method && method.TryGetValue(out string? name) && name == "Runtime.evaluate" &&
         @params["commandParams"]?["expression"] is JsonValue code && code.TryGetValue(out string? script) && script == McpServer.PageAgeExpression);

    private readonly Dictionary<int, TemporaryTab> _temporaryTabs = [];  // under _stateLock
    private readonly Queue<int> _autoClosed = [];                         // the last ones closed, to say why a tab is gone
    private bool _autoCloseRunning;

    /// <summary>An agent's command, with what auto_close needs around it: the tab's last use, and the end of its watch.</summary>
    private async Task<JsonNode?> SendTabCommandAsync(string action, string normalized, JsonObject @params, double timeout,
        (string Agent, string Id)? client, List<string>? gone)
    {
        int? tabId = @params["tab_id"] is JsonValue given && given.TryGetValue(out int id) ? id : null;
        // A tab opened in front is for the user to see: never watched.
        bool asked = IsTrue(@params["autoClose"]) && !IsTrue(@params["active"]);
        @params.Remove("autoClose");
        TemporaryTab? tab = null;
        lock (_stateLock)
        {
            if (tabId is int used && _temporaryTabs.TryGetValue(used, out tab))
            {
                if (tab.Closing) throw new InvalidOperationException($"Tab {used} is closing by itself (auto_close). Nothing was done: open the page again with browser_new_tab.");
                if (!LeavesNothing(normalized, @params)) tab.Held = true;
                if (tab.Owner == client) tab.Running++;
                else tab = null;  // another session: the extension refuses it, or it takes the tab over (below)
            }
        }
        try
        {
            var result = await SendCommandToChromeAsync(action, @params, timeout, client, null, gone);
            var data = result as JsonObject;
            // A verification or block page: the user's to pass in this tab.
            if (tab is not null && (data?["handoff"] is JsonObject || IsTrue(data?["handoffRequired"]))) lock (_stateLock) tab.Held = true;
            // A user's tab taken over is handed back by its agent (browser_close_tab), at the end of its work.
            if (normalized == "create_tab" && asked && !IsTrue(data?["adopted"]) && !IsTrue(data?["reused_user_tab"]) && client is { } owner && data?["id"] is JsonValue opened && opened.TryGetValue(out int newTab))
            {
                lock (_stateLock)
                {
                    _temporaryTabs[newTab] = new TemporaryTab(owner);
                    if (!_autoCloseRunning && _cts is { IsCancellationRequested: false } running)
                    {
                        _autoCloseRunning = true;
                        var ct = running.Token;
                        _ = Task.Run(() => WatchTemporaryTabsAsync(ct), CancellationToken.None);
                    }
                }
                data["auto_close"] = true;
            }
            // A new conversation of the same agent took over the tabs of one that ended: the time already spent still counts.
            else if (normalized == "heartbeat" && client is { } heir && data?["reclaimed"] is JsonArray { Count: > 0 } reclaimed)
            {
                lock (_stateLock)
                    foreach (var taken in reclaimed.OfType<JsonValue>())
                        if (taken.TryGetValue(out int inherited) && _temporaryTabs.TryGetValue(inherited, out var former) && !former.Closing)
                            _temporaryTabs[inherited] = new TemporaryTab(heir) { LastUsed = former.LastUsed, Held = former.Held };
            }
            // Closed, handed back or taken by another conversation: no longer this one's to close.
            else if (tabId is int done && normalized is "close_tab" or "release_tab" or "adopt_tab" && data?["dialogOpened"] is null)
                lock (_stateLock) _temporaryTabs.Remove(tabId.Value);
            return result;
        }
        catch (InvalidOperationException ex) when (tabId is int closed && ex.Message.Contains("no longer exists", StringComparison.Ordinal))
        {
            bool byItself;
            lock (_stateLock) { _temporaryTabs.Remove(closed); byItself = _autoClosed.Contains(closed); }
            if (!byItself) throw;
            throw new InvalidOperationException($"Tab {closed} no longer exists: it closed by itself (auto_close) after {AutoCloseAfter.TotalMinutes:0} min without a command. Nothing was done: open the page again with browser_new_tab.", ex);
        }
        finally
        {
            if (tab is not null) lock (_stateLock) { tab.Running--; tab.LastUsed = Environment.TickCount64; }
        }
    }

    /// <summary>Runs while there are such tabs, and sleeps until the next one is due.</summary>
    private async Task WatchTemporaryTabsAsync(CancellationToken ct)
    {
        try
        {
            while (true)
            {
                var due = new List<(int Id, TemporaryTab Tab)>();
                double wait = AutoCloseAfter.TotalMilliseconds;
                lock (_stateLock)
                {
                    if (_temporaryTabs.Count == 0) { _autoCloseRunning = false; return; }
                    foreach (var (id, tab) in _temporaryTabs)
                    {
                        if (tab.Held || tab.Running > 0) continue;
                        double left = AutoCloseAfter.TotalMilliseconds - (Environment.TickCount64 - tab.LastUsed);
                        if (left <= 0) due.Add((id, tab)); else wait = Math.Min(wait, left);
                    }
                }
                foreach (var (id, tab) in due)
                    if (!await CloseTemporaryTabAsync(id, tab)) wait = Math.Min(wait, AutoCloseAfter.TotalMilliseconds / 10);  // no extension at the moment
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(wait, 50)), ct);
            }
        }
        catch (OperationCanceledException) { /* the bridge stops */ }
        catch (Exception caught) when (Boundary.Recoverable(caught))
        {
            // Deliberate boundary: the tabs stay open, as without auto_close
            Log("WARNING", $"auto_close stopped: {caught.GetType().Name}");
            lock (_stateLock) { _temporaryTabs.Clear(); _autoCloseRunning = false; }
        }
    }

    private static bool IsTrue(JsonNode? node) => node is JsonValue value && value.GetValueKind() == JsonValueKind.True;

    /// <summary>True when the tab is settled (closed, or left to stay); false when it must be tried again later.</summary>
    private async Task<bool> CloseTemporaryTabAsync(int id, TemporaryTab tab)
    {
        try
        {
            var tabs = await SendCommandToChromeAsync("list-tabs", new JsonObject(), 5, tab.Owner, housekeeping: true) as JsonArray;
            var state = tabs?.OfType<JsonObject>().FirstOrDefault(t => t["id"] is JsonValue v && v.TryGetValue(out int listed) && listed == id);
            // A verification page no answer has mentioned yet (a plain read does not look for one): the user's to pass.
            bool untouched = state is not null && !IsTrue(state["active"]) &&
                await SendCommandToChromeAsync("check-handoff", new JsonObject { ["tab_id"] = id }, 5, tab.Owner, housekeeping: true) is JsonObject page &&
                page["handoffRequired"] is JsonValue handoff && handoff.GetValueKind() == JsonValueKind.False;
            // Whether the user has clicked or typed in this page: a form they filled there says so nowhere else, and an ordinary page
            // does not ask before closing. A page that does not answer keeps its tab.
            untouched = untouched &&
                await SendCommandToChromeAsync("cdp-send", new JsonObject
                {
                    ["tab_id"] = id, ["method"] = "Runtime.evaluate",
                    ["commandParams"] = new JsonObject { ["expression"] = "navigator.userActivation.hasBeenActive", ["returnByValue"] = true },
                }, 5, tab.Owner, housekeeping: true) is JsonObject read &&
                read["result"]?["value"] is JsonValue touched && touched.GetValueKind() == JsonValueKind.False;
            lock (_stateLock)
            {
                // A command came meanwhile: its time starts again.
                if (tab.Held || tab.Running > 0 || Environment.TickCount64 - tab.LastUsed < AutoCloseAfter.TotalMilliseconds) return true;
                if (!untouched) { _temporaryTabs.Remove(id); return true; }
                tab.Closing = true;  // a command arriving now is refused, never run in a tab about to close
            }
            var answer = await SendCommandToChromeAsync("close-tab", new JsonObject { ["tab_id"] = id }, 10, tab.Owner, housekeeping: true) as JsonObject;
            // The page asks before closing (something typed is not saved): it stays, with its question answered "stay".
            bool asks = IsTrue(answer?["dialogOpened"]);
            if (asks)
                await SendCommandToChromeAsync("handle-dialog", new JsonObject { ["tab_id"] = id, ["accept"] = false }, 10, tab.Owner, housekeeping: true);
            lock (_stateLock)
            {
                _temporaryTabs.Remove(id);
                if (asks) return true;
                _autoClosed.Enqueue(id);
                while (_autoClosed.Count > 64) _autoClosed.Dequeue();
            }
            return true;
        }
        catch (Exception ex) when (IsNoExtension(ex.Message) || IsReloading(ex.Message) || ex is CommandCancelledException or IOException)
        {
            // IOException: the extension disconnected meanwhile. The next try reads the tabs again.
            lock (_stateLock) tab.Closing = false;
            return false;
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException)
        {
            // An open dialog, a tab taken by another session, or no answer: it stays.
            lock (_stateLock) _temporaryTabs.Remove(id);
            return true;
        }
    }
}
