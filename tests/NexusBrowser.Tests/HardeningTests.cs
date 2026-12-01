using System.Diagnostics;
using System.Text.Json.Nodes;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>Regressions of the 2.40.2 hardening pass: bridge sends, counters, status, token ACL, client commands and
/// the update route.</summary>
public sealed class HardeningTests : IDisposable
{
    private readonly TempDir _dir = new();
    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task ACommandIsAnsweredWhenTheExtensionStopsReadingItsSocket()
    {
        string tokenFile = _dir["token"];
        string token = BridgeSecurity.LoadOrCreateToken(tokenFile);
        await using var bridge = new BridgeServer(port: 0, tokenFile: tokenFile, allowedOrigins: [FakeExtension.Origin]);
        bridge.Start();
        using var ws = await FakeExtension.ConnectAsync(bridge.WsPort);
        await FakeExtension.HandshakeAsync(ws, token, "native", "service_worker");
        // The extension never reads again (service worker paused): the socket fills and the send blocks.
        string large = new('x', 8 * 1024 * 1024);
        var calls = Enumerable.Range(0, 3).Select(async _ =>
        {
            try { await bridge.SendCommandToChromeAsync("eval", new JsonObject { ["script"] = large }, 1, ("Codex", "codex-blocked-send")); return null; }
            catch (Exception error) when (error is TimeoutException or InvalidOperationException or IOException) { return error; }
        }).ToArray();
        var errors = await Task.WhenAll(calls).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.All(errors, Assert.NotNull);
        Assert.Contains(errors, error => error is TimeoutException && error.Message.Contains("Nothing was sent"));
    }

    [Fact]
    public void CountersOfTwoSourcesReportedTogetherAreBothKept()
    {
        string file = Path.Join(BridgeSecurity.DefaultDataDir(), "compteurs.json");
        Assert.StartsWith(Path.GetFullPath(Path.GetTempPath()), Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase);
        string a = Guid.NewGuid().ToString(), b = Guid.NewGuid().ToString();
        JsonObject Report(string source, bool active, int count = 0) => new() { ["event"] = "compteurs", ["source"] = source, ["actif"] = active, ["gmail"] = count };
        try
        {
            Parallel.For(0, 300, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => BridgeServer.EcrireCompteurs(Report(i % 2 == 0 ? a : b, true, i)));
            var sources = JsonNode.Parse(File.ReadAllText(file))!["sources"]!;
            Assert.NotNull(sources[a]);
            Assert.NotNull(sources[b]);
            Assert.False(File.Exists(file + ".tmp"));
        }
        finally
        {
            BridgeServer.EcrireCompteurs(Report(a, false));
            BridgeServer.EcrireCompteurs(Report(b, false));
        }
    }

    [Fact]
    public void AValueReadOncePerPeriodIsNotReadAgainByABurst()
    {
        double now = 100;
        int reads = 0;
        var value = new TimedValue<int>(() => ++reads, 1.0, () => now);
        for (int i = 0; i < 10; i++) Assert.Equal(1, value.Value);
        now = 100.9;
        Assert.Equal(1, value.Value);
        now = 101.0;
        Assert.Equal(2, value.Value);
        // The status route goes through it: no scan of every chrome.exe per poll.
        Assert.Contains("[\"chrome_running\"] = _chromeRunning.Value", File.ReadAllText(Repo.File("native", "BridgeServer.cs")));
    }

    [Fact]
    public void TheUserSidComesFromTheProcessTokenWithoutAChildProcess()
    {
        Assert.StartsWith("S-1-5-", BridgeSecurity.CurrentUserSid());
        Assert.DoesNotContain("ProcessStartInfo(\"whoami\"", File.ReadAllText(Repo.File("native", "BridgeSecurity.cs")));
    }

    [Fact]
    public void ACommandShimUnderAPathWithASpaceRunsWithItsArgumentsIntact()
    {
        string folder = Directory.CreateDirectory(_dir["Jean Dupont"]).FullName;
        string shim = Path.Join(folder, "claude.cmd");
        File.WriteAllText(shim, "@echo off\r\necho %*\r\n");
        string engine = @"C:\Program Files\Nexus Browser\NexusBrowser.exe";
        var (code, text) = ClientRegistration.RunProcess(shim, ["mcp", "add", "nexus-browser", "--", engine, "--mcp"]);
        Assert.Equal(0, code);
        Assert.Contains($"\"{engine}\"", text);
        Assert.Contains("\"--mcp\"", text);
        Assert.Equal("\"a\\\\\"", ClientRegistration.Quoted("a\\"));   // a trailing backslash never escapes the closing quote
        Assert.Equal("\"a\\\"b\"", ClientRegistration.Quoted("a\"b"));
    }

    [Fact]
    public void AClientCommandThatHangsIsStoppedAtItsTimeout()
    {
        string shim = _dir["slow.cmd"];
        File.WriteAllText(shim, "@echo started 1>&2\r\n@ping -n 9 127.0.0.1 >nul\r\n");
        var clock = Stopwatch.StartNew();
        var (code, text) = ClientRegistration.RunProcess(shim, [], timeoutMs: 700);
        Assert.Equal(1, code);
        Assert.Equal("timed out", text);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(6), clock.Elapsed.ToString());
    }

    [Theory]
    [InlineData(null, "standalone")]
    [InlineData("get-nexus.ps1", "worker")]
    [InlineData("NexusMaintenance.exe", "engine")]
    public void SelfUpdateDelegatesToNexusSystemByItsEngineOrItsOlderWorker(string? file, string expected)
    {
        string home = _dir["home"];
        string root = Directory.CreateDirectory(Path.Join(home, ".nexus", "nexussystem", "maintenance")).FullName;
        if (file is not null) File.WriteAllText(Path.Join(root, file), "");
        Assert.Equal(expected, SelfUpdate.Route(home));
    }
}
