using System;
using System.Collections.Generic;

namespace HelixForge;

/// <summary>
/// <see cref="IDelayStrategy"/> that records requested delays instead of blocking,
/// making pacing and arming behaviour deterministic in tests.
/// </summary>
public sealed class ManualDelayStrategy : IDelayStrategy
{
    private readonly List<TimeSpan> _delays = new List<TimeSpan>();
    private TimeSpan _totalWaited;

    /// <summary>
    /// Gets the requested delays in call order.
    /// </summary>
    public IReadOnlyList<TimeSpan> Delays => _delays;

    /// <summary>
    /// Gets the number of recorded waits.
    /// </summary>
    public int WaitCount => _delays.Count;

    /// <summary>
    /// Gets the sum of all recorded delays.
    /// </summary>
    public TimeSpan TotalWaited => _totalWaited;

    /// <inheritdoc />
    public void Wait(TimeSpan duration)
    {
        _delays.Add(duration);
        if (duration > TimeSpan.Zero)
            _totalWaited += duration;
    }

    /// <summary>
    /// Clears all recorded delays.
    /// </summary>
    public void Clear()
    {
        _delays.Clear();
        _totalWaited = TimeSpan.Zero;
    }
}
