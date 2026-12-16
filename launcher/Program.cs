namespace NexusBrowser.Launcher;

internal static class Program
{
    // Entry point only: the logic is in EngineLauncher.cs, which the tests compile on their own.
    private static int Main(string[] args) => EngineLauncher.Run(args);
}
