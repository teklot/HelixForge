using System;

namespace HelixForge;

/// <summary>
/// Deterministic <see cref="IClock"/> advanced explicitly by tests or simulation code.
/// </summary>
public sealed class ManualClock : IClock
{
    private TimeSpan _elapsed;

    /// <summary>
    /// Creates a manual clock at the specified elapsed time.
    /// </summary>
    /// <param name="start">Initial elapsed time. Defaults to zero.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="start"/> is negative.</exception>
    public ManualClock(TimeSpan start = default)
    {
        if (start < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(start), "Elapsed time cannot be negative.");

        _elapsed = start;
    }

    /// <inheritdoc />
    public TimeSpan Elapsed => _elapsed;

    /// <summary>
    /// Advances the clock by the specified duration.
    /// </summary>
    /// <param name="duration">Non-negative duration to add.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="duration"/> is negative.</exception>
    public void Advance(TimeSpan duration)
    {
        if (duration < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(duration), "Duration cannot be negative.");

        _elapsed += duration;
    }

    /// <summary>
    /// Sets the elapsed time to an absolute value.
    /// </summary>
    /// <param name="elapsed">Non-negative elapsed time.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="elapsed"/> is negative.</exception>
    public void Set(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(elapsed), "Elapsed time cannot be negative.");

        _elapsed = elapsed;
    }
}
