namespace HelixForge.Runtime;

/// <summary>
/// Determines how the runtime reacts when a device update throws.
/// </summary>
public enum DeviceErrorPolicy
{
    /// <summary>Rethrow immediately and stop the run.</summary>
    FailFast = 0,

    /// <summary>Record the failure, mark the device unhealthy, and continue other devices.</summary>
    IsolateAndContinue = 1
}
