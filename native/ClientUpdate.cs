using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace NexusBrowser.Native;

public static partial class ClientRegistration
{
    // Maintenance never treats a missing entry, a matching executable basename, or a disabled plugin as consent.
    private static bool InstalledEntry(Context c, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] JsonNode? existing, string agent)
    {
        if (existing is not JsonObject current || current["enabled"]?.ToString() == "false" ||
            current["disabled"]?.ToString() == "true" || current["command"] is not JsonValue command) return false;
        string path = command.ToString();
        string relative = Path.GetRelativePath(Path.Join(c.LocalAppData, "NexusBrowser"), Path.GetFullPath(path)).Replace('\\', '/');
        // The stable launcher, or an engine path of an earlier installer (moved to the launcher by this update).
        if (!Regex.IsMatch(relative, @"^((versions/[0-9a-f]{16}|app/engine|native)/)?NexusBrowser\.exe$", RegexOptions.IgnoreCase)) return false;
        var copy = current.DeepClone().AsObject();
        if (copy["type"]?.ToString() == "stdio") copy.Remove("type");
        return JsonNode.DeepEquals(copy, Entry(path, agent));
    }

    private static string UpdateJsonExisting(Context c, string path, string agent)
    {
        if (!File.Exists(path)) return "kept (not installed)";
        var current = (ReadJson(path)["mcpServers"] as JsonObject)?[Name];
        if (!InstalledEntry(c, current, agent)) return "kept (absent, disabled or custom route)";
        var next = Entry(c.Exe, agent);
        if (current["type"]?.ToString() == "stdio") next["type"] = "stdio";
        return SetJsonServer(path, next, c.Backups);
    }

    private static string UpdateExisting(Context c, string client)
    {
        if (client == "Claude Code")
        {
            var settings = ReadJson(Path.Join(c.Home, ".claude", "settings.json"));
            if (settings["enabledPlugins"] is JsonObject plugins && plugins.Any(p => p.Key.Split('@')[0] == Name)) return Plugin;
            return UpdateJsonExisting(c, Path.Join(c.Home, ".claude.json"), "Claude");
        }
        if (client == "Codex")
        {
            string path = Path.Join(c.Home, ".codex", "config.toml");
            if (!File.Exists(path)) return "kept (not installed)";
            string text = File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿').Replace("\r\n", "\n");
            var parsed = ReadCodexToml(text);
            if (CodexPluginConfigured(parsed)) return Plugin;
            var (_, block) = CutTomlTables(text);
            return block != null && CodexInstallerBlock(block, c.LocalAppData) ? Codex(c) ?? "kept" : "kept (absent, disabled or custom route)";
        }
        foreach (string folder in new[] { Path.Join(c.Home, ".gemini", "config"), Path.Join(c.Home, ".gemini", "antigravity") })
        {
            string plugin = Path.Join(folder, "plugins", Name), config = Path.Join(plugin, "mcp_config.json");
            if (!File.Exists(Path.Join(plugin, "plugin.json")) || !File.Exists(config)) continue;
            var settings = ReadJson(Path.Join(folder, "config.json"));
            var choice = settings["plugins"]?[Name];
            if (choice is JsonValue flag && flag.TryGetValue<bool>(out bool enabled) && !enabled ||
                choice is JsonObject item && item["enabled"]?.ToString() == "false") return "kept (disabled plugin)";
            var current = (ReadJson(config)["mcpServers"] as JsonObject)?[Name];
            bool native = InstalledEntry(c, current, "Antigravity");
            string? knownToken = Environment.GetEnvironmentVariable("NEXUS_MCP_TOKEN");
            string? authorization = current?["headers"]?["Authorization"]?.ToString();
            bool ownBearer = authorization == "Bearer ${NEXUS_MCP_TOKEN}" ||
                !string.IsNullOrEmpty(knownToken) && authorization == "Bearer " + knownToken;
            bool daemon = current is JsonObject route && route.Count == 2 &&
                (route["serverUrl"] ?? route["httpUrl"] ?? route["url"])?.ToString() == "http://127.0.0.1:16182/mcp?agent=antigravity" &&
                route["headers"] is JsonObject headers && headers.Count == 1 && ownBearer;
            if (!native && !daemon) return "kept (custom plugin route)";
            // Preserve the transport, choice of app and enablement. Refresh only an already installed own guide.
            if (native) UpdateJsonExisting(c, config, "Antigravity");
            string source = Path.Join(c.SourceRoot, "plugin");
            WriteAtomic(Path.Join(plugin, "plugin.json"), File.ReadAllText(Path.Join(source, "plugin.json")));
            WriteAtomic(Path.Join(plugin, "skills", Name, "SKILL.md"), File.ReadAllText(Path.Join(source, "skills", Name, "SKILL.md")));
            if (daemon) CopyAntigravityHook(source, plugin);
            return "updated existing plugin (transport and enablement preserved)";
        }
        return "kept (not installed)";
    }

    private static IEnumerable<string> DesktopFolders(Context c)
    {
        var roots = new List<string> { Path.Join(c.RoamingAppData, "Claude") };
        string packages = Path.Join(c.LocalAppData, "Packages"), data = Path.Join(c.LocalAppData, "Claude-Data");
        if (Directory.Exists(packages)) roots.AddRange(Directory.EnumerateDirectories(packages, "*Claude_*").Select(p => Path.Join(p, "LocalCache", "Roaming", "Claude")));
        if (Directory.Exists(data)) roots.AddRange(Directory.EnumerateDirectories(data));
        return roots.Where(Directory.Exists).Where(p => !Directory.EnumerateFileSystemEntries(p, ".user-data-left.*").Any());
    }

    private static List<string> UpdateExistingDesktops(Context c) =>
        [.. DesktopFolders(c).Select(p => McpbInstalled(p) ? Mcpb
            : ClaudePluginEnabled(c.Home) ? CodePlugin + (RemoveJsonServer(Path.Join(p, "claude_desktop_config.json"), c.Backups) ? " (the installer's own entry removed)" : "")
            : UpdateJsonExisting(c, Path.Join(p, "claude_desktop_config.json"), "Claude"))];

    /// <summary>
    /// Update-only, for an AI app outside NEXUS_PACK_TARGETS. NexusSystem maintenance lists only the apps it maintains
    /// (never Claude Desktop), so the entry this installer wrote there was never refreshed, and an entry naming a
    /// versions\ folder breaks once that build is removed (Claude-Data, 16/12/2026). Nothing is configured there; only
    /// an exact entry of this installer that names a versioned engine moves to the stable launcher, the one change that
    /// keeps it working. Null when the target is not the stable launcher (nothing to move to).
    /// </summary>
    private static string? MoveToLauncher(Context c, string client)
    {
        if (!TargetsStableLauncher(c)) return null;
        string Move(string path, string agent) => MoveJsonToLauncher(c, path, agent) ?? Skipped;
        switch (client)
        {
            case "Claude Code":
                return ClaudePluginEnabled(c.Home) ? Skipped : Move(Path.Join(c.Home, ".claude.json"), "Claude");
            case "Codex":
            {
                string path = Path.Join(c.Home, ".codex", "config.toml");
                if (!File.Exists(path)) return Skipped;
                string text = File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿').Replace("\r\n", "\n");
                if (CodexPluginConfigured(ReadCodexToml(text))) return Skipped;
                var (_, block) = CutTomlTables(text);
                if (block is null || !CodexInstallerBlock(block, c.LocalAppData) || block.TrimEnd('\n') + "\n" == CodexBlock(c.Exe)) return Skipped;
                return (Codex(c) ?? "kept") + " (moved to the stable launcher)";
            }
            case "Antigravity":
            {
                var moved = new[] { Path.Join(c.Home, ".gemini", "config"), Path.Join(c.Home, ".gemini", "antigravity") }
                    .Select(folder => Move(Path.Join(folder, "plugins", Name, "mcp_config.json"), "Antigravity")).FirstOrDefault(r => r != Skipped);
                return moved ?? Skipped;
            }
            default:
                return null;
        }
    }

    private static List<string> MoveDesktopsToLauncher(Context c)
    {
        if (!TargetsStableLauncher(c)) return [Skipped];
        var moved = DesktopFolders(c).Where(p => !McpbInstalled(p))
            .Select(p => MoveJsonToLauncher(c, Path.Join(p, "claude_desktop_config.json"), "Claude")).OfType<string>().ToList();
        return moved.Count > 0 ? moved : [Skipped];
    }

    private static bool TargetsStableLauncher(Context c) =>
        Path.GetRelativePath(Path.Join(c.LocalAppData, "NexusBrowser"), Path.GetFullPath(c.Exe)).Equals("NexusBrowser.exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>The entry of <paramref name="path"/> moved to the launcher when it is an exact entry of this installer
    /// naming another engine path; null otherwise (nothing written).</summary>
    private static string? MoveJsonToLauncher(Context c, string path, string agent)
    {
        if (!File.Exists(path)) return null;
        var current = (ReadJson(path)["mcpServers"] as JsonObject)?[Name];
        if (!InstalledEntry(c, current, agent) || string.Equals(current["command"]?.ToString(), c.Exe, StringComparison.OrdinalIgnoreCase)) return null;
        return UpdateJsonExisting(c, path, agent) + " (moved to the stable launcher)";
    }
}
