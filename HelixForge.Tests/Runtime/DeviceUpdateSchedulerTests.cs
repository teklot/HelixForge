using System;
using HelixForge;
using HelixForge.Runtime;

namespace HelixForge.Tests.Runtime;

public class DeviceUpdateSchedulerTests
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(10);

    [Fact]
    public void Update_InvokesEntriesInRegistrationOrder()
    {
        var order = new List<string>();
        var scheduler = new DeviceUpdateScheduler();
        scheduler.Add("first", Step, _ => order.Add("first"));
        scheduler.Add("second", Step, _ => order.Add("second"));
        scheduler.Add("third", Step, _ => order.Add("third"));

        scheduler.Update(Step);

        Assert.Equal(new[] { "first", "second", "third" }, order);
        Assert.Equal(3, scheduler.Count);
    }

    [Fact]
    public void Update_DoesNotInvokeBeforeIntervalElapsed()
    {
        int updates = 0;
        var scheduler = new DeviceUpdateScheduler();
        scheduler.Add("slow", TimeSpan.FromMilliseconds(30), _ => updates++);

        scheduler.Update(Step);
        scheduler.Update(Step);

        Assert.Equal(0, updates);

        scheduler.Update(Step);

        Assert.Equal(1, updates);
    }

    [Fact]
    public void Update_PassesAccumulatedTimeToDueEntry()
    {
        TimeSpan received = TimeSpan.Zero;
        var scheduler = new DeviceUpdateScheduler();
        scheduler.Add("slow", TimeSpan.FromMilliseconds(30), delta => received = delta);

        scheduler.Update(Step);
        scheduler.Update(Step);
        scheduler.Update(Step);

        Assert.Equal(TimeSpan.FromMilliseconds(30), received);
    }

    [Fact]
    public void Update_MultiRate_FiresEachEntryAtItsOwnRate()
    {
        int fast = 0;
        int slow = 0;
        var scheduler = new DeviceUpdateScheduler();
        scheduler.Add("fast", TimeSpan.FromMilliseconds(10), _ => fast++);
        scheduler.Add("slow", TimeSpan.FromMilliseconds(50), _ => slow++);

        for (int i = 0; i < 10; i++)
            scheduler.Update(Step);

        Assert.Equal(10, fast);
        Assert.Equal(2, slow);
    }

    [Fact]
    public void Update_SuccessRecordsHealthyState()
    {
        var monitor = new DeviceHealthMonitor();
        var scheduler = new DeviceUpdateScheduler(DeviceErrorPolicy.FailFast, monitor);
        scheduler.Add("device-01", Step, _ => { });

        scheduler.Update(Step);

        Assert.Equal(DeviceHealthState.Healthy, monitor.GetSnapshot("device-01").State);
    }

    [Fact]
    public void Update_IsolateAndContinue_RecordsFailureAndContinues()
    {
        var monitor = new DeviceHealthMonitor();
        var scheduler = new DeviceUpdateScheduler(DeviceErrorPolicy.IsolateAndContinue, monitor);
        int successfulUpdates = 0;
        scheduler.Add("broken", Step, _ => throw new InvalidOperationException("sensor failure"));
        scheduler.Add("healthy", Step, _ => successfulUpdates++);

        scheduler.Update(Step);

        Assert.Equal(1, successfulUpdates);

        DeviceHealthSnapshot snapshot = monitor.GetSnapshot("broken");
        Assert.Equal(DeviceHealthState.Faulted, snapshot.State);
        Assert.Equal("sensor failure", snapshot.LastError);
    }

    [Fact]
    public void Update_FailFast_RethrowsAndSkipsRemainingEntries()
    {
        int successfulUpdates = 0;
        var scheduler = new DeviceUpdateScheduler(DeviceErrorPolicy.FailFast);
        scheduler.Add("broken", Step, _ => throw new InvalidOperationException("sensor failure"));
        scheduler.Add("healthy", Step, _ => successfulUpdates++);

        Assert.Throws<InvalidOperationException>(() => scheduler.Update(Step));
        Assert.Equal(0, successfulUpdates);
    }

    [Fact]
    public void Add_ReplacesExistingEntryForSameDevice()
    {
        int first = 0;
        int second = 0;
        var scheduler = new DeviceUpdateScheduler();
        scheduler.Add("device-01", Step, _ => first++);
        scheduler.Add("device-01", Step, _ => second++);

        scheduler.Update(Step);

        Assert.Equal(0, first);
        Assert.Equal(1, second);
        Assert.Equal(1, scheduler.Count);
    }

    [Fact]
    public void Remove_RemovesEntryAndReportsWhetherFound()
    {
        var scheduler = new DeviceUpdateScheduler();
        scheduler.Add("device-01", Step, _ => { });

        Assert.True(scheduler.Remove("DEVICE-01"));
        Assert.False(scheduler.Remove("DEVICE-01"));
        Assert.Equal(0, scheduler.Count);
    }

    [Fact]
    public void Clear_RemovesAllEntries()
    {
        var scheduler = new DeviceUpdateScheduler();
        scheduler.Add("first", Step, _ => { });
        scheduler.Add("second", Step, _ => { });

        scheduler.Clear();

        Assert.Equal(0, scheduler.Count);
    }

    [Fact]
    public void Reset_ClearsAccumulatedTime()
    {
        int updates = 0;
        var scheduler = new DeviceUpdateScheduler();
        scheduler.Add("slow", TimeSpan.FromMilliseconds(30), _ => updates++);

        scheduler.Update(Step);
        scheduler.Update(Step);
        scheduler.Reset();
        scheduler.Update(Step);
        scheduler.Update(Step);

        Assert.Equal(0, updates);

        scheduler.Update(Step);

        Assert.Equal(1, updates);
    }

    [Fact]
    public void Update_NegativeElapsed_Throws()
    {
        var scheduler = new DeviceUpdateScheduler();

        Assert.Throws<ArgumentOutOfRangeException>(() => scheduler.Update(TimeSpan.FromMilliseconds(-1)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Add_NonPositiveInterval_Throws(int milliseconds)
    {
        var scheduler = new DeviceUpdateScheduler();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            scheduler.Add("device-01", TimeSpan.FromMilliseconds(milliseconds), _ => { }));
    }

    [Fact]
    public void Add_InvalidArguments_Throw()
    {
        var scheduler = new DeviceUpdateScheduler();

        Assert.Throws<ArgumentException>(() => scheduler.Add(string.Empty, Step, _ => { }));
        Assert.Throws<ArgumentNullException>(() => scheduler.Add("device-01", Step, null!));
    }

    [Fact]
    public void Constructor_UnknownPolicy_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceUpdateScheduler((DeviceErrorPolicy)99));
    }
}
