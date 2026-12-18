using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>--refresh-extension: installation defers while agent tabs are live and never acts on a user tab
/// (mirrors tests/test_extension_refresh.py against native/ExtensionRefresh.cs).</summary>
public sealed class ExtensionRefreshTests
{
    private static readonly (string Version, string[] Features) Expected = ExtensionRefresh.Expected();
    private static readonly Func<TimeSpan, CancellationToken, Task> NoDelay = (_, _) => Task.CompletedTask;

    private static JsonObject Ping(string version, IEnumerable<string> features) =>
        new() { ["version"] = version, ["features"] = new JsonArray(features.Select(f => (JsonNode?)f).ToArray()), ["installation_type"] = "development" };

    private static JsonObject CurrentPing => Ping(Expected.Version, Expected.Features);

    private sealed class Bridge(Func<string, List<string>, JsonNode?> answer)
    {
        public List<string> Calls { get; } = [];
        public List<(string Action, double Timeout, JsonObject? Parameters)> Sent { get; } = [];

        public Task<JsonNode?> Call(string action, double timeout, CancellationToken ct, JsonObject? parameters = null)
        {
            Calls.Add(action);
            Sent.Add((action, timeout, parameters));
            return Task.FromResult(answer(action, Calls));
        }
    }

    private static Task<(int Code, JsonObject Report)> Run(Bridge bridge, bool checkOnly = false, double waitReady = 0, bool forceReload = false) =>
        ExtensionRefresh.RunAsync(bridge.Call, checkOnly, waitReady, Expected.Version, Expected.Features, NoDelay, TestContext.Current.CancellationToken, forceReload);

    // Loaded extension 2.35.10 or later: keeps agent tabs across a reload and drains its commands first.
    private static JsonObject DrainingPing(string version = "2.35.10") => Ping(version, ["tab-ownership", ExtensionRefresh.ReloadDrainFeature]);

    private static JsonArray AgentTab(int id = 42, string owner = "Claude") => new(new JsonObject { ["id"] = id, ["owner"] = owner, ["state"] = "other" }, new JsonObject { ["id"] = 1, ["owner"] = null, ["state"] = "user" });

    [Fact]
    public void TheExtensionShippedHereKeepsAgentTabsAcrossAReload()
    {
        Assert.Contains(ExtensionRefresh.ReloadDrainFeature, Expected.Features);
        Assert.True(ExtensionRefresh.KeepsTabsAcrossReload(CurrentPing));
        Assert.False(ExtensionRefresh.KeepsTabsAcrossReload(Ping("2.35.7", ["tab-ownership", "installer-reload"])));
    }

    [Fact]
    public async Task AnAgentDrivingTabsNoLongerBlocksAnExtensionThatKeepsThem()
    {
        var bridge = new Bridge((action, calls) => action switch
        {
            "list-tabs" => AgentTab(),
            "ping" => calls.Contains("reload_extension") ? CurrentPing : DrainingPing(),
            _ => new JsonObject { ["reloading"] = true, ["drained_ms"] = 120 },
        });
        var (code, report) = await Run(bridge);
        Assert.Equal(ExtensionRefresh.Current, code);
        Assert.Equal(["ping", "list-tabs", "reload_extension", "ping", "list-tabs"], bridge.Calls);
        // The reload waits for the commands in flight, within a bounded delay that the call outlasts.
        var reload = bridge.Sent.Single(s => s.Action == "reload_extension");
        Assert.Equal(ExtensionRefresh.DrainSeconds, (double)reload.Parameters!["drain_s"]!);
        Assert.True(reload.Timeout > ExtensionRefresh.DrainSeconds);
        Assert.True((bool)report["reloaded"]!);
        Assert.Equal(1, (int)report["agent_tabs"]!);
        Assert.Equal(1, (int)report["agent_tabs_kept"]!);
        Assert.Null(report["warning"]);
    }

    [Fact]
    public async Task CommandsStillRunningAfterTheDrainDelayDeferTheReload()
    {
        var bridge = new Bridge((action, _) => action switch
        {
            "list-tabs" => AgentTab(),
            "ping" => DrainingPing(),
            _ => throw new InvalidOperationException("reload_extension deferred: 1 command(s) still running after 20 s. Nothing was reloaded; agents keep working."),
        });
        var (code, report) = await Run(bridge);
        Assert.Equal(ExtensionRefresh.Busy, code);
        Assert.Equal(["ping", "list-tabs", "reload_extension"], bridge.Calls);
        Assert.Contains("still running", (string?)report["error"]);
        Assert.False((bool)report["verified"]!);
    }

    /// <summary>Clock that moves only when the refresh waits.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        public TimeSpan Now => TimeSpan.FromTicks(_ticks);
        public Task Delay(TimeSpan span, CancellationToken ct) { _ticks += span.Ticks; return Task.CompletedTask; }
    }

    [Theory]
    [InlineData(BridgeServer.ReloadingMessage)]  // the bridge, or the extension's RELOADING_MESSAGE (same text)
    [InlineData("reload_extension is already in progress: nothing was done.")]  // the extension while it drains
    public async Task AReloadAlreadyUnderWayIsVerifiedAcrossItsDrainInsteadOfFailing(string refusal)
    {
        // The bridge reloads an older extension by itself (2.43.2): the installer's own reload meets it. It is a
        // reload under way, verified for its whole drain, never "reload it in chrome://extensions".
        var clock = new ManualClock();
        TimeSpan? refused = null;
        var bridge = new Bridge((action, _) =>
        {
            if (action == "list-tabs") return AgentTab();
            if (action == "reload_extension") { refused = clock.Now; throw new InvalidOperationException(refusal); }
            // Back on this version once its drain (up to DrainSeconds) is over, past the usual 10 s of verification.
            return refused is { } at && clock.Now - at >= TimeSpan.FromSeconds(ExtensionRefresh.DrainSeconds - 5) ? CurrentPing : DrainingPing();
        });
        var (code, report) = await ExtensionRefresh.RunAsync(bridge.Call, false, 0, Expected.Version, Expected.Features, clock.Delay,
            TestContext.Current.CancellationToken, time: clock);
        Assert.True(code == ExtensionRefresh.Current, report.ToJsonString());
        Assert.True((bool)report["reloaded"]!);
        Assert.Equal(1, (int)report["agent_tabs_kept"]!);
        Assert.Single(bridge.Calls, "reload_extension");
    }

    [Fact]
    public async Task AReloadUnderWayThatIsNotDoneInTimeIsBusyNeverTheWrongFolderHint()
    {
        // The bridge's own reload, deferred while an agent finishes a long command: the extension stays older for now.
        var clock = new ManualClock();
        var bridge = new Bridge((action, _) =>
        {
            if (action == "list-tabs") return AgentTab();
            if (action == "reload_extension") throw new InvalidOperationException("reload_extension is already in progress: nothing was done.");
            return DrainingPing();
        });
        var (code, report) = await ExtensionRefresh.RunAsync(bridge.Call, false, 0, Expected.Version, Expected.Features, clock.Delay,
            TestContext.Current.CancellationToken, time: clock);
        Assert.Equal(ExtensionRefresh.Busy, code);
        Assert.Equal("reload-under-way-unconfirmed", (string?)report["reason"]);
        Assert.Null(report["hint"]);
    }

    [Fact]
    public async Task CheckOnlyStillReportsAgentTabsSoTheRunningBridgeIsKept()
    {
        var bridge = new Bridge((action, _) => action == "ping" ? DrainingPing() : AgentTab());
        Assert.Equal(ExtensionRefresh.Busy, (await Run(bridge, checkOnly: true)).Code);
        Assert.Equal(["ping", "list-tabs"], bridge.Calls);
    }

    [Fact]
    public async Task AnOlderExtensionWithAgentTabsIsRefusedAndNamesTheForceOption()
    {
        var bridge = new Bridge((action, _) => action == "ping" ? Ping("2.35.7", ["tab-ownership"]) : AgentTab());
        var (code, report) = await Run(bridge);
        Assert.Equal(ExtensionRefresh.Busy, code);
        Assert.Equal(["ping", "list-tabs"], bridge.Calls);
        Assert.Equal("extension-cannot-keep-agent-tabs", (string?)report["reason"]);
        Assert.Contains("--force-reload", (string?)report["hint"]);
    }

    [Fact]
    public async Task ForceReloadsAnOlderExtensionAndSaysTheAgentTabsAreLost()
    {
        var bridge = new Bridge((action, calls) => action switch
        {
            // After the reload of a 2.35.7 extension, the agent tab is the user's.
            "list-tabs" => calls.Contains("reload_extension") ? new JsonArray(new JsonObject { ["id"] = 42, ["owner"] = null, ["state"] = "user" }) : AgentTab(),
            "ping" => calls.Contains("reload_extension") ? CurrentPing : Ping("2.35.7", ["tab-ownership"]),
            _ => new JsonObject { ["reloading"] = true },
        });
        var (code, report) = await Run(bridge, forceReload: true);
        Assert.Equal(ExtensionRefresh.Current, code);
        Assert.Equal(["ping", "list-tabs", "reload_extension", "ping", "list-tabs"], bridge.Calls);
        Assert.Null(bridge.Sent.Single(s => s.Action == "reload_extension").Parameters);
        Assert.True((bool)report["forced"]!);
        Assert.Equal(ExtensionRefresh.ForceWarning, (string?)report["warning"]);
        Assert.Contains("lost one last time", (string?)report["warning"]);
        Assert.Equal(0, (int)report["agent_tabs_kept"]!);
    }

    [Fact]
    public async Task AnUnpackedExtensionStillOlderAfterItsReloadNamesTheFolderToLoad()
    {
        // 04/11/2026: Chrome loaded the extension from an old checkout; every reload brought back 2.35.4.
        var bridge = new Bridge((action, _) => action switch
        {
            "list-tabs" => new JsonArray(),
            "ping" => Ping("2.35.4", ["tab-ownership"]),
            _ => new JsonObject { ["reloading"] = true },
        });
        var (code, report) = await Run(bridge);
        Assert.Equal(ExtensionRefresh.Stale, code);
        Assert.Equal("unpacked-extension-loaded-from-another-folder", (string?)report["reason"]);
        Assert.Equal("2.35.4", (string?)report["version"]);
        string hint = (string)report["hint"]!;
        Assert.Contains("Load unpacked", hint);
        Assert.Contains(@"NexusBrowser\app\extension", hint);
        Assert.Contains("NexusWindows", hint);
    }

    [Fact]
    public async Task ForceNeverOverridesAnOlderExtensionProtectingALiveSessionOrARunningCommand()
    {
        // The 2.35.7 extension refuses on its own while a live session drives a tab or a command runs: nothing reloads.
        var bridge = new Bridge((action, _) => action switch
        {
            "list-tabs" => AgentTab(),
            "ping" => Ping("2.35.7", ["tab-ownership"]),
            _ => throw new InvalidOperationException("reload_extension refused: Claude is still working in Chrome (driven tabs or running commands). Run install.ps1 again once the agents have closed their tabs."),
        });
        var (code, report) = await Run(bridge, forceReload: true);
        Assert.Equal(ExtensionRefresh.Busy, code);
        Assert.Equal(["ping", "list-tabs", "reload_extension"], bridge.Calls);
        Assert.True((bool)report["forced"]!);
        Assert.Contains("still working", (string?)report["error"]);
    }

    [Fact]
    public async Task LiveAgentTabsPreventEveryRefresh()
    {
        var bridge = new Bridge((action, _) => action == "ping" ? Ping("old", []) : new JsonArray(new JsonObject { ["owner"] = "Claude" }));
        var (code, report) = await Run(bridge);
        Assert.Equal(ExtensionRefresh.Busy, code);
        Assert.Equal(3, code);
        Assert.Equal(["ping", "list-tabs"], bridge.Calls);
        Assert.True((bool)report["busy"]!);
        Assert.False((bool)report["verified"]!);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CurrentExtensionWithUserTabsIsOnlyRead(bool checkOnly)
    {
        var bridge = new Bridge((action, _) => action == "ping" ? CurrentPing : new JsonArray(new JsonObject { ["owner"] = null }, new JsonObject { ["owner"] = "" }));
        var (code, report) = await Run(bridge, checkOnly);
        Assert.Equal(ExtensionRefresh.Current, code);
        Assert.Equal(["ping", "list-tabs"], bridge.Calls);
        Assert.True((bool)report["verified"]!);
        Assert.False((bool)report["reloaded"]!);
    }

    [Fact]
    public async Task FeatureOrderDoesNotMatter()
    {
        var bridge = new Bridge((action, _) => action == "ping" ? Ping(Expected.Version, Expected.Features.Reverse()) : new JsonArray());
        Assert.Equal(ExtensionRefresh.Current, (await Run(bridge, checkOnly: true)).Code);
    }

    [Fact]
    public async Task StaleExtensionInCheckOnlyIsReportedWithoutReload()
    {
        var bridge = new Bridge((action, _) => action == "ping" ? Ping(Expected.Version, Expected.Features.Skip(1)) : new JsonArray());
        var (code, report) = await Run(bridge, checkOnly: true);
        Assert.Equal(ExtensionRefresh.Stale, code);
        Assert.Equal(1, code);
        Assert.Equal(["ping", "list-tabs"], bridge.Calls);
        Assert.True((bool)report["stale"]!);
    }

    [Fact]
    public async Task DialogCloseUpdateRejectsThePreviousWorkerEvenWhenItsFeaturesMatch()
    {
        // 2.34.4 shipped changed background code under 2.34.1 with no new feature: the previous worker matched.
        Assert.NotEqual("2.34.1", Expected.Version);
        var bridge = new Bridge((action, _) => action == "ping" ? Ping("2.34.1", Expected.Features) : new JsonArray());
        var (code, report) = await Run(bridge, checkOnly: true);
        Assert.Equal(ExtensionRefresh.Stale, code);
        Assert.False((bool)report["verified"]!);
        Assert.Equal(["ping", "list-tabs"], bridge.Calls);

        var updated = new Bridge((action, _) => action == "ping" ? CurrentPing : new JsonArray());
        Assert.Equal(ExtensionRefresh.Current, (await Run(updated, checkOnly: true)).Code);
        Assert.Equal(["ping", "list-tabs"], updated.Calls);
    }

    [Fact]
    public async Task StaleExtensionReloadIsRechecked()
    {
        var bridge = new Bridge((action, calls) => action switch
        {
            "list-tabs" => new JsonArray(new JsonObject { ["owner"] = null }),
            "ping" => calls.Contains("reload_extension") ? CurrentPing : Ping("old", []),
            _ => new JsonObject { ["reloading"] = true },
        });
        var (code, report) = await Run(bridge);
        Assert.Equal(ExtensionRefresh.Current, code);
        Assert.Equal(["ping", "list-tabs", "reload_extension", "ping"], bridge.Calls);
        Assert.True((bool)report["reloaded"]!);
        Assert.True((bool)report["verified"]!);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StoreExtensionNeedsADownloadBeforeAnyReload(bool downloadable)
    {
        var bridge = new Bridge((action, calls) => action switch
        {
            "list-tabs" => new JsonArray(),
            "ping" when calls.Contains("reload_extension") => CurrentPing,
            "ping" => new JsonObject { ["version"] = "old", ["features"] = new JsonArray(), ["installation_type"] = "store", ["update_check"] = true },
            "update_extension" => new JsonObject { ["downloaded"] = downloadable, ["status"] = downloadable ? "update_available" : "no_update" },
            _ => new JsonObject(),
        });
        var (code, report) = await Run(bridge);
        Assert.Equal(downloadable ? ExtensionRefresh.Current : ExtensionRefresh.Stale, code);
        Assert.Contains("update_extension", bridge.Calls);
        Assert.Equal(downloadable, bridge.Calls.Contains("reload_extension"));
        Assert.Equal(downloadable, (bool)report["verified"]!);
        if (!downloadable) Assert.True((bool)report["deferred"]!);
    }

    [Fact]
    public async Task LegacyStoreExtensionRemainsUsableAndDeferredWithoutUnknownCommands()
    {
        var bridge = new Bridge((action, _) => action == "ping" ? new JsonObject { ["version"] = "old", ["installation_type"] = "store" } : new JsonArray());
        var (code, report) = await Run(bridge);
        Assert.Equal(ExtensionRefresh.Stale, code);
        Assert.True((bool)report["deferred"]!);
        Assert.Equal(["ping", "list-tabs"], bridge.Calls);
    }

    [Fact]
    public async Task MissingInstallationMetadataNeverAuthorizesReload()
    {
        var bridge = new Bridge((action, _) => action == "ping" ? new JsonObject { ["version"] = "old" } : new JsonArray());
        var (code, report) = await Run(bridge);
        Assert.Equal(ExtensionRefresh.Stale, code);
        Assert.True((bool)report["deferred"]!);
        Assert.Equal("extension-installation-type-unverified", (string?)report["reason"]);
        Assert.Equal(["ping", "list-tabs"], bridge.Calls);
    }

    [Fact]
    public async Task ACurrentBusyExtensionCanBeVerifiedWithoutReloading()
    {
        var bridge = new Bridge((action, _) => action == "ping" ? CurrentPing : new JsonArray(new JsonObject { ["owner"] = "Claude" }));
        Assert.Equal(ExtensionRefresh.Current, (await Run(bridge, checkOnly: true)).Code);
        Assert.Equal(["ping", "list-tabs"], bridge.Calls);
    }

    [Fact]
    public async Task ReloadThatIsNotBackYetIsRetried()
    {
        int pingsAfterReload = 0;
        var bridge = new Bridge((action, calls) =>
        {
            if (action == "list-tabs") return new JsonArray();
            if (action == "ping" && calls.Contains("reload_extension") && ++pingsAfterReload == 1)
                throw new InvalidOperationException("No Chrome browser extension connected to the NexusBrowser bridge.");
            return action == "ping" ? (calls.Contains("reload_extension") ? CurrentPing : Ping("old", [])) : new JsonObject();
        });
        var (code, _) = await Run(bridge);
        Assert.Equal(ExtensionRefresh.Current, code);
        Assert.Equal(["ping", "list-tabs", "reload_extension", "ping", "ping"], bridge.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisconnectedBridgeIsUnverified(bool checkOnly)
    {
        var bridge = new Bridge((_, _) => throw new IOException("disconnected"));
        var (code, report) = await Run(bridge, checkOnly);
        Assert.Equal(ExtensionRefresh.Disconnected, code);
        Assert.Equal(2, code);
        Assert.Equal(["ping"], bridge.Calls);
        Assert.False((bool)report["connected"]!);
    }

    [Fact]
    public async Task WaitReadyRetriesUntilTheBridgeAnswers()
    {
        var bridge = new Bridge((action, calls) =>
        {
            if (calls.Count == 1) throw new HttpRequestException("refused");
            return action == "ping" ? CurrentPing : new JsonArray();
        });
        var (code, _) = await Run(bridge, checkOnly: true, waitReady: 5);
        Assert.Equal(ExtensionRefresh.Current, code);
        Assert.Equal(["ping", "ping", "list-tabs"], bridge.Calls);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(31)]
    public async Task WaitReadyOutOfRangeIsRefused(double waitReady)
    {
        var bridge = new Bridge((_, _) => CurrentPing);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Run(bridge, waitReady: waitReady));
        Assert.Empty(bridge.Calls);
    }

    [Fact]
    public void FeaturesAreParsedSortedFromTheDeclaration()
    {
        const string source = "const X = 1;\nconst AGY_FEATURES = [\n  \"zeta\",\n  \"alpha\", \"Mid\"\n];\nconst Y = [\"other\"];";
        Assert.Equal(["Mid", "alpha", "zeta"], ExtensionRefresh.Features(source));
        Assert.Throws<InvalidDataException>(() => ExtensionRefresh.Features("const OTHER = [\"a\"];"));
    }

    [Fact]
    public void MatchesNeedsTheSameVersionAndFeatureSet()
    {
        Assert.True(ExtensionRefresh.Matches(Ping("1.0.0", ["b", "a"]), "1.0.0", ["a", "b"]));
        Assert.False(ExtensionRefresh.Matches(Ping("1.0.1", ["a", "b"]), "1.0.0", ["a", "b"]));
        Assert.False(ExtensionRefresh.Matches(Ping("1.0.0", ["a"]), "1.0.0", ["a", "b"]));
        Assert.False(ExtensionRefresh.Matches(new JsonArray(), "1.0.0", []));
        Assert.False(ExtensionRefresh.Matches(null, "1.0.0", []));
    }

    [Fact]
    public void ExpectedIsTheExtensionShippedInThisRepository()
    {
        string version = (string)JsonNode.Parse(File.ReadAllText(Repo.File("extension", "manifest.json")))!["version"]!;
        string background = File.ReadAllText(Repo.File("extension", "background.js"));
        var declared = Regex.Match(background, @"const AGY_FEATURES = \[(.*?)\];", RegexOptions.Singleline);
        Assert.True(declared.Success);
        var features = Regex.Matches(declared.Groups[1].Value, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(version, Expected.Version);
        Assert.NotEmpty(Expected.Features);
        Assert.Equal(features, Expected.Features);
    }

    [Fact]
    public void AnOldExtensionWithTheUnpackedIdIsADevelopmentFolderAndAnyOtherStaysUnknown()
    {
        // Chrome's ID of an unpacked extension: SHA-256 of its public key, first 16 bytes, each nibble as a letter a-p.
        string key = (string)JsonNode.Parse(File.ReadAllText(Repo.File("extension", "manifest.json")))!["key"]!;
        byte[] hash = System.Security.Cryptography.SHA256.HashData(Convert.FromBase64String(key));
        string derived = string.Concat(hash.Take(16).Select(b => $"{(char)('a' + (b >> 4))}{(char)('a' + (b & 15))}"));
        Assert.Equal(ExtensionRefresh.UnpackedExtensionId, derived);
        Assert.Equal("development", ExtensionRefresh.LegacyInstallationType(derived));
        string store = (string)JsonNode.Parse(File.ReadAllText(Repo.File("native", "resources", "bridge_config.json")))!["store_id"]!;
        Assert.Equal("unknown", ExtensionRefresh.LegacyInstallationType(store));
        Assert.Equal("unknown", ExtensionRefresh.LegacyInstallationType(null));
    }

    [Fact]
    public void InstallerIdentityIsTheOnlyOneTheExtensionLetsReload()
    {
        // reload_extension is reserved by the extension to the "Installer" agent: the name used by the native refresh
        // must be exactly that one, and accepted by the bridge identity check.
        var reserved = Regex.Match(File.ReadAllText(Repo.File("extension", "background.js")), "const INSTALLER_AGENT = \"([^\"]+)\";");
        Assert.True(reserved.Success);
        Assert.Equal(ExtensionRefresh.InstallerAgent, reserved.Groups[1].Value);
        Assert.NotNull(BridgeSecurity.CheckIdentity(ExtensionRefresh.InstallerAgent, "installer-0123456789ab"));
    }
}
