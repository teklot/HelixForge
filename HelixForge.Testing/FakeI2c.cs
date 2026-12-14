using System;
using System.Collections.Generic;
using HelixForge.Hardware.Transports;

namespace HelixForge.Testing;

/// <summary>
/// In-memory <see cref="II2cBus"/> that opens register-backed devices.
/// </summary>
public sealed class FakeI2cBus : II2cBus
{
    private readonly Dictionary<int, byte> _initialRegisters;

    /// <summary>
    /// Creates a bus whose devices start with a chip ID at a single register.
    /// </summary>
    /// <param name="chipId">Value placed in the chip-ID register. Defaults to the BMI160 ID.</param>
    /// <param name="chipIdRegister">Register address that holds the chip ID. Defaults to 0x00.</param>
    public FakeI2cBus(byte chipId = 0xD1, int chipIdRegister = 0x00)
    {
        _initialRegisters = new Dictionary<int, byte> { [chipIdRegister] = chipId };
    }

    /// <summary>
    /// Creates a bus whose devices start with a caller-provided register map.
    /// </summary>
    /// <param name="initialRegisters">Initial register values keyed by register address.</param>
    public FakeI2cBus(IDictionary<int, byte> initialRegisters)
    {
        if (initialRegisters == null)
            throw new ArgumentNullException(nameof(initialRegisters));

        _initialRegisters = new Dictionary<int, byte>(initialRegisters);
    }

    /// <summary>Gets the most recently opened device.</summary>
    public FakeI2cDevice? Device { get; private set; }

    /// <summary>Gets a value indicating whether the bus has been disposed.</summary>
    public bool Disposed { get; private set; }

    /// <inheritdoc />
    public II2cDevice OpenDevice(int deviceAddress)
    {
        Device = new FakeI2cDevice(deviceAddress, _initialRegisters);
        return Device;
    }

    /// <inheritdoc />
    public void Dispose() => Disposed = true;
}

/// <summary>
/// In-memory <see cref="II2cDevice"/> backed by a 256-byte register file.
/// </summary>
public sealed class FakeI2cDevice : II2cDevice
{
    private readonly byte[] _registers = new byte[256];

    /// <summary>
    /// Creates a device whose register 0x00 holds the supplied chip ID.
    /// </summary>
    /// <param name="deviceAddress">7-bit I2C address.</param>
    /// <param name="chipId">Value placed in register 0x00.</param>
    public FakeI2cDevice(int deviceAddress, byte chipId)
        : this(deviceAddress, new Dictionary<int, byte> { [0x00] = chipId })
    {
    }

    /// <summary>
    /// Creates a device with a caller-provided initial register map.
    /// </summary>
    /// <param name="deviceAddress">7-bit I2C address.</param>
    /// <param name="initialRegisters">Initial register values keyed by register address.</param>
    public FakeI2cDevice(int deviceAddress, IDictionary<int, byte> initialRegisters)
    {
        if (initialRegisters == null)
            throw new ArgumentNullException(nameof(initialRegisters));

        DeviceAddress = deviceAddress;
        foreach (KeyValuePair<int, byte> pair in initialRegisters)
            _registers[pair.Key & 0xFF] = pair.Value;
    }

    /// <inheritdoc />
    public int DeviceAddress { get; }

    /// <summary>Gets a value indicating whether the device has been disposed.</summary>
    public bool Disposed { get; private set; }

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
        if (buffer.Length < 1)
            return;

        int address = buffer[0];
        for (int i = 1; i < buffer.Length; i++)
            _registers[(address + i - 1) & 0xFF] = buffer[i];
    }

    /// <inheritdoc />
    public void WriteRead(ReadOnlySpan<byte> writeBuffer, Span<byte> readBuffer)
    {
        int startRegister = writeBuffer[0];
        for (int i = 0; i < readBuffer.Length; i++)
            readBuffer[i] = _registers[(startRegister + i) & 0xFF];
    }

    /// <inheritdoc />
    public void Dispose() => Disposed = true;
}

/// <summary>
/// In-memory <see cref="II2cBus"/> for devices with 16-bit big-endian registers,
/// such as the INA219. Each register address maps to one 16-bit value, matching
/// pointer-based register access rather than a byte-addressable memory map.
/// </summary>
public sealed class FakeI2cRegisterBus : II2cBus
{
    private readonly Dictionary<int, ushort> _initialRegisters;

    /// <summary>
    /// Creates a bus with an optional initial 16-bit register map.
    /// </summary>
    /// <param name="initialRegisters">Initial register values keyed by register address.</param>
    public FakeI2cRegisterBus(IDictionary<int, ushort>? initialRegisters = null)
    {
        _initialRegisters = initialRegisters == null
            ? new Dictionary<int, ushort>()
            : new Dictionary<int, ushort>(initialRegisters);
    }

    /// <summary>Gets the most recently opened device.</summary>
    public FakeI2cRegisterDevice? Device { get; private set; }

    /// <summary>Gets a value indicating whether the bus has been disposed.</summary>
    public bool Disposed { get; private set; }

    /// <inheritdoc />
    public II2cDevice OpenDevice(int deviceAddress)
    {
        Device = new FakeI2cRegisterDevice(deviceAddress, _initialRegisters);
        return Device;
    }

    /// <inheritdoc />
    public void Dispose() => Disposed = true;
}

/// <summary>
/// In-memory <see cref="II2cDevice"/> backed by a 16-bit big-endian register map.
/// </summary>
public sealed class FakeI2cRegisterDevice : II2cDevice
{
    private readonly Dictionary<int, ushort> _registers;

    /// <summary>
    /// Creates a device with a caller-provided initial register map.
    /// </summary>
    /// <param name="deviceAddress">7-bit I2C address.</param>
    /// <param name="initialRegisters">Initial 16-bit register values keyed by register address.</param>
    public FakeI2cRegisterDevice(int deviceAddress, IDictionary<int, ushort> initialRegisters)
    {
        DeviceAddress = deviceAddress;
        _registers = new Dictionary<int, ushort>(initialRegisters);
    }

    /// <inheritdoc />
    public int DeviceAddress { get; }

    /// <summary>Gets a value indicating whether the device has been disposed.</summary>
    public bool Disposed { get; private set; }

    /// <summary>Sets a 16-bit register value.</summary>
    /// <param name="address">Register address.</param>
    /// <param name="value">Value to store.</param>
    public void SetRegister(int address, ushort value) => _registers[address] = value;

    /// <summary>Gets a 16-bit register value.</summary>
    /// <param name="address">Register address.</param>
    public ushort GetRegister(int address) => _registers.TryGetValue(address, out ushort value) ? value : (ushort)0;

    /// <inheritdoc />
    public void Read(Span<byte> buffer) => buffer.Clear();

    /// <inheritdoc />
    public void Write(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < 3)
            return;

        int address = buffer[0];
        _registers[address] = (ushort)((buffer[1] << 8) | buffer[2]);
    }

    /// <inheritdoc />
    public void WriteRead(ReadOnlySpan<byte> writeBuffer, Span<byte> readBuffer)
    {
        if (writeBuffer.Length == 0 || readBuffer.Length == 0)
            return;

        ushort value = GetRegister(writeBuffer[0]);
        readBuffer[0] = (byte)(value >> 8);
        if (readBuffer.Length > 1)
            readBuffer[1] = (byte)(value & 0xFF);
        for (int i = 2; i < readBuffer.Length; i++)
            readBuffer[i] = 0;
    }

    /// <inheritdoc />
    public void Dispose() => Disposed = true;
}
