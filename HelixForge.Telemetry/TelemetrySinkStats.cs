using System;

namespace HelixForge.Telemetry;

/// <summary>
/// Immutable failure statistics for a single registered telemetry sink.
/// </summary>
public readonly struct TelemetrySinkStats
{
    /// <summary>
    /// Creates a new sink statistics snapshot.
    /// </summary>
    /// <param name="sink">The registered sink.</param>
    /// <param name="failedCount">Number of callbacks that threw for this sink.</param>
    /// <param name="lastFailure">Most recent exception thrown by this sink, or <c>null</c>.</param>
    public TelemetrySinkStats(ITelemetrySink sink, long failedCount, Exception? lastFailure)
    {
        Sink = sink;
        FailedCount = failedCount;
        LastFailure = lastFailure;
    }

    /// <summary>Gets the registered sink.</summary>
    public ITelemetrySink Sink { get; }

    /// <summary>Gets the number of callbacks that threw for this sink.</summary>
    public long FailedCount { get; }

    /// <summary>Gets the most recent exception thrown by this sink, or <c>null</c>.</summary>
    public Exception? LastFailure { get; }
}
