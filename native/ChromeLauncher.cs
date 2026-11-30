using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NexusBrowser.Native;

/// <summary>Normal Chrome startup on the installed Default profile, as the bridge client always did.</summary>
internal sealed class ChromeLauncher
{
    private readonly Func<bool> _running;
    private readonly Func<string?> _locate;
    private readonly Func<ProcessStartInfo, bool> _start;

    internal ChromeLauncher(Func<bool>? running = null, Func<string?>? locate = null, Func<ProcessStartInfo, bool>? start = null)
    {
        _running = running ?? IsRunning;
        _locate = locate ?? LocateExecutable;
        _start = start ?? StartProcess;
    }

    internal bool EnsureStarted(bool allowStart = true)
    {
        if (_running()) return true;
        if (!allowStart) return false;
        string? executable = _locate();
        if (string.IsNullOrEmpty(executable)) return false;
        var info = new ProcessStartInfo(executable) { UseShellExecute = false };
        foreach (string arg in LaunchArguments(Environment.GetEnvironmentVariable("NEXUS_CHROME_EXTRA_ARGS")))
            info.ArgumentList.Add(arg);
        try { return _start(info); }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    }

    private static bool StartProcess(ProcessStartInfo info)
    {
        // The MCP daemon belongs to a KILL_ON_JOB_CLOSE supervisor job. A direct Process.Start,
        // including UseShellExecute=true, would attach the user's Chrome to that lifetime.
        // Ask the interactive Explorer desktop to launch it instead. No inherited-child fallback.
        var launch = new ProcessStartInfo(info.FileName)
        {
            // Every argument came from LaunchArguments' strict, whitespace-free allowlist.
            Arguments = string.Join(" ", info.ArgumentList),
            WorkingDirectory = Path.GetDirectoryName(info.FileName) ?? "",
        };
        bool entered = false;
        try
        {
            UserApplication.Start(launch, () => entered = true);
            return true;
        }
        catch (UserApplicationUnavailableException error) { Console.Error.WriteLine($"Chrome startup unavailable: {error.Message}"); return false; }
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            // Once ShellExecute was entered, wait for the extension; do not submit a second launch.
            Console.Error.WriteLine($"Chrome launch outcome uncertain: {error}");
            return entered;
        }
    }

    /// <summary>The user's own Chrome runs in this Windows session: its browser process, on the user's real profile.
    /// Another chrome.exe (a headless Playwright Chrome with its own temporary profile, 27/11) is not the user's
    /// Chrome: counting it said "Chrome is running, but its extension has not connected" while Chrome was closed, and
    /// kept browser_new_tab from opening it.</summary>
    internal static bool IsRunning()
    {
        using var current = Process.GetCurrentProcess();
        int session = current.SessionId;
        string defaultProfile = DefaultUserDataDir();
        bool running = false;
        // Every handle is disposed, also after a match.
        foreach (var process in Process.GetProcessesByName("chrome"))
            using (process)
                try
                {
                    running = running || !process.HasExited && process.SessionId == session &&
                        IsUserBrowser(EngineProcesses.Read(process.Id), defaultProfile);
                }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { /* exited or inaccessible: not ours */ }
        return running;
    }

    /// <summary>Chrome's own user data folder (%LOCALAPPDATA%\Google\Chrome\User Data), where the extension lives.</summary>
    internal static string DefaultUserDataDir() =>
        Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "User Data");

    /// <summary>
    /// Whether a chrome.exe command line is the user's browser: the browser process itself (Chrome's renderers, GPU and
    /// utility processes carry --type=), not headless, on the default user data folder (no --user-data-dir, or that
    /// very folder). An unreadable command line (null) counts as the user's, as before: never "closed" by doubt.
    /// </summary>
    internal static bool IsUserBrowser((bool Exited, string? Image, string? CommandLine) read, string defaultUserDataDir) =>
        // A process gone between the listing and the read is no Chrome at all: its null command line is not "unreadable".
        !read.Exited && IsUserBrowser(read.CommandLine, defaultUserDataDir);

    internal static bool IsUserBrowser(string? commandLine, string defaultUserDataDir)
    {
        if (commandLine is null) return true;
        foreach (string arg in EngineProcesses.SplitCommandLine(commandLine).Skip(1))
        {
            if (arg.StartsWith("--type=", StringComparison.OrdinalIgnoreCase)) return false;
            if (arg.Equals("--headless", StringComparison.OrdinalIgnoreCase) || arg.StartsWith("--headless=", StringComparison.OrdinalIgnoreCase)) return false;
            if (arg.StartsWith("--user-data-dir=", StringComparison.OrdinalIgnoreCase) &&
                !SameFolder(arg["--user-data-dir=".Length..].Trim('"'), defaultUserDataDir))
                return false;
        }
        return true;
    }

    private static bool SameFolder(string a, string b)
    {
        try
        {
            return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
    }

    internal static string? LocateExecutable()
    {
        const string keyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe";
        var candidates = new List<string>();
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                try
                {
                    using var root = RegistryKey.OpenBaseKey(hive, view);
                    using var key = root.OpenSubKey(keyPath);
                    if (key?.GetValue(null) is string path && !string.IsNullOrWhiteSpace(path))
                        candidates.Add(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { /* unreadable registry view: next candidate */ }
        foreach (string root in new[] { "ProgramFiles", "ProgramFiles(x86)", "LOCALAPPDATA" }
                     .Select(Environment.GetEnvironmentVariable).OfType<string>().Where(root => root.Length > 0))
            candidates.Add(Path.Join(root, "Google", "Chrome", "Application", "chrome.exe"));
        return candidates.FirstOrDefault(File.Exists);
    }

    internal static IReadOnlyList<string> LaunchArguments(string? extra)
    {
        var arguments = new List<string> { "--profile-directory=Default" };
        foreach (string item in Regex.Split(extra ?? "", @"\s+"))
        {
            int equals = item.IndexOf('=');
            string name = equals < 0 ? item : item[..equals];
            string value = equals < 0 ? "" : item[(equals + 1)..];
            string? pattern = name switch
            {
                "--lang" => @"^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$",
                "--accept-lang" => @"^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*(,[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*)*$",
                "--variations-override-country" => @"^[A-Za-z]{2}$",
                "--disable-features" => @"^Glic\w*(,Glic\w*)*$",
                _ => null,
            };
            if ((name == "--force-dark-mode" && equals < 0) ||
                (pattern is not null && equals > 0 && Regex.IsMatch(value, pattern, RegexOptions.CultureInvariant)))
                arguments.Add(item);
        }
        return arguments;
    }
}
