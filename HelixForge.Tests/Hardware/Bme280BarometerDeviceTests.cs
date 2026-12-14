using HelixForge;
using HelixForge.Hardware.Drivers;
using HelixForge.Testing;

namespace HelixForge.Tests.Hardware;

public class Bme280BarometerDeviceTests
{
    private const int ChipIdRegister = 0xD0;
    private const int CalibrationRegister = 0x88;
    private const int DataRegister = 0xF7;

    private static FakeI2cBus CreateBus(byte chipId = 0x60)
    {
        var registers = new Dictionary<int, byte>
        {
            [ChipIdRegister] = chipId,
        };

        WriteInt16(registers, CalibrationRegister + 0, 27504);
        WriteInt16(registers, CalibrationRegister + 2, 26435);
        WriteInt16(registers, CalibrationRegister + 4, -1000);
        WriteInt16(registers, CalibrationRegister + 6, 36477);
        WriteInt16(registers, CalibrationRegister + 8, -10685);
        WriteInt16(registers, CalibrationRegister + 10, 3024);
        WriteInt16(registers, CalibrationRegister + 12, 2855);
        WriteInt16(registers, CalibrationRegister + 14, 140);
        WriteInt16(registers, CalibrationRegister + 16, -7);
        WriteInt16(registers, CalibrationRegister + 18, 15500);
        WriteInt16(registers, CalibrationRegister + 20, -14600);
        WriteInt16(registers, CalibrationRegister + 22, 6000);

        WriteInt32Triplet(registers, DataRegister, 415148);
        WriteInt32Triplet(registers, DataRegister + 3, 519888);
        return new FakeI2cBus(registers);
    }

    private static void WriteInt16(IDictionary<int, byte> registers, int address, int value)
    {
        registers[address] = (byte)(value & 0xFF);
        registers[address + 1] = (byte)((value >> 8) & 0xFF);
    }

    private static void WriteInt32Triplet(IDictionary<int, byte> registers, int address, int value)
    {
        registers[address] = (byte)((value >> 12) & 0xFF);
        registers[address + 1] = (byte)((value >> 4) & 0xFF);
        registers[address + 2] = (byte)((value & 0x0F) << 4);
    }

    [Fact]
    public void Initialize_ConfiguresSensor()
    {
        var bus = CreateBus();
        using var barometer = new Bme280BarometerDevice("baro-01", bus);
        barometer.Initialize();

        Assert.True(barometer.IsInitialized);
        FakeI2cDevice device = bus.Device!;
        Assert.Equal(0x01, device.GetRegister(0xF2));
        Assert.Equal(0x00, device.GetRegister(0xF5));
        Assert.Equal(0x27, device.GetRegister(0xF4));
        Assert.Equal(DeviceHealthState.Healthy, barometer.Health.State);
    }

    [Fact]
    public void Initialize_WaitsForSensorStartup()
    {
        var delay = new ManualDelayStrategy();
        using var barometer = new Bme280BarometerDevice("baro-01", CreateBus(), delay: delay);

        barometer.Initialize();

        Assert.Contains(TimeSpan.FromMilliseconds(2), delay.Delays);
    }

    [Fact]
    public void Initialize_WrongChipId_ThrowsAndFaults()
    {
        var bus = CreateBus(chipId: 0x11);
        using var barometer = new Bme280BarometerDevice("baro-01", bus);

        Assert.Throws<InvalidOperationException>(() => barometer.Initialize());
        Assert.False(barometer.IsInitialized);
        Assert.Equal(DeviceHealthState.Faulted, barometer.Health.State);
    }

    [Fact]
    public void Initialize_Bmp280ChipId_AllowedByDefault()
    {
        var bus = CreateBus(chipId: 0x58);
        using var barometer = new Bme280BarometerDevice("baro-01", bus);

        barometer.Initialize();

        Assert.True(barometer.IsInitialized);
        Assert.Equal(0x00, bus.Device!.GetRegister(0xF2));
    }

    [Fact]
    public void Initialize_Bmp280RejectedWhenDisabled()
    {
        var bus = CreateBus(chipId: 0x58);
        using var barometer = new Bme280BarometerDevice(
            "baro-01",
            bus,
            new Bme280Config { AllowBmp280 = false });

        Assert.Throws<InvalidOperationException>(() => barometer.Initialize());
    }

    [Fact]
    public void Read_AppliesDatasheetCompensation()
    {
        var bus = CreateBus();
        using var barometer = new Bme280BarometerDevice("baro-01", bus);
        barometer.Initialize();

        BarometerData data = barometer.Read();

        Assert.Equal(1006.53, data.Pressure, 1);
        Assert.Equal(56.1, data.Altitude, 1);
        Assert.Equal(DeviceHealthState.Healthy, barometer.Health.State);
    }

    [Fact]
    public void Read_TimestampIsRelativeToInitialize()
    {
        var bus = CreateBus();
        var clock = new ManualClock(TimeSpan.FromSeconds(5));
        using var barometer = new Bme280BarometerDevice("baro-01", bus, clock: clock);
        barometer.Initialize();

        clock.Advance(TimeSpan.FromSeconds(2));
        BarometerData data = barometer.Read();

        Assert.Equal(TimeSpan.FromSeconds(2), data.Timestamp);
    }

    [Fact]
    public void Read_BeforeInitialize_Throws()
    {
        var bus = CreateBus();
        using var barometer = new Bme280BarometerDevice("baro-01", bus);

        Assert.Throws<InvalidOperationException>(() => barometer.Read());
    }

    [Fact]
    public void SelfTest_ReflectsChipPresence()
    {
        var bus = CreateBus();
        using var barometer = new Bme280BarometerDevice("baro-01", bus);

        Assert.False(barometer.SelfTest());
        barometer.Initialize();
        Assert.True(barometer.SelfTest());
    }

    [Fact]
    public void Dispose_ResetsState()
    {
        var bus = CreateBus();
        var barometer = new Bme280BarometerDevice("baro-01", bus);
        barometer.Initialize();

        barometer.Dispose();

        Assert.False(barometer.IsInitialized);
        Assert.Equal(DeviceHealthState.Unknown, barometer.Health.State);
    }

    [Fact]
    public void Read_SameInputs_ProduceIdenticalReadings()
    {
        using var first = new Bme280BarometerDevice("baro-01", CreateBus(), clock: new ManualClock());
        using var second = new Bme280BarometerDevice("baro-01", CreateBus(), clock: new ManualClock());
        first.Initialize();
        second.Initialize();

        Assert.Equal(first.Read(), second.Read());
    }
}
