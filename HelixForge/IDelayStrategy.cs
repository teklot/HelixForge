using System;

namespace HelixForge;

/// <summary>
/// Abstraction over waiting so run loops and driver arming can be tested without
/// wall-clock delays.
/// </summary>
public interface IDelayStrategy
{
    /// <summary>
    /// Waits for the specified duration.
    /// </summary>
    /// <param name="duration">Duration to wait. Non-positive values return immediately.</param>
    void Wait(TimeSpan duration);
}
