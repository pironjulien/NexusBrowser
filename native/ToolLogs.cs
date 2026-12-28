using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace NexusBrowser.Native;

/// <summary>
/// browser_logs(scope="tool"): NexusBrowser's own logs read from disk, without a tab, the bridge or the extension, so
/// an AI finds a failure of the tool by itself. Sources: the shared journal of the calling agent
/// (~\.nexus\journal\browser\&lt;agent&gt;, this month and the last), bridge.log (and bridge.log.1), engine.log and
/// install.log (~\.nexus\nexus-browser). Each file is read from its last <see cref="TailBytes"/> only; entries are
/// merged by time, filtered by level and timestamp, and the last limit ones returned.
/// </summary>
internal static class ToolLogs
{
    internal const int DefaultLimit = 50;
    internal const int MaxLimit = 500;
    internal const int TailBytes = 256 * 1024;
    internal const int EntryChars = 2000;

    private static readonly Dictionary<string, int> Severity = new(StringComparer.Ordinal)
    {
        ["debug"] = 0, ["info"] = 1, ["warning"] = 2, ["error"] = 3,
    };

    private static readonly Regex BridgeLine = new(@"^(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}),(\d{3}) ([A-Z]+) (.*)$", RegexOptions.Compiled);
    private static readonly Regex InstallLine = new(@"^(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}) (.*)$", RegexOptions.Compiled);
    private static readonly Regex EngineLine = new(@"^(\d{4}-\d{2}-\d{2}T\S+) (.*)$", RegexOptions.Compiled);
    private static readonly Regex InstallFailure = new(@"\b(fail\w*|error\w*|exception|cannot|could not|denied|unable|refused|aborted)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private sealed record Entry(long Timestamp, string Source, string Level, string? Text, JsonObject? Line);

    /// <summary>The tool answer: {status, data: [entries], sources: [files read]}, or an error for a wrong filter.</summary>
    internal static string Answer(string agent, JsonObject args, string? dataDir = null, string? journalRoot = null, DateTimeOffset? now = null)
    {
        string? level = args["level"] is JsonValue lv && lv.TryGetValue(out string? l) ? l : null;
        if (level is not null && !Severity.ContainsKey(level))
            return Error($"level: one of error, warning, info, debug (not {level})");
        long? since = args["since_ms"] is JsonValue s && s.TryGetValue(out long ms) ? ms : null;
        int? limit = args["limit"] is JsonValue lm && lm.TryGetValue(out int n) ? n : null;
        if (limit is <= 0)
            return Error($"limit must be at least 1 (not {limit})");

        var sources = new JsonArray();
        var entries = Read(agent, level, since, limit, sources, dataDir, journalRoot, now);
        return new JsonObject
        {
            ["status"] = "success",
            ["data"] = entries,
            ["sources"] = sources,
        }.ToJsonString();
    }

    internal static JsonArray Read(string agent, string? level, long? sinceMs, int? limit, JsonArray? sources = null,
        string? dataDir = null, string? journalRoot = null, DateTimeOffset? now = null)
    {
        dataDir ??= BridgeSecurity.DefaultDataDir();
        journalRoot ??= Journal.Racine();
        var at = now ?? DateTimeOffset.UtcNow;
        int floor = level is null ? 0 : Severity[level];
        var found = new List<Entry>();

        string agentDir = Path.Join(journalRoot, Journal.NomAgent(agent));
        foreach (var month in new[] { at.AddMonths(-1), at })
            found.AddRange(ReadJournal(Path.Join(agentDir, $"{month:yyyy-MM}.jsonl"), sources));
        string bridge = Path.Join(dataDir, "bridge.log");
        found.AddRange(ReadText(bridge + ".1", "bridge", sources, ParseBridge));
        found.AddRange(ReadText(bridge, "bridge", sources, ParseBridge));
        found.AddRange(ReadText(Path.Join(dataDir, "engine.log"), "engine", sources, ParseEngine));
        found.AddRange(ReadText(Path.Join(dataDir, "install.log"), "install", sources, ParseInstall));

        var kept = found
            .Where(e => Severity[e.Level] >= floor && (!sinceMs.HasValue || e.Timestamp >= sinceMs.Value))
            .Select((e, i) => (e, i))
            .OrderBy(x => x.e.Timestamp).ThenBy(x => x.i)
            .Select(x => x.e)
            .ToList();
        int take = Math.Min(limit ?? DefaultLimit, MaxLimit);
        var result = new JsonArray();
        foreach (var e in kept.Skip(Math.Max(0, kept.Count - take)))
        {
            var item = new JsonObject { ["timestamp"] = e.Timestamp, ["source"] = e.Source, ["level"] = e.Level };
            if (e.Line is not null) item["entry"] = e.Line;
            else item["text"] = e.Text!.Length > EntryChars ? McpServer.Head(e.Text, EntryChars) + "…" : e.Text;
            result.Add((JsonNode)item);
        }
        return result;
    }

    private static List<Entry> ReadJournal(string path, JsonArray? sources)
    {
        var lines = Tail(path, "journal", sources);
        var entries = new List<Entry>();
        foreach (var raw in lines)
        {
            JsonObject? line;
            try { line = JsonNode.Parse(raw) as JsonObject; }
            catch (JsonException) { continue; } // a line cut by the tail or being written
            if (line?["ts"] is not JsonValue ts || !ts.TryGetValue(out string? text) ||
                !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var when))
                continue;
            string issue = line["issue"] is JsonValue iv && iv.TryGetValue(out string? i) ? i : "";
            string lvl = issue is "✗" or "arrêt" ? "error" : issue == "~" ? "warning" : "info";
            entries.Add(new Entry(when.ToUnixTimeMilliseconds(), "journal", lvl, null, line));
        }
        return entries;
    }

    private delegate (long Timestamp, string Level, string Text)? LineParser(string line);

    private static List<Entry> ReadText(string path, string source, JsonArray? sources, LineParser parse)
    {
        var entries = new List<Entry>();
        foreach (var line in Tail(path, source, sources))
        {
            if (parse(line) is { } parsed)
                entries.Add(new Entry(parsed.Timestamp, source, parsed.Level, parsed.Text, null));
            else if (entries.Count > 0 && line.Length > 0 && entries[^1].Text!.Length < EntryChars)
                entries[^1] = entries[^1] with { Text = entries[^1].Text + "\n" + line }; // stack trace, continued message
        }
        return entries;
    }

    private static (long, string, string)? ParseBridge(string line)
    {
        var m = BridgeLine.Match(line);
        if (!m.Success || !LocalTime(m.Groups[1].Value, out long ms)) return null;
        string lvl = m.Groups[3].Value switch
        {
            "ERROR" or "CRITICAL" => "error",
            "WARNING" => "warning",
            "DEBUG" => "debug",
            _ => "info",
        };
        return (ms + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), lvl, m.Groups[4].Value);
    }

    private static (long, string, string)? ParseInstall(string line)
    {
        var m = InstallLine.Match(line);
        if (!m.Success || !LocalTime(m.Groups[1].Value, out long ms)) return null;
        string text = m.Groups[2].Value;
        return (ms, InstallFailure.IsMatch(text) ? "error" : "info", text);
    }

    private static (long, string, string)? ParseEngine(string line)
    {
        var m = EngineLine.Match(line);
        if (!m.Success || !DateTimeOffset.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var when)) return null;
        return (when.ToUnixTimeMilliseconds(), "error", m.Groups[2].Value); // engine.log holds only the engine's fatal errors
    }

    private static bool LocalTime(string text, out long ms)
    {
        ms = 0;
        if (!DateTime.TryParseExact(text, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var local))
            return false;
        ms = new DateTimeOffset(local).ToUnixTimeMilliseconds();
        return true;
    }

    /// <summary>The whole lines of the file's last <see cref="TailBytes"/> (the first one dropped when cut); none when absent.</summary>
    private static List<string> Tail(string path, string source, JsonArray? sources)
    {
        var lines = new List<string>();
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long start = Math.Max(0, stream.Length - TailBytes);
            stream.Seek(start, SeekOrigin.Begin);
            var buffer = new byte[stream.Length - start];
            stream.ReadExactly(buffer);
            var all = Encoding.UTF8.GetString(buffer).Split('\n');
            lines.AddRange(all.Skip(start > 0 ? 1 : 0).Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0));
            sources?.Add((JsonNode)new JsonObject { ["source"] = source, ["path"] = path, ["size_bytes"] = stream.Length });
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // Not written yet (no failure, no installation on this PC): nothing to read.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            sources?.Add((JsonNode)new JsonObject { ["source"] = source, ["path"] = path, ["error"] = ex.Message });
        }
        return lines;
    }

    private static string Error(string message) => new JsonObject { ["status"] = "error", ["error"] = message }.ToJsonString();
}
