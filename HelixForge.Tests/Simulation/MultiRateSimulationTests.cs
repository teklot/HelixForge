using System;
using HelixForge;
using HelixForge.Runtime;
using HelixForge.Simulation;

namespace HelixForge.Tests.Simulation;

public class MultiRateSimulationTests
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(10);

    [Fact]
    public void Engine_ImplementsRuntimeBackend()
    {
        var engine = new SimulationEngine(new DeviceRegistry(), null, new SimulationConfig { TimeStep = Step });

        Assert.IsAssignableFrom<IRuntimeBackend>(engine);
        Assert.Equal(Step, engine.TimeStep);
    }

    [Fact]
    public void Step_HonorsPerDeviceUpdateIntervals()
    {
        var registry = new DeviceRegistry();
        var fast = new CountingSensor("fast");
        var slow = new CountingSensor("slow");
        registry.Register(fast);
        registry.Register(slow);

        var config = new SimulationConfig { TimeStep = Step };
        config.SetDeviceUpdateInterval("slow", TimeSpan.FromMilliseconds(30));
        var engine = new SimulationEngine(registry, null, config);

        for (int i = 0; i < 6; i++)
            engine.Step();

        Assert.Equal(6, fast.UpdateCount);
        Assert.Equal(2, slow.UpdateCount);
        Assert.Equal(TimeSpan.FromMilliseconds(30), slow.LastDelta);
    }

    [Fact]
    public void Step_DeltaOverloadAdvancesVirtualTime()
    {
        var registry = new DeviceRegistry();
        var sensor = new CountingSensor("sensor-01");
        registry.Register(sensor);
        var engine = new SimulationEngine(registry, null, new SimulationConfig { TimeStep = Step });

        engine.Step(TimeSpan.FromMilliseconds(25));

        Assert.Equal(TimeSpan.FromMilliseconds(25), engine.CurrentTime);
        Assert.Equal(1, engine.StepCount);
        Assert.Equal(TimeSpan.FromMilliseconds(25), sensor.LastDelta);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Step_NonPositiveDelta_Throws(int milliseconds)
    {
        var engine = new SimulationEngine(new DeviceRegistry(), null, new SimulationConfig());

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            engine.Step(TimeSpan.FromMilliseconds(milliseconds)));
    }

    [Fact]
    public void Step_RaisesEventWithStepDetails()
    {
        var registry = new DeviceRegistry();
        registry.Register(new CountingSensor("sensor-01"));
        var engine = new SimulationEngine(registry, null, new SimulationConfig { TimeStep = Step });
        SimulationStepCompletedEventArgs? received = null;
        engine.StepCompleted += (_, e) => received = e;

        engine.Step();

        Assert.NotNull(received);
        Assert.Equal(1, received!.StepNumber);
        Assert.Equal(Step, received.TimeStep);
        Assert.Equal(Step, received.CurrentTime);
    }

    [Fact]
    public void Step_IsolatesDeviceFailureWhenConfigured()
    {
        var registry = new DeviceRegistry();
        registry.Register(new ThrowingSensor("broken"));
        var healthy = new CountingSensor("healthy");
        registry.Register(healthy);
        var config = new SimulationConfig
        {
            TimeStep = Step,
            ErrorPolicy = DeviceErrorPolicy.IsolateAndContinue
        };
        var engine = new SimulationEngine(registry, null, config);

        engine.Step();

        Assert.Equal(1, healthy.UpdateCount);
        Assert.Equal(1, engine.StepCount);
    }

    [Fact]
    public void Step_FailsFastByDefault()
    {
        var registry = new DeviceRegistry();
        registry.Register(new ThrowingSensor("broken"));
        var engine = new SimulationEngine(registry, null, new SimulationConfig { TimeStep = Step });

        Assert.Throws<InvalidOperationException>(() => engine.Step());
    }

    [Fact]
    public void RuntimeHost_DrivesSimulationEngineToDuration()
    {
        var registry = new DeviceRegistry();
        var sensor = new CountingSensor("sensor-01");
        registry.Register(sensor);
        var engine = new SimulationEngine(registry, null, new SimulationConfig { TimeStep = Step });
        using var host = new RuntimeHost(engine, new RuntimeHostOptions { Duration = TimeSpan.FromMilliseconds(50) });

        host.Run(null, TestContext.Current.CancellationToken);

        Assert.Equal(5, host.StepCount);
        Assert.Equal(5, sensor.UpdateCount);
        Assert.Equal(TimeSpan.FromMilliseconds(50), host.CurrentTime);
    }

    [Fact]
    public void Step_WithNoTelemetryOrSubscribers_DoesNotAllocate()
    {
        var registry = new DeviceRegistry();
        registry.Register(new CountingSensor("sensor-01"));
        registry.Register(new CountingSensor("sensor-02"));
        var engine = new SimulationEngine(registry, null, new SimulationConfig { TimeStep = Step });

        for (int i = 0; i < 100; i++)
            engine.Step();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            engine.Step();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    private sealed class CountingSensor : ISensor
    {
        public CountingSensor(string deviceId)
        {
            DeviceId = deviceId;
        }

        public string DeviceId { get; }

        public bool IsInitialized { get; private set; }

        public int UpdateCount { get; private set; }

        public TimeSpan LastDelta { get; private set; }

        public void Initialize()
        {
            IsInitialized = true;
        }

        public void Reset()
        {
            UpdateCount = 0;
            LastDelta = TimeSpan.Zero;
        }

        public void Update(TimeSpan deltaTime)
        {
            UpdateCount++;
            LastDelta = deltaTime;
        }

        public void Dispose()
        {
            IsInitialized = false;
        }
    }

    private sealed class ThrowingSensor : ISensor
    {
        public ThrowingSensor(string deviceId)
        {
            DeviceId = deviceId;
        }

        public string DeviceId { get; }

        public bool IsInitialized => true;

        public void Initialize()
        {
        }

        public void Reset()
        {
        }

        public void Update(TimeSpan deltaTime)
        {
            throw new InvalidOperationException($"Sensor '{DeviceId}' failed.");
        }

        public void Dispose()
        {
        }
    }
}
