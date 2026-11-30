using System;
using HelixForge.Hardware.Transports;

namespace HelixForge.Hardware.Drivers;

/// <summary>
/// Real IMU device driver for the Bosch BMI160 chip over I2C.
/// Provides accelerometer and gyroscope data via the IImuDevice interface.
/// </summary>
public sealed class Bmi160ImuDevice : IImuDevice, IDeviceHealth
{
    private const int ChipIdRegister = 0x00;
    private const int ExpectedChipId = 0xD1;
    private const int DataRegister = 0x0C;
    private const int DataLength = 12;
    private const int AccelConfigRegister = 0x40;
    private const int GyroConfigRegister = 0x42;
    private const int CommandRegister = 0x7E;
    private const int AccelNormalMode = 0x11;
    private const int GyroNormalMode = 0x15;

    private const double AccelScale = 2.0 / 32768.0;
    private const double GyroScale = 2000.0 / 32768.0;

    private readonly int _busId;
    private readonly bool _ownsBus;
    private readonly int _deviceAddress;
    private readonly IClock _clock;
    private readonly DeviceHealthTracker _health;
    private readonly RetryRunner _retry;
    private readonly Func<ImuData> _readCore;
    private II2cBus? _bus;
    private II2cDevice? _device;
    private TimeSpan _startTime;
    private ImuData _latestReading;

    /// <inheritdoc />
    public string DeviceId { get; }

    /// <inheritdoc />
    public bool IsInitialized { get; private set; }

    /// <inheritdoc />
    public ImuData LatestReading => _latestReading;

    /// <inheritdoc />
    public DeviceHealthSnapshot Health => _health.Snapshot;

    /// <summary>Creates a new BMI160 IMU device on a physical I2C bus.</summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="busId">I2C bus ID (typically 1 on Raspberry Pi).</param>
    /// <param name="deviceAddress">I2C address (0x68 or 0x69 depending on SDO pin).</param>
    /// <param name="clock">Optional clock used for timestamps and health.</param>
    /// <param name="retryPolicy">Optional retry policy applied to reads.</param>
    /// <param name="delay">Optional delay strategy used between retries.</param>
    public Bmi160ImuDevice(
        string deviceId,
        int busId,
        int deviceAddress,
        IClock? clock = null,
        RetryPolicy? retryPolicy = null,
        IDelayStrategy? delay = null)
    {
        DeviceId = deviceId;
        _busId = busId;
        _deviceAddress = deviceAddress;
        _ownsBus = true;
        _clock = clock ?? new StopwatchClock();
        _health = new DeviceHealthTracker(deviceId, _clock);
        _retry = new RetryRunner(retryPolicy ?? new RetryPolicy(), delay, (_, _) => _health.RecordRetry());
        _readCore = ReadCore;
        _latestReading = ImuData.Empty;
    }

    /// <summary>Creates a new BMI160 IMU device on a supplied I2C bus.</summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="deviceAddress">I2C address (0x68 or 0x69 depending on SDO pin).</param>
    /// <param name="bus">I2C bus to open the device on. The caller keeps ownership of the bus.</param>
    /// <param name="clock">Optional clock used for timestamps and health.</param>
    /// <param name="retryPolicy">Optional retry policy applied to reads.</param>
    /// <param name="delay">Optional delay strategy used between retries.</param>
    public Bmi160ImuDevice(
        string deviceId,
        int deviceAddress,
        II2cBus bus,
        IClock? clock = null,
        RetryPolicy? retryPolicy = null,
        IDelayStrategy? delay = null)
    {
        DeviceId = deviceId;
        _deviceAddress = deviceAddress;
        _bus = bus;
        _clock = clock ?? new StopwatchClock();
        _health = new DeviceHealthTracker(deviceId, _clock);
        _retry = new RetryRunner(retryPolicy ?? new RetryPolicy(), delay, (_, _) => _health.RecordRetry());
        _readCore = ReadCore;
        _latestReading = ImuData.Empty;
    }

    /// <inheritdoc />
    public void Initialize()
    {
        if (IsInitialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is already initialized.");

        try
        {
            II2cBus bus = _bus ?? (_bus = new I2cBusAdapter(_busId));
            _device = bus.OpenDevice(_deviceAddress);

            byte chipId = ReadRegister(ChipIdRegister);
            if (chipId != ExpectedChipId)
                throw new InvalidOperationException(
                    $"BMI160 at address 0x{_deviceAddress:X2} returned chip ID 0x{chipId:X2}, expected 0x{ExpectedChipId:X2}.");

            WriteRegister(AccelConfigRegister, 0x28);
            WriteRegister(GyroConfigRegister, 0x28);
            WriteRegister(CommandRegister, AccelNormalMode);
            WriteRegister(CommandRegister, GyroNormalMode);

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

    /// <inheritdoc />
    public ImuData Read()
    {
        if (!IsInitialized)
            throw new InvalidOperationException($"Device '{DeviceId}' is not initialized.");

        try
        {
            ImuData reading = _retry.Execute(_readCore);
            _health.MarkHealthy();
            return reading;
        }
        catch (Exception ex)
        {
            _health.MarkFaulted(ex.Message);
            throw;
        }
    }

    /// <inheritdoc />
    public void Update(TimeSpan deltaTime)
    {
        Read();
    }

    /// <inheritdoc />
    public void Reset()
    {
        Dispose();
        _latestReading = ImuData.Empty;
    }

    /// <inheritdoc />
    public bool SelfTest()
    {
        try
        {
            if (!IsInitialized)
                return false;

            return ReadRegister(ChipIdRegister) == ExpectedChipId;
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc />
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

    private ImuData ReadCore()
    {
        Span<byte> buffer = stackalloc byte[DataLength];
        ReadRegisters(DataRegister, buffer);

        short gyroX = ReadInt16(buffer, 0);
        short gyroY = ReadInt16(buffer, 2);
        short gyroZ = ReadInt16(buffer, 4);
        short accelX = ReadInt16(buffer, 6);
        short accelY = ReadInt16(buffer, 8);
        short accelZ = ReadInt16(buffer, 10);

        var acceleration = new Vector3(accelX * AccelScale, accelY * AccelScale, accelZ * AccelScale);
        var angularVelocity = new Vector3(gyroX * GyroScale, gyroY * GyroScale, gyroZ * GyroScale);

        _latestReading = new ImuData(Vector3.Zero, angularVelocity, acceleration, _clock.Elapsed - _startTime);
        return _latestReading;
    }

    private byte ReadRegister(byte register)
    {
        Span<byte> writeBuf = stackalloc byte[] { register };
        Span<byte> readBuf = stackalloc byte[1];
        _device!.WriteRead(writeBuf, readBuf);
        return readBuf[0];
    }

    private void ReadRegisters(byte startRegister, Span<byte> buffer)
    {
        Span<byte> writeBuf = stackalloc byte[] { startRegister };
        _device!.WriteRead(writeBuf, buffer);
    }

    private void WriteRegister(byte register, byte value)
    {
        Span<byte> buffer = stackalloc byte[] { register, value };
        _device!.Write(buffer);
    }

    private static short ReadInt16(Span<byte> buffer, int offset)
    {
        return (short)(buffer[offset] | (buffer[offset + 1] << 8));
    }
}
