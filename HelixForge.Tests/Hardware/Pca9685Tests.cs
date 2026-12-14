using HelixForge;
using HelixForge.Hardware.Drivers;
using HelixForge.Testing;

namespace HelixForge.Tests.Hardware;

public class Pca9685Tests
{
    private static FakeI2cBus CreateBus() => new FakeI2cBus(new Dictionary<int, byte>());

    [Fact]
    public void Controller_Initialize_ProgramsPrescaleForFiftyHertz()
    {
        var bus = CreateBus();
        using var controller = new Pca9685Controller(bus);

        controller.Initialize();

        Assert.True(controller.IsInitialized);
        Assert.Equal(121, controller.Prescale);
        Assert.Equal(121, bus.Device!.GetRegister(0xFE));
        Assert.Equal(0x04, bus.Device!.GetRegister(0x01));
    }

    [Fact]
    public void Controller_Initialize_IsIdempotent()
    {
        var bus = CreateBus();
        using var controller = new Pca9685Controller(bus);

        controller.Initialize();
        controller.Initialize();

        Assert.True(controller.IsInitialized);
    }

    [Fact]
    public void Controller_SetPulse_WritesLedRegisters()
    {
        var bus = CreateBus();
        using var controller = new Pca9685Controller(bus);
        controller.Initialize();

        controller.SetPulseMicroseconds(0, 1500.0);

        FakeI2cDevice device = bus.Device!;
        Assert.Equal(0x00, device.GetRegister(0x06));
        Assert.Equal(0x00, device.GetRegister(0x07));
        Assert.Equal(0x33, device.GetRegister(0x08));
        Assert.Equal(0x01, device.GetRegister(0x09));
    }

    [Fact]
    public void Controller_SetPulse_ClampsToPeriod()
    {
        var bus = CreateBus();
        using var controller = new Pca9685Controller(bus);
        controller.Initialize();

        controller.SetPulseMicroseconds(1, 50_000.0);

        FakeI2cDevice device = bus.Device!;
        Assert.Equal(0xFF, device.GetRegister(0x0A + 2));
        Assert.Equal(0x0F, device.GetRegister(0x0A + 3));
    }

    [Fact]
    public void Controller_SetPulse_InvalidChannel_Throws()
    {
        var bus = CreateBus();
        using var controller = new Pca9685Controller(bus);
        controller.Initialize();

        Assert.Throws<ArgumentOutOfRangeException>(() => controller.SetPulseMicroseconds(16, 1500.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => controller.SetPulseMicroseconds(-1, 1500.0));
    }

    [Fact]
    public void Controller_SetPulse_BeforeInitialize_Throws()
    {
        var bus = CreateBus();
        using var controller = new Pca9685Controller(bus);

        Assert.Throws<InvalidOperationException>(() => controller.SetPulseMicroseconds(0, 1500.0));
    }

    [Fact]
    public void Controller_InvalidFrequency_Throws()
    {
        var bus = CreateBus();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new Pca9685Controller(bus, new Pca9685Config { FrequencyHz = 0.0 }));
    }

    [Fact]
    public void Servo_Initialize_WritesInitialPulse()
    {
        var bus = CreateBus();
        using var controller = new Pca9685Controller(bus);
        using var servo = new Pca9685ServoDevice("servo-01", controller);
        servo.Initialize();

        Assert.True(servo.IsInitialized);
        Assert.True(servo.IsActive);
        Assert.Equal(90.0, servo.Angle, 6);
        Assert.Equal(90.0, servo.TargetAngle, 6);
        Assert.Equal(0x33, bus.Device!.GetRegister(0x08));
        Assert.Equal(0x01, bus.Device!.GetRegister(0x09));
    }

    [Fact]
    public void Servo_SetAngle_ClampsToLimits()
    {
        var bus = CreateBus();
        using var controller = new Pca9685Controller(bus);
        using var servo = new Pca9685ServoDevice("servo-01", controller);
        servo.Initialize();

        servo.SetAngle(270.0);
        Assert.Equal(180.0, servo.TargetAngle, 6);

        servo.SetAngle(-30.0);
        Assert.Equal(0.0, servo.TargetAngle, 6);
    }

    [Fact]
    public void Servo_Update_SlewsTowardTarget()
    {
        var bus = CreateBus();
        using var controller = new Pca9685Controller(bus);
        using var servo = new Pca9685ServoDevice(
            "servo-01",
            controller,
            new Pca9685ServoConfig { SlewRate = 180.0 });
        servo.Initialize();
        servo.SetAngle(180.0);

        servo.Update(TimeSpan.FromSeconds(0.1));
        Assert.Equal(108.0, servo.Angle, 3);

        servo.Update(TimeSpan.FromSeconds(1.0));
        Assert.Equal(180.0, servo.Angle, 3);
        Assert.Equal(0x00, bus.Device!.GetRegister(0x08));
        Assert.Equal(0x02, bus.Device!.GetRegister(0x09));
    }

    [Fact]
    public void Servo_SetAngle_BeforeInitialize_Throws()
    {
        var bus = CreateBus();
        using var controller = new Pca9685Controller(bus);
        using var servo = new Pca9685ServoDevice("servo-01", controller);

        Assert.Throws<InvalidOperationException>(() => servo.SetAngle(90.0));
    }

    [Fact]
    public void Servo_SharedController_SupportsMultipleChannels()
    {
        var bus = CreateBus();
        using var controller = new Pca9685Controller(bus);
        using var first = new Pca9685ServoDevice(
            "servo-01",
            controller,
            new Pca9685ServoConfig { Channel = 0 });
        using var second = new Pca9685ServoDevice(
            "servo-02",
            controller,
            new Pca9685ServoConfig { Channel = 1 });
        first.Initialize();
        second.Initialize();

        second.SetAngle(0.0);
        second.Update(TimeSpan.FromSeconds(1.0));

        int secondOff = (bus.Device!.GetRegister(0x0D) << 8) | bus.Device!.GetRegister(0x0C);
        int firstOff = (bus.Device!.GetRegister(0x09) << 8) | bus.Device!.GetRegister(0x08);
        Assert.Equal(102, secondOff);
        Assert.Equal(307, firstOff);
    }

    [Fact]
    public void Servo_SelfTest_ReflectsInitialization()
    {
        var bus = CreateBus();
        using var controller = new Pca9685Controller(bus);
        using var servo = new Pca9685ServoDevice("servo-01", controller);

        Assert.False(servo.SelfTest());
        servo.Initialize();
        Assert.True(servo.SelfTest());
    }

    [Fact]
    public void Servo_Reset_ReturnsToInitialAngle()
    {
        var bus = CreateBus();
        using var controller = new Pca9685Controller(bus);
        using var servo = new Pca9685ServoDevice(
            "servo-01",
            controller,
            new Pca9685ServoConfig { InitialAngle = 45.0 });
        servo.Initialize();
        servo.SetAngle(120.0);
        servo.Update(TimeSpan.FromSeconds(1.0));

        servo.Reset();

        Assert.Equal(45.0, servo.Angle, 6);
        Assert.Equal(45.0, servo.TargetAngle, 6);
    }

    [Fact]
    public void Servo_Config_InvalidRange_Throws()
    {
        var bus = CreateBus();
        using var controller = new Pca9685Controller(bus);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new Pca9685ServoDevice(
                "servo-01",
                controller,
                new Pca9685ServoConfig { MinAngle = 180.0, MaxAngle = 0.0 }));
    }

    [Fact]
    public void Servo_SameCommands_ProduceIdenticalRegisterState()
    {
        var firstBus = CreateBus();
        var secondBus = CreateBus();
        using var firstController = new Pca9685Controller(firstBus);
        using var secondController = new Pca9685Controller(secondBus);
        using var first = new Pca9685ServoDevice("servo-01", firstController);
        using var second = new Pca9685ServoDevice("servo-01", secondController);
        first.Initialize();
        second.Initialize();

        first.SetAngle(150.0);
        second.SetAngle(150.0);
        first.Update(TimeSpan.FromSeconds(0.25));
        second.Update(TimeSpan.FromSeconds(0.25));

        Assert.Equal(first.Angle, second.Angle);
        for (int register = 0; register < 0x10; register++)
            Assert.Equal(firstBus.Device!.GetRegister(register), secondBus.Device!.GetRegister(register));
    }
}
