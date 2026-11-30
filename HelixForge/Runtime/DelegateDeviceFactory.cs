using System;

namespace HelixForge.Runtime;

/// <summary>
/// <see cref="IDeviceFactory"/> that delegates creation to a function.
/// </summary>
public sealed class DelegateDeviceFactory : IDeviceFactory
{
    private readonly Func<DeviceRegistry, IDevice>? _createWithRegistry;
    private readonly Func<IDevice>? _create;

    /// <summary>
    /// Creates a factory that can resolve other devices from the registry.
    /// </summary>
    /// <param name="deviceId">Device identifier the factory is expected to create.</param>
    /// <param name="create">Creation delegate.</param>
    public DelegateDeviceFactory(string deviceId, Func<DeviceRegistry, IDevice> create)
    {
        DeviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
        _createWithRegistry = create ?? throw new ArgumentNullException(nameof(create));
    }

    /// <summary>
    /// Creates a factory that does not need registry access.
    /// </summary>
    /// <param name="deviceId">Device identifier the factory is expected to create.</param>
    /// <param name="create">Creation delegate.</param>
    public DelegateDeviceFactory(string deviceId, Func<IDevice> create)
    {
        DeviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
        _create = create ?? throw new ArgumentNullException(nameof(create));
    }

    /// <inheritdoc />
    public string DeviceId { get; }

    /// <inheritdoc />
    public IDevice Create(DeviceRegistry registry)
    {
        if (registry == null)
            throw new ArgumentNullException(nameof(registry));

        IDevice device = _createWithRegistry != null
            ? _createWithRegistry(registry)
            : _create!();

        return device ?? throw new InvalidOperationException($"Factory for device '{DeviceId}' returned null.");
    }
}
