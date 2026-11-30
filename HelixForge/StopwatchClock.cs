using System;
using System.Diagnostics;

namespace HelixForge;

/// <summary>
/// Default <see cref="IClock"/> backed by a running <see cref="Stopwatch"/>.
/// </summary>
public sealed class StopwatchClock : IClock
{
    private readonly Stopwatch _stopwatch;

    /// <summary>
    /// Creates a stopwatch-backed clock and starts it immediately.
    /// </summary>
    public StopwatchClock()
    {
        _stopwatch = Stopwatch.StartNew();
    }

    /// <inheritdoc />
    public TimeSpan Elapsed => _stopwatch.Elapsed;
}
