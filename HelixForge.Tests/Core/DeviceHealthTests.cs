using System;
using HelixForge;
using HelixForge.Runtime;

namespace HelixForge.Tests.Core;

public class DeviceHealthTests
{
    [Fact]
    public void NewTracker_ReportsUnknown()
    {
        var tracker = new DeviceHealthTracker("imu-01");

        DeviceHealthSnapshot snapshot = tracker.Snapshot;

        Assert.Equal("imu-01", snapshot.DeviceId);
        Assert.Equal(DeviceHealthState.Unknown, snapshot.State);
        Assert.Null(snapshot.LastError);
        Assert.Equal(0, snapshot.RetryCount);
    }

    [Fact]
    public void MarkHealthy_SetsStateAndClearsError()
    {
        var tracker = new DeviceHealthTracker("imu-01");
        tracker.MarkFaulted("bus error");

        tracker.MarkHealthy();

        Assert.Equal(DeviceHealthState.Healthy, tracker.Snapshot.State);
        Assert.Null(tracker.Snapshot.LastError);
    }

    [Fact]
    public void MarkDegraded_RecordsReason()
    {
        var tracker = new DeviceHealthTracker("imu-01");

        tracker.MarkDegraded("intermittent read");

        Assert.Equal(DeviceHealthState.Degraded, tracker.Snapshot.State);
        Assert.Equal("intermittent read", tracker.Snapshot.LastError);
    }

    [Fact]
    public void MarkFaulted_RecordsReason()
    {
        var tracker = new DeviceHealthTracker("imu-01");

        tracker.MarkFaulted("chip not responding");

        Assert.Equal(DeviceHealthState.Faulted, tracker.Snapshot.State);
        Assert.Equal("chip not responding", tracker.Snapshot.LastError);
    }

    [Fact]
    public void RecordRetry_IncrementsCountAndDegrades()
    {
        var tracker = new DeviceHealthTracker("imu-01");

        tracker.RecordRetry();
        tracker.RecordRetry();

        Assert.Equal(2, tracker.Snapshot.RetryCount);
        Assert.Equal(DeviceHealthState.Degraded, tracker.Snapshot.State);
    }

    [Fact]
    public void Reset_ClearsAllHealthInformation()
    {
        var tracker = new DeviceHealthTracker("imu-01");
        tracker.RecordRetry();
        tracker.MarkFaulted("bus error");

        tracker.Reset();

        DeviceHealthSnapshot snapshot = tracker.Snapshot;
        Assert.Equal(DeviceHealthState.Unknown, snapshot.State);
        Assert.Null(snapshot.LastError);
        Assert.Equal(0, snapshot.RetryCount);
        Assert.Equal(TimeSpan.Zero, snapshot.Timestamp);
    }

    [Fact]
    public void Snapshot_UsesInjectedClockTimestamp()
    {
        var clock = new ManualClock();
        var tracker = new DeviceHealthTracker("imu-01", clock);
        clock.Advance(TimeSpan.FromSeconds(2));

        tracker.MarkHealthy();

        Assert.Equal(TimeSpan.FromSeconds(2), tracker.Snapshot.Timestamp);
    }

    [Fact]
    public void Constructor_NullDeviceId_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new DeviceHealthTracker(null!));
    }

    [Fact]
    public void Snapshot_EqualityComparesAllFields()
    {
        var first = new DeviceHealthSnapshot("imu-01", DeviceHealthState.Healthy, null, 0, TimeSpan.Zero);
        var same = new DeviceHealthSnapshot("imu-01", DeviceHealthState.Healthy, null, 0, TimeSpan.Zero);
        var different = new DeviceHealthSnapshot("imu-01", DeviceHealthState.Degraded, "error", 0, TimeSpan.Zero);

        Assert.Equal(first, same);
        Assert.True(first == same);
        Assert.False(first != same);
        Assert.NotEqual(first, different);
        Assert.Equal(first.GetHashCode(), same.GetHashCode());
        Assert.False(first.Equals((object)"not a snapshot"));
    }

    [Fact]
    public void Unknown_CreatesUnknownSnapshot()
    {
        DeviceHealthSnapshot snapshot = DeviceHealthSnapshot.Unknown("gps-01");

        Assert.Equal("gps-01", snapshot.DeviceId);
        Assert.Equal(DeviceHealthState.Unknown, snapshot.State);
    }

    [Fact]
    public void Monitor_RecordsSuccessFailureAndRetry()
    {
        var monitor = new DeviceHealthMonitor();

        monitor.RecordSuccess("imu-01");
        Assert.Equal(DeviceHealthState.Healthy, monitor.GetSnapshot("imu-01").State);

        monitor.RecordFailure("imu-01", new InvalidOperationException("read failed"));
        Assert.Equal(DeviceHealthState.Faulted, monitor.GetSnapshot("imu-01").State);
        Assert.Equal("read failed", monitor.GetSnapshot("imu-01").LastError);

        monitor.RecordRetry("imu-01");
        Assert.Equal(1, monitor.GetSnapshot("imu-01").RetryCount);
    }

    [Fact]
    public void Monitor_UnknownDevice_ReportsUnknown()
    {
        var monitor = new DeviceHealthMonitor();

        DeviceHealthSnapshot snapshot = monitor.GetSnapshot("never-seen");

        Assert.Equal(DeviceHealthState.Unknown, snapshot.State);
    }

    [Fact]
    public void Monitor_GetSnapshots_ReturnsEveryTrackedDevice()
    {
        var monitor = new DeviceHealthMonitor();
        monitor.RecordSuccess("first");
        monitor.RecordFailure("second", new InvalidOperationException("failure"));

        var snapshots = monitor.GetSnapshots();

        Assert.Equal(2, snapshots.Count);
        Assert.Contains(snapshots, s => s.DeviceId == "first");
        Assert.Contains(snapshots, s => s.DeviceId == "second");
    }

    [Fact]
    public void Monitor_Clear_RemovesTrackedState()
    {
        var monitor = new DeviceHealthMonitor();
        monitor.RecordSuccess("imu-01");

        monitor.Clear();

        Assert.Empty(monitor.GetSnapshots());
        Assert.Equal(DeviceHealthState.Unknown, monitor.GetSnapshot("imu-01").State);
    }

    [Fact]
    public void Monitor_InvalidArguments_Throw()
    {
        var monitor = new DeviceHealthMonitor();

        Assert.Throws<ArgumentNullException>(() => monitor.RecordFailure("imu-01", null!));
        Assert.Throws<ArgumentNullException>(() => monitor.GetSnapshot(null!));
        Assert.Throws<ArgumentNullException>(() => monitor.RecordSuccess(null!));
    }

    [Fact]
    public void Monitor_UsesInjectedClock()
    {
        var clock = new ManualClock();
        var monitor = new DeviceHealthMonitor(clock);
        clock.Advance(TimeSpan.FromMilliseconds(500));

        monitor.RecordSuccess("imu-01");

        Assert.Equal(TimeSpan.FromMilliseconds(500), monitor.GetSnapshot("imu-01").Timestamp);
    }
}
