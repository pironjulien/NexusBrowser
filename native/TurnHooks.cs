using System.Text.Json;
using System.Text.Json.Nodes;

namespace NexusBrowser.Native;

/// <summary>
/// Which conversation uses which tab, and when its turn is over. The conversations of one AI app share one identity, alive as
/// long as the daemon: nothing in it tells them apart. The daemon reads the conversation in each call it serves: Codex and
/// Antigravity name it in _meta; Claude Code gives there only the id of the call, which its PreToolUse hook has just sent with the
/// conversation (POST /hook?agent=claude). A tab belongs to the conversation that used it last; while its turn lasts, a command of
/// another one that acts on it is refused. Only reading a tab does not hold it: a window the page opened, or a tab from before the daemon
/// restarted, may be the work of a conversation the daemon does not know. At the end of the turn (Claude: HTTP hooks; Codex: a hook that calls <see cref="TurnEndedTool"/>;
/// Antigravity: a hook that runs --turn-ended), the user's own tabs it took are offered (another AI may take them, its next command
/// keeps them); at the end of a Claude session they also go back to their place, still kept by its next command: the Claude app stops an
/// idle conversation's process and starts it again later. The extension does both and leaves alone a tab the agent opened itself,
/// or one in use. Conversation unknown: nothing is refused, a tab stays with its agent.
/// </summary>
public sealed partial class McpServer
{
    /// <summary>Called by the hooks of the Codex plugin, over the MCP connection already open; no other AI sees or calls it.</summary>
    internal const string TurnEndedTool = "turn_ended";

    // Claude Code calls the tool as soon as its hook is answered: a call not seen after that was refused or cancelled.
    private const double HookedCallSeconds = 600;
    private const int MaxHookedCalls = 1024, MaxTabUses = 512;

    /// <summary>The conversation behind a call, and its sub-agent when one makes it. Antigravity does not name its sub-agents.</summary>
    private sealed record Caller(string Conversation, string? Helper);

    /// <summary>A tab's last user. Free: that turn is over. Identity: null when only a hook named the tab. Acted: it did more than read.</summary>
    private sealed class TabUse(Caller by, string? identity, bool acted)
    {
        public Caller By { get; set; } = by;
        public string? Identity { get; } = identity;
        public bool Acted { get; } = acted;
        public bool Free { get; set; }
        public double Seen { get; set; } = EmergencyStop.NowMonotonic();
    }

    private readonly Lock _turnLock = new();
    private readonly Dictionary<(string Agent, int Tab), TabUse> _tabUses = [];
    // Conversations whose own turn ended and that have called nothing since: a sub-agent may still work.
    private readonly Dictionary<(string Agent, string Conversation), double> _turnsOver = [];
    private readonly Dictionary<string, (Caller By, double At)> _hookedCalls = new(StringComparer.Ordinal);
    private readonly AsyncLocal<Caller?> _caller = new();

    // (session identity, tab) -> what its next heartbeat says of the tab, kept until the extension has answered.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string Identity, int Tab), TabOffer> _tabOffers = new();

    // A class, not a record: an offer made again while the first one travels is another one.
    private sealed class TabOffer(bool ended) { public bool Ended { get; } = ended; }

    // -------------------------------------------------------------------------
    // What the apps say
    // -------------------------------------------------------------------------

    private Caller? CallerOf(string agent, JsonObject? parameters)
    {
        if (parameters?["_meta"] is not JsonObject meta) return null;
        switch (agent)
        {
            case "Claude":
                if (GetString(meta, "claudecode/toolUseId") is not { } call) return null;
                lock (_turnLock)
                    return _hookedCalls.TryGetValue(call, out var hooked) && EmergencyStop.NowMonotonic() - hooked.At < HookedCallSeconds ? hooked.By : null;
            case "Codex":
                if (GetString(meta, "threadId") is not { Length: > 0 } thread) return null;
                string root = GetString(meta, "sessionId") is { Length: > 0 } session ? session : thread;
                return new Caller(root, thread == root ? null : thread);
            case "Antigravity":
                return GetString(meta, "antigravity.google/root_conversation_id") is { Length: > 0 } conversation ? new Caller(conversation, null) : null;
            default:
                return null;
        }
    }

    private void NoteHook(string agent, JsonObject input)
    {
        if (agent == "Antigravity") { NoteAntigravityStop(agent, input); return; }
        if (GetString(input, "session_id") is not { Length: > 0 } conversation) return;
        string? helper = GetString(input, "agent_id") is { Length: > 0 } id ? id : null;
        var caller = new Caller(conversation, helper);
        string? happened = GetString(input, "hook_event_name");
        string tool = GetString(input, "tool_name") ?? "";
        lock (_turnLock)
            switch (happened)
            {
                case "PreToolUse":
                    if (GetString(input, "tool_use_id") is not { Length: > 0 } call) return;
                    double now = EmergencyStop.NowMonotonic();
                    foreach (string old in _hookedCalls.Where(p => now - p.Value.At >= HookedCallSeconds).Select(p => p.Key).ToList()) _hookedCalls.Remove(old);
                    if (_hookedCalls.Count >= MaxHookedCalls) _hookedCalls.Remove(_hookedCalls.MinBy(p => p.Value.At).Key);
                    _hookedCalls[call] = (caller, now);
                    break;
                // A conversation opened before the plugin had PreToolUse: its tabs are only known after the call.
                case "PostToolUse" or "PostToolUseFailure":
                    bool over = happened == "PostToolUse" && (tool.EndsWith("__browser_close_tab", StringComparison.Ordinal) || tool.EndsWith("__browser_release_tab", StringComparison.Ordinal));
                    bool acts = !ReadsOnly(tool.Split("__")[^1]);
                    TurnGoesOn(agent, caller);
                    foreach (int tab in TabsOfCall(tool, input))
                    {
                        if (over) _tabUses.Remove((agent, tab));
                        else UseTab(agent, null, caller, tab, acts, takes: tool.EndsWith("__browser_new_tab", StringComparison.Ordinal));
                        foreach (string identity in Identities(agent)) _tabOffers.TryRemove((identity, tab), out _);
                    }
                    break;
                case "Stop" when helper is null:
                    // Work still running in the background may drive these tabs: it wakes the conversation, whose next Stop offers them.
                    if ((input["background_tasks"] as JsonArray ?? []).OfType<JsonObject>().Any(MayDriveTabs)) return;
                    EndTurn(agent, conversation, _ => true);
                    break;
                // Neither says whether a sub-agent still works: what one used last waits for its own end, or for the next Stop.
                case "StopFailure" or "Interrupt" when helper is null:
                    EndTurn(agent, conversation, use => use.By.Helper is null);
                    break;
                case "SubagentStop" when helper is not null:
                    EndHelper(agent, helper);
                    break;
                case "SessionEnd":
                    foreach (int tab in Tabs(agent, use => use.By.Conversation == conversation)) { _tabUses.Remove((agent, tab)); Offer(agent, tab, ended: true); }
                    _turnsOver.Remove((agent, conversation));
                    break;
            }

        // A tool of another server (a long wait, for instance) never touches a tab.
        static bool MayDriveTabs(JsonObject task) => GetString(task, "type") switch
        {
            "shell" or "monitor" => false,
            "MCP task" => GetString(task, "server") is not { } server || server.Contains(ServerName, StringComparison.Ordinal),
            _ => true,
        };
    }

    /// <summary>Stop of Antigravity: of the conversation itself, not of a sub-agent, and with nothing left in the background.</summary>
    private void NoteAntigravityStop(string agent, JsonObject input)
    {
        if (GetString(input, "conversationId") is not { Length: > 0 } conversation || GetString(input, "rootConversationId") != conversation || !GetBool(input, "fullyIdle", false)) return;
        lock (_turnLock) EndTurn(agent, conversation, _ => true);
    }

    /// <summary>Stop, Interrupt or SubagentStop of Codex. Each sub-agent is a thread of its own, which says its own end.</summary>
    private void NoteCodexTurnEnd(string agent, JsonObject? parameters)
    {
        if (GetString(parameters?["_meta"] as JsonObject ?? [], "threadId") is not { Length: > 0 } thread) return;
        lock (_turnLock)
            if (GetString(parameters?["arguments"] as JsonObject ?? [], "event") == "SubagentStop") EndHelper(agent, thread);
            else EndTurn(agent, thread, use => (use.By.Helper ?? use.By.Conversation) == thread, anyConversation: true);
    }

    // -------------------------------------------------------------------------
    // The table, under _turnLock
    // -------------------------------------------------------------------------

    private List<int> Tabs(string agent, Func<TabUse, bool> which) => [.. _tabUses.Where(p => p.Key.Agent == agent && which(p.Value)).Select(p => p.Key.Tab)];

    private void EndTurn(string agent, string conversation, Func<TabUse, bool> which, bool anyConversation = false)
    {
        double now = EmergencyStop.NowMonotonic();
        foreach (var old in _turnsOver.Where(p => now - p.Value >= _sessionIdleSeconds).Select(p => p.Key).ToList()) _turnsOver.Remove(old);
        _turnsOver[(agent, conversation)] = now;
        foreach (int tab in Tabs(agent, use => (anyConversation || use.By.Conversation == conversation) && which(use))) Offer(agent, tab);
    }

    /// <summary>A sub-agent is done: its tabs are its conversation's again, or offered when that one's own turn is over.</summary>
    private void EndHelper(string agent, string helper)
    {
        foreach (int tab in Tabs(agent, use => use.By.Helper == helper))
        {
            var use = _tabUses[(agent, tab)];
            use.By = use.By with { Helper = null };
            if (_turnsOver.ContainsKey((agent, use.By.Conversation))) Offer(agent, tab);
        }
    }

    private void Offer(string agent, int tab, bool ended = false)
    {
        if (_tabUses.TryGetValue((agent, tab), out var use)) use.Free = true;
        // Each identity of the agent says it: the extension acts only on the tabs of the one that speaks.
        foreach (string identity in Identities(agent)) _tabOffers[(identity, tab)] = new TabOffer(ended);
    }

    private IEnumerable<string> Identities(string agent)
    {
        foreach (var session in _sessionAgents.Where(p => p.Value == agent)) yield return SessionIdentity(agent, session.Key).Id;
        if (_statelessSessions.TryGetValue(agent, out string? shared)) yield return SessionIdentity(agent, shared).Id;
    }

    /// <summary>A new call of this conversation, or of this sub-agent of it: every tab it uses is its own again.</summary>
    private void TurnGoesOn(string agent, Caller caller)
    {
        if (caller.Helper is null) _turnsOver.Remove((agent, caller.Conversation));
        foreach (int tab in Tabs(agent, use => use.By == caller)) { var use = _tabUses[(agent, tab)]; use.Free = false; use.Seen = EmergencyStop.NowMonotonic(); }
    }

    /// <summary>Used by another conversation whose turn is not over. A conversation silent for as long as an idle session is kept no
    /// longer holds anything: a Codex turn cut by an error, or an app that was closed, says nothing.</summary>
    private bool HeldByAnother(string agent, string? identity, Caller caller, int tab) =>
        _tabUses.TryGetValue((agent, tab), out var use) && use.By.Conversation != caller.Conversation && use.Acted && !use.Free &&
        !OfAnotherSession(use, identity) && EmergencyStop.NowMonotonic() - use.Seen < _sessionIdleSeconds;

    /// <summary>A tab of another session of this agent, alive or dead: the extension refuses it itself, until browser_adopt_tab.</summary>
    private static bool OfAnotherSession(TabUse use, string? identity) => use.Identity is not null && identity is not null && use.Identity != identity;

    private void UseTab(string agent, string? identity, Caller caller, int tab, bool acts, bool takes = false)
    {
        if (_tabUses.TryGetValue((agent, tab), out var use) && !takes && (OfAnotherSession(use, identity) || HeldByAnother(agent, identity, caller, tab))) return;
        if (_tabUses.Count >= MaxTabUses && !_tabUses.ContainsKey((agent, tab))) _tabUses.Remove(_tabUses.MinBy(p => p.Value.Seen).Key);
        _tabUses[(agent, tab)] = new TabUse(caller, identity, acts || takes || (use is { Acted: true } && use.By.Conversation == caller.Conversation));
    }

    // -------------------------------------------------------------------------
    // Around each call
    // -------------------------------------------------------------------------

    private void CallStarts(string agent, JsonObject? parameters)
    {
        _caller.Value = CallerOf(agent, parameters);
        if (_caller.Value is { } caller) lock (_turnLock) TurnGoesOn(agent, caller);
    }

    private void CallEnds(string agent, JsonObject args)
    {
        if (_caller.Value is not { } caller) return;
        lock (_turnLock)
        {
            // Interrupted during the call: what it did since (a tab opened, the next step of a batch) took its tabs back.
            if (caller.Helper is null && _turnsOver.ContainsKey((agent, caller.Conversation)))
                foreach (int tab in Tabs(agent, use => use.By == caller)) Offer(agent, tab);
            // Read by another conversation, a tab left at the end of a turn is still to be taken.
            foreach (int tab in NamedTabs(args))
                if (_tabUses.TryGetValue((agent, tab), out var use) && use.Free && use.By.Conversation != caller.Conversation) Offer(agent, tab);
        }
    }

    /// <summary>Notes the tabs a tool (or a step of a batch) is about to use, or says why it must not act on one of them.</summary>
    private string? TabsRefusal(string tool, JsonObject args, (string Agent, string Id) identity, bool acts)
    {
        // browser_adopt_tab: the user asked for that tab, or it is an orphan. browser_batch: each step has its own turn here.
        if (_caller.Value is not { } caller || tool is "browser_adopt_tab" or "browser_batch") return null;
        var tabs = NamedTabs(args);
        lock (_turnLock)
        {
            if (acts)
                foreach (int held in tabs.Where(tab => HeldByAnother(identity.Agent, identity.Id, caller, tab)))
                    return $"Tab {held} is being used by another {identity.Agent} conversation, whose turn is not over. Nothing was done. Open your own tab with browser_new_tab " +
                        $"(or browser_adopt_tab({held}, user_asked=True), only if the user explicitly asked for that very tab).";
            foreach (int tab in tabs.Where(tab => acts || !_tabUses.TryGetValue((identity.Agent, tab), out var use) || use.By.Conversation == caller.Conversation))
                UseTab(identity.Agent, identity.Id, caller, tab, acts);
        }
        return null;
    }

    /// <summary>A tab opened, taken, closed or handed back by a tool that answered.</summary>
    private void NoteTabAnswer(string tool, JsonObject args, (string Agent, string Id) identity, string answer)
    {
        if (tool is not ("browser_new_tab" or "browser_adopt_tab" or "browser_close_tab" or "browser_release_tab") ||
            JsonNode.Parse(answer) is not JsonObject envelope || GetString(envelope, "status") != "success") return;
        var data = envelope["data"] as JsonObject;
        if ((tool == "browser_new_tab" ? TryGetInt(data, "id") : TryGetInt(args, "tab_id")) is not int tab) return;
        // Already of this agent, and nobody asked for it: it stays with the conversation that uses it.
        if (tool == "browser_adopt_tab" && !GetBool(args, "user_asked", false) && !GetBool(data ?? [], "reclaimed", false)) return;
        lock (_turnLock)
        {
            _tabUses.Remove((identity.Agent, tab));
            if (_caller.Value is { } caller && tool is "browser_new_tab" or "browser_adopt_tab") UseTab(identity.Agent, identity.Id, caller, tab, acts: true, takes: true);
        }
    }

    /// <summary>browser_list_tabs: a tab another conversation is using is not "mine", although it has the same identity.</summary>
    private string MarkOtherConversations(string answer, (string Agent, string Id) identity)
    {
        if (_caller.Value is not { } caller || JsonNode.Parse(answer) is not JsonObject envelope || envelope["data"] is not JsonArray tabs) return answer;
        lock (_turnLock)
            foreach (var tab in tabs.OfType<JsonObject>().Where(tab => GetBool(tab, "mine", false) && TryGetInt(tab, "id") is int id && HeldByAnother(identity.Agent, identity.Id, caller, id)))
            {
                tab["mine"] = false;
                tab["state"] = "other";
                tab["other_conversation"] = true;
            }
        return envelope.ToJsonString(CompactJson);
    }

    private KeyValuePair<(string Identity, int Tab), TabOffer>[] OffersOf(string identity) => [.. _tabOffers.Where(p => p.Key.Identity == identity)];

    /// <summary>A heartbeat with what it has to say of this session's tabs, which an extension older than this ignores.</summary>
    private static JsonObject HeartbeatWith(KeyValuePair<(string Identity, int Tab), TabOffer>[] offers)
    {
        var parameters = new JsonObject { ["reclaim"] = false };
        foreach (var list in offers.GroupBy(p => p.Value.Ended))
            parameters[list.Key ? "endedTabs" : "idleTabs"] = new JsonArray([.. list.Select(p => (JsonNode?)JsonValue.Create(p.Key.Tab))]);
        return parameters;
    }

    /// <summary>A command on a tab takes back what was still to be said of it: its agent is at work there again.</summary>
    private void KeepTab(string identity, JsonObject parameters)
    {
        if (!_tabOffers.IsEmpty && (parameters["tab_id"] ?? parameters["tabId"]) is JsonValue id && id.TryGetValue(out int tab)) _tabOffers.TryRemove((identity, tab), out _);
    }

    /// <summary>The tabs the arguments of a call name, its batch steps included.</summary>
    private static HashSet<int> NamedTabs(JsonObject? args)
    {
        var tabs = new HashSet<int>();
        foreach (var named in (args?["steps"] as JsonArray ?? []).OfType<JsonObject>().Select(step => step["args"] as JsonObject).Prepend(args))
        {
            AddTab(tabs, named?["tab_id"]);
            foreach (var id in named?["tab_ids"] as JsonArray ?? []) AddTab(tabs, id);  // browser_group_tabs
        }
        return tabs;
    }

    private static void AddTab(HashSet<int> tabs, JsonNode? id) { if (id is JsonValue value && value.TryGetValue(out int tab)) tabs.Add(tab); }

    /// <summary>The tabs a call names, its batch steps included, and those browser_new_tab opened or took over.</summary>
    internal static HashSet<int> TabsOfCall(string tool, JsonObject input)
    {
        var tabs = NamedTabs(input["tool_input"] as JsonObject);
        bool batch = tool.EndsWith("__browser_batch", StringComparison.Ordinal);
        if (!batch && !tool.EndsWith("__browser_new_tab", StringComparison.Ordinal)) return tabs;
        // A failed call (a batch stopped after opening a tab) gives its answer as its error.
        if (Answer(input["tool_response"] ?? input["error"]) is not { } answer) return tabs;
        if (!batch) AddTab(tabs, (answer["data"] as JsonObject)?["id"]);
        else
            foreach (var step in (answer["steps"] as JsonArray ?? []).OfType<JsonObject>().Where(s => GetString(s, "tool") == "browser_new_tab"))
                AddTab(tabs, ((step["result"] as JsonObject)?["data"] as JsonObject)?["id"]);
        return tabs;

        // The tool's own JSON, as text, in MCP content blocks or already read.
        static JsonObject? Answer(JsonNode? node)
        {
            switch (node)
            {
                case JsonArray blocks: return blocks.OfType<JsonObject>().Select(b => Answer(b["text"])).FirstOrDefault(a => a is not null);
                case JsonObject { } result: return result["content"] is JsonArray content ? Answer(content) : result;
                case JsonValue value when value.TryGetValue(out string? text) && text.IndexOf('{') is >= 0 and int start:
                    try { return JsonNode.Parse(text[start..]) as JsonObject; } catch (JsonException) { return null; }
                default: return null;
            }
        }
    }
}
