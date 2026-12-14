using System;
using System.Collections.Generic;
using System.Device.Spi;
using HelixForge.Hardware.Transports;

namespace HelixForge.Testing;

/// <summary>
/// In-memory <see cref="ISpiBus"/> that opens register-backed devices.
/// </summary>
public sealed class FakeSpiBus : ISpiBus
{
    private readonly byte _chipId;

    /// <summary>
    /// Creates a bus whose devices start with a chip ID at register 0x00.
    /// </summary>
    /// <param name="chipId">Value placed in the chip-ID register. Defaults to the BMI160 ID.</param>
    public FakeSpiBus(byte chipId = 0xD1)
    {
        _chipId = chipId;
    }

    /// <summary>Gets the most recently opened device.</summary>
    public FakeSpiDevice? Device { get; private set; }

    /// <summary>Gets the chip-select line passed to the most recent open call.</summary>
    public int ChipSelectLine { get; private set; }

    /// <summary>Gets the clock frequency passed to the most recent open call.</summary>
    public int ClockFrequencyHz { get; private set; }

    /// <summary>Gets the SPI mode passed to the most recent open call.</summary>
    public SpiMode Mode { get; private set; }

    /// <summary>Gets a value indicating whether the bus has been disposed.</summary>
    public bool Disposed { get; private set; }

    /// <inheritdoc />
    public ISpiDevice OpenDevice(int chipSelectLine, int clockFrequencyHz, SpiMode mode)
    {
        ChipSelectLine = chipSelectLine;
        ClockFrequencyHz = clockFrequencyHz;
        Mode = mode;
        Device = new FakeSpiDevice(_chipId);
        return Device;
    }

    /// <inheritdoc />
    public void Dispose() => Disposed = true;
}

/// <summary>
/// In-memory <see cref="ISpiDevice"/> backed by a 256-byte register file.
/// </summary>
public sealed class FakeSpiDevice : ISpiDevice
{
    private const byte ReadBit = 0x80;

    private readonly byte[] _registers = new byte[256];

    /// <summary>
    /// Creates a device whose register 0x00 holds the supplied chip ID.
    /// </summary>
    /// <param name="chipId">Value placed in register 0x00.</param>
    public FakeSpiDevice(byte chipId = 0xD1)
    {
        _registers[0x00] = chipId;
    }

    /// <summary>Gets a value indicating whether the device has been disposed.</summary>
    public bool Disposed { get; private set; }

    /// <summary>Gets the addresses read since the device was created.</summary>
    public List<byte> ReadAddresses { get; } = new List<byte>();

    /// <summary>Gets the addresses written since the device was created.</summary>
    public List<byte> WrittenAddresses { get; } = new List<byte>();

    /// <summary>Sets a register value.</summary>
    /// <param name="address">Register address.</param>
    /// <param name="value">Value to store.</param>
    public void SetRegister(int address, byte value) => _registers[address & 0xFF] = value;

    /// <summary>Gets a register value.</summary>
    /// <param name="address">Register address.</param>
    public byte GetRegister(int address) => _registers[address & 0xFF];

    /// <inheritdoc />
    public void Read(Span<byte> buffer) => buffer.Clear();

    /// <inheritdoc />
    public void Write(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < 2)
            return;

        byte address = (byte)(buffer[0] & 0x7F);
        _registers[address] = buffer[1];
        WrittenAddresses.Add(address);
    }

    /// <inheritdoc />
    public void TransferFullDuplex(ReadOnlySpan<byte> writeBuffer, Span<byte> readBuffer)
    {
        readBuffer.Clear();

        if (writeBuffer.Length == 0)
            return;

        byte rawAddress = writeBuffer[0];
        if ((rawAddress & ReadBit) == 0)
        {
            if (writeBuffer.Length >= 2)
            {
                byte writeAddress = (byte)(rawAddress & 0x7F);
                _registers[writeAddress] = writeBuffer[1];
                WrittenAddresses.Add(writeAddress);
            }

            return;
        }

        byte readAddress = (byte)(rawAddress & 0x7F);
        ReadAddresses.Add(readAddress);

        int dataLength = writeBuffer.Length - 2;
        for (int i = 0; i < dataLength && i + 2 < readBuffer.Length; i++)
            readBuffer[i + 2] = _registers[(readAddress + i) & 0xFF];
    }

    /// <inheritdoc />
    public void Dispose() => Disposed = true;
}

/// <summary>
/// In-memory <see cref="ISerialTransport"/> with a feedable receive queue and
/// recorded writes.
/// </summary>
public sealed class FakeSerialTransport : ISerialTransport
{
    private readonly Queue<byte> _incoming = new Queue<byte>();

    /// <inheritdoc />
    public bool IsOpen { get; private set; }

    /// <summary>Gets a value indicating whether the transport has been disposed.</summary>
    public bool Disposed { get; private set; }

    /// <inheritdoc />
    public int BytesToRead => _incoming.Count;

    /// <summary>Gets the byte arrays written since the transport was created.</summary>
    public List<byte[]> Writes { get; } = new List<byte[]>();

    /// <summary>Queues bytes for the next read.</summary>
    /// <param name="bytes">Bytes to enqueue.</param>
    public void Feed(byte[] bytes)
    {
        foreach (byte value in bytes)
            _incoming.Enqueue(value);
    }

    /// <summary>Queues ASCII text for the next read.</summary>
    /// <param name="text">Text to enqueue.</param>
    public void Feed(string text) => Feed(System.Text.Encoding.ASCII.GetBytes(text));

    /// <inheritdoc />
    public void Open() => IsOpen = true;

    /// <inheritdoc />
    public void Close() => IsOpen = false;

    /// <inheritdoc />
    public byte[] ReadAvailable()
    {
        var result = _incoming.ToArray();
        _incoming.Clear();
        return result;
    }

    /// <inheritdoc />
    public void Write(byte[] bytes) => Writes.Add(bytes);

    /// <inheritdoc />
    public void Dispose()
    {
        IsOpen = false;
        Disposed = true;
    }
}

/// <summary>
/// In-memory <see cref="IPwmChannel"/> that records start/stop calls and the
/// current frequency and duty cycle.
/// </summary>
public sealed class FakePwmChannel : IPwmChannel
{
    /// <inheritdoc />
    public int Frequency { get; set; } = 50;

    /// <inheritdoc />
    public double DutyCycle { get; set; }

    /// <summary>Gets the number of times <see cref="Start"/> was called.</summary>
    public int StartCount { get; private set; }

    /// <summary>Gets the number of times <see cref="Stop"/> was called.</summary>
    public int StopCount { get; private set; }

    /// <summary>Gets a value indicating whether the channel has been disposed.</summary>
    public bool Disposed { get; private set; }

    /// <inheritdoc />
    public void Start() => StartCount++;

    /// <inheritdoc />
    public void Stop() => StopCount++;

    /// <inheritdoc />
    public void Dispose() => Disposed = true;
}

/// <summary>
/// In-memory <see cref="IDShotTransport"/> that records encoded frames.
/// </summary>
public sealed class FakeDShotTransport : IDShotTransport
{
    /// <summary>Gets the frames sent since the transport was created.</summary>
    public List<ushort> Frames { get; } = new List<ushort>();

    /// <summary>Gets a value indicating whether the transport has been disposed.</summary>
    public bool Disposed { get; private set; }

    /// <inheritdoc />
    public void SendFrame(ushort frame) => Frames.Add(frame);

    /// <inheritdoc />
    public void Dispose() => Disposed = true;
}
