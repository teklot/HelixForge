using System;
using System.Collections.Generic;

namespace HelixForge.Runtime;

/// <summary>
/// Resolves a device set for <see cref="ExecutionMode.Simulation"/> or
/// <see cref="ExecutionMode.Real"/> from one configuration.
/// </summary>
public sealed class DeviceComposition
{
    private readonly List<Entry> _entries = new List<Entry>();

    /// <summary>
    /// Creates a composition for the specified execution mode.
    /// </summary>
    /// <param name="mode">Execution mode used by <see cref="Build"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the mode is not defined.</exception>
    public DeviceComposition(ExecutionMode mode)
    {
        if (mode != ExecutionMode.Simulation && mode != ExecutionMode.Real)
            throw new ArgumentOutOfRangeException(nameof(mode), "Unknown execution mode.");

        Mode = mode;
    }

    /// <summary>
    /// Gets the execution mode this composition resolves.
    /// </summary>
    public ExecutionMode Mode { get; }

    /// <summary>
    /// Gets the number of registered device slots.
    /// </summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Registers a device that has separate simulation and hardware factories.
    /// </summary>
    /// <param name="simulationFactory">Factory used in <see cref="ExecutionMode.Simulation"/>.</param>
    /// <param name="hardwareFactory">Factory used in <see cref="ExecutionMode.Real"/>.</param>
    public void Add(IDeviceFactory simulationFactory, IDeviceFactory hardwareFactory)
    {
        if (simulationFactory == null)
            throw new ArgumentNullException(nameof(simulationFactory));
        if (hardwareFactory == null)
            throw new ArgumentNullException(nameof(hardwareFactory));

        _entries.Add(new Entry
        {
            SimulationFactory = simulationFactory,
            HardwareFactory = hardwareFactory
        });
    }

    /// <summary>
    /// Registers a device that exists only in simulation mode.
    /// </summary>
    /// <param name="simulationFactory">Factory used in <see cref="ExecutionMode.Simulation"/>.</param>
    public void AddSimulationOnly(IDeviceFactory simulationFactory)
    {
        if (simulationFactory == null)
            throw new ArgumentNullException(nameof(simulationFactory));

        _entries.Add(new Entry { SimulationFactory = simulationFactory });
    }

    /// <summary>
    /// Registers a device that exists only in real-hardware mode.
    /// </summary>
    /// <param name="hardwareFactory">Factory used in <see cref="ExecutionMode.Real"/>.</param>
    public void AddHardwareOnly(IDeviceFactory hardwareFactory)
    {
        if (hardwareFactory == null)
            throw new ArgumentNullException(nameof(hardwareFactory));

        _entries.Add(new Entry { HardwareFactory = hardwareFactory });
    }

    /// <summary>
    /// Registers a device that is identical in both execution modes.
    /// </summary>
    /// <param name="factory">Factory used in both modes.</param>
    public void AddShared(IDeviceFactory factory)
    {
        if (factory == null)
            throw new ArgumentNullException(nameof(factory));

        _entries.Add(new Entry { SimulationFactory = factory, HardwareFactory = factory });
    }

    /// <summary>
    /// Creates every device selected for the configured mode and registers it.
    /// Devices are created and initialized in registration order.
    /// </summary>
    /// <param name="registry">Registry to populate.</param>
    /// <param name="initialize">True to initialize each device after registration.</param>
    /// <returns>The created devices in registration order.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when a device has no factory for the selected mode or a duplicate identifier is found.
    /// </exception>
    public IReadOnlyList<IDevice> Build(DeviceRegistry registry, bool initialize = true)
    {
        if (registry == null)
            throw new ArgumentNullException(nameof(registry));

        var selected = new List<IDeviceFactory>(_entries.Count);
        var identifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < _entries.Count; i++)
        {
            IDeviceFactory? factory = _entries[i].Select(Mode);
            if (factory == null)
                continue;

            if (!identifiers.Add(factory.DeviceId))
                throw new InvalidOperationException(
                    $"Device ID '{factory.DeviceId}' is registered more than once in the composition.");
            selected.Add(factory);
        }

        var created = new List<IDevice>(selected.Count);
        try
        {
            for (int i = 0; i < selected.Count; i++)
            {
                IDeviceFactory factory = selected[i];
                IDevice device = factory.Create(registry);
                created.Add(device);

                if (!string.Equals(device.DeviceId, factory.DeviceId, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(
                        $"Factory for '{factory.DeviceId}' created a device with ID '{device.DeviceId}'.");

                registry.Register(device);
            }

            if (initialize)
            {
                for (int i = 0; i < created.Count; i++)
                    created[i].Initialize();
            }

            return created;
        }
        catch
        {
            DisposeCreated(registry, created);
            throw;
        }
    }

    private static void DisposeCreated(DeviceRegistry registry, List<IDevice> created)
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            IDevice device = created[i];
            try
            {
                registry.Unregister(device.DeviceId);
            }
            catch
            {
                // Preserve the original failure.
            }

            try
            {
                device.Dispose();
            }
            catch
            {
                // Preserve the original failure.
            }
        }
    }

    private sealed class Entry
    {
        public IDeviceFactory? SimulationFactory { get; set; }

        public IDeviceFactory? HardwareFactory { get; set; }

        public IDeviceFactory? Select(ExecutionMode mode)
        {
            return mode == ExecutionMode.Simulation ? SimulationFactory : HardwareFactory;
        }
    }
}
