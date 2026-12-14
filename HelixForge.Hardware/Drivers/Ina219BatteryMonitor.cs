using System;
using HelixForge.Hardware.Transports;

namespace HelixForge.Hardware.Drivers;

/// <summary>
/// Texas Instruments INA219 high-side current/voltage monitor over I2C, exposed as
/// an <see cref="IBatteryDevice"/>. State of charge is derived from bus voltage
/// because the INA219 has no coulomb counter.
/// </summary>
public sealed class Ina219BatteryMonitor : IBatteryDevice, IDeviceHealth
{
    private const int ConfigRegister = 0x00;
    private const int BusVoltageRegister = 0x02;
    private const int CurrentRegister = 0x04;
    private const int CalibrationRegister = 0x05;
    private const int ConfigBase = 0x399F;
    private const int BusVoltageLsbMicrovolts = 4000;
    private const double CalibrationFactor = 0.04096;

    private readonly int _busId;
    private readonly bool _ownsBus;
    private readonly Ina219Config _config;
    private readonly IClock _clock;
    private readonly DeviceHealthTracker _health;
    private readonly RetryRunner _retry;
    private readonly Func<BatteryData> _readCore;
    private readonly double _currentLsb;
    private readonly int _calibration;
    private readonly int _configValue;
    private II2cBus? _bus;
    private II2cDevice? _device;
    private TimeSpan _startTime;
    private BatteryData _latestReading = BatteryData.Empty;

    /// <summary>
    /// Creates an INA219 monitor on a physical I2C bus.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="busId">I2C bus ID (typically 1 on Raspberry Pi).</param>
    /// <param name="config">Optional driver configuration.</param>
    /// <param name="clock">Optional clock used for timestamps and health tracking.</param>
    /// <param name="retryPolicy">Optional retry policy applied to reads.</param>
    /// <param name="delay">Optional delay strategy used between retries.</param>
    public Ina219BatteryMonitor(
        string deviceId,
        int busId,
        Ina219Config? config = null,
        IClock? clock = null,
        RetryPolicy? retryPolicy = null,
        IDelayStrategy? delay = null)
    {
        DeviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
        _busId = busId;
        _ownsBus = true;
        _config = config ?? new Ina219Config();
        _config.Validate();
        _clock = clock ?? new StopwatchClock();
        _health = new DeviceHealthTracker(deviceId, _clock);
        _retry = new RetryRunner(retryPolicy ?? new RetryPolicy(), delay, (_, _) => _health.RecordRetry());
        _readCore = ReadCore;
        _currentLsb = _config.MaxExpectedCurrentAmps / 32768.0;
        _configValue = (ConfigBase & ~0x1800) | (_config.SelectPga() << 11);
        int calibration = (int)(CalibrationFactor / (_currentLsb * _config.ShuntResistanceOhms));
        _calibration = calibration < 1 ? 1 : (calibration > ushort.MaxValue ? ushort.MaxValue : calibration);
    }

    /// <summary>
    /// Creates an INA219 monitor on a supplied I2C bus. The caller keeps ownership of the bus.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="bus">I2C bus to open the device on.</param>
    /// <param name="config">Optional driver configuration.</param>
    /// <param name="clock">Optional clock used for timestamps and health tracking.</param>
    /// <param name="retryPolicy">Optional retry policy applied to reads.</param>
    /// <param name="delay">Optional delay strategy used between retries.</param>
    public Ina219BatteryMonitor(
        string deviceId,
        II2cBus bus,
        Ina219Config? config = null,
        IClock? clock = null,
        RetryPolicy? retryPolicy = null,
        IDelayStrategy? delay = null)
    {
        DeviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _config = config ?? new Ina219Config();
        _config.Validate();
        _clock = clock ?? new StopwatchClock();
        _health = new DeviceHealthTracker(deviceId, _clock);
        _retry = new RetryRunner(retryPolicy ?? new RetryPolicy(), delay, (_, _) => _health.RecordRetry());
        _readCore = ReadCore;
        _currentLsb = _config.MaxExpectedCurrentAmps / 32768.0;
        _configValue = (ConfigBase & ~0x1800) | (_config.SelectPga() << 11);
        int calibration = (int)(CalibrationFactor / (_currentLsb * _config.ShuntResistanceOhms));
        _calibration = calibration < 1 ? 1 : (calibration > ushort.MaxValue ? ushort.MaxValue : calibration);
    }

    /// <inheritdoc/>
    public string DeviceId { get; }

    /// <inheritdoc/>
    public bool IsInitialized { get; private set; }

    /// <inheritdoc/>
    public BatteryData LatestReading => _latestReading;

    /// <inheritdoc/>
    public DeviceHealthSnapshot Health => _health.Snapshot;

    /// <inheritdoc/>
    public void Initialize()
    {
        if (IsInitialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is already initialized.");

        try
        {
            II2cBus bus = _bus ?? (_bus = new I2cBusAdapter(_busId));
            _device = bus.OpenDevice(_config.DeviceAddress);

            WriteRegister16(ConfigRegister, _configValue);
            WriteRegister16(CalibrationRegister, _calibration);

            _startTime = _clock.Elapsed;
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
    public BatteryData Read()
    {
        if (!IsInitialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is not initialized.");

        try
        {
            BatteryData reading = _retry.Execute(_readCore);
            _health.MarkHealthy();
            return reading;
        }
        catch (Exception ex)
        {
            _health.MarkFaulted(ex.Message);
            throw;
        }
    }

    /// <inheritdoc/>
    public void Update(TimeSpan deltaTime) => Read();

    /// <inheritdoc/>
    public void Reset()
    {
        Dispose();
        _latestReading = BatteryData.Empty;
    }

    /// <inheritdoc/>
    public bool SelfTest()
    {
        try
        {
            if (!IsInitialized)
                return false;

            return ReadRegister16(ConfigRegister) == _configValue;
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _device?.Dispose();
        _device = null;

        if (_ownsBus)
        {
            _bus?.Dispose();
            _bus = null;
        }

        _startTime = TimeSpan.Zero;
        IsInitialized = false;
        _health.Reset();
    }

    private BatteryData ReadCore()
    {
        int busRaw = ReadRegister16(BusVoltageRegister);
        int currentRaw = ReadRegister16(CurrentRegister);

        double busVoltage = (busRaw >> 3) * (BusVoltageLsbMicrovolts / 1_000_000.0);
        double current = (short)currentRaw * _currentLsb;
        double charge = ComputeChargeFraction(busVoltage);

        _latestReading = new BatteryData(busVoltage, current, charge, _clock.Elapsed - _startTime);
        return _latestReading;
    }

    private double ComputeChargeFraction(double voltage)
    {
        double fraction = (voltage - _config.EmptyVoltage) / (_config.FullVoltage - _config.EmptyVoltage);
        if (fraction < 0.0)
            return 0.0;
        if (fraction > 1.0)
            return 1.0;
        return fraction;
    }

    private int ReadRegister16(int register)
    {
        Span<byte> writeBuffer = stackalloc byte[] { (byte)register };
        Span<byte> readBuffer = stackalloc byte[2];
        _device!.WriteRead(writeBuffer, readBuffer);
        return (readBuffer[0] << 8) | readBuffer[1];
    }

    private void WriteRegister16(int register, int value)
    {
        Span<byte> buffer = stackalloc byte[] { (byte)register, (byte)(value >> 8), (byte)value };
        _device!.Write(buffer);
    }
}
