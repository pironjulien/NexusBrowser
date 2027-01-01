using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NexusBrowser.Native;

/// <summary>
/// What an AI app's hooks tell the daemon (POST /hook?agent=...; Claude Code's come with the plugin, .claude-plugin/plugin.json).
/// Claude's conversations share one identity, alive as long as the daemon: nothing else says that one of them has finished. The
/// hook after a tool names the conversation that uses a tab; at the end of its turn, the user's own tabs it took are offered
/// (another AI may take them, its next command keeps them); at the end of its session they also go back to their place, still
/// kept by its next command: the Claude app stops an idle conversation's process and starts it again later. The extension does
/// both and leaves alone a tab the agent opened itself, or one in use. Nothing heard: a tab stays with its agent, as without hooks.
/// </summary>
public sealed partial class McpServer
{
    // (agent, tab) -> the conversation that used it last, and whether a sub-agent of it did.
    private readonly ConcurrentDictionary<(string Agent, int Tab), (string Conversation, bool SubAgent)> _tabConversations = new();

    // (session identity, tab) -> what its next heartbeat says of the tab, kept until the extension has answered.
    private readonly ConcurrentDictionary<(string Identity, int Tab), TabOffer> _tabOffers = new();

    // A class, not a record: an offer made again while the first one travels is another one.
    private sealed class TabOffer(bool ended) { public bool Ended { get; } = ended; }

    private void NoteHook(string agent, JsonObject input)
    {
        if (GetString(input, "session_id") is not { Length: > 0 } conversation) return;
        string? happened = GetString(input, "hook_event_name");
        switch (happened)
        {
            case "PostToolUse" or "PostToolUseFailure":
                string tool = GetString(input, "tool_name") ?? "";
                bool over = happened == "PostToolUse" && (tool.EndsWith("__browser_close_tab", StringComparison.Ordinal) || tool.EndsWith("__browser_release_tab", StringComparison.Ordinal));
                foreach (int tab in TabsOfCall(tool, input))
                {
                    if (over) _tabConversations.TryRemove((agent, tab), out _);
                    else _tabConversations[(agent, tab)] = (conversation, GetString(input, "agent_id") is { Length: > 0 });
                    foreach (string identity in Identities()) _tabOffers.TryRemove((identity, tab), out _);
                }
                break;
            case "Stop" or "StopFailure" or "Interrupt":
                if (GetString(input, "agent_id") is { Length: > 0 }) return;  // a sub-agent's own end, not the conversation's
                // Work still running in the background may drive these tabs: it wakes the conversation, whose next Stop offers them.
                // An interruption, or a turn cut by an error, may not list it: the tabs a sub-agent used last wait for that Stop.
                if (input["background_tasks"] is JsonArray tasks && tasks.OfType<JsonObject>().Any(t => GetString(t, "type") is not ("shell" or "monitor"))) return;
                Offer(false, p => happened == "Stop" || input["background_tasks"] is JsonArray || !p.SubAgent);
                break;
            case "SessionEnd":
                Offer(true, _ => true);
                break;
        }

        void Offer(bool ended, Func<(string Conversation, bool SubAgent), bool> which)
        {
            foreach (int tab in _tabConversations.Where(p => p.Key.Agent == agent && p.Value.Conversation == conversation && which(p.Value)).Select(p => p.Key.Tab))
            {
                if (ended) _tabConversations.TryRemove((agent, tab), out _);
                foreach (string identity in Identities()) _tabOffers[(identity, tab)] = new TabOffer(ended);
            }
        }

        // Each identity of the agent says it: the extension acts only on the tabs of the one that speaks.
        IEnumerable<string> Identities()
        {
            foreach (var session in _sessionAgents.Where(p => p.Value == agent)) yield return SessionIdentity(agent, session.Key).Id;
            if (_statelessSessions.TryGetValue(agent, out string? shared)) yield return SessionIdentity(agent, shared).Id;
        }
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

    /// <summary>The tabs a call names, its batch steps included, and those browser_new_tab opened or took over.</summary>
    internal static HashSet<int> TabsOfCall(string tool, JsonObject input)
    {
        var tabs = new HashSet<int>();
        var args = input["tool_input"] as JsonObject;
        Add(args?["tab_id"]);
        foreach (var step in (args?["steps"] as JsonArray ?? []).OfType<JsonObject>()) Add((step["args"] as JsonObject)?["tab_id"]);
        bool batch = tool.EndsWith("__browser_batch", StringComparison.Ordinal);
        if (!batch && !tool.EndsWith("__browser_new_tab", StringComparison.Ordinal)) return tabs;
        // A failed call (a batch stopped after opening a tab) gives its answer as its error.
        if (Answer(input["tool_response"] ?? input["error"]) is not { } answer) return tabs;
        if (!batch) Add((answer["data"] as JsonObject)?["id"]);
        else
            foreach (var step in (answer["steps"] as JsonArray ?? []).OfType<JsonObject>().Where(s => GetString(s, "tool") == "browser_new_tab"))
                Add(((step["result"] as JsonObject)?["data"] as JsonObject)?["id"]);
        return tabs;

        void Add(JsonNode? id) { if (id is JsonValue value && value.TryGetValue(out int tab)) tabs.Add(tab); }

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
