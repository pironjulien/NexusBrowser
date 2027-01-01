using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>Repository-wide contracts of the native-only NexusBrowser: one version everywhere it is published, the
/// packages point to the native engine, no Python left, the Chrome Web Store listing matches the extension.</summary>
public sealed class RepositoryTests
{
    private static JsonNode Json(params string[] path) => JsonNode.Parse(File.ReadAllText(Repo.File(path)))!;
    private static string Text(params string[] path) => File.ReadAllText(Repo.File(path));

    private static readonly string Version = Text("VERSION").Trim();

    // ---------------------------------------------------------------------------------------------
    // Versions and published packages
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void VersionsAgree()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+$", Version);
        Assert.Equal(BridgeSecurity.Version, Version);
        Assert.Equal(Version, (string?)Json("mcpb", "manifest.json")["version"]);
        Assert.Equal(Version, (string?)Json("plugin", "plugin.json")["version"]);
        Assert.Equal(Version, (string?)Json("plugin", ".claude-plugin", "plugin.json")["version"]);
        Assert.Equal(Version, (string?)Json("plugin", ".codex-plugin", "plugin.json")["version"]);
        Assert.Equal(Version, (string?)Json("gemini-extension.json")["version"]);
        var server = Json("server.json");
        Assert.Equal(Version, (string?)server["version"]);
        Assert.All(server["packages"]!.AsArray(), package => Assert.Equal(Version, (string?)package!["version"]));
        // extension/manifest.json has its own version: the extension is released only when it changes.
    }

    [Fact]
    public void AntigravityMarketplaceBundleMatchesThePluginAndBridgesToTheLocalService()
    {
        // plugin/antigravity is what the Antigravity Marketplace installs: the same manifest, skill and logo as plugin/.
        Assert.Equal(Text("plugin", "plugin.json"), Text("plugin", "antigravity", "plugin.json"));
        Assert.Equal(Text("plugin", "skills", "nexus-browser", "SKILL.md"), Text("plugin", "antigravity", "skills", "nexus-browser", "SKILL.md"));
        Assert.Equal(File.ReadAllBytes(Repo.File("plugin", "logo.png")), File.ReadAllBytes(Repo.File("plugin", "antigravity", "logo.png")));
        Assert.InRange(((string)Json("plugin", "plugin.json")["description"]!).Length, 120, 160);
        Assert.True(File.Exists(Repo.File("plugin", "antigravity", "README.md")));
        // The engine's own --stdio-relay, found by a launcher relative to ${PLUGIN_ROOT}: no PowerShell, nothing compiled.
        var server = Json("plugin", "antigravity", "mcp_config.json")["mcpServers"]!["nexus-browser"]!;
        Assert.Equal("cmd.exe", (string?)server["command"]);
        var args = server["args"]!.AsArray().Select(a => (string?)a).ToList();
        Assert.Equal(["/d", "/c", @"${PLUGIN_ROOT}\scripts\start.cmd", "--stdio-relay"], args.Take(4));
        Assert.Equal(StdioRelay.DefaultUrl, args[args.IndexOf("--url") + 1]);
        Assert.Equal(StdioRelay.DefaultProduct, args[args.IndexOf("--product") + 1]);
        Assert.Equal(["hooks.json", "logo.png", "mcp_config.json", "plugin.json", "README.md", Path.Join("scripts", "start.cmd"), Path.Join("skills", "nexus-browser", "SKILL.md")],
            Directory.EnumerateFiles(Repo.File("plugin", "antigravity"), "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(Repo.File("plugin", "antigravity"), f)).Order(StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void RegistryPackagesAreTheReleasedMcpbOfBothArchitectures()
    {
        var packages = Json("server.json")["packages"]!.AsArray();
        Assert.Equal(new[] { "x64", "arm64" }.Select(architecture =>
                $"https://github.com/pironjulien/NexusBrowser/releases/download/v{Version}/nexus-browser-win-{architecture}.mcpb"),
            packages.Select(package => (string?)package!["identifier"]));
        Assert.All(packages, package =>
        {
            Assert.Equal("mcpb", (string?)package!["registryType"]);
            Assert.Equal("stdio", (string?)package["transport"]?["type"]);
        });
    }

    [Fact]
    public void McpbRunsTheNativeEngine()
    {
        var server = Json("mcpb", "manifest.json")["server"]!;
        Assert.Equal("binary", (string?)server["type"]);
        Assert.Equal("${__dirname}/server/NexusBrowser.exe", (string?)server["mcp_config"]?["command"]);
        Assert.True(JsonNode.DeepEquals(new JsonArray("--mcp"), server["mcp_config"]?["args"]), server.ToJsonString());
        Assert.Equal("server/NexusBrowser.exe", (string?)server["entry_point"]);
    }

    [Fact]
    public void GeminiExtensionUsesTheSharedDaemonWithItsToken()
    {
        var entry = Json("gemini-extension.json")["mcpServers"]!["nexus-browser"]!;
        var url = new Uri((string)entry["httpUrl"]!);
        Assert.Equal("http://127.0.0.1:16182/mcp?agent=antigravity", url.ToString()); // the daemon knows claude, codex and antigravity only
        Assert.Equal("Bearer ${NEXUS_MCP_TOKEN}", (string?)entry["headers"]?["Authorization"]);
        Assert.Null(entry["command"]); // no local process: the daemon installed by get.ps1
    }

    // ---------------------------------------------------------------------------------------------
    // No Python left
    // ---------------------------------------------------------------------------------------------

    /// <summary>Tracked and new (not ignored) files present in the working tree.</summary>
    private static List<string> RepositoryFiles()
    {
        var info = new ProcessStartInfo("git") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Repo.Root };
        foreach (string arg in new[] { "-c", "core.quotepath=off", "ls-files", "-z", "--cached", "--others", "--exclude-standard" }) info.ArgumentList.Add(arg);
        using var git = Process.Start(info)!;
        string output = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        Assert.Equal(0, git.ExitCode);
        return output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(f => File.Exists(Repo.File(f))).ToList();
    }

    [Fact]
    public void NoPythonFileIsTracked()
    {
        var files = RepositoryFiles();
        Assert.Contains("native/NexusBrowser.csproj", files);
        Assert.DoesNotContain(files, f => f.EndsWith(".py", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(f) is "pyproject.toml" or "uv.lock" or "requirements.txt" or ".python-version");
    }

    /// <summary>
    /// The public repository is English: every PowerShell script opens with an English header (its first comment
    /// lines). French function words or accented letters there mean a header left untranslated. registre-reel.ps1 keeps
    /// its French name: NexusInfra's NexusPoste dot-sources it by that path (its header says so).
    /// </summary>
    [Fact]
    public void ScriptHeadersAreInEnglish()
    {
        var scripts = RepositoryFiles().Where(f => f.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.Contains("scripts/legacy-extension.ps1", scripts);
        var french = new Regex(@"(?i)(\s|^)(le|la|les|des|du|une|est|pas|sans|avec|puis|pour|dans|sur|ou|et)(\s|$)|[àâçéèêëîïôûùœ]");
        foreach (string script in scripts)
        {
            var header = File.ReadLines(Repo.File(script.Split('/'))).Take(12)
                .Select(l => l.Trim()).Where(l => l.StartsWith('#')).Select(l => l.TrimStart('#').Trim());
            foreach (string line in header) Assert.False(french.IsMatch(line), $"{script}: {line}");
        }
    }

    [Fact]
    public void NoScriptOrConfigurationRunsPython()
    {
        // Invocations only: the word "Python" legitimately remains in comments about the migration (former entries
        // replaced in place, the former environment removed). This test folder is exempt: its fixtures write
        // former Python entries on purpose.
        var invocation = new Regex(@"\bpythonw?(\.exe)?[""']?\s+(-[a-z]\b|\S+\.py\b)|\buv\s+(sync|run|pip)\b|\buvx\b|\bpip3?\s+install\b|\bpy\s+-3\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var found = new List<string>();
        foreach (string file in RepositoryFiles().Where(f => Regex.IsMatch(f, @"\.(ps1|psm1|yml|yaml|json|cs|cmd|bat)$", RegexOptions.IgnoreCase) &&
                     !f.StartsWith("tests/NexusBrowser.Tests/", StringComparison.Ordinal)))
        {
            var lines = File.ReadAllLines(Repo.File(file));
            for (int i = 0; i < lines.Length; i++)
                if (invocation.IsMatch(lines[i])) found.Add($"{file}:{i + 1}: {lines[i].Trim()}");
        }
        Assert.Empty(found);
    }

    [Fact]
    public void NothingRunsDownloadedOrEncodedCodeInMemory()
    {
        // Microsoft Defender flags these lines (Trojan:Win32/Commando.A!ml): installers are files run with -File.
        // This file and the changelog name the patterns; everything else must not use them.
        var pattern = new Regex(@"\|\s*iex\b|Invoke-Expression|-EncodedCommand|\[scriptblock\]::Create|\birm\s+https?://",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var found = new List<string>();
        foreach (string file in RepositoryFiles().Where(f => Regex.IsMatch(f, @"\.(ps1|psm1|yml|yaml|json|cs|cmd|bat|md|js|html)$", RegexOptions.IgnoreCase) &&
                     f is not ("CHANGELOG.md" or "tests/NexusBrowser.Tests/RepositoryTests.cs")))
        {
            var lines = File.ReadAllLines(Repo.File(file));
            for (int i = 0; i < lines.Length; i++)
                if (pattern.IsMatch(lines[i])) found.Add($"{file}:{i + 1}: {lines[i].Trim()}");
        }
        Assert.Empty(found);
    }

    [Fact]
    public void NoPythonCacheOrToolFolderInTheRepository()
    {
        foreach (string name in new[] { ".venv", ".ruff_cache", ".pytest_cache", "__pycache__" })
            Assert.False(Directory.Exists(Repo.File(name)), name);
        Assert.DoesNotContain(Directory.EnumerateDirectories(Repo.Root, "__pycache__", SearchOption.AllDirectories),
            d => !d.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
    }

    // ---------------------------------------------------------------------------------------------
    // Chrome Web Store listing and the extension's reach
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void ListingMatchesTheManifest()
    {
        var manifest = Json("extension", "manifest.json");
        string listing = Text("store", "README.md");
        var justified = Regex.Matches(listing, @"^\| `([a-zA-Z]+)` \|", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToHashSet();
        var permissions = manifest["permissions"]!.AsArray().Select(p => (string)p!).ToHashSet();
        Assert.Equal(permissions.Order(), justified.Order());
        // The description is the default catalog's message (default_locale "en"), the summary the store lists in English.
        Assert.Equal("en", (string)manifest["default_locale"]!);
        var key = Regex.Match((string)manifest["description"]!, "^__MSG_([A-Za-z0-9_@]+)__$");
        Assert.True(key.Success, (string)manifest["description"]!);
        string description = (string)Json("extension", "_locales", "en", "messages.json")[key.Groups[1].Value]!["message"]!;
        Assert.True(description.Length <= 132, $"{description.Length} characters");
        Assert.Contains((string)manifest["name"]!, listing);
        static string Squash(string text) => Regex.Replace(text, @"\s+", " ");
        Assert.Contains(Squash(description), Squash(listing));
    }

    [Fact]
    public void ListingLinksAndPicturesAreCurrent()
    {
        string listing = Text("store", "README.md");
        // GitHub's anchor of a heading: lower case, punctuation and emoji dropped, spaces as hyphens.
        var anchors = Regex.Matches(Text("README.md"), @"^#+ (.+?)\r?$", RegexOptions.Multiline)
            .Select(m => Regex.Replace(m.Groups[1].Value.ToLowerInvariant(), @"[^\p{L}\p{N} _-]", "").Replace(' ', '-')).ToHashSet();
        var linked = Regex.Matches(listing, @"github\.com/pironjulien/NexusBrowser#([\w-]+)").Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(linked);
        Assert.All(linked, anchor => Assert.Contains(anchor, anchors));
        // The store takes 1280 x 800, 24-bit PNG without transparency.
        var pictures = Directory.GetFiles(Repo.File("store", "assets"), "screenshot-*.png");
        Assert.Equal(3, pictures.Length);
        Assert.All(pictures, file =>
        {
            byte[] head = File.ReadAllBytes(file)[..26];
            Assert.Equal((1280, 800), (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(16)), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(20))));
            Assert.Equal((8, 2), (head[24], head[25]));
        });
        // The install picture names the same route as the description, never a script pasted into PowerShell.
        string layout = Text("store", "shots", "layout.html");
        Assert.Contains("Get NexusSystem", layout);
        Assert.DoesNotContain("| iex", layout + listing);
    }

    [Fact]
    public void CspReachesOnlyTheBridgeAndTheDocumentedGmailFeed()
    {
        string policy = (string)Json("extension", "manifest.json")["content_security_policy"]!["extension_pages"]!;
        var connect = Regex.Match(policy, "connect-src ([^;]+);");
        Assert.True(connect.Success, policy);
        var remote = connect.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(s => s != "'self'" && !Regex.IsMatch(s, @"^(ws|http)://(127\.0\.0\.1|localhost):\*$")).ToList();
        Assert.Equal(["https://mail.google.com"], remote);
        foreach (string doc in new[] { "README.md", "store/SINGLE_PURPOSE.md" })
        {
            var hosts = Regex.Matches(Text(doc.Split('/')), @"https://[^\s)`'""<>]+").Select(m => Uri.TryCreate(m.Value, UriKind.Absolute, out var u) ? u.Host : "");
            Assert.Contains("mail.google.com", hosts);
        }
        Assert.Contains("FLUX_GMAIL", Text("extension", "background.js"));
    }

    // ---------------------------------------------------------------------------------------------
    // Texts an agent reads outside tools/list
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void PublicSkillNamesNobodyAndDescribesOneTabPerSession()
    {
        string skill = Text("plugin", "skills", "nexus-browser", "SKILL.md");
        Assert.DoesNotContain("Julien", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("lastAgentTabId", skill, StringComparison.Ordinal);
        Assert.Contains("One tab per agent session", skill);
        Assert.Contains("browser_adopt_tab", skill);
        Assert.Contains("full page access with no masking", skill);
    }

    [Fact]
    public void SkillSaysNeverToWaitInsideEvalNorBeyondWhatTheAppsAllow()
    {
        // Scripts polling or sleeping inside browser_eval hit its 20 s timeout, and waits of 60 to 115 s were cut by the
        // AI apps (27/11 to 03/12).
        string skill = Text("plugin", "skills", "nexus-browser", "SKILL.md");
        Assert.Contains("Never wait inside `browser_eval`", skill, StringComparison.Ordinal);
        Assert.Contains("`browser_wait_for`", skill, StringComparison.Ordinal);
        Assert.Contains($"at most {McpServer.MaxWaitMs} ms", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("115", skill, StringComparison.Ordinal);
    }

    [Fact]
    public void SkillAndInstructionsNameTheDedicatedToolForEachEverydayNeed()
    {
        // 417 browser_eval calls in a month for Antigravity, mostly to read, wait, fill or click: eval is outside the
        // outward-action check and the masking. The guide and the server instructions name the tool made for each need.
        string skill = Text("plugin", "skills", "nexus-browser", "SKILL.md");
        int section = skill.IndexOf("## The dedicated tool for each need, before `browser_eval`", StringComparison.Ordinal);
        Assert.True(section >= 0, "no dedicated-tool section in the skill");
        string list = skill[section..skill.IndexOf("\n## ", section + 3, StringComparison.Ordinal)];
        foreach (string need in new[] { "- Read:", "- Find what to act on:", "- Wait:", "- Fill:", "- Click and move:" })
            Assert.Contains(need, list, StringComparison.Ordinal);
        var tools = JsonNode.Parse(Text("native", "tools.json"))!.AsArray().Select(t => (string)t!["name"]!).ToHashSet();
        var named = Regex.Matches(list, @"`(browser_[a-z_]+)").Select(m => m.Groups[1].Value).ToList();
        Assert.True(named.Count >= 20, string.Join(", ", named));
        Assert.All(named, name => Assert.Contains(name, tools));  // every tool named exists
        Assert.DoesNotContain(list.Split('\n'), line => line.StartsWith("- ", StringComparison.Ordinal) && line.Contains("browser_eval", StringComparison.Ordinal));
        foreach (string tool in new[] { "browser_export", "browser_find", "browser_wait_for", "browser_fill", "browser_click" })
            Assert.Contains(tool, McpServer.Instructions, StringComparison.Ordinal);
        Assert.Contains("the dedicated tool rather than browser_eval", McpServer.Instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadmeAnnouncesEvalFullAccessAndMaskedValues()
    {
        string readme = Text("README.md");
        Assert.Contains("full access to the page", readme);
        Assert.Contains("[masked value]", readme);
        // Copied into the Antigravity plugin: the one skill of the shared plugin folder.
        string install = Text("native", "Installer.cs");
        Assert.DoesNotContain(@"perso\nexus-browser", install);
        Assert.Contains("Path.Join(pluginSource, \"skills\", \"nexus-browser\", \"SKILL.md\")", install);
    }
}
