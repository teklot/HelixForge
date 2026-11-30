using System;
using HelixForge.Hardware.Transports;

namespace HelixForge.Hardware.Drivers;

/// <summary>
/// Motor ESC driver that transmits DShot throttle frames through an
/// <see cref="IDShotTransport"/>. Frame timing is delegated to the transport,
/// which is expected to run on a timing-capable co-processor.
/// </summary>
public sealed class DShotMotorDevice : IMotorDevice, ITickable, IDeviceHealth
{
    private const ushort DisarmedFrame = 0;

    private readonly IDShotTransport _transport;
    private readonly bool _telemetryRequested;
    private readonly IClock _clock;
    private readonly DeviceHealthTracker _health;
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

    /// <summary>Creates a new DShot motor device.</summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="transport">Frame transport. The driver takes ownership of it.</param>
    /// <param name="telemetryRequested">True to request telemetry on every frame.</param>
    /// <param name="clock">Optional clock used for watchdog timing.</param>
    public DShotMotorDevice(
        string deviceId,
        IDShotTransport transport,
        bool telemetryRequested = false,
        IClock? clock = null)
    {
        DeviceId = deviceId;
        _transport = transport;
        _telemetryRequested = telemetryRequested;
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
            _transport.SendFrame(DisarmedFrame);
            _throttle = 0.0;
            _outputThrottle = 0.0;
            _lastCommandTime = _clock.Elapsed;
            IsInitialized = true;
            IsArmed = true;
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
        _transport.SendFrame(DisarmedFrame);
    }

    /// <inheritdoc />
    public void Disarm()
    {
        IsArmed = false;
        _throttle = 0.0;
        _outputThrottle = 0.0;

        if (IsInitialized)
            _transport.SendFrame(DisarmedFrame);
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
            WriteThrottle(normalizedThrottle);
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
            double next = _slewLimiter.Step(_outputThrottle, _throttle, deltaTime);
            WriteThrottle(next);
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
            _transport.SendFrame(DisarmedFrame);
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
            return IsInitialized && IsArmed;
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
                _transport.SendFrame(DisarmedFrame);
            }
        }
        finally
        {
            _transport.Dispose();
            _throttle = 0.0;
            _outputThrottle = 0.0;
            IsInitialized = false;
            IsArmed = false;
            _health.Reset();
        }
    }

    private void WriteThrottle(double normalizedThrottle)
    {
        _outputThrottle = normalizedThrottle;
        _transport.SendFrame(DShotCodec.Encode(normalizedThrottle, _telemetryRequested));
    }
}
