using System;
using HelixForge.Runtime;

namespace HelixForge.Hardware;

/// <summary>
/// Runtime backend for real hardware. Updates tickable drivers and publishes the
/// same telemetry snapshot as the simulation backend.
/// </summary>
public sealed class HardwareRuntimeBackend : IRuntimeBackend
{
    private readonly DeviceRegistry _registry;
    private readonly ITelemetryPublisher? _telemetry;
    private readonly HardwareRuntimeOptions _options;
    private readonly DeviceUpdateScheduler _scheduler;
    private TimeSpan _currentTime;
    private int _stepCount;

    /// <summary>
    /// Creates a hardware runtime backend.
    /// </summary>
    /// <param name="registry">Registry containing the hardware devices.</param>
    /// <param name="telemetry">Optional telemetry publisher.</param>
    /// <param name="options">Backend options.</param>
    /// <param name="healthMonitor">Optional monitor receiving per-device update outcomes.</param>
    public HardwareRuntimeBackend(
        DeviceRegistry registry,
        ITelemetryPublisher? telemetry,
        HardwareRuntimeOptions options,
        DeviceHealthMonitor? healthMonitor = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _telemetry = telemetry;
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _scheduler = BuildScheduler(healthMonitor);
    }

    /// <inheritdoc />
    public TimeSpan CurrentTime => _currentTime;

    /// <inheritdoc />
    public TimeSpan TimeStep => _options.TimeStep;

    /// <inheritdoc />
    public int StepCount => _stepCount;

    /// <inheritdoc />
    public void Step(TimeSpan deltaTime)
    {
        if (deltaTime <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "Step time must be greater than zero.");

        _scheduler.Update(deltaTime);
        _currentTime += deltaTime;
        _stepCount++;

        DeviceTelemetryPublisher.Publish(_registry, _telemetry, _currentTime);
    }

    /// <inheritdoc />
    public void Reset()
    {
        _currentTime = TimeSpan.Zero;
        _stepCount = 0;
        _scheduler.Reset();

        var devices = _registry.GetAllDevices();
        for (int i = 0; i < devices.Count; i++)
            devices[i].Reset();
    }

    private DeviceUpdateScheduler BuildScheduler(DeviceHealthMonitor? healthMonitor)
    {
        var scheduler = new DeviceUpdateScheduler(_options.ErrorPolicy, healthMonitor);
        IReadOnlyList<IDevice> devices = _registry.GetAllDevices();

        for (int i = 0; i < devices.Count; i++)
        {
            IDevice device = devices[i];
            if (!(device is ITickable tickable))
                continue;

            TimeSpan interval = _options.DeviceUpdateIntervals.TryGetValue(device.DeviceId, out TimeSpan configured)
                ? configured
                : _options.TimeStep;
            scheduler.Add(device.DeviceId, interval, tickable.Update);
        }

        return scheduler;
    }
}
