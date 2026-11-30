using System;

namespace HelixForge.Runtime;

/// <summary>
/// Configuration for <see cref="RuntimeHost"/>.
/// </summary>
public sealed class RuntimeHostOptions
{
    /// <summary>
    /// Gets or sets the total run duration. <c>null</c> runs without a duration limit.
    /// </summary>
    public TimeSpan? Duration { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of steps per <see cref="RuntimeHost.Run"/> call.
    /// Zero means unlimited.
    /// </summary>
    public int MaxSteps { get; set; }

    /// <summary>
    /// Gets or sets whether each step waits for wall-clock time before executing.
    /// Enable for hardware; leave disabled for deterministic simulation.
    /// </summary>
    public bool PaceWithWallClock { get; set; }

    /// <summary>
    /// Gets or sets how backend-level step failures are handled.
    /// Per-device failures are handled by the backend's device error policy.
    /// </summary>
    public DeviceErrorPolicy ErrorPolicy { get; set; } = DeviceErrorPolicy.FailFast;

    /// <summary>
    /// Gets or sets the delay strategy used for wall-clock pacing.
    /// Defaults to <see cref="ThreadDelayStrategy"/>.
    /// </summary>
    public IDelayStrategy? DelayStrategy { get; set; }
}
