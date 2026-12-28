using System;
using System.Collections.Generic;

namespace HelixForge;

/// <summary>
/// Central registry for device lookup by ID and type.
/// Populated at system startup; used for device resolution.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Thread-safety contract:</strong> registration and unregistration are
/// composition-time operations and must be completed before the runtime loop starts.
/// Reads (<see cref="GetById"/>, <see cref="GetByType{T}"/>,
/// <see cref="GetAllByType{T}"/>, <see cref="GetAllImplementing{T}"/>,
/// <see cref="GetAllDevices"/>, <see cref="Contains"/>, <see cref="Count"/>) are safe
/// to call concurrently from readers once composition has finished; typed lookups
/// return cached snapshot arrays that are invalidated by later registration changes
/// and must not be mutated. Do not register or unregister while readers are active.
/// </para>
/// <para>
/// Matching uses runtime <c>is T</c> checks over the registration-order list rather
/// than <see cref="Type.GetInterfaces"/>, so capability lookups are trimming- and
/// Native AOT-safe without requiring root annotations on dynamically loaded types.
/// </para>
/// </remarks>
public sealed class DeviceRegistry
{
    private readonly Dictionary<string, IDevice> _devicesById = new Dictionary<string, IDevice>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Type, object> _typeSnapshots = new Dictionary<Type, object>();
    private readonly List<IDevice> _registrationOrder = new List<IDevice>();

    /// <summary>
    /// Gets the total number of registered devices.
    /// </summary>
    public int Count => _devicesById.Count;

    /// <summary>
    /// Registers a device in the registry. Call during composition, before the runtime loop starts.
    /// </summary>
    /// <param name="device">The device to register.</param>
    /// <exception cref="ArgumentNullException">Thrown when device is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when a device with the same ID is already registered.
    /// </exception>
    public void Register(IDevice device)
    {
        if (device == null)
            throw new ArgumentNullException(nameof(device));

        if (_devicesById.ContainsKey(device.DeviceId))
            throw new InvalidOperationException($"A device with ID '{device.DeviceId}' is already registered.");

        _devicesById[device.DeviceId] = device;
        _registrationOrder.Add(device);
        _typeSnapshots.Clear();
    }

    /// <summary>
    /// Unregisters a device by its ID. Call during composition, before the runtime loop starts.
    /// </summary>
    /// <param name="deviceId">The device ID to remove.</param>
    /// <returns>True if the device was found and removed.</returns>
    public bool Unregister(string deviceId)
    {
        if (!_devicesById.TryGetValue(deviceId, out var device))
            return false;

        _devicesById.Remove(deviceId);
        _registrationOrder.Remove(device);
        _typeSnapshots.Clear();
        return true;
    }

    /// <summary>
    /// Retrieves a device by its unique ID.
    /// </summary>
    /// <param name="deviceId">The device ID.</param>
    /// <returns>The device, or null if not found.</returns>
    public IDevice? GetById(string deviceId)
    {
        _devicesById.TryGetValue(deviceId, out var device);
        return device;
    }

    /// <summary>
    /// Retrieves the first device matching the specified type.
    /// </summary>
    /// <typeparam name="T">The device interface or concrete type.</typeparam>
    /// <returns>The first matching device, or null if none found.</returns>
    public T? GetByType<T>() where T : class, IDevice
    {
        T[] matches = GetAllImplementing<T>();
        return matches.Length > 0 ? matches[0] : null;
    }

    /// <summary>
    /// Retrieves all devices matching the specified type.
    /// </summary>
    /// <typeparam name="T">The device interface or concrete type.</typeparam>
    /// <returns>A cached snapshot array of matching devices (empty if none found).</returns>
    /// <remarks>
    /// Registration and unregistration are expected during composition, before the
    /// runtime loop starts. The returned array is a snapshot invalidated by later
    /// registration changes; it must not be mutated.
    /// </remarks>
    public T[] GetAllByType<T>() where T : class, IDevice
    {
        return GetAllImplementing<T>();
    }

    /// <summary>
    /// Retrieves all registered devices that implement the specified type, including
    /// non-device capability interfaces such as <see cref="ITickable"/>.
    /// </summary>
    /// <typeparam name="T">The interface or concrete type to match.</typeparam>
    /// <returns>A cached snapshot array in registration order (empty if none found).</returns>
    /// <remarks>
    /// Registration and unregistration are expected during composition, before the
    /// runtime loop starts. The returned array is a snapshot invalidated by later
    /// registration changes; it must not be mutated.
    /// </remarks>
    public T[] GetAllImplementing<T>() where T : class
    {
        if (_typeSnapshots.TryGetValue(typeof(T), out var cached))
            return (T[])cached;

        int count = 0;
        for (int i = 0; i < _registrationOrder.Count; i++)
        {
            if (_registrationOrder[i] is T)
                count++;
        }

        if (count == 0)
        {
            _typeSnapshots[typeof(T)] = Array.Empty<T>();
            return Array.Empty<T>();
        }

        var snapshot = new T[count];
        int index = 0;
        for (int i = 0; i < _registrationOrder.Count; i++)
        {
            if (_registrationOrder[i] is T match)
                snapshot[index++] = match;
        }

        _typeSnapshots[typeof(T)] = snapshot;
        return snapshot;
    }

    /// <summary>
    /// Gets all registered devices in registration order.
    /// </summary>
    /// <returns>A snapshot of all registered devices in registration order.</returns>
    public IReadOnlyList<IDevice> GetAllDevices()
    {
        return new List<IDevice>(_registrationOrder).AsReadOnly();
    }

    /// <summary>
    /// Checks whether a device with the specified ID is registered.
    /// </summary>
    /// <param name="deviceId">The device ID.</param>
    /// <returns>True if the device is registered.</returns>
    public bool Contains(string deviceId)
    {
        return _devicesById.ContainsKey(deviceId);
    }
}
