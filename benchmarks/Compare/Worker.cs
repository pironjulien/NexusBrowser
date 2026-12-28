// The bench run, on the invisible desktop: fixture server, then for each tool its rig and every scenario, rounds
// interleaved so that no tool always runs first; results.json and summary.md at the end.
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NexusBrowserCompare;

internal static class Worker
{
    static string progressFile = "";
    public static void LogTo(string folder) => progressFile = Path.Join(folder, "progress.log");
    public const string ChromiumRevision = "chromium-1234";

    public static void Log(string line)
    {
        string stamped = DateTime.Now.ToString("HH:mm:ss") + " " + line;
        // The host reads this file while the worker writes it: a sharing violation is retried, never fatal to the run.
        lock (typeof(Worker))
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using var stream = new FileStream(progressFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                    using var writer = new StreamWriter(stream);
                    writer.WriteLine(stamped);
                    return;
                }
                catch (IOException) when (attempt < 20) { Thread.Sleep(50); }
            }
    }

    public static RigPaths Paths(Options options)
    {
        string bench = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NexusBench", "compare");
        // Chrome for Testing as Playwright installs it (pinned revision): the same binary for every tool.
        string chrome = options.Chrome is { Length: > 0 } c ? c
            : Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ms-playwright", ChromiumRevision, "chrome-win64", "chrome.exe");
        if (!File.Exists(chrome)) throw new FileNotFoundException("Chrome for Testing missing: npx playwright install chromium (revision " + ChromiumRevision + ")", chrome);
        string repo = FindRepo();
        string engine = options.NexusEngine is { Length: > 0 } e ? e
            : JsonNode.Parse(File.ReadAllText(Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NexusBrowser", "current.json")))!["exe"]!.ToString();
        // The installed release is measured with its own extension; a development engine with this checkout's.
        string extension = options.NexusEngine is { Length: > 0 } ? Path.Join(repo, "extension")
            : Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NexusBrowser", "app", "extension");
        // browser-use (a Python tool, measured only) in a virtual environment outside AppData (a packaged parent app
        // virtualizes AppData for its children, and the workstation sync removes what it finds there): its install
        // commands are in benchmarks/README.md.
        string browserUse = Environment.GetEnvironmentVariable("NEXUS_BENCH_BROWSER_USE") is { Length: > 0 } b ? b
            : Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nexus", "bench-tools", "browser-use-venv", "Scripts", "browser-use.exe");
        return new RigPaths(options.Out, chrome, Path.Join(bench, "node_modules"), engine, extension, browserUse);
    }

    public static string FindRepo()
    {
        string? env = Environment.GetEnvironmentVariable("NEXUS_BROWSER_REPO");
        if (env is { Length: > 0 }) return env;
        // The build output lives outside the repository (Directory.Build.props): the checkout is recorded at build time.
        return typeof(Worker).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "RepoRoot").Value!;
    }

    public static Rig NewRig(string key) => key switch
    {
        "nexus" => new NexusRig(),
        "playwright" => new PlaywrightRig(),
        "devtools" => new DevToolsRig(),
        "agent" => new AgentBrowserRig(),
        "playwriter" => new PlaywriterRig(),
        "browseruse" => new BrowserUseRig(),
        _ => throw new ArgumentException("unknown tool " + key),
    };

    public static async Task<int> RunAsync(Options options)
    {
        Directory.CreateDirectory(options.Out);
        progressFile = Path.Join(options.Out, "progress.log");
        var paths = Paths(options);
        await using var fixture = await Fixture.StartAsync(18931);
        Log($"fixture on {fixture.Origin}; chrome {paths.Chrome}; nexus engine {paths.NexusEngine}; extension {paths.NexusExtension}");
        if (options.ListTools)
        {
            foreach (var key in options.Tools)
            {
                await using var rig = NewRig(key);
                try
                {
                    await rig.StartAsync(paths);
                    File.WriteAllText(Path.Join(options.Out, $"tools-{key}.json"), rig.Mcp.Tools.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                    Log($"{rig.Name} {rig.Version}: {rig.Mcp.Tools.Count} tools");
                }
                catch (Exception error) { Log($"{key}: start failed: {error}"); }
            }
            return 0;
        }
        return await Bench.RunAsync(options, paths, fixture);
    }
}
