using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HelixForge;
using HelixForge.Simulation;
using HelixForge.Telemetry;

namespace HelixForge.Tests.Telemetry;

public class TelemetryReadSideTests
{
    [Fact]
    public void TryGetLatest_BeforePublish_ReturnsFalse()
    {
        using var bus = new TelemetryBus();

        Assert.False(bus.TryGetLatest("imu-01", "orientation.x", out _));
        Assert.Equal(0, bus.LatestCount);
    }

    [Fact]
    public void TryGetLatest_Scalar_ReturnsValueAndTimestamp()
    {
        using var bus = new TelemetryBus();
        bus.Publish("imu-01", "orientation.x", 1.5, TimeSpan.FromSeconds(2));

        Assert.True(bus.TryGetLatest("imu-01", "orientation.x", out TelemetryEvent latest));
        Assert.Equal(1.5, latest.DoubleValue);
        Assert.False(latest.IsVector);
        Assert.Equal(TimeSpan.FromSeconds(2), latest.Timestamp);
    }

    [Fact]
    public void TryGetLatest_Vector_ReturnsVector()
    {
        using var bus = new TelemetryBus();
        var value = new Vector3(1.0, 2.0, 3.0);
        bus.Publish("imu-01", "acceleration", in value, TimeSpan.FromSeconds(3));

        Assert.True(bus.TryGetLatest("imu-01", "acceleration", out TelemetryEvent latest));
        Assert.True(latest.IsVector);
        Assert.Equal(value, latest.VectorValue);
    }

    [Fact]
    public void TryGetLatestScalar_VectorValue_ReturnsFalse()
    {
        using var bus = new TelemetryBus();
        var value = new Vector3(1.0, 2.0, 3.0);
        bus.Publish("imu-01", "acceleration", in value, TimeSpan.Zero);

        Assert.False(bus.TryGetLatestScalar("imu-01", "acceleration", out _, out _));
    }

    [Fact]
    public void TryGetLatestVector_ScalarValue_ReturnsFalse()
    {
        using var bus = new TelemetryBus();
        bus.Publish("imu-01", "throttle", 0.5, TimeSpan.Zero);

        Assert.False(bus.TryGetLatestVector("imu-01", "throttle", out _, out _));
    }

    [Fact]
    public void TryGetLatest_UpdatesOnSubsequentPublish()
    {
        using var bus = new TelemetryBus();
        bus.Publish("imu-01", "throttle", 0.25, TimeSpan.FromSeconds(1));
        bus.Publish("imu-01", "throttle", 0.75, TimeSpan.FromSeconds(2));

        Assert.True(bus.TryGetLatestScalar("imu-01", "throttle", out double value, out TimeSpan timestamp));
        Assert.Equal(0.75, value);
        Assert.Equal(TimeSpan.FromSeconds(2), timestamp);
    }

    [Fact]
    public void GetLatestSnapshot_OrderedByDeviceThenMetric()
    {
        using var bus = new TelemetryBus();
        bus.Publish("b", "z", 1.0, TimeSpan.Zero);
        bus.Publish("a", "y", 2.0, TimeSpan.Zero);
        bus.Publish("a", "x", 3.0, TimeSpan.Zero);

        TelemetryEvent[] snapshot = bus.GetLatestSnapshot();

        Assert.Collection(
            snapshot,
            item => Assert.Equal(("a", "x"), (item.DeviceId, item.MetricName)),
            item => Assert.Equal(("a", "y"), (item.DeviceId, item.MetricName)),
            item => Assert.Equal(("b", "z"), (item.DeviceId, item.MetricName)));
    }

    [Fact]
    public void LatestCount_TracksDistinctPairs()
    {
        using var bus = new TelemetryBus();
        bus.Publish("imu-01", "orientation.x", 1.0, TimeSpan.Zero);
        bus.Publish("imu-01", "orientation.x", 2.0, TimeSpan.Zero);
        bus.Publish("imu-01", "orientation.y", 3.0, TimeSpan.Zero);
        bus.Publish("gps-01", "latitude", 4.0, TimeSpan.Zero);

        Assert.Equal(3, bus.LatestCount);
    }

    [Fact]
    public void Subscribe_DeliversMatchingEvents()
    {
        using var bus = new TelemetryBus();
        var received = new List<TelemetryEvent>();
        using ITelemetrySubscription subscription = bus.Subscribe("imu-01", "orientation.x", e => received.Add(e));

        bus.Publish("imu-01", "orientation.x", 1.0, TimeSpan.Zero);
        bus.Publish("imu-01", "orientation.y", 2.0, TimeSpan.Zero);
        bus.Publish("gps-01", "orientation.x", 3.0, TimeSpan.Zero);

        Assert.Single(received);
        Assert.Equal(1.0, received[0].DoubleValue);
    }

    [Fact]
    public void Subscribe_NullFilters_AreWildcards()
    {
        using var bus = new TelemetryBus();
        int count = 0;
        using ITelemetrySubscription subscription = bus.Subscribe(null, null, _ => count++);

        bus.Publish("imu-01", "orientation.x", 1.0, TimeSpan.Zero);
        bus.Publish("gps-01", "latitude", 2.0, TimeSpan.Zero);

        Assert.Equal(2, count);
    }

    [Fact]
    public void SubscribeScalar_IgnoresVectors()
    {
        using var bus = new TelemetryBus();
        var values = new List<double>();
        using ITelemetrySubscription subscription = bus.SubscribeScalar(null, null, (value, _) => values.Add(value));

        bus.Publish("imu-01", "throttle", 0.5, TimeSpan.Zero);
        var vector = new Vector3(1.0, 2.0, 3.0);
        bus.Publish("imu-01", "acceleration", in vector, TimeSpan.Zero);

        Assert.Equal(new[] { 0.5 }, values);
    }

    [Fact]
    public void SubscribeVector_IgnoresScalars()
    {
        using var bus = new TelemetryBus();
        var values = new List<Vector3>();
        using ITelemetrySubscription subscription = bus.SubscribeVector(null, null, (value, _) => values.Add(value));

        bus.Publish("imu-01", "throttle", 0.5, TimeSpan.Zero);
        var vector = new Vector3(1.0, 2.0, 3.0);
        bus.Publish("imu-01", "acceleration", in vector, TimeSpan.Zero);

        Assert.Single(values);
        Assert.Equal(vector, values[0]);
    }

    [Fact]
    public void Subscription_Dispose_StopsDelivery()
    {
        using var bus = new TelemetryBus();
        int count = 0;
        ITelemetrySubscription subscription = bus.Subscribe(null, null, _ => count++);

        bus.Publish("imu-01", "throttle", 0.5, TimeSpan.Zero);
        subscription.Dispose();
        bus.Publish("imu-01", "throttle", 0.6, TimeSpan.Zero);

        Assert.Equal(1, count);
        Assert.False(subscription.IsActive);
        Assert.Equal(0, bus.SubscriptionCount);
    }

    [Fact]
    public void Subscription_Failure_IsIsolatedAndCounted()
    {
        using var bus = new TelemetryBus();
        int healthyCount = 0;
        using ITelemetrySubscription throwing = bus.Subscribe(
            null,
            null,
            _ => throw new InvalidOperationException("boom"));
        using ITelemetrySubscription healthy = bus.Subscribe(null, null, _ => healthyCount++);

        bus.Publish("imu-01", "throttle", 0.5, TimeSpan.Zero);
        bus.Publish("imu-01", "throttle", 0.6, TimeSpan.Zero);

        Assert.Equal(2, healthyCount);
        Assert.Equal(2, throwing.FailedCount);
        Assert.IsType<InvalidOperationException>(throwing.LastFailure);
        Assert.Equal(2, bus.FailedPublishCount);
        Assert.IsType<InvalidOperationException>(bus.LastFailure);
    }

    [Fact]
    public void GetSinkStats_TracksFailuresPerSink()
    {
        using var bus = new TelemetryBus();
        var throwing = new DelegateSink(_ => throw new InvalidOperationException("boom"));
        var healthy = new DelegateSink(_ => { });
        bus.AddSink(throwing);
        bus.AddSink(healthy);

        bus.Publish("imu-01", "throttle", 0.5, TimeSpan.Zero);
        bus.Publish("imu-01", "throttle", 0.6, TimeSpan.Zero);

        TelemetrySinkStats[] stats = bus.GetSinkStats();

        Assert.Equal(2, stats.Length);
        Assert.Same(throwing, stats[0].Sink);
        Assert.Equal(2, stats[0].FailedCount);
        Assert.IsType<InvalidOperationException>(stats[0].LastFailure);
        Assert.Same(healthy, stats[1].Sink);
        Assert.Equal(0, stats[1].FailedCount);
        Assert.Null(stats[1].LastFailure);
    }

    [Fact]
    public void AddSink_AfterDispose_Throws()
    {
        var bus = new TelemetryBus();
        bus.Dispose();

        Assert.Throws<ObjectDisposedException>(() => bus.AddSink(new DelegateSink(_ => { })));
    }

    [Fact]
    public void Subscribe_AfterDispose_Throws()
    {
        var bus = new TelemetryBus();
        bus.Dispose();

        Assert.Throws<ObjectDisposedException>(() => bus.Subscribe(null, null, _ => { }));
    }

    [Fact]
    public void Dispose_DeactivatesSubscriptions()
    {
        var bus = new TelemetryBus();
        ITelemetrySubscription subscription = bus.Subscribe(null, null, _ => { });

        bus.Dispose();

        Assert.False(subscription.IsActive);
        Assert.Equal(0, bus.SubscriptionCount);
    }

    [Fact]
    public async Task ConcurrentRegistrationAndPublishing_DoesNotThrow()
    {
        using var bus = new TelemetryBus();
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        Task publisher = Task.Run(() =>
        {
            for (int i = 0; i < 2000; i++)
                bus.Publish("imu-01", "throttle", i, TimeSpan.Zero);
        }, cancellationToken);

        Task registrations = Task.Run(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                using ITelemetrySubscription subscription = bus.Subscribe(null, null, _ => { });
                bus.AddSink(new DelegateSink(_ => { }));
            }
        }, cancellationToken);

        await Task.WhenAll(publisher, registrations);

        Assert.Equal(0, bus.FailedPublishCount);
        Assert.Equal(1999.0, bus.GetLatestSnapshot().Single().DoubleValue);
        Assert.Equal(0, bus.SubscriptionCount);
    }

    [Fact]
    public void SeededSimulation_ProducesIdenticalReadingsSnapshotAndSubscriptionSequence()
    {
        (List<ImuData> firstReadings, TelemetryEvent[] firstSnapshot, List<TelemetryEvent> firstEvents) = RunSeededSimulation();
        (List<ImuData> secondReadings, TelemetryEvent[] secondSnapshot, List<TelemetryEvent> secondEvents) = RunSeededSimulation();

        Assert.Equal(firstReadings, secondReadings);
        Assert.Equal(firstSnapshot, secondSnapshot);
        Assert.Equal(firstEvents, secondEvents);
    }

    private static (List<ImuData> Readings, TelemetryEvent[] Snapshot, List<TelemetryEvent> Events) RunSeededSimulation()
    {
        var registry = new DeviceRegistry();
        var imu = new SimImuDevice("imu-01", new ImuSimConfig { RandomSeed = 7 });
        registry.Register(imu);

        using var telemetry = new TelemetryBus();
        var events = new List<TelemetryEvent>();
        using ITelemetrySubscription subscription = telemetry.Subscribe("imu-01", "acceleration", events.Add);

        var config = new SimulationConfig { TimeStep = TimeSpan.FromMilliseconds(10) };
        var engine = new SimulationEngine(registry, telemetry, config);

        var readings = new List<ImuData>();
        engine.Run(TimeSpan.FromSeconds(1), _ => readings.Add(imu.Read()));

        return (readings, telemetry.GetLatestSnapshot(), events);
    }
}
