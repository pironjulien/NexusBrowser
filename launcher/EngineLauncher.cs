// Stable entry point of NexusBrowser: %LOCALAPPDATA%\NexusBrowser\NexusBrowser.exe. The installer declares this path to
// every AI client (Claude Code, Claude Desktop, Codex, Antigravity); it never changes when the engine is updated, so a
// configuration copied or left behind (Claude Desktop moving its data to Claude-Data with an old copy, 16/12/2026) never
// names a removed version. It reads current.json next to itself, checks that the engine it names is an immutable build
// under versions\<first 16 characters of its fingerprint>\, then runs it with the same arguments and the same
// stdin/stdout/stderr handles (inherited: nothing is copied or buffered) and returns its exit code. An update writes a
// new build and a new current.json: running sessions keep their engine, the next start gets the new one.
// The engine is tied to this process by a job object: killing the launcher (what an MCP host does) ends the engine;
// what the engine starts itself (Chrome) is not tied to it.
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NexusBrowser.Launcher;

internal static partial class EngineLauncher
{
    public const int Unavailable = 3;

    public static int Run(string[] args)
    {
        string engine;
        try { engine = Resolve(AppContext.BaseDirectory); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            Console.Error.WriteLine("NexusBrowser: " + error.Message + " Run the NexusBrowser installer again.");
            return Unavailable;
        }
        using var job = KillOnCloseJob();
        // MCP over stdio: relayed, so that a later build replaces the engine during the session (McpRelay.cs).
        if (args.Contains("--mcp") && !args.Contains("--http")) return RunRelayed(args, engine, job);
        var start = new ProcessStartInfo(engine) { UseShellExecute = false, WorkingDirectory = Environment.CurrentDirectory };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        Process child;
        try { child = Process.Start(start) ?? throw new Win32Exception("no process"); }
        catch (Win32Exception error)
        {
            Console.Error.WriteLine($"NexusBrowser: the engine {engine} could not start ({error.Message}).");
            return Unavailable;
        }
        using (child)
        {
            // A failure here (a job that forbids nesting) leaves the engine running unbound, as it ran before the
            // launcher existed: never a reason to refuse the session.
            if (job is not null) AssignProcessToJobObject(job, child.Handle);
            child.WaitForExit();
            return child.ExitCode;
        }
    }

    private static int RunRelayed(string[] args, string firstEngine, SafeJobHandle? job)
    {
        string home = AppContext.BaseDirectory;
        string suffix = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(6));
        var utf8 = new System.Text.UTF8Encoding(false);
        IRelayEngine Start(string engine, bool swapped)
        {
            var start = new ProcessStartInfo(engine)
            {
                UseShellExecute = false, WorkingDirectory = Environment.CurrentDirectory,
                RedirectStandardInput = true, RedirectStandardOutput = true,
                StandardInputEncoding = utf8, StandardOutputEncoding = utf8,
            };
            foreach (string arg in args) start.ArgumentList.Add(arg);
            start.Environment[McpRelay.SuffixVariable] = suffix;
            start.Environment[McpRelay.SessionPidVariable] = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            // Relayed: the engine announces tools.listChanged. Swapped: it takes over this session's identity (nothing to reclaim).
            start.Environment[McpRelay.RelayedVariable] = "1";
            if (swapped) start.Environment[McpRelay.SwappedVariable] = "1";
            else start.Environment.Remove(McpRelay.SwappedVariable);
            var child = Process.Start(start) ?? throw new Win32Exception("no process");
            if (job is not null) AssignProcessToJobObject(job, child.Handle);
            return new ProcessEngine(child);
        }
        McpRelay relay;
        try { relay = new McpRelay(() => Resolve(home), Start, new StreamReader(Console.OpenStandardInput(), utf8), Console.OpenStandardOutput(), TimeSpan.FromSeconds(5), McpRelay.DefaultLog()); }
        catch (Win32Exception error)
        {
            Console.Error.WriteLine($"NexusBrowser: the engine {firstEngine} could not start ({error.Message}).");
            return Unavailable;
        }
        using (relay) return relay.Run(TimeSpan.FromSeconds(10));
    }

    /// <summary>The engine current.json (next to the launcher) names. The installers replace that file atomically; a
    /// read racing that replacement is retried.</summary>
    public static string Resolve(string home)
    {
        string manifest = Path.Join(home, "current.json");
        for (int attempt = 0; ; attempt++)
        {
            try { return Validate(home, File.ReadAllBytes(manifest)); }
            catch (Exception error) when (attempt < 20 && error is IOException or JsonException && error is not FileNotFoundException and not DirectoryNotFoundException)
            {
                Thread.Sleep(25);
            }
        }
    }

    /// <summary>The engine of current.json, only when it is &lt;home&gt;\versions\&lt;16 hex&gt;\NexusBrowser.exe, that
    /// folder named after the recorded fingerprint, and present.</summary>
    public static string Validate(string home, byte[] manifest)
    {
        using var document = JsonDocument.Parse(manifest);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("current.json is not a JSON object.");
        string declared = root.TryGetProperty("exe", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()! : "";
        string fingerprint = root.TryGetProperty("fingerprint", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString()! : "";
        if (!Fingerprint().IsMatch(fingerprint)) throw new InvalidDataException("current.json names no engine build.");
        string engine = Path.GetFullPath(Path.Join(home, "versions", fingerprint[..16], "NexusBrowser.exe"));
        // An empty path is refused here: Path.GetFullPath("") throws an ArgumentException nobody catches.
        if (declared.Length == 0 || declared.Contains('\0') || !string.Equals(Path.GetFullPath(declared), engine, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("current.json names an engine outside its versioned folder.");
        if (!File.Exists(engine)) throw new InvalidDataException($"The engine {engine} is missing.");
        return engine;
    }

    private static SafeJobHandle? KillOnCloseJob()
    {
        var job = CreateJobObjectW(0, null);
        if (job.IsInvalid) { job.Dispose(); return null; }
        var limits = new JobObjectExtendedLimitInformation
        {
            // KILL_ON_JOB_CLOSE: the engine ends with this launcher. SILENT_BREAKAWAY_OK: what the engine starts (Chrome)
            // is not in the job. BREAKAWAY_OK: the engine may also ask for it explicitly (CREATE_BREAKAWAY_FROM_JOB).
            BasicLimitInformation = new() { LimitFlags = 0x2000 | 0x1000 | 0x800 },
        };
        if (!SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<JobObjectExtendedLimitInformation>())) { job.Dispose(); return null; }
        return job;
    }

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.IgnoreCase)] private static partial Regex Fingerprint();

    private sealed class SafeJobHandle() : Microsoft.Win32.SafeHandles.SafeHandleZeroOrMinusOneIsInvalid(true)
    {
        protected override bool ReleaseHandle() => CloseHandle(handle);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInformation
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInformation
    {
        public JobObjectBasicLimitInformation BasicLimitInformation;
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeJobHandle CreateJobObjectW(nint attributes, string? name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(SafeJobHandle job, int infoClass, ref JobObjectExtendedLimitInformation info, int length);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(SafeJobHandle job, nint process);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
