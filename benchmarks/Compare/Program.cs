// NexusBrowserCompare: entry point.
//   run [options]      host side: invisible desktop, the worker started there in a job capped at half the processors,
//                      the person's foreground and cursor sampled every 250 ms for the whole run (host.json).
//   worker [options]   the bench itself (only ever started by run, on the invisible desktop).
//   shots [options]    the Chrome Web Store pictures (store/assets), taken on the invisible desktop too: see Shots.cs.
//   report <dir>       rebuilds summary.md from results.json.
//   export <dir> <to>  copies a run's results.json (compact, the user profile path replaced), summary.md and host.json
//                      into the repository's benchmarks/results/<name> (profiles, downloads and logs stay behind).
// Options: --out <dir> --rounds N --tools a,b --scenarios x,y --nexus-engine <exe> --chrome <exe> --list-tools
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NexusBrowserCompare;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0) { Console.Error.WriteLine("usage: NexusBrowserCompare run|report [options]"); return 2; }
        try
        {
            return args[0] switch
            {
                "run" => Host("worker", args[1..]),
                "shots" => Host("shots-worker", args[1..]),
                "shots-worker" => await Shots.RunAsync(Options.Parse(args[1..])),
                "worker" => await Worker.RunAsync(Options.Parse(args[1..])),
                "report" => Report.Rebuild(args[1]),
                "export" => Export(args[1], args[2]),
                _ => 2,
            };
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            if (args[0] is "worker" or "shots-worker") try { Worker.Log("worker failed: " + error); } catch (IOException) { }
            return 1;
        }
    }

    static int Export(string run, string to)
    {
        Directory.CreateDirectory(to);
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        // The profile path as written raw, JSON-escaped once, and twice (tool answers quoted inside transcripts).
        string Clean(string text) => text.Replace(profile.Replace("\\", "\\\\\\\\"), "%USERPROFILE%")
            .Replace(profile.Replace("\\", "\\\\"), "%USERPROFILE%").Replace(profile, "%USERPROFILE%");
        var doc = JsonNode.Parse(File.ReadAllText(Path.Join(run, "results.json")))!;
        var relaxed = new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(Path.Join(to, "results.json"), Clean(doc.ToJsonString(relaxed)));
        Report.Write(run);
        File.WriteAllText(Path.Join(to, "summary.md"), Clean(File.ReadAllText(Path.Join(run, "summary.md"))));
        if (File.Exists(Path.Join(run, "host.json"))) File.Copy(Path.Join(run, "host.json"), Path.Join(to, "host.json"), true);
        return 0;
    }

    static int Host(string mode, string[] args)
    {
        var options = Options.Parse(args);
        Directory.CreateDirectory(options.Out);
        string self = Environment.ProcessPath!;
        string command = $"\"{self}\" {mode} " + string.Join(' ', args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a));
        using var desktop = Native.CreateHiddenDesktop("NexusBrowserCompare");
        var worker = Native.StartOnDesktop(command, desktop.Name, AppContext.BaseDirectory);
        var tree = new HashSet<int> { worker.Id };
        string screen = Native.ScreenState();
        int samples = 0, benchInFront = 0, cursorMoved = 0;
        Native.GetCursorPos(out var cursor0);
        string progress = Path.Join(options.Out, "progress.log");
        int printed = 0;
        var foreign = new List<string>();
        while (!worker.HasExited)
        {
            Thread.Sleep(250);
            samples++;
            // A window of the bench tree (the worker, its tools, their browsers) in front of the person's desktop.
            int front = Native.ForegroundProcessId();
            if (front != 0 && IsInTree(front, worker.Id, tree)) { benchInFront++; foreign.Add(DateTime.Now.ToString("HH:mm:ss.fff") + " pid " + front); }
            if (samples % 4 == 0 && File.Exists(progress))
            {
                try
                {
                    using var stream = new FileStream(progress, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    var lines = new StreamReader(stream).ReadToEnd().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var line in lines.Skip(printed)) Console.WriteLine(line);
                    printed = lines.Length;
                }
                catch (IOException) { }
            }
        }
        if (File.Exists(progress)) foreach (var line in File.ReadAllLines(progress).Skip(printed)) Console.WriteLine(line);
        File.WriteAllText(Path.Join(options.Out, "host.json"), new JsonObject
        {
            ["foregroundSamples"] = samples,
            ["benchWindowInFront"] = benchInFront,
            ["benchWindowInFrontAt"] = new JsonArray([.. foreign.Take(50).Select(f => (JsonNode)f)]),
            ["screenAtStartAndEnd"] = new JsonArray(screen, Native.ScreenState()),
            ["note"] = "Every browser ran on an invisible desktop; the person's foreground was sampled every 250 ms during the whole run.",
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"host: {benchInFront} of {samples} foreground samples showed a bench window");
        return worker.ExitCode;
    }

    /// <summary>Whether a process descends from the worker (parent chain read with the toolhelp snapshot).</summary>
    static bool IsInTree(int pid, int root, HashSet<int> known)
    {
        if (known.Contains(pid)) return true;
        int current = pid;
        for (int depth = 0; depth < 12; depth++)
        {
            int parent = ParentProcess.Of(current);
            if (parent <= 0) return false;
            if (parent == root || known.Contains(parent)) { known.Add(pid); return true; }
            current = parent;
        }
        return false;
    }
}

internal sealed record Options(string Out, int Rounds, string[] Tools, string[] Scenarios, string? NexusEngine, bool ListTools, string? Chrome)
{
    public static Options Parse(string[] args)
    {
        string Get(string name, string fallback)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }
        // Outside AppData (a packaged parent app such as Claude virtualizes it for its children: a tool that resolves the
        // real path of an upload then refuses it), outside ~/.nexus (NexusBrowser refuses to write exports there) and
        // outside the repository (its tests read every file of the checkout).
        string defaultOut = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nexus-bench", "browser-compare", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        return new Options(
            Path.GetFullPath(Get("--out", defaultOut)),
            int.Parse(Get("--rounds", "3")),
            Get("--tools", "nexus,playwright,devtools,agent").Split(',', StringSplitOptions.RemoveEmptyEntries),
            Get("--scenarios", "").Split(',', StringSplitOptions.RemoveEmptyEntries),
            args.Contains("--nexus-engine") ? Get("--nexus-engine", "") : null,
            args.Contains("--list-tools"),
            args.Contains("--chrome") ? Get("--chrome", "") : null);
    }
}

internal static class ParentProcess
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Entry
    {
        public int size, usage, processId; public IntPtr heapId; public int moduleId, threads, parentProcessId, priority, flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string exeFile;
    }
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32First(IntPtr snapshot, ref Entry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32Next(IntPtr snapshot, ref Entry entry);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    public static int Of(int pid)
    {
        IntPtr snapshot = CreateToolhelp32Snapshot(0x2, 0);
        try
        {
            var entry = new Entry { size = Marshal.SizeOf<Entry>() };
            if (!Process32First(snapshot, ref entry)) return -1;
            do { if (entry.processId == pid) return entry.parentProcessId; } while (Process32Next(snapshot, ref entry));
            return -1;
        }
        finally { CloseHandle(snapshot); }
    }
}
