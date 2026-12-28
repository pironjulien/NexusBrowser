// How each tool is started: its MCP server, pinned, with its own fresh browser profile, the same Chrome for Testing
// binary and the same browser flags for all. Everything runs on the bench's invisible desktop (see Native.cs).
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace NexusBrowserCompare;

internal sealed record RigPaths(string Root, string Chrome, string NodeModules, string NexusEngine, string NexusExtension, string BrowserUse = "");

internal abstract class Rig : IAsyncDisposable
{
    public abstract string Name { get; }
    public string Dir { get; private set; } = "";
    public string Profile => Path.Join(Dir, "profile");
    public string Downloads => Path.Join(Dir, "downloads");
    public string Output => Path.Join(Dir, "out");
    public McpClient Mcp { get; protected set; } = null!;
    public Cdp? Cdp { get; set; }
    protected RigPaths Paths { get; private set; } = null!;
    public string Version { get; protected set; } = "";
    /// <summary>Shared mode: the tool's own option for sharing a browser with a person is turned on where it exists.</summary>
    public bool Shared { get; set; }

    /// <summary>Browser flags common to every tool: no first-run pages, no occlusion-based throttling of a window that
    /// sits on an invisible desktop, a fixed window size, and a DevTools port the bench uses for the user's tab.</summary>
    public static readonly string[] CommonChromeArgs =
    [
        "--no-first-run", "--no-default-browser-check", "--disable-features=CalculateNativeWinOcclusion",
        "--window-size=1280,900", "--remote-debugging-port=0", "--disable-search-engine-choice-screen",
        // More flags for one machine: a CI runner is an administrator, and Chrome started elevated restarts itself without
        // the rights, on the visible desktop (--do-not-de-elevate).
        .. (Environment.GetEnvironmentVariable("NEXUS_BENCH_CHROME_ARGS") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries),
    ];

    public async Task StartAsync(RigPaths paths)
    {
        Paths = paths;
        Dir = Path.Join(paths.Root, (Shared ? "shared-" : "own-") + Name.Replace(' ', '-').ToLowerInvariant());
        Directory.CreateDirectory(Profile);
        Directory.CreateDirectory(Downloads);
        Directory.CreateDirectory(Output);
        // Downloads of this profile go to its own folder, never the person's Downloads, without a prompt.
        Directory.CreateDirectory(Path.Join(Profile, "Default"));
        File.WriteAllText(Path.Join(Profile, "Default", "Preferences"), new JsonObject
        {
            ["download"] = new JsonObject { ["default_directory"] = Downloads, ["prompt_for_download"] = false, ["directory_upgrade"] = true },
            ["savefile"] = new JsonObject { ["default_directory"] = Downloads },
        }.ToJsonString());
        await LaunchAsync();
    }

    protected abstract Task LaunchAsync();

    protected string Node => "node";

    public virtual async ValueTask DisposeAsync()
    {
        if (Cdp is not null) await Cdp.DisposeAsync();
        if (Mcp is not null) await Mcp.DisposeAsync();
    }
}

internal sealed class NexusRig : Rig
{
    public override string Name => "NexusBrowser";
    Process? bridge, chrome;
    public const int WsPort = 19224, HttpPort = 19225;
    string TokenFile => Path.Join(Dir, "bridge-token");

    Dictionary<string, string> Environment => new()
    {
        ["NEXUS_JOURNAL_HOME"] = Path.Join(Dir, "journal"),
        ["NEXUS_SHARED_HOME"] = Path.Join(Dir, "shared"),
        ["NEXUS_STATUS_DIR"] = Path.Join(Dir, "status"),
        ["NEXUS_BROWSER_HTTP_PORT"] = HttpPort.ToString(),
        ["NEXUS_BROWSER_TOKEN_FILE"] = TokenFile,
    };

    protected override async Task LaunchAsync()
    {
        // 1. A copy of the extension that talks to this bench's own bridge port instead of the person's bridge (9224).
        string extension = Path.Join(Dir, "extension");
        CopyDirectory(Paths.NexusExtension, extension);
        foreach (var file in Directory.GetFiles(extension, "*.js"))
        {
            string text = File.ReadAllText(file);
            string patched = text.Replace("ws://127.0.0.1:9224", $"ws://127.0.0.1:{WsPort}")
                // Pairing instead of the native host: the person's native host answers for the person's bridge token,
                // never for this bench's (the path the Microsoft Store build of Chrome takes).
                .Replace("let nativeHostMissing = !chrome.runtime?.sendNativeMessage;", "let nativeHostMissing = true;");
            if (patched != text) File.WriteAllText(file, patched);
        }
        // 2. The engine's bridge on those ports with a token of its own (never the person's).
        var start = new ProcessStartInfo(Paths.NexusEngine) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "--bridge", "--port", WsPort.ToString(), "--token-file", TokenFile, "--log-file", Path.Join(Dir, "bridge.log") }) start.ArgumentList.Add(a);
        foreach (var (k, v) in Environment) start.Environment[k] = v;
        bridge = Process.Start(start)!;
        bridge.OutputDataReceived += (_, _) => { };
        bridge.ErrorDataReceived += (_, _) => { };
        bridge.BeginOutputReadLine();
        bridge.BeginErrorReadLine();
        using var http = new HttpClient();
        string token = "";
        for (int i = 0; i < 100 && token.Length == 0; i++)
        {
            await Task.Delay(100);
            // Still being written by the bridge: read at the next turn.
            try { if (File.Exists(TokenFile)) token = File.ReadAllText(TokenFile).Trim(); } catch (IOException) { }
        }
        http.DefaultRequestHeaders.Add("X-Nexus-Browser-Token", token);
        JsonNode? offer = null;
        for (int i = 0; i < 150 && offer is null; i++)
        {
            try { offer = JsonNode.Parse(await (await http.PostAsync($"http://127.0.0.1:{HttpPort}/api/pair", JsonContent.Create(new { }))).Content.ReadAsStringAsync()); }
            catch (HttpRequestException) { await Task.Delay(200); }
        }
        string secret = offer?["secret"]?.ToString() ?? throw new InvalidOperationException("No pairing secret from the bench bridge: " + offer?.ToJsonString());
        // 3. Chrome for Testing with the extension, paired through the address fragment (no native host, no registry).
        var chromeStart = new ProcessStartInfo(Paths.Chrome) { UseShellExecute = false };
        foreach (var a in CommonChromeArgs) chromeStart.ArgumentList.Add(a);
        chromeStart.ArgumentList.Add($"--user-data-dir={Profile}");
        chromeStart.ArgumentList.Add($"--load-extension={extension}");
        chromeStart.ArgumentList.Add($"chrome-extension://blcgddmjdkobmgakjffjpgiicjlflgjf/pair.html#{secret}");
        chrome = Process.Start(chromeStart)!;
        DateTime deadline = DateTime.UtcNow.AddSeconds(60), reopenAt = DateTime.UtcNow.AddSeconds(3);
        while (true)
        {
            await Task.Delay(300);
            try
            {
                var status = JsonNode.Parse(await http.GetStringAsync($"http://127.0.0.1:{HttpPort}/api/status"));
                if ((status?["connected_clients"]?.GetValue<int>() ?? 0) >= 1 && status?["target"]?["role"]?.ToString() == "service_worker") break;
            }
            catch (HttpRequestException) { }
            // On a slow machine (a CI runner) Chrome opens the pairing page before it has loaded the extension, and shows an
            // error page that nothing retries: opened again until the extension answers.
            if (DateTime.UtcNow > reopenAt)
            {
                reopenAt = DateTime.UtcNow.AddSeconds(3);
                await ReopenFailedPageAsync($"chrome-extension://blcgddmjdkobmgakjffjpgiicjlflgjf/pair.html#{secret}");
            }
            if (DateTime.UtcNow > deadline)
            {
                string targets = "";
                try
                {
                    await using var probe = await Cdp.ConnectAsync(Profile, TimeSpan.FromSeconds(5));
                    targets = (await probe.SendAsync("Target.getTargets"))?.ToJsonString() ?? "";
                    foreach (var sw in (await probe.SendAsync("Target.getTargets"))?["targetInfos"] as JsonArray ?? [])
                    {
                        if (sw?["type"]?.ToString() != "service_worker" || !sw["url"]!.ToString().Contains("blcgdd")) continue;
                        var session = (await probe.SendAsync("Target.attachToTarget", new JsonObject { ["targetId"] = sw["targetId"]!.ToString(), ["flatten"] = true }))!["sessionId"]!.ToString();
                        var text = await probe.SendAsync("Runtime.evaluate", new JsonObject { ["expression"] = "JSON.stringify({missing: nativeHostMissing, err: lastBridgeAuthError, refused: bridgeRefused, attempts: reconnectAttempts, state: bridgeLink && bridgeLink.state, linkErr: bridgeLink && bridgeLink.error})", ["returnByValue"] = true }, session);
                        targets += " | worker: " + text?["result"]?["value"] + text?["exceptionDetails"]?.ToJsonString();
                    }
                    foreach (var page in await probe.PageTargetsAsync())
                    {
                        var session = (await probe.SendAsync("Target.attachToTarget", new JsonObject { ["targetId"] = page!["targetId"]!.ToString(), ["flatten"] = true }))!["sessionId"]!.ToString();
                        var text = await probe.SendAsync("Runtime.evaluate", new JsonObject { ["expression"] = "JSON.stringify({h:location.href, d:document.getElementById('detail')?.textContent, s:document.getElementById('state')?.className, ready:document.readyState, vis:document.visibilityState, i18n:typeof chrome.i18n, link:typeof globalThis.AgyPairing})", ["returnByValue"] = true }, session);
                        targets += " | page text: " + text?["result"]?["value"];
                    }
                }
                catch (Exception error) { targets = error.Message; }
                throw new TimeoutException("The NexusBrowser extension did not connect to the bench bridge; see " + Path.Join(Dir, "bridge.log") + "; targets: " + targets);
            }
        }
        // 4. The MCP server as an AI app starts it (stdio), on the bench bridge.
        Mcp = await StartAgentAsync("claude");
        Version = Mcp.ServerVersion;
        Cdp = await Cdp.ConnectAsync(Profile, TimeSpan.FromSeconds(20));
        // The pairing page is the bench's own: replace it with a blank tab (the window must keep one), so that only
        // the user's tab and the tool's tabs remain.
        await Cdp.SendAsync("Target.createTarget", new JsonObject { ["url"] = "about:blank" });
        foreach (var page in await Cdp.PageTargetsAsync())
            if (page?["url"]?.ToString().StartsWith("chrome-extension://") == true)
                await Cdp.SendAsync("Target.closeTarget", new JsonObject { ["targetId"] = page["targetId"]!.ToString() });
    }

    /// <summary>One more AI app on the same bridge, as its own MCP server: its tabs go to its own group.</summary>
    public Task<McpClient> StartAgentAsync(string agent) =>
        McpClient.StartAsync(Paths.NexusEngine, ["--mcp", "--agent", agent, "--token-file", TokenFile], Environment, root: Paths.Root);

    public int ChromeProcessId => chrome!.Id;

    async Task ReopenFailedPageAsync(string url)
    {
        try
        {
            await using var probe = await Cdp.ConnectAsync(Profile, TimeSpan.FromSeconds(2));
            foreach (var page in await probe.PageTargetsAsync())
            {
                var session = (await probe.SendAsync("Target.attachToTarget", new JsonObject { ["targetId"] = page!["targetId"]!.ToString(), ["flatten"] = true }))!["sessionId"]!.ToString();
                var href = await probe.SendAsync("Runtime.evaluate", new JsonObject { ["expression"] = "location.href", ["returnByValue"] = true }, session);
                if (href?["result"]?["value"]?.ToString().StartsWith("chrome-error://") == true)
                    await probe.SendAsync("Page.navigate", new JsonObject { ["url"] = url }, session);
            }
        }
        catch (Exception error) when (error is TimeoutException or OperationCanceledException or InvalidOperationException or IOException or System.Net.WebSockets.WebSocketException) { }
    }

    static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Join(to, Path.GetFileName(file)), true);
        foreach (var dir in Directory.GetDirectories(from)) CopyDirectory(dir, Path.Join(to, Path.GetFileName(dir)));
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        foreach (var p in new[] { chrome, bridge })
        {
            try { if (p is { HasExited: false }) p.Kill(true); } catch (InvalidOperationException) { }
            p?.Dispose();
        }
    }
}

internal sealed class PlaywrightRig : Rig
{
    public override string Name => "Playwright MCP";
    protected override async Task LaunchAsync()
    {
        // Its own launch (persistent profile in a fresh folder), the bench's Chrome binary and flags; --background is
        // its option for sharing a browser with a person (no tab activated, no window focused).
        string config = Path.Join(Dir, "config.json");
        var args = new JsonArray();
        foreach (var a in CommonChromeArgs) args.Add(a);
        File.WriteAllText(config, new JsonObject
        {
            ["browser"] = new JsonObject
            {
                ["browserName"] = "chromium",
                ["userDataDir"] = Profile,
                ["launchOptions"] = new JsonObject { ["executablePath"] = Paths.Chrome, ["args"] = args, ["headless"] = false },
            },
        }.ToJsonString());
        Mcp = await McpClient.StartAsync(Node, [Path.Join(Paths.NodeModules, "@playwright", "mcp", "cli.js"), "--config", config,
            "--output-dir", Output, "--caps", "pdf", .. (Shared ? new[] { "--background" } : [])], root: Paths.Root);
        Version = Mcp.ServerVersion;
    }
}

internal sealed class DevToolsRig : Rig
{
    public override string Name => "Chrome DevTools MCP";
    protected override async Task LaunchAsync()
    {
        var argv = new List<string>
        {
            Path.Join(Paths.NodeModules, "chrome-devtools-mcp", "out", "Default", "gen", "src", "bin", "chrome-devtools-mcp.js"),
            "--executablePath", Paths.Chrome, "--userDataDir", Profile, "--usageStatistics=false", "--performanceCrux=false",
        };
        if (Shared) argv.Add("--backgroundNewPages");
        foreach (var a in CommonChromeArgs.Where(a => !a.StartsWith("--no-first-run") && !a.StartsWith("--no-default"))) argv.Add("--chromeArg=" + a);
        Mcp = await McpClient.StartAsync(Node, argv, new Dictionary<string, string> { ["CHROME_DEVTOOLS_MCP_NO_USAGE_STATISTICS"] = "1" }, root: Paths.Root);
        Version = Mcp.ServerVersion;
    }
}

internal sealed class AgentBrowserRig : Rig
{
    public override string Name => "agent-browser";
    protected override async Task LaunchAsync()
    {
        string exe = Path.Join(Paths.NodeModules, "@agent-browser", "cli-win32-x64-msvc", "bin", "agent-browser.exe");
        Mcp = await McpClient.StartAsync(exe, ["mcp", "--tools", "all"], new Dictionary<string, string>
        {
            ["AGENT_BROWSER_EXECUTABLE_PATH"] = Paths.Chrome,
            ["AGENT_BROWSER_PROFILE"] = Profile,
            ["AGENT_BROWSER_HEADED"] = "1",
            ["AGENT_BROWSER_ARGS"] = string.Join("\n", CommonChromeArgs),
            ["AGENT_BROWSER_SESSION"] = "nexusbench",
            ["AGENT_BROWSER_DOWNLOAD_PATH"] = Downloads,
        }, root: Paths.Root);
        Version = Mcp.ServerVersion;
    }
}

/// <summary>Chrome for Testing started by the bench itself, for the tools that attach to a running Chrome (Playwriter
/// through its extension, browser-use over the DevTools endpoint): the same binary, flags and fresh profile as the
/// others.</summary>
internal static class BenchChrome
{
    public static Process Start(string chrome, string profile, params string[] extra)
    {
        var start = new ProcessStartInfo(chrome) { UseShellExecute = false };
        foreach (var a in Rig.CommonChromeArgs) start.ArgumentList.Add(a);
        start.ArgumentList.Add($"--user-data-dir={profile}");
        foreach (var a in extra) start.ArgumentList.Add(a);
        start.ArgumentList.Add("about:blank");
        return Process.Start(start)!;
    }

    /// <summary>The browser's DevTools WebSocket, from the DevToolsActivePort file Chrome writes in its profile.</summary>
    public static async Task<string> WebSocketAsync(string profile, TimeSpan timeout)
    {
        string file = Path.Join(profile, "DevToolsActivePort");
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            try
            {
                var lines = File.ReadAllLines(file);
                if (lines.Length >= 2 && int.TryParse(lines[0], out int port)) return $"ws://127.0.0.1:{port}{lines[1]}";
            }
            catch (IOException) { }
            if (DateTime.UtcNow > deadline) throw new TimeoutException("No DevTools endpoint in " + file);
            await Task.Delay(200);
        }
    }

    public static void Kill(Process? p)
    {
        try { if (p is { HasExited: false }) p.Kill(true); } catch (InvalidOperationException) { }
        p?.Dispose();
    }

    public static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Join(to, Path.GetFileName(file)), true);
        foreach (var dir in Directory.GetDirectories(from)) CopyDirectory(dir, Path.Join(to, Path.GetFileName(dir)));
    }
}

internal sealed class PlaywriterRig : Rig
{
    public override string Name => "Playwriter";
    /// <summary>Not its default 19988: a Playwriter extension in the person's own Chrome must never reach this relay.</summary>
    public const int RelayPort = 19998;
    Process? chrome;

    protected override async Task LaunchAsync()
    {
        string package = Path.Join(Paths.NodeModules, "playwriter");
        // 1. Its extension (shipped in the npm package), told to reach this bench's relay port instead of 19988.
        string extension = Path.Join(Dir, "extension");
        BenchChrome.CopyDirectory(Path.Join(package, "dist", "extension"), extension);
        string background = Path.Join(extension, "background.js");
        string text = File.ReadAllText(background);
        string patched = text.Replace("Number(\"19988\") || 19988", $"Number(\"{RelayPort}\") || {RelayPort}");
        if (patched == text) throw new InvalidOperationException("Playwriter's extension no longer names its relay port as expected: " + background);
        File.WriteAllText(background, patched);
        // 2. Chrome for Testing with the extension, its own profile.
        chrome = BenchChrome.Start(Paths.Chrome, Profile, $"--load-extension={extension}");
        // 3. The MCP server as an AI app starts it (`playwriter` with no command); it starts its relay itself. Its home
        // (logs, recordings, the relay's working folder) is this rig's folder, never the person's ~/.playwriter.
        var environment = new Dictionary<string, string>
        {
            ["PLAYWRITER_PORT"] = RelayPort.ToString(),
            ["PLAYWRITER_TELEMETRY"] = "0",
            ["DO_NOT_TRACK"] = "1",
            ["PLAYWRITER_LOG_FILE_PATH"] = Path.Join(Dir, "relay.log"),
            ["PLAYWRITER_RECORDINGS_DIR"] = Path.Join(Dir, "recordings"),
            ["USERPROFILE"] = Dir,
            ["HOME"] = Dir,
        };
        Mcp = await McpClient.StartAsync(Node, [Path.Join(package, "bin.js")], environment, root: Paths.Root);
        Version = Mcp.ServerVersion;
        // 4. Its extension connects to the relay by itself once the relay runs.
        using var http = new HttpClient();
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            try
            {
                var status = JsonNode.Parse(await http.GetStringAsync($"http://127.0.0.1:{RelayPort}/extensions/status"));
                if ((status?["extensions"] as JsonArray)?.Count > 0) break;
            }
            catch (HttpRequestException) { }
            if (DateTime.UtcNow > deadline) throw new TimeoutException("The Playwriter extension did not connect to its relay; see " + Path.Join(Dir, "relay.log"));
            await Task.Delay(300);
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        // Its relay runs detached from the MCP server: stopped by the pid it reports.
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            var info = JsonNode.Parse(await http.GetStringAsync($"http://127.0.0.1:{RelayPort}/version"));
            if (info?["pid"]?.GetValue<int>() is int pid) BenchChrome.Kill(Process.GetProcessById(pid));
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or ArgumentException or InvalidOperationException) { }
        BenchChrome.Kill(chrome);
    }
}

internal sealed class BrowserUseRig : Rig
{
    public override string Name => "browser-use";
    Process? chrome;

    protected override async Task LaunchAsync()
    {
        chrome = BenchChrome.Start(Paths.Chrome, Profile);
        string ws = await BenchChrome.WebSocketAsync(Profile, TimeSpan.FromSeconds(30));
        // Its MCP server (`browser-use --cli-mcp`) on the Chrome at BU_CDP_WS: no language model, no cloud, no API key.
        // Its harness files (daemon socket, config, temp, workspace) in this rig's folder; telemetry and update checks off.
        Mcp = await McpClient.StartAsync(Paths.BrowserUse, ["--cli-mcp"], new Dictionary<string, string>
        {
            ["BU_CDP_WS"] = ws,
            ["BU_NAME"] = "nexusbench",
            // The agent's own owner name (its tabs): never an id inherited from the AI app that started the bench.
            ["BH_OWNER"] = "nexusbench",
            ["BH_HOME"] = Path.Join(Dir, "bh"),
            ["BH_CONFIG_DIR"] = Path.Join(Dir, "bh", "config"),
            ["BH_RUNTIME_DIR"] = Path.Join(Dir, "bh", "run"),
            ["BH_TMP_DIR"] = Path.Join(Dir, "bh", "tmp"),
            ["BH_AGENT_WORKSPACE"] = Path.Join(Dir, "bh", "workspace"),
            ["BROWSER_USE_CONFIG_DIR"] = Path.Join(Dir, "bu-config"),
            ["ANONYMIZED_TELEMETRY"] = "false",
            ["BH_TELEMETRY"] = "0",
            ["BH_UPDATE_CHECK"] = "0",
            ["PYTHONUTF8"] = "1",
        }, root: Paths.Root);
        Version = Mcp.ServerVersion;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        // Its harness daemon outlives the MCP server: every Python process of its install is the bench's own.
        string install = Path.GetFullPath(Path.Join(Path.GetDirectoryName(Paths.BrowserUse)!, "..", ".."));
        foreach (var p in Process.GetProcessesByName("python").Concat(Process.GetProcessesByName("pythonw")))
        {
            try { if (p.MainModule?.FileName?.StartsWith(install, StringComparison.OrdinalIgnoreCase) == true) p.Kill(true); }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            p.Dispose();
        }
        BenchChrome.Kill(chrome);
    }
}
