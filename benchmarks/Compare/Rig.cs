// How each tool is started: its MCP server, pinned, with its own fresh browser profile, the same Chrome for Testing
// binary and the same browser flags for all. Everything runs on the bench's invisible desktop (see Native.cs).
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace NexusBrowserCompare;

internal sealed record RigPaths(string Root, string Chrome, string NodeModules, string NexusEngine, string NexusExtension);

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
            if (File.Exists(TokenFile)) token = File.ReadAllText(TokenFile).Trim();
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
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            await Task.Delay(300);
            try
            {
                var status = JsonNode.Parse(await http.GetStringAsync($"http://127.0.0.1:{HttpPort}/api/status"));
                if ((status?["connected_clients"]?.GetValue<int>() ?? 0) >= 1 && status?["target"]?["role"]?.ToString() == "service_worker") break;
            }
            catch (HttpRequestException) { }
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
        Mcp = await McpClient.StartAsync(Paths.NexusEngine, ["--mcp", "--agent", "claude", "--token-file", TokenFile], Environment, root: Paths.Root);
        Version = Mcp.ServerVersion;
        Cdp = await Cdp.ConnectAsync(Profile, TimeSpan.FromSeconds(20));
        // The pairing page is the bench's own: replace it with a blank tab (the window must keep one), so that only
        // the user's tab and the tool's tabs remain.
        await Cdp.SendAsync("Target.createTarget", new JsonObject { ["url"] = "about:blank" });
        foreach (var page in await Cdp.PageTargetsAsync())
            if (page?["url"]?.ToString().StartsWith("chrome-extension://") == true)
                await Cdp.SendAsync("Target.closeTarget", new JsonObject { ["targetId"] = page["targetId"]!.ToString() });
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
