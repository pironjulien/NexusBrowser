using System.Security.Cryptography;

namespace NexusBrowser.Native;

/// <summary>
/// The stable launcher %LOCALAPPDATA%\NexusBrowser\NexusBrowser.exe (launcher\EngineLauncher.cs): the one path the
/// installer declares to the AI clients, so no client configuration ever names a versions\&lt;fingerprint&gt; folder a
/// later update removes (Claude Desktop copied an old configuration into Claude-Data on 16/12/2026). It runs the engine
/// current.json names. A running program cannot be overwritten or deleted, but it can be renamed: the new copy is staged
/// beside it, then swapped in by one ReplaceFile; the running copy becomes NexusBrowser.exe.old-&lt;guid&gt;, removed by
/// a later pass once its session has ended.
/// </summary>
internal static class StableLauncher
{
    public const string FileName = "NexusBrowser.exe";
    private const string AsidePrefix = FileName + ".old-";
    private static readonly int[] TransientErrors = [unchecked((int)0x80070020), unchecked((int)0x80070021), unchecked((int)0x80070005)];

    /// <summary>The launcher shipped with an engine build (scripts\build-native.ps1: launcher\ beside the engine).</summary>
    public static string In(string engineFolder) => Path.Join(engineFolder, "launcher", FileName);

    /// <summary>Puts <paramref name="source"/> at <paramref name="target"/>; true when the file changed. An external,
    /// transient hold (a scanner opening the fresh copy) is waited out, at most 10 s.</summary>
    public static bool Install(string source, string target, Action<TimeSpan> pause)
    {
        if (File.Exists(target) && SameContent(source, target)) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string staged = $"{target}.{Guid.NewGuid():N}.new";
        File.Copy(source, staged);
        File.SetLastWriteTimeUtc(staged, DateTime.UtcNow);  // the copy keeps its source's time: RemoveAside reads this one
        try
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    if (File.Exists(target)) File.Replace(staged, target, Path.Join(Path.GetDirectoryName(target), AsidePrefix + Guid.NewGuid().ToString("N")), ignoreMetadataErrors: true);
                    else File.Move(staged, target);
                    return true;
                }
                catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && TransientErrors.Contains(e.HResult) && attempt < 40)
                {
                    pause(TimeSpan.FromMilliseconds(250));
                }
            }
        }
        finally
        {
            if (File.Exists(staged)) File.Delete(staged);
        }
    }

    /// <summary>Copies set aside (and staged copies an interrupted pass left) that no process runs any more.</summary>
    public static List<string> RemoveAside(string folder)
    {
        var removed = new List<string>();
        if (!Directory.Exists(folder)) return removed;
        foreach (string file in Directory.EnumerateFiles(folder, FileName + ".*").ToList())
        {
            string name = Path.GetFileName(file);
            bool aside = name.StartsWith(AsidePrefix, StringComparison.OrdinalIgnoreCase);
            // A staged copy is left only by an interrupted pass: never one another installer may be swapping in now.
            bool staged = name.EndsWith(".new", StringComparison.OrdinalIgnoreCase) && File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddMinutes(-10);
            if (!aside && !staged) continue;
            try { File.Delete(file); removed.Add(file); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* still running: a later pass */ }
        }
        return removed;
    }

    private static bool SameContent(string a, string b)
    {
        if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
        using var left = File.OpenRead(a);
        using var right = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return SHA256.HashData(left).AsSpan().SequenceEqual(SHA256.HashData(right));
    }
}
