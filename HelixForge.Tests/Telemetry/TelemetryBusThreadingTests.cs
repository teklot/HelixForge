using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HelixForge;
using HelixForge.Telemetry;

namespace HelixForge.Tests.Telemetry;

/// <summary>
/// Verifies the published threading contract: publishing, sink/subscription
/// registration, and latest-value reads may run concurrently; failures stay isolated.
/// </summary>
public class TelemetryBusThreadingTests
{
    private const int ProducerCount = 4;
    private const int EventsPerProducer = 250;

    [Fact]
    public async Task ConcurrentPublishRegistrationAndReads_RemainConsistent()
    {
        using var bus = new TelemetryBus();
        bus.AddSink(new DelegateSink(_ => { }));

        using var start = new ManualResetEventSlim(false);
        CancellationToken token = TestContext.Current.CancellationToken;

        Task[] producers = Enumerable.Range(0, ProducerCount).Select(p => Task.Run(() =>
        {
            start.Wait(token);
            for (int i = 0; i < EventsPerProducer; i++)
                bus.Publish($"dev-{p}", "value", i, TimeSpan.FromMilliseconds(i));
        }, token)).ToArray();

        Task registrar = Task.Run(() =>
        {
            start.Wait(token);
            for (int i = 0; i < 100; i++)
            {
                var tempSink = new DelegateSink(_ => { });
                bus.AddSink(tempSink);
                using var sub = bus.SubscribeScalar(null, "value", (_, _) => { });
                Assert.True(bus.SubscriptionCount <= 1);
                bus.RemoveSink(tempSink);
            }
        }, token);

        Task reader = Task.Run(() =>
        {
            start.Wait(token);
            for (int i = 0; i < 200; i++)
            {
                _ = bus.TryGetLatest("dev-0", "value", out _);
                _ = bus.GetLatestSnapshot();
                _ = bus.GetSinkStats();
                Assert.True(bus.SinkCount >= 1);
            }
        }, token);

        start.Set();
        await Task.WhenAll(producers.Append(registrar).Append(reader));

        Assert.Equal(1, bus.SinkCount);
        Assert.Equal(0, bus.SubscriptionCount);
        Assert.Equal(ProducerCount, bus.LatestCount);
        Assert.Equal(0, bus.FailedPublishCount);

        TelemetryEvent[] snapshot = bus.GetLatestSnapshot();
        Assert.Equal(ProducerCount, snapshot.Length);
        for (int p = 0; p < ProducerCount; p++)
            Assert.True(bus.TryGetLatestScalar($"dev-{p}", "value", out _, out _));
    }

    [Fact]
    public void FailingCallbacks_AreIsolatedAndCountedUnderConcurrency()
    {
        using var bus = new TelemetryBus();
        var goodSink = new DelegateSink(_ => { });
        var badSink = new DelegateSink(_ => throw new InvalidOperationException("sink failed"));
        bus.AddSink(goodSink);
        bus.AddSink(badSink);

        int subscriptionCalls = 0;
        using var goodSub = bus.Subscribe(null, null, _ => Interlocked.Increment(ref subscriptionCalls));
        using var badSub = bus.Subscribe(null, null, _ => throw new InvalidOperationException("subscription failed"));

        const int total = 120;
        Parallel.For(0, total, i => bus.Publish("dev", "metric", i, TimeSpan.FromMilliseconds(i)));

        Assert.Equal(total, subscriptionCalls);
        Assert.Equal(total * 2, bus.FailedPublishCount);
        Assert.NotNull(bus.LastFailure);

        TelemetrySinkStats[] stats = bus.GetSinkStats();
        Assert.Equal(2, stats.Length);
        Assert.Same(goodSink, stats[0].Sink);
        Assert.Equal(0, stats[0].FailedCount);
        Assert.Same(badSink, stats[1].Sink);
        Assert.Equal(total, stats[1].FailedCount);
    }

    [Fact]
    public async Task Dispose_WhilePublishing_NeverThrows()
    {
        var bus = new TelemetryBus();
        bus.AddSink(new DelegateSink(_ => { }));
        using var start = new ManualResetEventSlim(false);
        CancellationToken token = TestContext.Current.CancellationToken;

        Task publisher = Task.Run(() =>
        {
            start.Wait(token);
            for (int i = 0; i < 500; i++)
                bus.Publish("dev", "metric", i, TimeSpan.FromMilliseconds(i));
        }, token);

        Task disposer = Task.Run(() =>
        {
            start.Wait(token);
            bus.Dispose();
        }, token);

        start.Set();
        await Task.WhenAll(publisher, disposer);

        Assert.Equal(0, bus.SinkCount);
        Assert.Equal(0, bus.LatestCount);
    }
}
