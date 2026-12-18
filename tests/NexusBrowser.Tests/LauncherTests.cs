using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using NexusBrowser.Launcher;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>
/// The stable launcher %LOCALAPPDATA%\NexusBrowser\NexusBrowser.exe (launcher\EngineLauncher.cs), the one path the AI
/// clients declare. On 16/12/2026 Claude Desktop copied an old configuration into Claude-Data naming a versions\ folder
/// an update had removed ("could not start"): a declared path must never depend on the engine version. The launcher
/// runs only the build current.json names, with the caller's arguments, standard streams and exit code, and its engine
/// ends with it.
/// </summary>
public sealed class LauncherTests : IDisposable
{
    private const string Fingerprint = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private string Home => _dir["local\\NexusBrowser"];

    private string Engine(string fingerprint = Fingerprint) => Path.Join(Home, "versions", fingerprint[..16], "NexusBrowser.exe");

    private static byte[] Current(string exe, string fingerprint = Fingerprint) =>
        Encoding.UTF8.GetBytes(new JsonObject { ["exe"] = exe, ["version"] = "2.40.17", ["fingerprint"] = fingerprint }.ToJsonString());

    [Fact]
    public void ItRunsOnlyTheBuildCurrentJsonNames()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Engine())!);
        File.WriteAllText(Engine(), "engine");
        Assert.Equal(Path.GetFullPath(Engine()), EngineLauncher.Validate(Home, Current(Engine())));
        // The same path spelled differently is the same build.
        Assert.Equal(Path.GetFullPath(Engine()), EngineLauncher.Validate(Home, Current(Engine().ToUpperInvariant())));

        string other = Path.Join(_dir.Path, "elsewhere", "NexusBrowser.exe");
        foreach (byte[] refused in new[]
                 {
                     Current(other),                                                          // outside versions\
                     Current(Engine(), new string('f', 64)),                                  // folder of another fingerprint
                     Current(Path.Join(Home, "versions", Fingerprint[..16], "..", "x", "NexusBrowser.exe")),
                     Current(""), Current(Engine(), "not-a-fingerprint"),
                     "{}"u8.ToArray(), "[]"u8.ToArray(),
                 })
            Assert.Throws<InvalidDataException>(() => EngineLauncher.Validate(Home, refused));
        File.Delete(Engine());
        Assert.Contains("missing", Assert.Throws<InvalidDataException>(() => EngineLauncher.Validate(Home, Current(Engine()))).Message);
    }

    [Fact]
    public void WithoutCurrentJsonItSaysToInstallAgain()
    {
        Directory.CreateDirectory(Home);
        Assert.Throws<FileNotFoundException>(() => EngineLauncher.Resolve(Home));
        File.WriteAllText(Path.Join(Home, "current.json"), "{not json");
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => EngineLauncher.Resolve(Home));
    }

    private static readonly Lazy<Task<string>> Published = new(PublishAsync);

    /// <summary>The launcher as scripts\build-native.ps1 builds it for a development install (framework-dependent single
    /// file), outside the repository.</summary>
    private static async Task<string> PublishAsync()
    {
        string buildRoot = Environment.GetEnvironmentVariable("NEXUS_BROWSER_BUILD_ROOT") is { Length: > 0 } configured
            ? configured
            : Path.Join(TestEnvironment.OriginalUserProfile!, ".nexus", "build", "nexus-browser");
        string output = Path.Join(buildRoot, "NexusBrowser.Launcher", "publish-tests");
        // dotnet publish needs the real profile (NuGet cache) and no MSBuild state inherited from the test host.
        var env = new Dictionary<string, string?>
        {
            ["USERPROFILE"] = TestEnvironment.OriginalUserProfile,
            ["HOME"] = TestEnvironment.OriginalHome,
            ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1",
            ["DOTNET_NOLOGO"] = "1",
        };
        foreach (string name in Environment.GetEnvironmentVariables().Keys.Cast<string>()
                     .Where(n => n.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase) || n is "DOTNET_HOST_PATH" or "MSBUILD_EXE_PATH"))
            env[name] = null;
        string rid = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "win-arm64" : "win-x64";
        var (code, stdout, stderr) = await ChildProcess.RunAsync("dotnet",
            ["publish", Repo.File("launcher", "NexusBrowser.Launcher.csproj"), "-c", "Release", "-o", output, "--nologo", "-nodeReuse:false",
                "-p:DebugType=none", "-r", rid, "--self-contained", "false", "-p:PublishSingleFile=true", "-p:PublishAot=false"],
            env, timeoutSeconds: 300);
        Assert.True(code == 0, stdout + stderr);
        return Path.Join(output, "NexusBrowser.exe");
    }

    /// <summary>An installed layout whose current build is the engine built for these tests (a junction to its folder).</summary>
    private async Task<string> InstalledAsync()
    {
        Directory.CreateDirectory(Path.Join(Home, "versions"));
        string build = Path.GetDirectoryName(Engine())!;
        using (var mklink = Process.Start(new ProcessStartInfo("cmd.exe", ["/d", "/c", "mklink", "/J", build, Path.GetDirectoryName(NativeExe.Path)!])
               { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!)
            mklink.WaitForExit();
        Assert.True(File.Exists(Engine()), "junction not created");
        File.WriteAllBytes(Path.Join(Home, "current.json"), Current(Engine()));
        string stable = Path.Join(Home, "NexusBrowser.exe");
        File.Copy(await Published.Value, stable);
        return stable;
    }

    [Fact]
    public async Task TheRealLauncherPassesArgumentsStreamsAndExitCodeThrough()
    {
        string stable = await InstalledAsync();

        var (code, stdout, stderr) = await ChildProcess.RunAsync(stable, ["--version"], timeoutSeconds: 60);
        Assert.True(code == 0, stderr);
        Assert.Equal(BridgeSecurity.Version, stdout.Trim());

        // MCP over stdio, as Claude Desktop or Codex start it: requests in, answers out, through the launcher.
        (code, stdout, stderr) = await ChildProcess.RunAsync(stable, ["--mcp", "--agent", "Claude"], stdin: """{"jsonrpc":"2.0","id":1,"method":"tools/list"}""" + "\n", timeoutSeconds: 60);
        Assert.True(code == 0, stderr);
        Assert.Equal(49, JsonNode.Parse(stdout.Trim())!["result"]!["tools"]!.AsArray().Count);

        // The engine's own failure code comes back (--http on a port already taken).
        using var taken = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        taken.Start();
        int port = ((System.Net.IPEndPoint)taken.LocalEndpoint).Port;
        (code, _, stderr) = await ChildProcess.RunAsync(stable, ["--http", port.ToString(System.Globalization.CultureInfo.InvariantCulture)],
            new Dictionary<string, string?> { ["NEXUS_MCP_TOKEN"] = new string('x', 64) }, timeoutSeconds: 30);
        Assert.Equal(1, code);
        Assert.StartsWith("NexusBrowser:", stderr);

        // A current.json naming no build: the launcher says so and exits, nothing started.
        File.WriteAllBytes(Path.Join(Home, "current.json"), Current(Path.Join(_dir.Path, "elsewhere", "NexusBrowser.exe")));
        (code, _, stderr) = await ChildProcess.RunAsync(stable, ["--version"], timeoutSeconds: 30);
        Assert.Equal(EngineLauncher.Unavailable, code);
        Assert.Contains("Run the NexusBrowser installer again", stderr);
    }

    [Fact]
    public async Task AnIdleSessionMovesToTheNewBuildAndKeepsItsIdentity()
    {
        // 18/12/2026: a Claude conversation opened on 16/12 still ran the 2.40.18 engine six releases later.
        string stable = await InstalledAsync();
        string agent = "relay-" + Guid.NewGuid().ToString("N")[..12];
        using var launcher = new ChildProcess(stable, ["--mcp", "--agent", agent], redirectStdin: true);
        var input = launcher.Process.StandardInput;
        var output = launcher.Process.StandardOutput;
        var ct = TestContext.Current.CancellationToken;
        async Task<JsonNode> Next(TimeSpan within)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(within);
            string? line = await output.ReadLineAsync(limit.Token);
            Assert.NotNull(line);
            return JsonNode.Parse(line)!;
        }
        async Task Send(string line) { await input.WriteLineAsync(line.AsMemory(), ct); await input.FlushAsync(ct); }

        await Send("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""");
        var initialized = await Next(TimeSpan.FromSeconds(30));
        Assert.Equal(1, (int)initialized["id"]!);
        // Relayed: the engine says the tool list may change (the launcher's notice after a change is then expected).
        Assert.True((bool)initialized["result"]!["capabilities"]!["tools"]!["listChanged"]!);
        await Send("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        int Engine(string folder)
        {
            foreach (var process in Process.GetProcessesByName("NexusBrowser"))
                using (process)
                    if (process.Id != launcher.Process.Id && EngineProcesses.Read(process.Id).CommandLine is { } line && line.Contains(agent, StringComparison.Ordinal)
                        && line.Contains(folder, StringComparison.OrdinalIgnoreCase)) return process.Id;
            return 0;
        }
        Assert.NotEqual(0, Engine(Fingerprint[..16]));

        // An update: a new build and a new current.json (the same engine in another versions folder, as a release makes).
        string next = new string('a', 64);
        string build = Path.Join(Home, "versions", next[..16]);
        using (var mklink = Process.Start(new ProcessStartInfo("cmd.exe", ["/d", "/c", "mklink", "/J", build, Path.GetDirectoryName(NativeExe.Path)!])
               { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!)
            mklink.WaitForExit();
        File.WriteAllBytes(Path.Join(Home, "current.json"), Current(Path.Join(build, "NexusBrowser.exe"), next));

        // Idle: the launcher changes engines, answers nothing for the replayed handshake, and says the tools may have changed.
        var notice = await Next(TimeSpan.FromSeconds(45));
        Assert.Equal("notifications/tools/list_changed", notice["method"]!.ToString());
        Assert.NotEqual(0, Engine(next[..16]));
        Assert.Equal(0, Engine(Fingerprint[..16]));
        await Send("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        var tools = await Next(TimeSpan.FromSeconds(30));
        Assert.Equal(2, (int)tools["id"]!);
        Assert.Equal(49, tools["result"]!["tools"]!.AsArray().Count);
        // One line per attempt in the profile's relay.log (the launcher inherits the test profile).
        string log = File.ReadAllText(Path.Join(TestEnvironment.Home, ".nexus", "nexus-browser", "relay.log"));
        Assert.Contains($"launcher={launcher.Process.Id} ", log);
        Assert.Contains(next[..16], log);
        Assert.Contains("outcome=swapped", log);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ARelayedEngineAnnouncesListChangedAndASwappedOneReclaimsNothing(bool relayed, bool swapped)
    {
        using var bridge = new FakeBridge((_, _) => new JsonObject());
        string agent = "Codex";
        using var engine = new ChildProcess(NativeExe.Path, ["--mcp", "--agent", agent], new Dictionary<string, string?>
        {
            ["NEXUS_BROWSER_HTTP_PORT"] = bridge.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["NEXUS_BROWSER_TOKEN_FILE"] = bridge.TokenFile,
            [McpRelay.RelayedVariable] = relayed ? "1" : null,
            [McpRelay.SwappedVariable] = swapped ? "1" : null,
        }, redirectStdin: true);
        var ct = TestContext.Current.CancellationToken;
        await engine.Process.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}""".AsMemory(), ct);
        await engine.Process.StandardInput.FlushAsync(ct);
        string? line = await engine.Process.StandardOutput.ReadLineAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(30), ct);
        Assert.NotNull(line);
        Assert.Equal(relayed, (bool)JsonNode.Parse(line)!["result"]!["capabilities"]!["tools"]!["listChanged"]!);
        // Its first heartbeat: a swapped engine has the session's identity already, nothing to take back.
        var beat = await bridge.WaitForAsync(r => r.Action == "heartbeat", TimeSpan.FromSeconds(30));
        Assert.Equal(!swapped, (bool)beat.Body["params"]!["reclaim"]!);
    }

    [Fact]
    public async Task KillingTheLauncherEndsItsEngine()
    {
        string stable = await InstalledAsync();
        string agent = "launcher-" + Guid.NewGuid().ToString("N");
        using var launcher = new ChildProcess(stable, ["--mcp", "--agent", agent], redirectStdin: true);
        var clock = Stopwatch.StartNew();
        int engine = 0;
        while (engine == 0 && clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            foreach (var process in Process.GetProcessesByName("NexusBrowser"))
            {
                using (process)
                {
                    if (process.Id == launcher.Process.Id) continue;
                    if (EngineProcesses.Read(process.Id).CommandLine?.Contains(agent, StringComparison.Ordinal) == true) engine = process.Id;
                }
            }
            if (engine == 0) await Task.Delay(50, TestContext.Current.CancellationToken);
        }
        Assert.True(engine != 0, "the engine did not start under the launcher");
        using var child = Process.GetProcessById(engine);
        launcher.Process.Kill(entireProcessTree: false);  // what an MCP host does to the process it started
        Assert.True(child.WaitForExit(10_000), "the engine outlived its launcher");
    }
}
