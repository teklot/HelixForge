using System;

namespace HelixForge.Hardware.Drivers;

/// <summary>
/// Limits how quickly a normalized throttle can change over time.
/// </summary>
public sealed class ThrottleSlewLimiter
{
    /// <summary>
    /// Creates a slew limiter.
    /// </summary>
    /// <param name="maxRatePerSecond">Maximum normalized throttle change per second. Must be finite and greater than zero.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the rate is not finite or is not positive.</exception>
    public ThrottleSlewLimiter(double maxRatePerSecond)
    {
        if (double.IsNaN(maxRatePerSecond) || double.IsInfinity(maxRatePerSecond) || maxRatePerSecond <= 0.0)
            throw new ArgumentOutOfRangeException(nameof(maxRatePerSecond), "Slew rate must be finite and greater than zero.");

        MaxRatePerSecond = maxRatePerSecond;
    }

    /// <summary>
    /// Gets the maximum normalized throttle change per second.
    /// </summary>
    public double MaxRatePerSecond { get; }

    /// <summary>
    /// Advances a throttle value toward a target without exceeding the configured rate.
    /// </summary>
    /// <param name="current">Current output throttle.</param>
    /// <param name="target">Requested throttle.</param>
    /// <param name="deltaTime">Elapsed time since the previous update.</param>
    /// <returns>The limited throttle value.</returns>
    public double Step(double current, double target, TimeSpan deltaTime)
    {
        if (deltaTime <= TimeSpan.Zero)
            return current;

        double maxDelta = MaxRatePerSecond * deltaTime.TotalSeconds;
        double difference = target - current;

        if (difference > maxDelta)
            return current + maxDelta;
        if (difference < -maxDelta)
            return current - maxDelta;
        return target;
    }
}
