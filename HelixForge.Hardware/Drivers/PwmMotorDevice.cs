using System;
using HelixForge.Hardware.Transports;

namespace HelixForge.Hardware.Drivers;

/// <summary>
/// Real motor ESC driver using standard 50Hz PWM (1000–2000µs pulse width).
/// Compatible with most hobby ESCs supporting conventional PWM input.
/// </summary>
public sealed class PwmMotorDevice : IMotorDevice, ITickable, IDeviceHealth
{
    private const int Frequency = 50;
    private const double MinPulseMs = 1.0;
    private const double MaxPulseMs = 2.0;
    private const int ArmDelayMs = 2000;

    private readonly int _chip;
    private readonly int _channelNumber;
    private readonly TimeSpan _armDelay;
    private readonly IDelayStrategy _delay;
    private readonly IClock _clock;
    private readonly DeviceHealthTracker _health;
    private IPwmChannel? _channel;
    private double _throttle;
    private double _outputThrottle;
    private TimeSpan _lastCommandTime;
    private ThrottleSlewLimiter? _slewLimiter;

    /// <inheritdoc />
    public string DeviceId { get; }

    /// <inheritdoc />
    public bool IsInitialized { get; private set; }

    /// <inheritdoc />
    public bool IsActive => IsArmed;

    /// <inheritdoc />
    public bool IsArmed { get; private set; }

    /// <inheritdoc />
    public double Throttle => _throttle;

    /// <summary>
    /// Gets or sets the optional command timeout. When set, the motor disarms if no
    /// throttle command arrives within this interval. Default is disabled.
    /// </summary>
    public TimeSpan? CommandTimeout { get; set; }

    /// <summary>
    /// Gets or sets the maximum normalized throttle change per second.
    /// Defaults to <see cref="double.PositiveInfinity"/> (no limiting).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not finite or is not positive.</exception>
    public double MaxThrottleSlewRate
    {
        get => _slewLimiter?.MaxRatePerSecond ?? double.PositiveInfinity;
        set
        {
            if (double.IsPositiveInfinity(value))
            {
                _slewLimiter = null;
                return;
            }

            _slewLimiter = new ThrottleSlewLimiter(value);
        }
    }

    /// <inheritdoc />
    public DeviceHealthSnapshot Health => _health.Snapshot;

    /// <summary>Creates a new PWM motor device on a physical PWM channel.</summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="chip">PWM chip number (0 on most boards).</param>
    /// <param name="channel">PWM channel number.</param>
    /// <param name="delay">Optional delay strategy used for the arming pulse.</param>
    /// <param name="clock">Optional clock used for watchdog timing.</param>
    public PwmMotorDevice(string deviceId, int chip, int channel, IDelayStrategy? delay = null, IClock? clock = null)
    {
        DeviceId = deviceId;
        _chip = chip;
        _channelNumber = channel;
        _armDelay = TimeSpan.FromMilliseconds(ArmDelayMs);
        _delay = delay ?? new ThreadDelayStrategy();
        _clock = clock ?? new StopwatchClock();
        _health = new DeviceHealthTracker(deviceId, _clock);
    }

    /// <summary>Creates a new PWM motor device on a supplied PWM channel.</summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="channel">PWM channel. The driver takes ownership of it.</param>
    /// <param name="armDelay">How long to hold the disarmed pulse on initialization before accepting commands. Defaults to 2 seconds.</param>
    /// <param name="delay">Optional delay strategy used for the arming pulse.</param>
    /// <param name="clock">Optional clock used for watchdog timing.</param>
    public PwmMotorDevice(
        string deviceId,
        IPwmChannel channel,
        TimeSpan? armDelay = null,
        IDelayStrategy? delay = null,
        IClock? clock = null)
    {
        DeviceId = deviceId;
        _channel = channel;
        _armDelay = armDelay ?? TimeSpan.FromMilliseconds(ArmDelayMs);
        _delay = delay ?? new ThreadDelayStrategy();
        _clock = clock ?? new StopwatchClock();
        _health = new DeviceHealthTracker(deviceId, _clock);
    }

    /// <inheritdoc />
    public void Initialize()
    {
        if (IsInitialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is already initialized.");

        try
        {
            IPwmChannel channel = _channel ?? (_channel = new PwmChannelAdapter(_chip, _channelNumber, Frequency));
            channel.Start();

            if (_armDelay > TimeSpan.Zero)
                _delay.Wait(_armDelay);

            IsInitialized = true;
            IsArmed = true;
            _throttle = 0.0;
            _outputThrottle = 0.0;
            _lastCommandTime = _clock.Elapsed;
            WriteDutyCycle(0.0);
            _health.MarkHealthy();
        }
        catch (Exception ex)
        {
            _health.MarkFaulted(ex.Message);
            throw;
        }
    }

    /// <inheritdoc />
    public void Arm()
    {
        if (!IsInitialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is not initialized.");

        _throttle = 0.0;
        _outputThrottle = 0.0;
        _lastCommandTime = _clock.Elapsed;
        IsArmed = true;
        WriteDutyCycle(0.0);
    }

    /// <inheritdoc />
    public void Disarm()
    {
        IsArmed = false;
        _throttle = 0.0;
        _outputThrottle = 0.0;

        if (IsInitialized)
            WriteDutyCycle(0.0);
    }

    /// <inheritdoc />
    public void SetThrottle(double normalizedThrottle)
    {
        if (!IsInitialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is not initialized.");
        if (!IsArmed)
            throw new InvalidOperationException($"Device '{DeviceId}' is disarmed.");
        if (normalizedThrottle < 0.0 || normalizedThrottle > 1.0)
            throw new ArgumentOutOfRangeException(nameof(normalizedThrottle),
                $"Throttle must be in [0.0, 1.0], got {normalizedThrottle}.");

        _throttle = normalizedThrottle;
        _lastCommandTime = _clock.Elapsed;

        if (_slewLimiter == null)
        {
            _outputThrottle = normalizedThrottle;
            WriteDutyCycle(_outputThrottle);
        }
    }

    /// <inheritdoc />
    public void Update(TimeSpan deltaTime)
    {
        if (!IsInitialized)
            return;

        if (IsArmed && CommandTimeout.HasValue
            && _clock.Elapsed - _lastCommandTime > CommandTimeout.Value)
        {
            Disarm();
            return;
        }

        if (_slewLimiter != null)
        {
            _outputThrottle = _slewLimiter.Step(_outputThrottle, _throttle, deltaTime);
            WriteDutyCycle(_outputThrottle);
        }
    }

    /// <inheritdoc />
    public void Reset()
    {
        if (IsInitialized)
        {
            _throttle = 0.0;
            _outputThrottle = 0.0;
            _lastCommandTime = _clock.Elapsed;
            IsArmed = true;
            WriteDutyCycle(0.0);
        }
        else
        {
            _throttle = 0.0;
            _outputThrottle = 0.0;
            IsArmed = false;
        }
    }

    /// <inheritdoc />
    public bool SelfTest()
    {
        try
        {
            return IsInitialized && _channel != null;
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            if (IsInitialized)
            {
                IsArmed = false;
                _throttle = 0.0;
                _outputThrottle = 0.0;
                WriteDutyCycle(0.0);
                _channel?.Stop();
            }
        }
        finally
        {
            _channel?.Dispose();
            _channel = null;
            _throttle = 0.0;
            _outputThrottle = 0.0;
            IsInitialized = false;
            IsArmed = false;
            _health.Reset();
        }
    }

    private void WriteDutyCycle(double normalizedThrottle)
    {
        if (_channel == null)
            return;

        double pulseMs = MinPulseMs + normalizedThrottle * (MaxPulseMs - MinPulseMs);
        _channel.DutyCycle = pulseMs / (1000.0 / Frequency);
    }
}
