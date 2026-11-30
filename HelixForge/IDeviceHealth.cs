namespace HelixForge;

/// <summary>
/// Optional interface implemented by devices that can report health and run a
/// lightweight self-test. Devices are not required to implement it.
/// </summary>
public interface IDeviceHealth
{
    /// <summary>
    /// Gets the latest health snapshot for this device.
    /// </summary>
    DeviceHealthSnapshot Health { get; }

    /// <summary>
    /// Runs a lightweight, side-effect-free check of the device.
    /// </summary>
    /// <returns>True when the device responds as expected; otherwise false.</returns>
    bool SelfTest();
}
