using System;

namespace HelixForge.Telemetry;

/// <summary>
/// Composite key identifying a single latest-value slot on the telemetry bus.
/// </summary>
internal readonly struct TelemetryKey : IEquatable<TelemetryKey>
{
    public TelemetryKey(string deviceId, string metricName)
    {
        DeviceId = deviceId;
        MetricName = metricName;
    }

    public string DeviceId { get; }

    public string MetricName { get; }

    /// <inheritdoc />
    public bool Equals(TelemetryKey other)
    {
        return string.Equals(DeviceId, other.DeviceId, StringComparison.Ordinal)
            && string.Equals(MetricName, other.MetricName, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is TelemetryKey other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + (DeviceId?.GetHashCode() ?? 0);
            hash = hash * 31 + (MetricName?.GetHashCode() ?? 0);
            return hash;
        }
    }
}
