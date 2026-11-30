using System;

namespace HelixForge;

/// <summary>
/// Monotonic time source used by hardware drivers and the runtime host.
/// Implementations must never move backwards.
/// </summary>
public interface IClock
{
    /// <summary>
    /// Gets the total elapsed time since the clock was created.
    /// </summary>
    TimeSpan Elapsed { get; }
}
