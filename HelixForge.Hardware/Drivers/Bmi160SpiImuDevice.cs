using System;
using System.Device.Spi;
using HelixForge.Hardware.Transports;

namespace HelixForge.Hardware.Drivers;

/// <summary>
/// Real IMU device driver for the Bosch BMI160 chip over SPI.
/// Provides accelerometer and gyroscope data via the IImuDevice interface.
/// </summary>
public sealed class Bmi160SpiImuDevice : IImuDevice, IDeviceHealth
{
    private const byte ChipIdRegister = 0x00;
    private const byte ExpectedChipId = 0xD1;
    private const byte DataRegister = 0x0C;
    private const int DataLength = 12;
    private const byte AccelConfigRegister = 0x40;
    private const byte GyroConfigRegister = 0x42;
    private const byte CommandRegister = 0x7E;
    private const byte AccelNormalMode = 0x11;
    private const byte GyroNormalMode = 0x15;
    private const byte SpiReadBit = 0x80;
    private const byte SpiWriteMask = 0x7F;
    private const byte SpiEnableRegister = 0x7F;
    private const int DefaultClockFrequencyHz = 10_000_000;

    private const double AccelScale = 2.0 / 32768.0;
    private const double GyroScale = 2000.0 / 32768.0;

    private readonly int _busId;
    private readonly int _chipSelectLine;
    private readonly int _clockFrequencyHz;
    private readonly IClock _clock;
    private readonly DeviceHealthTracker _health;
    private readonly RetryRunner _retry;
    private readonly Func<ImuData> _readCore;
    private ISpiBus? _ownedBus;
    private ISpiDevice? _device;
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

    /// <summary>Creates a new BMI160 IMU device on a physical SPI bus.</summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="busId">SPI bus ID (typically 0 on Raspberry Pi).</param>
    /// <param name="chipSelectLine">Chip-select line number.</param>
    /// <param name="clockFrequencyHz">SPI clock frequency; the BMI160 supports up to 10 MHz.</param>
    /// <param name="clock">Optional clock used for timestamps and health.</param>
    /// <param name="retryPolicy">Optional retry policy applied to reads.</param>
    /// <param name="delay">Optional delay strategy used between retries.</param>
    public Bmi160SpiImuDevice(
        string deviceId,
        int busId,
        int chipSelectLine,
        int clockFrequencyHz = DefaultClockFrequencyHz,
        IClock? clock = null,
        RetryPolicy? retryPolicy = null,
        IDelayStrategy? delay = null)
    {
        DeviceId = deviceId;
        _busId = busId;
        _chipSelectLine = chipSelectLine;
        _clockFrequencyHz = clockFrequencyHz;
        _clock = clock ?? new StopwatchClock();
        _health = new DeviceHealthTracker(deviceId, _clock);
        _retry = new RetryRunner(retryPolicy ?? new RetryPolicy(), delay, (_, _) => _health.RecordRetry());
        _readCore = ReadCore;
        _latestReading = ImuData.Empty;
    }

    /// <summary>Creates a new BMI160 IMU device on a supplied SPI device.</summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="device">SPI device already connected to the chip. The driver takes ownership of it.</param>
    /// <param name="clock">Optional clock used for timestamps and health.</param>
    /// <param name="retryPolicy">Optional retry policy applied to reads.</param>
    /// <param name="delay">Optional delay strategy used between retries.</param>
    public Bmi160SpiImuDevice(
        string deviceId,
        ISpiDevice device,
        IClock? clock = null,
        RetryPolicy? retryPolicy = null,
        IDelayStrategy? delay = null)
    {
        DeviceId = deviceId;
        _device = device;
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
            if (_device == null)
            {
                _ownedBus = new SpiBusAdapter(_busId);
                _device = _ownedBus.OpenDevice(_chipSelectLine, _clockFrequencyHz, SpiMode.Mode0);
            }

            Span<byte> enable = stackalloc byte[1];
            ReadRegisters(SpiEnableRegister, enable);

            byte chipId = ReadRegister(ChipIdRegister);
            if (chipId != ExpectedChipId)
                throw new InvalidOperationException(
                    $"BMI160 returned chip ID 0x{chipId:X2}, expected 0x{ExpectedChipId:X2}.");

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
        _ownedBus?.Dispose();
        _ownedBus = null;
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
        Span<byte> result = stackalloc byte[1];
        ReadRegisters(register, result);
        return result[0];
    }

    private void ReadRegisters(byte startRegister, Span<byte> buffer)
    {
        Span<byte> writeBuffer = stackalloc byte[buffer.Length + 2];
        Span<byte> readBuffer = stackalloc byte[buffer.Length + 2];
        writeBuffer.Clear();
        writeBuffer[0] = (byte)(startRegister | SpiReadBit);

        _device!.TransferFullDuplex(writeBuffer, readBuffer);

        for (int i = 0; i < buffer.Length; i++)
            buffer[i] = readBuffer[i + 2];
    }

    private void WriteRegister(byte register, byte value)
    {
        Span<byte> buffer = stackalloc byte[] { (byte)(register & SpiWriteMask), value };
        _device!.Write(buffer);
    }

    private static short ReadInt16(Span<byte> buffer, int offset)
    {
        return (short)(buffer[offset] | (buffer[offset + 1] << 8));
    }
}
