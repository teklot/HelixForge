using System;
using HelixForge.Hardware.Transports;

namespace HelixForge.Hardware.Drivers;

/// <summary>
/// Bosch BME280/BMP280 barometer driver over I2C. Reads factory temperature and
/// pressure calibration, configures oversampling, and applies the datasheet
/// compensation formulas to produce pressure in hPa and barometric altitude.
/// </summary>
public sealed class Bme280BarometerDevice : IBarometerDevice, IDeviceHealth
{
    private const int ChipIdRegister = 0xD0;
    private const int Bme280ChipId = 0x60;
    private const int Bmp280ChipId = 0x58;
    private const int ResetRegister = 0xE0;
    private const byte SoftReset = 0xB6;
    private const int CalibrationRegister = 0x88;
    private const int CalibrationLength = 26;
    private const int CtrlHumRegister = 0xF2;
    private const int CtrlMeasRegister = 0xF4;
    private const int ConfigRegister = 0xF5;
    private const int DataRegister = 0xF7;
    private const int DataLength = 6;
    private const byte CtrlHumOversamplingX1 = 0x01;
    private const byte ConfigStandbyAndFilterOff = 0x00;
    private const byte CtrlMeasNormalX1 = 0x27;
    private static readonly TimeSpan StartupDelay = TimeSpan.FromMilliseconds(2);

    private readonly int _busId;
    private readonly bool _ownsBus;
    private readonly Bme280Config _config;
    private readonly IClock _clock;
    private readonly DeviceHealthTracker _health;
    private readonly RetryRunner _retry;
    private readonly IDelayStrategy _delay;
    private readonly Func<BarometerData> _readCore;
    private II2cBus? _bus;
    private II2cDevice? _device;
    private TimeSpan _startTime;
    private BarometerData _latestReading = BarometerData.Empty;
    private ushort _digT1;
    private short _digT2;
    private short _digT3;
    private ushort _digP1;
    private short _digP2;
    private short _digP3;
    private short _digP4;
    private short _digP5;
    private short _digP6;
    private short _digP7;
    private short _digP8;
    private short _digP9;
    private double _tFine;

    /// <summary>
    /// Creates a barometer driver on a physical I2C bus.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="busId">I2C bus ID (typically 1 on Raspberry Pi).</param>
    /// <param name="config">Optional driver configuration.</param>
    /// <param name="clock">Optional clock used for timestamps and health tracking.</param>
    /// <param name="retryPolicy">Optional retry policy applied to reads.</param>
    /// <param name="delay">Optional delay strategy used between retries.</param>
    public Bme280BarometerDevice(
        string deviceId,
        int busId,
        Bme280Config? config = null,
        IClock? clock = null,
        RetryPolicy? retryPolicy = null,
        IDelayStrategy? delay = null)
    {
        DeviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
        _busId = busId;
        _ownsBus = true;
        _config = config ?? new Bme280Config();
        _config.Validate();
        _clock = clock ?? new StopwatchClock();
        _health = new DeviceHealthTracker(deviceId, _clock);
        _delay = delay ?? new ThreadDelayStrategy();
        _retry = new RetryRunner(retryPolicy ?? new RetryPolicy(), _delay, (_, _) => _health.RecordRetry());
        _readCore = ReadCore;
    }

    /// <summary>
    /// Creates a barometer driver on a supplied I2C bus. The caller keeps ownership of the bus.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="bus">I2C bus to open the device on.</param>
    /// <param name="config">Optional driver configuration.</param>
    /// <param name="clock">Optional clock used for timestamps and health tracking.</param>
    /// <param name="retryPolicy">Optional retry policy applied to reads.</param>
    /// <param name="delay">Optional delay strategy used between retries.</param>
    public Bme280BarometerDevice(
        string deviceId,
        II2cBus bus,
        Bme280Config? config = null,
        IClock? clock = null,
        RetryPolicy? retryPolicy = null,
        IDelayStrategy? delay = null)
    {
        DeviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _config = config ?? new Bme280Config();
        _config.Validate();
        _clock = clock ?? new StopwatchClock();
        _health = new DeviceHealthTracker(deviceId, _clock);
        _delay = delay ?? new ThreadDelayStrategy();
        _retry = new RetryRunner(retryPolicy ?? new RetryPolicy(), _delay, (_, _) => _health.RecordRetry());
        _readCore = ReadCore;
    }

    /// <inheritdoc/>
    public string DeviceId { get; }

    /// <inheritdoc/>
    public bool IsInitialized { get; private set; }

    /// <inheritdoc/>
    public BarometerData LatestReading => _latestReading;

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

            int chipId = ReadRegister(ChipIdRegister);
            bool supported = chipId == Bme280ChipId
                || (_config.AllowBmp280 && chipId == Bmp280ChipId);
            if (!supported)
            {
                throw new InvalidOperationException(
                    $"BME280/BMP280 at address 0x{_config.DeviceAddress:X2} returned chip ID 0x{chipId:X2}.");
            }

            WriteRegister(ResetRegister, SoftReset);
            _delay.Wait(StartupDelay);
            ReadCalibration();
            WriteRegister(ConfigRegister, ConfigStandbyAndFilterOff);
            if (chipId == Bme280ChipId)
                WriteRegister(CtrlHumRegister, CtrlHumOversamplingX1);
            WriteRegister(CtrlMeasRegister, CtrlMeasNormalX1);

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
    public BarometerData Read()
    {
        if (!IsInitialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is not initialized.");

        try
        {
            BarometerData reading = _retry.Execute(_readCore);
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
        _latestReading = BarometerData.Empty;
    }

    /// <inheritdoc/>
    public bool SelfTest()
    {
        try
        {
            if (!IsInitialized)
                return false;

            int chipId = ReadRegister(ChipIdRegister);
            return chipId == Bme280ChipId || (_config.AllowBmp280 && chipId == Bmp280ChipId);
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

    private BarometerData ReadCore()
    {
        Span<byte> buffer = stackalloc byte[DataLength];
        ReadRegisters(DataRegister, buffer);

        int adcPressure = (buffer[0] << 12) | (buffer[1] << 4) | (buffer[2] >> 4);
        int adcTemperature = (buffer[3] << 12) | (buffer[4] << 4) | (buffer[5] >> 4);

        _ = CompensateTemperature(adcTemperature);
        double pressurePascals = CompensatePressure(adcPressure);
        double pressureHpa = pressurePascals / 100.0;
        double altitude = ComputeAltitude(pressureHpa);

        _latestReading = new BarometerData(
            pressureHpa,
            altitude,
            _clock.Elapsed - _startTime);

        return _latestReading;
    }

    private double CompensateTemperature(int adcTemperature)
    {
        double var1 = ((adcTemperature / 16384.0) - (_digT1 / 1024.0)) * _digT2;
        double offset = (adcTemperature / 131072.0) - (_digT1 / 8192.0);
        double var2 = offset * offset * _digT3;
        _tFine = var1 + var2;

        return _tFine / 5120.0;
    }

    private double CompensatePressure(int adcPressure)
    {
        double var1 = (_tFine / 2.0) - 64000.0;
        double var2 = var1 * var1 * _digP6 / 32768.0;
        var2 += var1 * _digP5 * 2.0;
        var2 = (var2 / 4.0) + (_digP4 * 65536.0);
        var1 = ((_digP3 * var1 * var1 / 524288.0) + (_digP2 * var1)) / 524288.0;
        var1 = (1.0 + (var1 / 32768.0)) * _digP1;

        if (var1 == 0.0)
            return 0.0;

        double pressure = 1048576.0 - adcPressure;
        pressure = (pressure - (var2 / 4096.0)) * 6250.0 / var1;
        var1 = _digP9 * pressure * pressure / 2147483648.0;
        var2 = pressure * _digP8 / 32768.0;

        return pressure + ((var1 + var2 + _digP7) / 16.0);
    }

    private double ComputeAltitude(double pressureHpa)
    {
        if (pressureHpa <= 0.0)
            return 0.0;

        return 44330.0 * (1.0 - Math.Pow(pressureHpa / _config.SeaLevelPressureHpa, 1.0 / 5.255));
    }

    private void ReadCalibration()
    {
        Span<byte> buffer = stackalloc byte[CalibrationLength];
        ReadRegisters(CalibrationRegister, buffer);

        _digT1 = ReadUInt16(buffer, 0);
        _digT2 = ReadInt16(buffer, 2);
        _digT3 = ReadInt16(buffer, 4);
        _digP1 = ReadUInt16(buffer, 6);
        _digP2 = ReadInt16(buffer, 8);
        _digP3 = ReadInt16(buffer, 10);
        _digP4 = ReadInt16(buffer, 12);
        _digP5 = ReadInt16(buffer, 14);
        _digP6 = ReadInt16(buffer, 16);
        _digP7 = ReadInt16(buffer, 18);
        _digP8 = ReadInt16(buffer, 20);
        _digP9 = ReadInt16(buffer, 22);
    }

    private int ReadRegister(int register)
    {
        Span<byte> writeBuffer = stackalloc byte[] { (byte)register };
        Span<byte> readBuffer = stackalloc byte[1];
        _device!.WriteRead(writeBuffer, readBuffer);
        return readBuffer[0];
    }

    private void ReadRegisters(int startRegister, Span<byte> buffer)
    {
        Span<byte> writeBuffer = stackalloc byte[] { (byte)startRegister };
        _device!.WriteRead(writeBuffer, buffer);
    }

    private void WriteRegister(int register, byte value)
    {
        Span<byte> buffer = stackalloc byte[] { (byte)register, value };
        _device!.Write(buffer);
    }

    private static ushort ReadUInt16(Span<byte> buffer, int offset) =>
        (ushort)(buffer[offset] | (buffer[offset + 1] << 8));

    private static short ReadInt16(Span<byte> buffer, int offset) =>
        (short)(buffer[offset] | (buffer[offset + 1] << 8));
}
