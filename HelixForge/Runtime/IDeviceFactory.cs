using System;

namespace HelixForge.Runtime;

/// <summary>
/// Creates one device instance. Factories are resolved per execution mode so a
/// single composition can describe both simulation and real hardware.
/// </summary>
public interface IDeviceFactory
{
    /// <summary>
    /// Gets the device identifier the factory is expected to create.
    /// </summary>
    string DeviceId { get; }

    /// <summary>
    /// Creates the device.
    /// </summary>
    /// <param name="registry">
    /// Registry containing devices created earlier in the same composition. Factories may use it
    /// to resolve dependencies such as current consumers.
    /// </param>
    /// <returns>The created device. Ownership transfers to the composition.</returns>
    IDevice Create(DeviceRegistry registry);
}
