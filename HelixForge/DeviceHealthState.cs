namespace HelixForge;

/// <summary>
/// Health classification reported by a device.
/// </summary>
public enum DeviceHealthState
{
    /// <summary>No health information has been recorded yet.</summary>
    Unknown = 0,

    /// <summary>The device is operating normally.</summary>
    Healthy = 1,

    /// <summary>The device recovered from a transient failure but may not be fully reliable.</summary>
    Degraded = 2,

    /// <summary>The device failed and a retry budget was exhausted.</summary>
    Faulted = 3
}
