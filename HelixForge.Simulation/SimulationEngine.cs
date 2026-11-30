using System;
using HelixForge.Runtime;

namespace HelixForge.Simulation;

/// <summary>
/// Deterministic, time-step-based simulation coordinator.
/// Advances virtual time and drives registered tickable devices through a
/// multi-rate scheduler. Does not depend on telemetry; observation is via events
/// or <see cref="ITelemetryPublisher"/> injection.
/// </summary>
public sealed class SimulationEngine : IRuntimeBackend
{
    private readonly DeviceRegistry _registry;
    private readonly ITelemetryPublisher? _telemetry;
    private readonly SimulationConfig _config;
    private readonly DeviceUpdateScheduler _scheduler;
    private TimeSpan _currentTime;
    private int _stepCount;

    /// <summary>
    /// Creates a new simulation engine.
    /// </summary>
    /// <param name="registry">Device registry containing all devices to simulate.</param>
    /// <param name="telemetry">Optional telemetry publisher for observation.</param>
    /// <param name="config">Simulation configuration.</param>
    public SimulationEngine(DeviceRegistry registry, ITelemetryPublisher? telemetry, SimulationConfig config)
        : this(registry, telemetry, config, null)
    {
    }

    /// <summary>
    /// Creates a new simulation engine with an optional health monitor.
    /// </summary>
    /// <param name="registry">Device registry containing all devices to simulate.</param>
    /// <param name="telemetry">Optional telemetry publisher for observation.</param>
    /// <param name="config">Simulation configuration.</param>
    /// <param name="healthMonitor">Optional monitor receiving per-device update outcomes.</param>
    public SimulationEngine(
        DeviceRegistry registry,
        ITelemetryPublisher? telemetry,
        SimulationConfig config,
        DeviceHealthMonitor? healthMonitor)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _telemetry = telemetry;
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _currentTime = config.StartTime;
        _scheduler = BuildScheduler(healthMonitor);
    }

    /// <summary>Current simulation time.</summary>
    public TimeSpan CurrentTime => _currentTime;

    /// <summary>Number of steps executed so far.</summary>
    public int StepCount => _stepCount;

    /// <summary>Time step configured for this engine.</summary>
    public TimeSpan TimeStep => _config.TimeStep;

    /// <summary>Fires after each simulation step completes.</summary>
    public event EventHandler<SimulationStepCompletedEventArgs>? StepCompleted;

    /// <summary>
    /// Advances the simulation by one configured time step.
    /// </summary>
    public void Step()
    {
        Step(_config.TimeStep);
    }

    /// <summary>
    /// Advances the simulation by the specified elapsed time.
    /// </summary>
    /// <param name="deltaTime">Elapsed time for this step. Must be greater than zero.</param>
    public void Step(TimeSpan deltaTime)
    {
        if (deltaTime <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "Step time must be greater than zero.");

        _scheduler.Update(deltaTime);
        _currentTime += deltaTime;
        _stepCount++;

        DeviceTelemetryPublisher.Publish(_registry, _telemetry, _currentTime);

        EventHandler<SimulationStepCompletedEventArgs>? handler = StepCompleted;
        if (handler != null)
            handler(this, new SimulationStepCompletedEventArgs(_currentTime, _stepCount, deltaTime));
    }

    /// <summary>
    /// Runs the simulation for the specified duration.
    /// </summary>
    /// <param name="duration">Total simulation time to execute.</param>
    public void Run(TimeSpan duration)
    {
        var endTime = _currentTime + duration;
        int iterationsThisRun = 0;
        while (_currentTime < endTime)
        {
            if (_config.MaxIterations > 0 && iterationsThisRun >= _config.MaxIterations)
                break;
            Step();
            iterationsThisRun++;
        }
    }

    /// <summary>
    /// Runs the simulation for the specified duration with a callback invoked after each step.
    /// </summary>
    /// <param name="duration">Total simulation time to execute.</param>
    /// <param name="onStep">Callback invoked after each step with the current simulation time.</param>
    public void Run(TimeSpan duration, Action<TimeSpan> onStep)
    {
        if (onStep == null)
            throw new ArgumentNullException(nameof(onStep));

        var endTime = _currentTime + duration;
        int iterationsThisRun = 0;
        while (_currentTime < endTime)
        {
            if (_config.MaxIterations > 0 && iterationsThisRun >= _config.MaxIterations)
                break;
            Step();
            iterationsThisRun++;
            onStep(_currentTime);
        }
    }

    /// <summary>
    /// Resets the simulation engine and all registered devices to their initial state.
    /// </summary>
    public void Reset()
    {
        _currentTime = _config.StartTime;
        _stepCount = 0;
        _scheduler.Reset();

        var devices = _registry.GetAllDevices();
        for (int i = 0; i < devices.Count; i++)
            devices[i].Reset();
    }

    private DeviceUpdateScheduler BuildScheduler(DeviceHealthMonitor? healthMonitor)
    {
        var scheduler = new DeviceUpdateScheduler(_config.ErrorPolicy, healthMonitor);
        IReadOnlyList<IDevice> devices = _registry.GetAllDevices();

        for (int i = 0; i < devices.Count; i++)
        {
            IDevice device = devices[i];
            if (!(device is ITickable tickable))
                continue;

            TimeSpan interval = _config.DeviceUpdateIntervals.TryGetValue(device.DeviceId, out TimeSpan configured)
                ? configured
                : _config.TimeStep;
            scheduler.Add(device.DeviceId, interval, tickable.Update);
        }

        return scheduler;
    }
}
