using System;

namespace HelixForge.Telemetry;

/// <summary>
/// Handle for an in-process telemetry subscription. Disposing the handle stops
/// delivery. Subscriptions receive live events only; no history is retained.
/// </summary>
public interface ITelemetrySubscription : IDisposable
{
    /// <summary>
    /// Gets a value indicating whether this subscription still receives events.
    /// </summary>
    bool IsActive { get; }

    /// <summary>
    /// Gets the number of callbacks that threw while handling events for this subscription.
    /// </summary>
    long FailedCount { get; }

    /// <summary>
    /// Gets the most recent exception thrown by the subscription handler, or <c>null</c>.
    /// </summary>
    Exception? LastFailure { get; }
}
