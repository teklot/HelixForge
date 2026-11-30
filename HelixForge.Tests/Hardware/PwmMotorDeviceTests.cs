using System;
using HelixForge.Hardware.Drivers;
using HelixForge.Hardware.Transports;

namespace HelixForge.Tests.Hardware;

public class PwmMotorDeviceTests
{
    [Fact]
    public void Initialize_StartsChannelAndMarksActive()
    {
        var channel = new FakePwmChannel();

        using var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero);
        motor.Initialize();

        Assert.Equal(1, channel.StartCount);
        Assert.True(motor.IsInitialized);
        Assert.True(motor.IsActive);
    }

    [Theory]
    [InlineData(0.0, 0.05)]
    [InlineData(0.5, 0.075)]
    [InlineData(1.0, 0.10)]
    public void SetThrottle_MapsToPulseWidthDutyCycle(double throttle, double expectedDutyCycle)
    {
        var channel = new FakePwmChannel();
        using var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero);
        motor.Initialize();

        motor.SetThrottle(throttle);

        Assert.Equal(expectedDutyCycle, channel.DutyCycle, 6);
        Assert.Equal(throttle, motor.Throttle);
    }

    [Fact]
    public void SetThrottle_BeforeInitialize_Throws()
    {
        var channel = new FakePwmChannel();
        using var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero);

        Assert.Throws<InvalidOperationException>(() => motor.SetThrottle(0.5));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    public void SetThrottle_OutOfRange_Throws(double throttle)
    {
        var channel = new FakePwmChannel();
        using var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero);
        motor.Initialize();

        Assert.Throws<ArgumentOutOfRangeException>(() => motor.SetThrottle(throttle));
    }

    [Fact]
    public void Reset_SetsZeroThrottle()
    {
        var channel = new FakePwmChannel();
        using var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero);
        motor.Initialize();
        motor.SetThrottle(0.8);

        motor.Reset();

        Assert.Equal(0.0, motor.Throttle);
        Assert.Equal(0.05, channel.DutyCycle, 6);
        Assert.True(motor.IsActive);
    }

    [Fact]
    public void Initialize_Twice_Throws()
    {
        var channel = new FakePwmChannel();
        using var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero);
        motor.Initialize();

        Assert.Throws<InvalidOperationException>(() => motor.Initialize());
    }

    [Fact]
    public void Dispose_DisarmsStopsAndDisposesChannel()
    {
        var channel = new FakePwmChannel();
        var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero);
        motor.Initialize();
        motor.SetThrottle(0.7);

        motor.Dispose();

        Assert.Equal(0.05, channel.DutyCycle, 6);
        Assert.Equal(1, channel.StopCount);
        Assert.True(channel.Disposed);
        Assert.Equal(0.0, motor.Throttle);
        Assert.False(motor.IsInitialized);
        Assert.False(motor.IsActive);
    }

    [Fact]
    public void Reset_AfterDispose_DoesNotThrowAndStaysInactive()
    {
        var channel = new FakePwmChannel();
        var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero);
        motor.Initialize();
        motor.SetThrottle(0.7);
        motor.Dispose();

        motor.Reset();

        Assert.Equal(0.0, motor.Throttle);
        Assert.False(motor.IsInitialized);
        Assert.False(motor.IsActive);
    }

    [Fact]
    public void Initialize_HonorsConfiguredArmDelay()
    {
        var channel = new FakePwmChannel();
        var delay = new ManualDelayStrategy();
        var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.FromMilliseconds(20), delay);

        motor.Initialize();

        Assert.Equal(1, delay.WaitCount);
        Assert.Equal(TimeSpan.FromMilliseconds(20), delay.Delays[0]);
        motor.Dispose();
    }

    [Fact]
    public void Initialize_ZeroArmDelay_DoesNotWait()
    {
        var delay = new ManualDelayStrategy();
        using var motor = new PwmMotorDevice("motor-01", new FakePwmChannel(), TimeSpan.Zero, delay);

        motor.Initialize();

        Assert.Equal(0, delay.WaitCount);
    }

    [Fact]
    public void Initialize_ArmsMotor()
    {
        using var motor = new PwmMotorDevice("motor-01", new FakePwmChannel(), TimeSpan.Zero);

        motor.Initialize();

        Assert.True(motor.IsArmed);
        Assert.Equal(DeviceHealthState.Healthy, motor.Health.State);
    }

    [Fact]
    public void Disarm_RejectsThrottleCommands()
    {
        using var motor = new PwmMotorDevice("motor-01", new FakePwmChannel(), TimeSpan.Zero);
        motor.Initialize();

        motor.Disarm();

        Assert.False(motor.IsArmed);
        Assert.Throws<InvalidOperationException>(() => motor.SetThrottle(0.5));
    }

    [Fact]
    public void Disarm_WritesNeutralDutyAndClearsThrottle()
    {
        var channel = new FakePwmChannel();
        using var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero);
        motor.Initialize();
        motor.SetThrottle(0.8);

        motor.Disarm();

        Assert.Equal(0.0, motor.Throttle);
        Assert.Equal(0.05, channel.DutyCycle, 6);
    }

    [Fact]
    public void Arm_AfterDisarm_RestoresThrottleCommands()
    {
        var channel = new FakePwmChannel();
        using var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero);
        motor.Initialize();
        motor.Disarm();

        motor.Arm();
        motor.SetThrottle(0.5);

        Assert.True(motor.IsArmed);
        Assert.Equal(0.5, motor.Throttle);
        Assert.Equal(0.075, channel.DutyCycle, 6);
    }

    [Fact]
    public void Arm_BeforeInitialize_Throws()
    {
        using var motor = new PwmMotorDevice("motor-01", new FakePwmChannel(), TimeSpan.Zero);

        Assert.Throws<InvalidOperationException>(() => motor.Arm());
    }

    [Fact]
    public void Update_WithSlewRate_LimitsThrottleChange()
    {
        var channel = new FakePwmChannel();
        using var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero)
        {
            MaxThrottleSlewRate = 1.0
        };
        motor.Initialize();
        motor.SetThrottle(1.0);

        motor.Update(TimeSpan.FromMilliseconds(100));

        Assert.Equal(1.0, motor.Throttle);
        Assert.Equal(0.055, channel.DutyCycle, 6);

        motor.Update(TimeSpan.FromMilliseconds(100));

        Assert.Equal(0.06, channel.DutyCycle, 6);
    }

    [Fact]
    public void Update_WithoutSlewRate_AppliesThrottleImmediately()
    {
        var channel = new FakePwmChannel();
        using var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero);
        motor.Initialize();

        motor.SetThrottle(0.5);
        motor.Update(TimeSpan.FromMilliseconds(10));

        Assert.Equal(0.075, channel.DutyCycle, 6);
    }

    [Fact]
    public void Update_WatchdogDisarmsAfterCommandTimeout()
    {
        var clock = new ManualClock();
        var channel = new FakePwmChannel();
        using var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero, delay: null, clock: clock)
        {
            CommandTimeout = TimeSpan.FromMilliseconds(50)
        };
        motor.Initialize();
        motor.SetThrottle(0.5);

        clock.Advance(TimeSpan.FromMilliseconds(40));
        motor.Update(TimeSpan.FromMilliseconds(10));

        Assert.True(motor.IsArmed);

        clock.Advance(TimeSpan.FromMilliseconds(20));
        motor.Update(TimeSpan.FromMilliseconds(10));

        Assert.False(motor.IsArmed);
        Assert.Equal(0.0, motor.Throttle);
        Assert.Equal(0.05, channel.DutyCycle, 6);
    }

    [Fact]
    public void Update_WithoutCommandTimeout_NeverDisarms()
    {
        var clock = new ManualClock();
        using var motor = new PwmMotorDevice("motor-01", new FakePwmChannel(), TimeSpan.Zero, delay: null, clock: clock);
        motor.Initialize();
        motor.SetThrottle(0.5);

        clock.Advance(TimeSpan.FromSeconds(30));
        motor.Update(TimeSpan.FromMilliseconds(10));

        Assert.True(motor.IsArmed);
    }

    [Fact]
    public void Update_BeforeInitialize_DoesNothing()
    {
        var channel = new FakePwmChannel();
        using var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero);

        motor.Update(TimeSpan.FromMilliseconds(10));

        Assert.Equal(0.0, channel.DutyCycle);
    }

    [Fact]
    public void Initialize_FailingChannel_MarksFaulted()
    {
        var channel = new ThrowingPwmChannel();

        using var motor = new PwmMotorDevice("motor-01", channel, TimeSpan.Zero);

        Assert.Throws<InvalidOperationException>(() => motor.Initialize());
        Assert.Equal(DeviceHealthState.Faulted, motor.Health.State);
        Assert.Equal("channel start failed", motor.Health.LastError);
        Assert.False(motor.IsInitialized);
    }

    [Fact]
    public void SelfTest_ReflectsInitializationState()
    {
        using var motor = new PwmMotorDevice("motor-01", new FakePwmChannel(), TimeSpan.Zero);

        Assert.False(motor.SelfTest());

        motor.Initialize();
        Assert.True(motor.SelfTest());

        motor.Dispose();
        Assert.False(motor.SelfTest());
        Assert.Equal(DeviceHealthState.Unknown, motor.Health.State);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    public void MaxThrottleSlewRate_InvalidValues_Throw(double rate)
    {
        using var motor = new PwmMotorDevice("motor-01", new FakePwmChannel(), TimeSpan.Zero);

        Assert.Throws<ArgumentOutOfRangeException>(() => motor.MaxThrottleSlewRate = rate);
    }

    [Fact]
    public void MaxThrottleSlewRate_PositiveInfinityDisablesLimiting()
    {
        using var motor = new PwmMotorDevice("motor-01", new FakePwmChannel(), TimeSpan.Zero)
        {
            MaxThrottleSlewRate = 2.0
        };

        motor.MaxThrottleSlewRate = double.PositiveInfinity;

        Assert.Equal(double.PositiveInfinity, motor.MaxThrottleSlewRate);
    }

    private sealed class ThrowingPwmChannel : IPwmChannel
    {
        public int Frequency { get; set; }

        public double DutyCycle { get; set; }

        public void Start() => throw new InvalidOperationException("channel start failed");

        public void Stop()
        {
        }

        public void Dispose()
        {
        }
    }
}
