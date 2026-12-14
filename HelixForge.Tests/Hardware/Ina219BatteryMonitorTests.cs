using HelixForge;
using HelixForge.Hardware.Drivers;
using HelixForge.Testing;

namespace HelixForge.Tests.Hardware;

public class Ina219BatteryMonitorTests
{
    private const int ConfigRegister = 0x00;
    private const int BusVoltageRegister = 0x02;
    private const int CurrentRegister = 0x04;
    private const int CalibrationRegister = 0x05;

    private static ushort EncodeBusVoltage(double volts) =>
        (ushort)((int)Math.Round(volts / 0.004) << 3);

    private static ushort EncodeCurrent(double amps, double maxExpectedCurrent = 3.2) =>
        unchecked((ushort)(short)Math.Round(amps / (maxExpectedCurrent / 32768.0)));

    private static FakeI2cRegisterBus CreateBus(double volts, double amps)
    {
        return new FakeI2cRegisterBus(new Dictionary<int, ushort>
        {
            [BusVoltageRegister] = EncodeBusVoltage(volts),
            [CurrentRegister] = EncodeCurrent(amps),
        });
    }

    [Fact]
    public void Initialize_ProgramsConfigurationAndCalibration()
    {
        var bus = CreateBus(12.0, 0.0);
        using var battery = new Ina219BatteryMonitor("batt-01", bus);

        battery.Initialize();

        Assert.True(battery.IsInitialized);
        Assert.Equal(0x399F, bus.Device!.GetRegister(ConfigRegister));
        Assert.Equal(4194, bus.Device!.GetRegister(CalibrationRegister));
        Assert.Equal(DeviceHealthState.Healthy, battery.Health.State);
    }

    [Fact]
    public void Initialize_SelectsShuntGainFromExpectedCurrent()
    {
        var bus = CreateBus(12.0, 0.0);
        using var battery = new Ina219BatteryMonitor(
            "batt-01",
            bus,
            new Ina219Config { ShuntResistanceOhms = 0.01, MaxExpectedCurrentAmps = 3.2 });

        battery.Initialize();

        // 3.2 A * 0.01 ohm = 32 mV, so the +/-40 mV gain range is selected.
        ushort config = bus.Device!.GetRegister(ConfigRegister);
        Assert.Equal(0, (config >> 11) & 0x03);
    }

    [Fact]
    public void Read_ReportsVoltageCurrentAndDerivedCharge()
    {
        var bus = CreateBus(3.6, 1.0);
        using var battery = new Ina219BatteryMonitor("batt-01", bus);
        battery.Initialize();

        BatteryData data = battery.Read();

        Assert.Equal(3.6, data.Voltage, 3);
        Assert.Equal(1.0, data.Current, 3);
        Assert.Equal(0.5, data.ChargeFraction, 3);
    }

    [Fact]
    public void Read_ChargeIsClampedToValidRange()
    {
        var bus = CreateBus(5.0, 0.0);
        using var battery = new Ina219BatteryMonitor("batt-01", bus);
        battery.Initialize();

        Assert.Equal(1.0, battery.Read().ChargeFraction, 6);
    }

    [Fact]
    public void Read_NegativeCurrent_IsPreserved()
    {
        var bus = CreateBus(3.6, -0.5);
        using var battery = new Ina219BatteryMonitor("batt-01", bus);
        battery.Initialize();

        Assert.Equal(-0.5, battery.Read().Current, 3);
    }

    [Fact]
    public void Read_TimestampIsRelativeToInitialize()
    {
        var bus = CreateBus(3.6, 0.0);
        var clock = new ManualClock(TimeSpan.FromSeconds(10));
        using var battery = new Ina219BatteryMonitor("batt-01", bus, clock: clock);
        battery.Initialize();

        clock.Advance(TimeSpan.FromSeconds(4));

        Assert.Equal(TimeSpan.FromSeconds(4), battery.Read().Timestamp);
    }

    [Fact]
    public void Read_BeforeInitialize_Throws()
    {
        var bus = CreateBus(3.6, 0.0);
        using var battery = new Ina219BatteryMonitor("batt-01", bus);

        Assert.Throws<InvalidOperationException>(() => battery.Read());
    }

    [Fact]
    public void SelfTest_ComparesProgrammedConfiguration()
    {
        var bus = CreateBus(3.6, 0.0);
        using var battery = new Ina219BatteryMonitor("batt-01", bus);

        Assert.False(battery.SelfTest());
        battery.Initialize();
        Assert.True(battery.SelfTest());

        bus.Device!.SetRegister(ConfigRegister, 0x0000);
        Assert.False(battery.SelfTest());
    }

    [Fact]
    public void Read_SameInputs_ProduceIdenticalReadings()
    {
        using var first = new Ina219BatteryMonitor("batt-01", CreateBus(3.6, 0.75), clock: new ManualClock());
        using var second = new Ina219BatteryMonitor("batt-01", CreateBus(3.6, 0.75), clock: new ManualClock());
        first.Initialize();
        second.Initialize();

        Assert.Equal(first.Read(), second.Read());
    }

    [Fact]
    public void Config_InvalidVoltageRange_Throws()
    {
        var bus = CreateBus(3.6, 0.0);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new Ina219BatteryMonitor(
                "batt-01",
                bus,
                new Ina219Config { EmptyVoltage = 4.2, FullVoltage = 3.0 }));
    }

    [Fact]
    public void Config_ShuntVoltageTooHigh_Throws()
    {
        var bus = CreateBus(3.6, 0.0);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new Ina219BatteryMonitor(
                "batt-01",
                bus,
                new Ina219Config { ShuntResistanceOhms = 0.5, MaxExpectedCurrentAmps = 3.2 }));
    }
}
