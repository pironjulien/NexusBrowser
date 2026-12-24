// summary.md from results.json: by tool and mode, by scenario, and every failure with its detail.
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace NexusBrowserCompare;

internal static class Report
{
    public static int Rebuild(string dir) { Write(dir); return 0; }

    static double Median(IEnumerable<double> values) => Percentile(values, 0.5);
    static double Percentile(IEnumerable<double> values, double p)
    {
        var v = values.OrderBy(x => x).ToList();
        if (v.Count == 0) return double.NaN;
        double rank = p * (v.Count - 1);
        int lo = (int)Math.Floor(rank), hi = (int)Math.Ceiling(rank);
        return v[lo] + (v[hi] - v[lo]) * (rank - lo);
    }

    static string F(double x) => double.IsNaN(x) ? "–" : x.ToString("0", CultureInfo.InvariantCulture);

    public static void Write(string dir)
    {
        var doc = JsonNode.Parse(File.ReadAllText(Path.Join(dir, "results.json")))!;
        var trials = (doc["trials"] as JsonArray ?? []).Select(x => x!).ToList();
        var md = new StringBuilder();
        md.AppendLine("# NexusBrowserCompare summary").AppendLine();
        md.AppendLine($"Run {doc["run"]}, {doc["machine"]?["os"]}, {doc["machine"]?["processors"]} processors capped at {doc["machine"]?["cpuCap"]}, Chrome for Testing ({doc["chrome"]}), every browser on an invisible desktop.");
        if (doc["chromeArgs"]?.ToString() is { Length: > 0 } chromeArgs) md.AppendLine($"Chrome flags added for every tool: `{chromeArgs}`.");
        foreach (var (name, version) in doc["versions"]!.AsObject()) md.AppendLine($"- {name}: {version}");
        md.AppendLine();
        var tools = trials.Select(t => t["tool"]!.ToString()).Distinct().ToList();
        var modes = trials.Select(t => t["mode"]!.ToString()).Distinct().ToList();
        md.AppendLine("## By tool").AppendLine();
        md.AppendLine("| Mode | Tool | Real effect | False success | No tool for it | Median time, ms (p25–p75) | Median calls | Median response tokens | User tab hidden |");
        md.AppendLine("|---|---|---|---|---|---|---|---|---|");
        foreach (var mode in modes)
            foreach (var tool in tools)
            {
                var set = trials.Where(t => t["tool"]!.ToString() == tool && t["mode"]!.ToString() == mode).ToList();
                if (set.Count == 0) continue;
                int ok = set.Count(t => t["ok"]!.GetValue<bool>());
                int falseOk = set.Count(t => !t["ok"]!.GetValue<bool>() && t["claimed"]!.GetValue<bool>());
                int na = set.Count(t => t["unsupported"]!.GetValue<bool>());
                var okSet = set.Where(t => t["ok"]!.GetValue<bool>()).ToList();
                var ms = okSet.Select(t => t["ms"]!.GetValue<double>());
                md.AppendLine($"| {mode} | {tool} | {ok}/{set.Count} | {falseOk} | {na} | {F(Median(ms))} ({F(Percentile(ms, .25))}–{F(Percentile(ms, .75))}) | {F(Median(okSet.Select(t => (double)t["calls"]!.GetValue<int>())))} | {F(Median(okSet.Select(t => (double)t["tokens"]!.GetValue<int>())))} | {(mode == "shared" ? UserTab(set) : "–")} |");
            }
        md.AppendLine().AppendLine("Real effect: judged by the page itself (trusted events, values, files, server log), never by the tool's answer. False success: the tool answered without an error but the effect is missing. Median time, calls and tokens are over successful trials. Tokens: o200k_base count of the text of every tool response of the trial (images not counted).").AppendLine();

        md.AppendLine("## By scenario (both modes)").AppendLine();
        md.AppendLine("| Scenario | " + string.Join(" | ", tools) + " |");
        md.AppendLine("|---|" + string.Concat(tools.Select(_ => "---|")));
        foreach (var scenario in trials.Select(t => t["scenario"]!.ToString()).Distinct())
        {
            var cells = tools.Select(tool =>
            {
                var set = trials.Where(t => t["tool"]!.ToString() == tool && t["scenario"]!.ToString() == scenario).ToList();
                if (set.Count == 0) return "";
                if (set.All(t => t["unsupported"]!.GetValue<bool>())) return "no tool";
                int ok = set.Count(t => t["ok"]!.GetValue<bool>());
                var ms = set.Where(t => t["ok"]!.GetValue<bool>()).Select(t => t["ms"]!.GetValue<double>());
                return $"{ok}/{set.Count}" + (ok > 0 ? $" · {F(Median(ms))} ms · {F(Median(set.Where(t => t["ok"]!.GetValue<bool>()).Select(t => (double)t["tokens"]!.GetValue<int>())))} tok" : "");
            });
            md.AppendLine($"| {scenario} | " + string.Join(" | ", cells) + " |");
        }
        md.AppendLine().AppendLine("## Failures").AppendLine();
        foreach (var t in trials.Where(t => !t["ok"]!.GetValue<bool>()))
            md.AppendLine($"- {t["mode"]} r{t["round"]} {t["scenario"]} / {t["tool"]}: {t["detail"]}{(t["error"] is { } e ? " — " + Trim(e.ToString(), 300) : "")}");
        File.WriteAllText(Path.Join(dir, "summary.md"), md.ToString());
    }

    /// <summary>Hidden among the trials where the user's tab was proved visible at the start ("hidden/measured").</summary>
    static string UserTab(List<JsonNode> set)
    {
        var measured = set.Where(t => t["userTabMeasured"]?.GetValue<bool>() != false).ToList();
        return $"{measured.Count(t => t["userTabHidden"]!.GetValue<bool>())}/{measured.Count}";
    }

    static string Trim(string s, int n) => (s.Length <= n ? s : s[..n] + "…").Replace("\n", " ").Replace("|", "/");
}
