using System;

namespace HelixForge;

/// <summary>
/// Immutable snapshot of a device's health.
/// </summary>
public readonly struct DeviceHealthSnapshot : IEquatable<DeviceHealthSnapshot>
{
    /// <summary>
    /// Creates a health snapshot.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="state">Current health state.</param>
    /// <param name="lastError">Last recorded error message, or <c>null</c>.</param>
    /// <param name="retryCount">Number of retries recorded for the device.</param>
    /// <param name="timestamp">Time at which the snapshot state was recorded.</param>
    public DeviceHealthSnapshot(
        string deviceId,
        DeviceHealthState state,
        string? lastError,
        int retryCount,
        TimeSpan timestamp)
    {
        DeviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
        State = state;
        LastError = lastError;
        RetryCount = retryCount;
        Timestamp = timestamp;
    }

    /// <summary>Gets the unique device identifier.</summary>
    public string DeviceId { get; }

    /// <summary>Gets the current health state.</summary>
    public DeviceHealthState State { get; }

    /// <summary>Gets the last recorded error message, or <c>null</c> when healthy.</summary>
    public string? LastError { get; }

    /// <summary>Gets the number of retries recorded for the device.</summary>
    public int RetryCount { get; }

    /// <summary>Gets the time at which the snapshot state was recorded.</summary>
    public TimeSpan Timestamp { get; }

    /// <summary>Creates an unknown-health snapshot for a device.</summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <returns>A snapshot with <see cref="DeviceHealthState.Unknown"/>.</returns>
    public static DeviceHealthSnapshot Unknown(string deviceId)
    {
        return new DeviceHealthSnapshot(deviceId, DeviceHealthState.Unknown, null, 0, TimeSpan.Zero);
    }

    /// <inheritdoc />
    public bool Equals(DeviceHealthSnapshot other)
    {
        return DeviceId == other.DeviceId
            && State == other.State
            && LastError == other.LastError
            && RetryCount == other.RetryCount
            && Timestamp == other.Timestamp;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is DeviceHealthSnapshot other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            int hash = DeviceId.GetHashCode();
            hash = (hash * 397) ^ (int)State;
            hash = (hash * 397) ^ (LastError?.GetHashCode() ?? 0);
            hash = (hash * 397) ^ RetryCount;
            hash = (hash * 397) ^ Timestamp.GetHashCode();
            return hash;
        }
    }

    /// <summary>Determines whether two snapshots are equal.</summary>
    /// <param name="left">Left snapshot.</param>
    /// <param name="right">Right snapshot.</param>
    /// <returns>True when all fields match.</returns>
    public static bool operator ==(DeviceHealthSnapshot left, DeviceHealthSnapshot right) => left.Equals(right);

    /// <summary>Determines whether two snapshots are different.</summary>
    /// <param name="left">Left snapshot.</param>
    /// <param name="right">Right snapshot.</param>
    /// <returns>True when any field differs.</returns>
    public static bool operator !=(DeviceHealthSnapshot left, DeviceHealthSnapshot right) => !left.Equals(right);
}
