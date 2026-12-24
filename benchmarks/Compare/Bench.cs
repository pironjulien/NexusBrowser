// The run: every tool's rig started once, then rounds of every scenario in two modes:
//   own    — the tool alone in its browser (its recommended use);
//   shared — a "user" tab is the visible tab of the same browser before every trial, as when the person keeps working
//            in their browser while the agent works; the page records whether that tab ever stopped being visible.
// The order of the tools rotates with every round and scenario.
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NexusBrowserCompare;

internal sealed record TrialResult(
    string Tool, string Mode, int Round, string Scenario, string Category, bool Ok, bool Claimed, bool Unsupported, string Detail, string? Error,
    double Ms, int Calls, int Tokens, int Images, bool UserTabHidden, bool UserWindowBlurred, bool UserTabClosed, string[] Transcript, string[]? PageEvents = null, bool UserTabMeasured = true);

internal static class Bench
{
    public static async Task<int> RunAsync(Options options, RigPaths paths, Fixture fixture)
    {
        Scenarios.UploadFile = Path.Join(options.Out, "upload-sample.txt");
        var content = new byte[Scenarios.UploadSize];
        new Random(3).NextBytes(content);
        for (int i = 0; i < content.Length; i++) content[i] = (byte)('a' + content[i] % 26);
        "NEXUSBENCH"u8.CopyTo(content);
        File.WriteAllBytes(Scenarios.UploadFile, content);

        var scenarios = Scenarios.All.Where(s => options.Scenarios.Length == 0 || options.Scenarios.Contains(s.Id)).ToList();
        var modes = (Environment.GetEnvironmentVariable("NEXUS_BENCH_MODES") ?? "own,shared").Split(',');
        var results = new List<TrialResult>();
        var versions = new JsonObject();
        int trialNo = 0;
        foreach (var mode in modes)
        {
            var rigs = new Dictionary<string, Rig>();
            var agents = new Dictionary<string, Agent>();
            try
            {
                foreach (var key in options.Tools)
                {
                    var rig = Worker.NewRig(key);
                    rig.Shared = mode == "shared";
                    rigs[key] = rig;
                    await rig.StartAsync(paths);
                    var agent = Agent.For(key, rig);
                    // A browser just started can abort its first navigation (net::ERR_ABORTED, Chrome DevTools MCP on
                    // 18/12/2026, which ended a 6-tool run): the warm-up is not a measure, it is tried again.
                    for (int attempt = 1; ; attempt++)
                    {
                        try { await agent.WarmUpAsync(fixture.Origin + "/p/home?t=warmup"); break; }
                        catch (ToolError error) when (attempt < 3) { Worker.Log($"{mode}: {key} warm-up retried ({error.Message})"); await Task.Delay(2000); }
                    }
                    rig.Cdp ??= await Cdp.ConnectAsync(rig.Profile, TimeSpan.FromSeconds(30));
                    agents[key] = agent;
                    versions[rig.Name] = rig.Version;
                    File.WriteAllText(Path.Join(options.Out, $"tools-{key}.json"), rig.Mcp.Tools.ToJsonString());
                    Worker.Log($"{mode}: {rig.Name} {rig.Version} ready ({rig.Mcp.Tools.Count} tools)");
                }
                var userTabs = new Dictionary<string, string>();
                if (mode == "shared")
                    foreach (var (key, rig) in rigs)
                    {
                        var created = await OpenUserTab(rig, fixture.OtherOrigin + $"/p/user?t=user-{key}");
                        userTabs[key] = created!["targetId"]!.ToString();
                        await Task.Delay(500);
                    }
                for (int round = 1; round <= options.Rounds; round++)
                {
                    for (int s = 0; s < scenarios.Count; s++)
                    {
                        var order = options.Tools.ToList();
                        int shift = (round + s) % order.Count;
                        order = [.. order.Skip(shift), .. order.Take(shift)];
                        foreach (var key in order)
                        {
                            trialNo++;
                            var r = await RunTrial(agents[key], rigs[key], scenarios[s], mode, round, trialNo, fixture, options.Out,
                                mode == "shared" ? userTabs : null, key);
                            results.Add(r);
                            string line = $"{mode} r{round} {scenarios[s].Id,-20} {rigs[key].Name,-20} {(r.Ok ? "OK  " : r.Unsupported ? "N/A " : "FAIL")} {r.Ms,7:0} ms {r.Calls,2} calls {r.Tokens,6} tok{(r.UserTabHidden ? " USER-TAB-HIDDEN" : "")} {(r.Ok ? "" : r.Detail + " " + (r.Error ?? ""))}".Replace('\n', ' ');
                            Worker.Log(line.Length > 400 ? line[..400] : line);
                        }
                    }
                    Save(options.Out, versions, results);
                }
            }
            finally
            {
                // Results first: a rig that fails to close must not lose the trials already run.
                Save(options.Out, versions, results);
                foreach (var rig in rigs.Values) await rig.DisposeAsync();
            }
        }
        Report.Write(options.Out);
        return 0;
    }

    /// <summary>The person's tab, opened again: when Chrome refuses a new tab (its last window closed by the tool,
    /// "Failed to open a new tab", 18/12/2026, which ended a 6-tool run), in a new window.</summary>
    static async Task<JsonNode?> OpenUserTab(Rig rig, string url)
    {
        try { return await rig.Cdp!.SendAsync("Target.createTarget", new JsonObject { ["url"] = url }); }
        catch (InvalidOperationException) { return await rig.Cdp!.SendAsync("Target.createTarget", new JsonObject { ["url"] = url, ["newWindow"] = true }); }
    }

    static async Task<string?> UserTabAlive(Rig rig, string id)
    {
        var pages = await rig.Cdp!.PageTargetsAsync();
        return pages.Any(p => p?["targetId"]?.ToString() == id) ? id : null;
    }

    static async Task<TrialResult> RunTrial(Agent agent, Rig rig, Scenario scenario, string mode, int round, int no, Fixture fixture, string outDir, Dictionary<string, string>? userTabs, string key)
    {
        string? userTab = userTabs?[key];
        string userT = $"user-{key}";
        string t = $"{scenario.Id}-{agent.Key}-{mode}-{round}-{no}";
        string dir = Path.Join(rig.Dir, "trials", t);
        Directory.CreateDirectory(dir);
        // The user's tab in front, proved by the page itself (its last visibility report says visible), before the
        // trial starts; otherwise this trial's disturbance is not measured (a tab already hidden reports nothing more).
        bool measured = userTab is null;
        if (userTab is not null)
        {
            for (int attempt = 0; attempt < 3 && !measured; attempt++)
            {
                await rig.Cdp!.SendAsync("Target.activateTarget", new JsonObject { ["targetId"] = userTab });
                for (int i = 0; i < 10 && !measured; i++)
                {
                    await Task.Delay(100);
                    measured = LastVisibility(fixture, userT, DateTime.UtcNow) == "visible";
                }
            }
            await Task.Delay(150);
        }
        var trial = new Trial { T = t, Fixture = fixture, Agent = agent, Dir = dir, RigDir = rig.Dir, Started = DateTime.UtcNow };
        agent.ResetCounters();
        DateTime start = DateTime.UtcNow;
        var watch = Stopwatch.StartNew();
        bool claimed = true, unsupported = false;
        string? error = null;
        var run = scenario.Run(trial);
        var finished = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(120)));
        if (finished != run) { claimed = false; error = "timeout after 120 s"; }
        else
        {
            try { await run; }
            catch (Unsupported u) { claimed = false; unsupported = true; error = u.Message; }
            catch (Exception e) { claimed = false; error = e.GetType().Name + ": " + e.Message; }
        }
        watch.Stop();
        DateTime end = DateTime.UtcNow;
        await Task.Delay(400); // late events (a duplicate click, an upload still being sent) reach the judge
        Verdict verdict;
        try { verdict = scenario.Judge(trial); }
        catch (Exception e) { verdict = Verdict.Of(false, "judge error: " + e.Message); }
        bool hidden = false, blurred = false, closed = false;
        if (userTab is not null && await UserTabAlive(rig, userTab) is null)
        {
            // The tool closed the person's tab: the worst disturbance; a new one is opened for the next trials.
            closed = true;
            var created = await OpenUserTab(rig, fixture.OtherOrigin + $"/p/user?t={userT}");
            userTabs![key] = created!["targetId"]!.ToString();
        }
        if (userTab is not null)
        {
            var userEvents = fixture.Events(userT).Where(e => DateTime.Parse(e["at"]!.ToString()).ToUniversalTime() is var at && at >= start && at <= end.AddMilliseconds(400)).ToList();
            hidden = userEvents.Any(e => e["k"]?.ToString() == "user-visibility" && e["state"]?.ToString() == "hidden")
                || LastVisibility(fixture, userT, end.AddMilliseconds(400)) != "visible";
            blurred = userEvents.Any(e => e["k"]?.ToString() == "user-blur");
            // The scenario brought a tab of the person's to the front itself: the "user" tab was hidden by the bench.
            if (scenario.PersonInFront) { hidden = blurred = false; measured = false; }
        }
        // Housekeeping, not counted: the tool closes its extra tabs; the bench closes any page left beyond the user's
        // tab and one tab of the tool's own (so a dialog left open cannot leak into the next trial).
        try { await agent.CleanupAsync(); } catch (Exception) { }
        await SweepPages(rig, userTabs?[key]);
        if (userTabs is not null && await UserTabAlive(rig, userTabs[key]) is null)
        {
            Worker.Log($"warning: the user tab of {rig.Name} disappeared during the bench's housekeeping; reopened");
            var created = await OpenUserTab(rig, fixture.OtherOrigin + $"/p/user?t={userT}");
            userTabs[key] = created!["targetId"]!.ToString();
        }
        double ms = agent.Calls.Count > 0 ? (end - start).TotalMilliseconds : 0;
        return new TrialResult(rig.Name, mode, round, scenario.Id, scenario.Category, verdict.Ok && !unsupported, claimed, unsupported, verdict.Detail, error,
            Math.Round(watch.Elapsed.TotalMilliseconds, 1), agent.Calls.Count, agent.Calls.Sum(c => c.Tokens), agent.Calls.Count(c => c.Image),
            hidden || closed, blurred, closed, [.. agent.Transcript],
            // A failed trial keeps what the page reported, so a judge or page problem can be told from a tool's.
            verdict.Ok ? null : [.. trial.Events.Select(e => e.ToJsonString())], measured);
    }

    static string? LastVisibility(Fixture fixture, string userT, DateTime until) =>
        fixture.Events(userT).Where(e => e["k"]?.ToString() == "user-visibility" && DateTime.Parse(e["at"]!.ToString()).ToUniversalTime() <= until)
            .Select(e => e["state"]?.ToString()).LastOrDefault();

    static async Task SweepPages(Rig rig, string? userTab)
    {
        try
        {
            var pages = await rig.Cdp!.PageTargetsAsync();
            // A dialog a trial left open (a "beforeunload" the tool could not answer) is answered by the bench, so the
            // next trial starts clean.
            foreach (var p in pages)
            {
                if (p?["targetId"]?.ToString() is not { } id || id == userTab) continue;
                try
                {
                    var attached = await rig.Cdp.SendAsync("Target.attachToTarget", new JsonObject { ["targetId"] = id, ["flatten"] = true }, timeoutSeconds: 3);
                    string session = attached!["sessionId"]!.ToString();
                    try { await rig.Cdp.SendAsync("Page.handleJavaScriptDialog", new JsonObject { ["accept"] = true }, session, 3); } catch (Exception) { }
                    await rig.Cdp.SendAsync("Target.detachFromTarget", new JsonObject { ["sessionId"] = session }, timeoutSeconds: 3);
                }
                catch (Exception) { }
            }
            var others = pages.Where(p => p?["targetId"]?.ToString() != userTab && !(p?["url"]?.ToString().Contains("/p/user") ?? false)).ToList();
            // The person's tabs (signed in for user-tab-session, at work for user-tab-busy) are never kept: a later trial
            // must not find them.
            var kept = others.FirstOrDefault(p => p?["url"]?.ToString() is { } u && !u.Contains("/p/account") && !u.Contains("-person"));
            foreach (var p in others.Where(p => p != kept))
                try { await rig.Cdp.SendAsync("Target.closeTarget", new JsonObject { ["targetId"] = p!["targetId"]!.ToString() }); } catch (InvalidOperationException) { }
        }
        catch (Exception) { }
    }

    static void Save(string dir, JsonObject versions, List<TrialResult> results)
    {
        var doc = new JsonObject
        {
            ["run"] = DateTime.UtcNow.ToString("O"),
            ["machine"] = new JsonObject { ["os"] = Environment.OSVersion.VersionString, ["processors"] = Environment.ProcessorCount, ["cpuCap"] = "50 %" },
            ["chromeArgs"] = Environment.GetEnvironmentVariable("NEXUS_BENCH_CHROME_ARGS") ?? "",
            ["chrome"] = Worker.ChromiumRevision,
            ["versions"] = versions.DeepClone(),
            ["trials"] = JsonSerializer.SerializeToNode(results, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }),
        };
        File.WriteAllText(Path.Join(dir, "results.json"), doc.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }
}
