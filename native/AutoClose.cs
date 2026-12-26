using System.Text.Json;
using System.Text.Json.Nodes;

namespace NexusBrowser.Native;

/// <summary>
/// Tabs opened with auto_close: closed by the bridge once their agent has sent them no command for a while, so an agent whose
/// work ends with a reading does not spend a whole model turn on closing its tab. The bridge does it, not the engine: it outlives
/// the conversation and an engine change. It closes the way browser_close_tab does, with the same agent's identity: the
/// extension's ownership check applies, and a user's tab taken over is handed back, never closed.
/// Kept open: a tab the user has in front, one that waits for the user (agreement, verification page), one whose page asks
/// before closing (unsaved input) or shows a dialog. A bridge that restarts forgets the list: its tabs stay, as without the option.
/// </summary>
public sealed partial class BridgeServer
{
    internal const string HoldTabAction = "hold-tab";

    /// <summary>Time without a command before an auto_close tab is closed: an agent that works elsewhere finds it again.</summary>
    internal TimeSpan AutoCloseAfter { get; set; } = TimeSpan.FromMinutes(10);

    private sealed class TemporaryTab((string Agent, string Id) owner)
    {
        public (string Agent, string Id) Owner { get; } = owner;
        public long LastUsed = Environment.TickCount64;
        public int Running;
        public bool Held;
    }

    private readonly Dictionary<int, TemporaryTab> _temporaryTabs = [];  // under _stateLock
    private readonly Queue<int> _autoClosed = [];                         // the last ones closed, to say why a tab is gone
    private bool _autoCloseRunning;

    /// <summary>An agent's command, with what auto_close needs around it: the tab's last use, and the end of its watch.</summary>
    private async Task<JsonNode?> SendTabCommandAsync(string action, string normalized, JsonObject @params, double timeout,
        (string Agent, string Id)? client, List<string>? gone)
    {
        int? tabId = @params["tab_id"] is JsonValue given && given.TryGetValue(out int id) ? id : null;
        if (normalized == NormalizeAction(HoldTabAction))
        {
            lock (_stateLock)
                if (tabId is int held && _temporaryTabs.TryGetValue(held, out var waiting) && waiting.Owner == client) waiting.Held = true;
            return new JsonObject { ["held"] = true };
        }
        bool asked = @params["autoClose"] is JsonValue wanted && wanted.GetValueKind() == JsonValueKind.True;
        @params.Remove("autoClose");
        TemporaryTab? tab = null;
        lock (_stateLock)
        {
            if (tabId is int used && _temporaryTabs.TryGetValue(used, out tab))
            {
                if (tab.Owner == client) { tab.Running++; tab.Held = false; }
                else tab = null;  // another session: the extension refuses it, or it takes the tab over (below)
            }
        }
        try
        {
            var result = await SendCommandToChromeAsync(action, @params, timeout, client, null, gone);
            var data = result as JsonObject;
            if (normalized == "create_tab" && asked && client is { } owner && data?["id"] is JsonValue opened && opened.TryGetValue(out int newTab))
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
                        if (taken.TryGetValue(out int inherited) && _temporaryTabs.TryGetValue(inherited, out var former))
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

    /// <summary>True when the tab is settled (closed, or left to stay); false when it must be tried again later.</summary>
    private async Task<bool> CloseTemporaryTabAsync(int id, TemporaryTab tab)
    {
        try
        {
            var tabs = await SendCommandToChromeAsync("list-tabs", new JsonObject(), 5, tab.Owner, housekeeping: true) as JsonArray;
            var state = tabs?.OfType<JsonObject>().FirstOrDefault(t => t["id"] is JsonValue v && v.TryGetValue(out int listed) && listed == id);
            bool inFront = state?["active"] is JsonValue active && active.GetValueKind() == JsonValueKind.True;
            lock (_stateLock)
            {
                // A command came meanwhile: its time starts again.
                if (tab.Held || tab.Running > 0 || Environment.TickCount64 - tab.LastUsed < AutoCloseAfter.TotalMilliseconds) return true;
                _temporaryTabs.Remove(id);
                if (state is null || inFront) return true;
                _autoClosed.Enqueue(id);
                while (_autoClosed.Count > 64) _autoClosed.Dequeue();
            }
            var answer = await SendCommandToChromeAsync("close-tab", new JsonObject { ["tab_id"] = id }, 10, tab.Owner, housekeeping: true) as JsonObject;
            // The page asks before closing (something typed is not saved): it stays, with its question answered "stay".
            if (answer?["dialogOpened"] is JsonValue asks && asks.GetValueKind() == JsonValueKind.True)
                await SendCommandToChromeAsync("handle-dialog", new JsonObject { ["tab_id"] = id, ["accept"] = false }, 10, tab.Owner, housekeeping: true);
            return true;
        }
        catch (Exception ex) when (IsNoExtension(ex.Message) || IsReloading(ex.Message) || ex is CommandCancelledException)
        {
            lock (_stateLock) _temporaryTabs.TryAdd(id, tab);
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
