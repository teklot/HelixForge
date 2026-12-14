using System;
using HelixForge.Hardware.Transports;

namespace HelixForge.Hardware.Drivers;

/// <summary>
/// PCA9685 16-channel, 12-bit PWM controller over I2C. Shared by
/// <see cref="Pca9685ServoDevice"/> instances; initialization is idempotent so
/// multiple devices can attach to the same controller.
/// </summary>
public sealed class Pca9685Controller : IDisposable
{
    private const int Mode1Register = 0x00;
    private const int Mode2Register = 0x01;
    private const int Led0OnLowRegister = 0x06;
    private const int PrescaleRegister = 0xFE;
    private const byte Mode1Sleep = 0x10;
    private const byte Mode1Wake = 0x00;
    private const byte Mode1Restart = 0x80;
    private const byte Mode2OutputDriver = 0x04;
    private const int ChannelCount = 16;

    private readonly int _busId;
    private readonly bool _ownsBus;
    private readonly Pca9685Config _config;
    private readonly int _prescale;
    private II2cBus? _bus;
    private II2cDevice? _device;

    /// <summary>
    /// Creates a controller on a physical I2C bus.
    /// </summary>
    /// <param name="busId">I2C bus ID (typically 1 on Raspberry Pi).</param>
    /// <param name="config">Optional controller configuration.</param>
    public Pca9685Controller(int busId, Pca9685Config? config = null)
    {
        _busId = busId;
        _ownsBus = true;
        _config = config ?? new Pca9685Config();
        _prescale = _config.ComputePrescale();
        PeriodMicroseconds = 1_000_000.0 / _config.FrequencyHz;
    }

    /// <summary>
    /// Creates a controller on a supplied I2C bus. The caller keeps ownership of the bus.
    /// </summary>
    /// <param name="bus">I2C bus to open the device on.</param>
    /// <param name="config">Optional controller configuration.</param>
    public Pca9685Controller(II2cBus bus, Pca9685Config? config = null)
    {
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _config = config ?? new Pca9685Config();
        _prescale = _config.ComputePrescale();
        PeriodMicroseconds = 1_000_000.0 / _config.FrequencyHz;
    }

    /// <summary>Gets a value indicating whether the controller has been initialized.</summary>
    public bool IsInitialized { get; private set; }

    /// <summary>Gets the programmed prescale value.</summary>
    public int Prescale => _prescale;

    /// <summary>Gets the PWM period in microseconds.</summary>
    public double PeriodMicroseconds { get; }

    /// <summary>Gets the number of PWM channels.</summary>
    public int Channels => ChannelCount;

    /// <summary>
    /// Wakes the controller, programs the prescale for the configured frequency,
    /// and restarts the PWM output. Safe to call more than once.
    /// </summary>
    public void Initialize()
    {
        if (IsInitialized)
            return;

        try
        {
            II2cBus bus = _bus ?? (_bus = new I2cBusAdapter(_busId));
            _device = bus.OpenDevice(_config.DeviceAddress);

            WriteRegister(Mode1Register, Mode1Sleep);
            WriteRegister(PrescaleRegister, (byte)_prescale);
            WriteRegister(Mode2Register, Mode2OutputDriver);
            WriteRegister(Mode1Register, Mode1Wake);
            WriteRegister(Mode1Register, Mode1Restart);

            IsInitialized = true;
        }
        catch
        {
            _device?.Dispose();
            _device = null;
            if (_ownsBus)
            {
                _bus?.Dispose();
                _bus = null;
            }

            throw;
        }
    }

    /// <summary>
    /// Sets the high-time pulse width for a channel.
    /// </summary>
    /// <param name="channel">Channel index, 0 through 15.</param>
    /// <param name="pulseMicroseconds">Pulse width in microseconds, clamped to the PWM period.</param>
    public void SetPulseMicroseconds(int channel, double pulseMicroseconds)
    {
        if (channel < 0 || channel >= ChannelCount)
            throw new ArgumentOutOfRangeException(nameof(channel), "The PCA9685 channel must be between 0 and 15.");
        if (!IsInitialized)
            throw new InvalidOperationException("The PCA9685 controller is not initialized.");

        double clamped = pulseMicroseconds;
        if (clamped < 0.0)
            clamped = 0.0;
        else if (clamped > PeriodMicroseconds)
            clamped = PeriodMicroseconds;

        int offCount = (int)Math.Round(clamped * 4096.0 / PeriodMicroseconds);
        if (offCount > 4095)
            offCount = 4095;

        int register = Led0OnLowRegister + (4 * channel);
        Span<byte> buffer = stackalloc byte[]
        {
            (byte)register,
            0x00,
            0x00,
            (byte)(offCount & 0xFF),
            (byte)((offCount >> 8) & 0x0F),
        };
        _device!.Write(buffer);
    }

    /// <summary>
    /// Turns a channel fully off.
    /// </summary>
    /// <param name="channel">Channel index, 0 through 15.</param>
    public void SetChannelOff(int channel)
    {
        if (channel < 0 || channel >= ChannelCount)
            throw new ArgumentOutOfRangeException(nameof(channel), "The PCA9685 channel must be between 0 and 15.");
        if (!IsInitialized)
            throw new InvalidOperationException("The PCA9685 controller is not initialized.");

        int register = Led0OnLowRegister + (4 * channel);
        Span<byte> buffer = stackalloc byte[] { (byte)register, 0x00, 0x00, 0x00, 0x10 };
        _device!.Write(buffer);
    }

    private void WriteRegister(int register, byte value)
    {
        Span<byte> buffer = stackalloc byte[] { (byte)register, value };
        _device!.Write(buffer);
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

        IsInitialized = false;
    }
}
