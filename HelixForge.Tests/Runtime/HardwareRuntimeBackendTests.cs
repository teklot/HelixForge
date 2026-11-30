using System;
using HelixForge;
using HelixForge.Hardware;
using HelixForge.Runtime;
using HelixForge.Simulation;
using HelixForge.Telemetry;

namespace HelixForge.Tests.Runtime;

public class HardwareRuntimeBackendTests
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(10);

    private static HardwareRuntimeOptions CreateOptions(DeviceErrorPolicy policy = DeviceErrorPolicy.FailFast)
    {
        return new HardwareRuntimeOptions { TimeStep = Step, ErrorPolicy = policy };
    }

    [Fact]
    public void Step_AdvancesTimeAndStepCount()
    {
        var backend = new HardwareRuntimeBackend(new DeviceRegistry(), null, CreateOptions());

        backend.Step(Step);
        backend.Step(Step);

        Assert.Equal(TimeSpan.FromMilliseconds(20), backend.CurrentTime);
        Assert.Equal(2, backend.StepCount);
        Assert.Equal(Step, backend.TimeStep);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Step_NonPositiveDelta_Throws(int milliseconds)
    {
        var backend = new HardwareRuntimeBackend(new DeviceRegistry(), null, CreateOptions());

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            backend.Step(TimeSpan.FromMilliseconds(milliseconds)));
    }

    [Fact]
    public void Step_UpdatesTickableDevices()
    {
        var registry = new DeviceRegistry();
        var sensor = new RecordingTickable("sensor-01");
        var actuator = new RecordingTickable("motor-01");
        registry.Register(sensor);
        registry.Register(actuator);
        var backend = new HardwareRuntimeBackend(registry, null, CreateOptions());

        backend.Step(Step);

        Assert.Equal(1, sensor.UpdateCount);
        Assert.Equal(1, actuator.UpdateCount);
        Assert.Equal(Step, sensor.LastDelta);
    }

    [Fact]
    public void Step_MultiRate_RespectsConfiguredIntervals()
    {
        var registry = new DeviceRegistry();
        var fast = new RecordingTickable("fast");
        var slow = new RecordingTickable("slow");
        registry.Register(fast);
        registry.Register(slow);
        HardwareRuntimeOptions options = CreateOptions();
        options.SetDeviceUpdateInterval("slow", TimeSpan.FromMilliseconds(30));
        var backend = new HardwareRuntimeBackend(registry, null, options);

        for (int i = 0; i < 6; i++)
            backend.Step(Step);

        Assert.Equal(6, fast.UpdateCount);
        Assert.Equal(2, slow.UpdateCount);
    }

    [Fact]
    public void Step_IsolateAndContinue_ContinuesAfterDeviceFailure()
    {
        var registry = new DeviceRegistry();
        registry.Register(new RecordingTickable("broken", throwOnUpdate: true));
        var healthy = new RecordingTickable("healthy");
        registry.Register(healthy);
        var monitor = new DeviceHealthMonitor();
        var backend = new HardwareRuntimeBackend(registry, null, CreateOptions(DeviceErrorPolicy.IsolateAndContinue), monitor);

        backend.Step(Step);

        Assert.Equal(1, healthy.UpdateCount);
        Assert.Equal(DeviceHealthState.Faulted, monitor.GetSnapshot("broken").State);
        Assert.Equal(DeviceHealthState.Healthy, monitor.GetSnapshot("healthy").State);
    }

    [Fact]
    public void Step_FailFast_RethrowsDeviceFailure()
    {
        var registry = new DeviceRegistry();
        registry.Register(new RecordingTickable("broken", throwOnUpdate: true));
        var backend = new HardwareRuntimeBackend(registry, null, CreateOptions());

        Assert.Throws<InvalidOperationException>(() => backend.Step(Step));
    }

    [Fact]
    public void Step_PublishesTelemetryWithBackendTimestamp()
    {
        var registry = new DeviceRegistry();
        var motor = new SimMotorDevice("motor-01", new MotorSimConfig());
        registry.Register(motor);
        motor.Initialize();

        var telemetry = new TelemetryBus();
        var events = new List<TelemetryEvent>();
        telemetry.AddSink(new DelegateSink(events.Add));

        var backend = new HardwareRuntimeBackend(registry, telemetry, CreateOptions());
        backend.Step(Step);

        Assert.Contains(events, e => e.DeviceId == "motor-01" && e.MetricName == "throttle");
        Assert.All(events, e => Assert.Equal(Step, e.Timestamp));

        telemetry.Dispose();
    }

    [Fact]
    public void Step_WithoutTelemetry_DoesNotThrow()
    {
        var registry = new DeviceRegistry();
        registry.Register(new SimMotorDevice("motor-01", new MotorSimConfig()));
        var backend = new HardwareRuntimeBackend(registry, null, CreateOptions());

        backend.Step(Step);

        Assert.Equal(1, backend.StepCount);
    }

    [Fact]
    public void Reset_RestoresTimeCountAndDevices()
    {
        var registry = new DeviceRegistry();
        var device = new RecordingTickable("device-01");
        registry.Register(device);
        var backend = new HardwareRuntimeBackend(registry, null, CreateOptions());
        backend.Step(Step);
        backend.Step(Step);

        backend.Reset();

        Assert.Equal(TimeSpan.Zero, backend.CurrentTime);
        Assert.Equal(0, backend.StepCount);
        Assert.Equal(0, device.UpdateCount);
    }

    [Fact]
    public void Step_UpdatesNonSensorTickablesSuchAsMotors()
    {
        var registry = new DeviceRegistry();
        var motor = new SimMotorDevice("motor-01", new MotorSimConfig());
        registry.Register(motor);
        motor.Initialize();
        var backend = new HardwareRuntimeBackend(registry, null, CreateOptions());

        backend.Step(Step);

        Assert.Equal(1, backend.StepCount);
    }

    [Fact]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => new HardwareRuntimeBackend(null!, null, CreateOptions()));
        Assert.Throws<ArgumentNullException>(() => new HardwareRuntimeBackend(new DeviceRegistry(), null, null!));
    }

    [Fact]
    public void Options_SetDeviceUpdateInterval_ValidatesArguments()
    {
        var options = new HardwareRuntimeOptions();

        Assert.Throws<ArgumentException>(() => options.SetDeviceUpdateInterval(string.Empty, Step));
        Assert.Throws<ArgumentOutOfRangeException>(() => options.SetDeviceUpdateInterval("device-01", TimeSpan.Zero));
    }
}
