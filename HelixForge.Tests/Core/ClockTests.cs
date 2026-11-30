using System;
using HelixForge;

namespace HelixForge.Tests.Core;

public class ClockTests
{
    [Fact]
    public void ManualClock_StartsAtZeroByDefault()
    {
        var clock = new ManualClock();

        Assert.Equal(TimeSpan.Zero, clock.Elapsed);
    }

    [Fact]
    public void ManualClock_StartsAtConfiguredTime()
    {
        var clock = new ManualClock(TimeSpan.FromSeconds(3));

        Assert.Equal(TimeSpan.FromSeconds(3), clock.Elapsed);
    }

    [Fact]
    public void ManualClock_AdvanceAddsDuration()
    {
        var clock = new ManualClock();
        clock.Advance(TimeSpan.FromMilliseconds(250));
        clock.Advance(TimeSpan.FromMilliseconds(250));

        Assert.Equal(TimeSpan.FromMilliseconds(500), clock.Elapsed);
    }

    [Fact]
    public void ManualClock_SetReplacesElapsed()
    {
        var clock = new ManualClock(TimeSpan.FromSeconds(10));
        clock.Set(TimeSpan.FromSeconds(2));

        Assert.Equal(TimeSpan.FromSeconds(2), clock.Elapsed);
    }

    [Fact]
    public void ManualClock_NegativeValues_Throw()
    {
        var clock = new ManualClock();

        Assert.Throws<ArgumentOutOfRangeException>(() => new ManualClock(TimeSpan.FromMilliseconds(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Advance(TimeSpan.FromMilliseconds(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Set(TimeSpan.FromMilliseconds(-1)));
    }

    [Fact]
    public void StopwatchClock_IsMonotonicAndNonNegative()
    {
        var clock = new StopwatchClock();
        TimeSpan first = clock.Elapsed;
        TimeSpan second = clock.Elapsed;

        Assert.True(first >= TimeSpan.Zero);
        Assert.True(second >= first);
    }

    [Fact]
    public void ManualDelayStrategy_RecordsRequests()
    {
        var delay = new ManualDelayStrategy();
        delay.Wait(TimeSpan.FromMilliseconds(10));
        delay.Wait(TimeSpan.FromMilliseconds(15));

        Assert.Equal(2, delay.WaitCount);
        Assert.Equal(TimeSpan.FromMilliseconds(25), delay.TotalWaited);
        Assert.Equal(TimeSpan.FromMilliseconds(15), delay.Delays[1]);
    }

    [Fact]
    public void ManualDelayStrategy_NonPositiveDelayDoesNotAccumulate()
    {
        var delay = new ManualDelayStrategy();
        delay.Wait(TimeSpan.Zero);
        delay.Wait(TimeSpan.FromMilliseconds(-5));

        Assert.Equal(2, delay.WaitCount);
        Assert.Equal(TimeSpan.Zero, delay.TotalWaited);
    }

    [Fact]
    public void ManualDelayStrategy_ClearResetsState()
    {
        var delay = new ManualDelayStrategy();
        delay.Wait(TimeSpan.FromMilliseconds(10));

        delay.Clear();

        Assert.Equal(0, delay.WaitCount);
        Assert.Equal(TimeSpan.Zero, delay.TotalWaited);
    }

    [Fact]
    public void ThreadDelayStrategy_NonPositiveDelayReturnsImmediately()
    {
        var delay = new ThreadDelayStrategy();

        delay.Wait(TimeSpan.Zero);
        delay.Wait(TimeSpan.FromMilliseconds(-1));
    }
}
