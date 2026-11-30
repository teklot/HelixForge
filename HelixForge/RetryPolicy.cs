using System;

namespace HelixForge;

/// <summary>
/// Bounded retry policy used by drivers and callers that need a deterministic
/// number of attempts without a background reconnect thread.
/// </summary>
public sealed class RetryPolicy
{
    private int _maxAttempts = 1;
    private TimeSpan _delay = TimeSpan.Zero;

    /// <summary>
    /// Creates a retry policy.
    /// </summary>
    public RetryPolicy()
    {
    }

    /// <summary>
    /// Creates a retry policy with the specified attempt count and delay.
    /// </summary>
    /// <param name="maxAttempts">Total attempts including the first one. Must be at least 1.</param>
    /// <param name="delay">Delay between attempts. Must be non-negative.</param>
    public RetryPolicy(int maxAttempts, TimeSpan delay)
    {
        MaxAttempts = maxAttempts;
        Delay = delay;
    }

    /// <summary>
    /// Gets or sets the total number of attempts, including the first one.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is less than 1.</exception>
    public int MaxAttempts
    {
        get => _maxAttempts;
        set
        {
            if (value < 1)
                throw new ArgumentOutOfRangeException(nameof(value), "At least one attempt is required.");
            _maxAttempts = value;
        }
    }

    /// <summary>
    /// Gets or sets the delay between attempts.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative.</exception>
    public TimeSpan Delay
    {
        get => _delay;
        set
        {
            if (value < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(value), "Delay cannot be negative.");
            _delay = value;
        }
    }
}
