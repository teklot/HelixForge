using System;

namespace HelixForge.Hardware.Drivers;

/// <summary>
/// Servo actuator on one channel of a PCA9685 PWM controller. Angles are mapped
/// linearly to pulse widths and slew-limited per <see cref="Update"/>.
/// </summary>
public sealed class Pca9685ServoDevice : IServoDevice, ITickable, IDeviceHealth
{
    private readonly Pca9685Controller _controller;
    private readonly bool _ownsController;
    private readonly Pca9685ServoConfig _config;
    private readonly IClock _clock;
    private readonly DeviceHealthTracker _health;
    private double _currentAngle;
    private double _targetAngle;

    /// <summary>
    /// Creates a servo on a shared PCA9685 controller. The controller is not disposed by the servo.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="controller">Shared controller that owns the PWM channel.</param>
    /// <param name="config">Optional servo configuration.</param>
    /// <param name="clock">Optional clock used for health tracking.</param>
    public Pca9685ServoDevice(
        string deviceId,
        Pca9685Controller controller,
        Pca9685ServoConfig? config = null,
        IClock? clock = null)
    {
        DeviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _config = config ?? new Pca9685ServoConfig();
        _config.Validate();
        _clock = clock ?? new StopwatchClock();
        _health = new DeviceHealthTracker(DeviceId, _clock);
        _currentAngle = _config.InitialAngle;
        _targetAngle = _config.InitialAngle;
    }

    /// <summary>
    /// Creates a servo on a controller that this device creates and owns.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="busId">I2C bus ID (typically 1 on Raspberry Pi).</param>
    /// <param name="config">Optional servo configuration.</param>
    /// <param name="controllerConfig">Optional controller configuration.</param>
    /// <param name="clock">Optional clock used for health tracking.</param>
    public Pca9685ServoDevice(
        string deviceId,
        int busId,
        Pca9685ServoConfig? config = null,
        Pca9685Config? controllerConfig = null,
        IClock? clock = null)
    {
        DeviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
        _controller = new Pca9685Controller(busId, controllerConfig);
        _ownsController = true;
        _config = config ?? new Pca9685ServoConfig();
        _config.Validate();
        _clock = clock ?? new StopwatchClock();
        _health = new DeviceHealthTracker(DeviceId, _clock);
        _currentAngle = _config.InitialAngle;
        _targetAngle = _config.InitialAngle;
    }

    /// <inheritdoc/>
    public string DeviceId { get; }

    /// <inheritdoc/>
    public bool IsInitialized { get; private set; }

    /// <inheritdoc/>
    public bool IsActive => IsInitialized;

    /// <inheritdoc/>
    public double Angle => _currentAngle;

    /// <inheritdoc/>
    public double TargetAngle => _targetAngle;

    /// <inheritdoc/>
    public DeviceHealthSnapshot Health => _health.Snapshot;

    /// <inheritdoc/>
    public void Initialize()
    {
        if (IsInitialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is already initialized.");

        try
        {
            _controller.Initialize();
            _currentAngle = _config.InitialAngle;
            _targetAngle = _config.InitialAngle;
            WritePulse();
            IsInitialized = true;
            _health.MarkHealthy();
        }
        catch (Exception ex)
        {
            _health.MarkFaulted(ex.Message);
            throw;
        }
    }

    /// <inheritdoc/>
    public void SetAngle(double degrees)
    {
        if (!IsInitialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is not initialized.");

        _targetAngle = Clamp(degrees, _config.MinAngle, _config.MaxAngle);
    }

    /// <inheritdoc/>
    public void Update(TimeSpan deltaTime)
    {
        if (!IsInitialized)
            return;

        double maxTravel = _config.SlewRate * deltaTime.TotalSeconds;
        double delta = _targetAngle - _currentAngle;
        delta = Clamp(delta, -maxTravel, maxTravel);
        _currentAngle += delta;

        try
        {
            WritePulse();
            _health.MarkHealthy();
        }
        catch (Exception ex)
        {
            _health.MarkDegraded(ex.Message);
            throw;
        }
    }

    /// <inheritdoc/>
    public void Reset()
    {
        _currentAngle = _config.InitialAngle;
        _targetAngle = _config.InitialAngle;
        if (IsInitialized)
            WritePulse();
    }

    /// <inheritdoc/>
    public bool SelfTest()
    {
        if (!IsInitialized)
            return false;

        try
        {
            WritePulse();
            _health.MarkHealthy();
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_ownsController)
            _controller.Dispose();

        IsInitialized = false;
        _health.Reset();
    }

    private void WritePulse()
    {
        double fraction = (_currentAngle - _config.MinAngle) / (_config.MaxAngle - _config.MinAngle);
        double pulse = _config.MinPulseMicroseconds
            + (fraction * (_config.MaxPulseMicroseconds - _config.MinPulseMicroseconds));
        _controller.SetPulseMicroseconds(_config.Channel, pulse);
    }

    private static double Clamp(double value, double min, double max) =>
        value < min ? min : (value > max ? max : value);
}
