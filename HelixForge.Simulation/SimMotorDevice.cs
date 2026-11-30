using System;

namespace HelixForge.Simulation;

/// <summary>
/// Simulated motor/ESC device with configurable response dynamics and current draw.
/// </summary>
public sealed class SimMotorDevice : IMotorDevice, ICurrentConsumer, ITickable
{
    private readonly MotorSimConfig _config;
    private double _currentThrottle;
    private double _targetThrottle;
    private double _currentRpm;
    private bool _initialized;
    private bool _armed;

    /// <summary>
    /// Creates a new simulated motor device.
    /// </summary>
    /// <param name="deviceId">Unique identifier for this device.</param>
    /// <param name="config">Simulation configuration for motor dynamics.</param>
    public SimMotorDevice(string deviceId, MotorSimConfig config)
    {
        DeviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _currentThrottle = config.InitialThrottle;
        _targetThrottle = config.InitialThrottle;
        _currentRpm = config.InitialThrottle * config.MaxRpm;
    }

    /// <inheritdoc/>
    public string DeviceId { get; }

    /// <inheritdoc/>
    public bool IsInitialized => _initialized;

    /// <inheritdoc/>
    public bool IsActive => _armed;

    /// <inheritdoc/>
    public bool IsArmed => _armed;

    /// <inheritdoc/>
    public double Throttle => _currentThrottle;

    /// <summary>Gets the current simulated RPM.</summary>
    public double CurrentRpm => _currentRpm;

    /// <inheritdoc/>
    public double Current => _currentThrottle * _config.MaxCurrentAmps;

    /// <inheritdoc/>
    public void Initialize()
    {
        if (_initialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is already initialized.");

        _initialized = true;
        _armed = true;
        _currentThrottle = _config.InitialThrottle;
        _targetThrottle = _config.InitialThrottle;
        _currentRpm = _config.InitialThrottle * _config.MaxRpm;
    }

    /// <inheritdoc/>
    public void Arm()
    {
        if (!_initialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is not initialized.");

        _armed = true;
    }

    /// <inheritdoc/>
    public void Disarm()
    {
        _armed = false;
        _currentThrottle = 0.0;
        _targetThrottle = 0.0;
        _currentRpm = 0.0;
    }

    /// <inheritdoc/>
    public void Reset()
    {
        _currentThrottle = _config.InitialThrottle;
        _targetThrottle = _config.InitialThrottle;
        _currentRpm = _config.InitialThrottle * _config.MaxRpm;
        _armed = _initialized;
    }

    /// <inheritdoc/>
    public void SetThrottle(double normalizedThrottle)
    {
        if (!_initialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is not initialized.");
        if (!_armed)
            throw new InvalidOperationException($"Device '{DeviceId}' is disarmed.");
        if (normalizedThrottle < 0.0 || normalizedThrottle > 1.0)
            throw new ArgumentOutOfRangeException(nameof(normalizedThrottle), "Throttle must be between 0.0 and 1.0.");

        _targetThrottle = normalizedThrottle;
    }

    /// <summary>
    /// Advances the motor state by the specified elapsed time.
    /// </summary>
    /// <param name="deltaTime">The elapsed time since the last update.</param>
    public void Update(TimeSpan deltaTime)
    {
        if (!_initialized)
            return;

        double dt = deltaTime.TotalSeconds;
        double alpha = 1.0 - Math.Exp(-dt / _config.ResponseTimeConstant);
        _currentThrottle += (_targetThrottle - _currentThrottle) * alpha;

        if (Math.Abs(_currentThrottle) < _config.Deadband)
            _currentThrottle = 0.0;

        _currentRpm = _currentThrottle * _config.MaxRpm;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _armed = false;
        _currentThrottle = 0.0;
        _targetThrottle = 0.0;
        _currentRpm = 0.0;
    }
}
