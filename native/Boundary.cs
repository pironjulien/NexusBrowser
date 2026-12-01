namespace NexusBrowser.Native;

/// <summary>Exception filter of the boundaries (host, connection, request, step, best-effort shutdown): every failure is
/// reported or contained there, except the fatal ones the process cannot recover from, which must still end it.</summary>
/// <summary>A value read at most once per period (seconds of the given monotonic clock), thread-safe.</summary>
internal sealed class TimedValue<T>(Func<T> read, double seconds, Func<double> clock)
{
    private readonly Lock _lock = new();
    private double _until = double.NegativeInfinity;
    private T _value = default!;

    public T Value
    {
        get
        {
            lock (_lock)
            {
                double now = clock();
                if (now >= _until) { _value = read(); _until = now + seconds; }
                return _value;
            }
        }
    }
}

public static class Boundary
{
    public static bool Recoverable(Exception error) => error is not (OutOfMemoryException or InsufficientExecutionStackException);
}
