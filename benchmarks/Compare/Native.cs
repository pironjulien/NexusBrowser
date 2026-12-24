// Win32 for the host side of the bench: an invisible desktop of this session for every browser, a job object capped at
// half of the processors, and the person's foreground sampled to prove that no bench window ever came in front.
using System.ComponentModel;
using System.Diagnostics;

namespace NexusBrowserCompare;

internal static partial class Native
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo
    {
        public int cb;
        public string? reserved, desktop, title;
        public int x, y, width, height, xChars, yChars, fill, flags;
        public short show, reserved2;
        public IntPtr reserved3, input, output, error;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInformation { public IntPtr process, thread; public int processId, threadId; }

    [StructLayout(LayoutKind.Sequential)]
    struct CpuRateControl { public uint flags; public uint rate; }

    [StructLayout(LayoutKind.Sequential)]
    struct BasicLimit
    {
        public long perProcessTime, perJobTime;
        public uint flags;
        public UIntPtr minWorkingSet, maxWorkingSet;
        public uint activeProcessLimit;
        public UIntPtr affinity;
        public uint priorityClass, schedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct IoCounters { public ulong a, b, c, d, e, f; }

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimit
    {
        public BasicLimit basic;
        public IoCounters io;
        public UIntPtr processMemory, jobMemory, peakProcess, peakJob;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr attributes);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcess(string? application, string commandLine, IntPtr pa, IntPtr ta, bool inherit, uint flags,
        IntPtr environment, string? directory, ref StartupInfo startup, out ProcessInformation info);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref CpuRateControl info, int size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref ExtendedLimit info, int size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    delegate uint PowerCallback(IntPtr context, uint type, IntPtr setting);
    [StructLayout(LayoutKind.Sequential)]
    struct PowerSubscription { public PowerCallback callback; public IntPtr context; }
    [DllImport("powrprof.dll")] static extern uint PowerSettingRegisterNotification(in Guid setting, uint flags, in PowerSubscription recipient, out IntPtr handle);
    [DllImport("powrprof.dll")] static extern uint PowerSettingUnregisterNotification(IntPtr handle);
    static readonly Guid ConsoleDisplayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");

    /// <summary>The PC's screen now (on, off, dimmed), as Windows tells a new subscriber: Chrome draws a background tab far
    /// less often once it is off, and a screenshot waits for that drawing.</summary>
    public static string ScreenState()
    {
        int state = -1;
        using var told = new ManualResetEventSlim();
        var subscription = new PowerSubscription { callback = (_, _, setting) => { state = Marshal.ReadInt32(setting, 20); told.Set(); return 0; } };
        if (PowerSettingRegisterNotification(ConsoleDisplayState, 2, subscription, out var handle) != 0) return "unknown";
        told.Wait(1000);
        _ = PowerSettingUnregisterNotification(handle);
        GC.KeepAlive(subscription.callback);
        return state switch { 0 => "off", 1 => "on", 2 => "dimmed", _ => "unknown" };
    }
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point point);

    [StructLayout(LayoutKind.Sequential)]
    public struct Point { public int X, Y; }

    public sealed class Desktop(IntPtr handle, string name) : IDisposable
    {
        public string Name { get; } = name;
        public void Dispose() => CloseDesktop(handle);
    }

    /// <summary>An invisible desktop of this session: windows created there never show on, or take focus from, the
    /// person's desktop.</summary>
    public static Desktop CreateHiddenDesktop(string name)
    {
        IntPtr desktop = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000 /* GENERIC_ALL */, IntPtr.Zero);
        if (desktop == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateDesktop");
        return new Desktop(desktop, name);
    }

    /// <summary>Starts a process on that desktop inside a job capped at half of the processors (its children inherit
    /// both), and returns it; the job is closed with the bench (KILL_ON_JOB_CLOSE).</summary>
    public static Started StartOnDesktop(string commandLine, string desktop, string? directory)
    {
        IntPtr job = CreateJobObject(IntPtr.Zero, null);
        if (job == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateJobObject");
        var rate = new CpuRateControl { flags = 0x1 | 0x4 /* ENABLE | HARD_CAP */, rate = 5000 /* 50.00 % */ };
        if (!SetInformationJobObject(job, 15 /* JobObjectCpuRateControlInformation */, ref rate, Marshal.SizeOf<CpuRateControl>()))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "SetInformationJobObject(cpu)");
        var limit = new ExtendedLimit { basic = new BasicLimit { flags = 0x2000 /* KILL_ON_JOB_CLOSE */ } };
        if (!SetInformationJobObject(job, 9 /* JobObjectExtendedLimitInformation */, ref limit, Marshal.SizeOf<ExtendedLimit>()))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "SetInformationJobObject(limit)");
        var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = "WinSta0\\" + desktop };
        const uint suspended = 0x4, noWindow = 0x08000000, unicode = 0x400;
        if (!CreateProcess(null, commandLine, IntPtr.Zero, IntPtr.Zero, false, suspended | noWindow | unicode, IntPtr.Zero, directory, ref startup, out var info))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateProcess");
        if (!AssignProcessToJobObject(job, info.process)) throw new Win32Exception(Marshal.GetLastWin32Error(), "AssignProcessToJobObject");
        ResumeThread(info.thread);
        CloseHandle(info.thread);
        return new Started(info.processId, info.process, job);
    }

    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process, out uint code);

    /// <summary>The worker: its id, whether it ended, its exit code. The job stays open for the life of the host, so
    /// closing the host ends the whole bench tree.</summary>
    public sealed class Started(int id, IntPtr process, IntPtr job)
    {
        public int Id { get; } = id;
        public IntPtr Job { get; } = job;
        public bool HasExited => WaitForSingleObject(process, 0) == 0;
        public int ExitCode => GetExitCodeProcess(process, out uint code) ? (int)code : -1;
    }

    public static int ForegroundProcessId()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint process);
        return (int)process;
    }
}
