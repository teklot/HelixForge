using System;
using HelixForge;

namespace HelixForge.Tests.Core;

public class RetryRunnerTests
{
    [Fact]
    public void Execute_SucceedsOnFirstAttemptWithoutRetrying()
    {
        int attempts = 0;
        var runner = new RetryRunner(new RetryPolicy(3, TimeSpan.Zero));

        int result = runner.Execute(() =>
        {
            attempts++;
            return 42;
        });

        Assert.Equal(42, result);
        Assert.Equal(1, attempts);
    }

    [Fact]
    public void Execute_RetriesUntilSuccess()
    {
        int attempts = 0;
        var runner = new RetryRunner(new RetryPolicy(3, TimeSpan.Zero));

        runner.Execute(() =>
        {
            attempts++;
            if (attempts < 3)
                throw new InvalidOperationException("transient");
        });

        Assert.Equal(3, attempts);
    }

    [Fact]
    public void Execute_ExhaustsAttemptsAndRethrowsLastFailure()
    {
        int attempts = 0;
        var runner = new RetryRunner(new RetryPolicy(2, TimeSpan.Zero));

        var ex = Assert.Throws<InvalidOperationException>(() => runner.Execute(() =>
        {
            attempts++;
            throw new InvalidOperationException($"failure {attempts}");
        }));

        Assert.Equal(2, attempts);
        Assert.Equal("failure 2", ex.Message);
    }

    [Fact]
    public void Execute_WaitsConfiguredDelayBetweenAttempts()
    {
        var delay = new ManualDelayStrategy();
        var runner = new RetryRunner(new RetryPolicy(3, TimeSpan.FromMilliseconds(25)), delay);
        int attempts = 0;

        runner.Execute(() =>
        {
            attempts++;
            if (attempts < 3)
                throw new InvalidOperationException("transient");
        });

        Assert.Equal(2, delay.WaitCount);
        Assert.Equal(TimeSpan.FromMilliseconds(50), delay.TotalWaited);
    }

    [Fact]
    public void Execute_ZeroDelay_DoesNotWait()
    {
        var delay = new ManualDelayStrategy();
        var runner = new RetryRunner(new RetryPolicy(3, TimeSpan.Zero), delay);
        int attempts = 0;

        runner.Execute(() =>
        {
            attempts++;
            if (attempts < 2)
                throw new InvalidOperationException("transient");
        });

        Assert.Equal(0, delay.WaitCount);
    }

    [Fact]
    public void Execute_InvokesOnRetryCallbackWithAttemptAndError()
    {
        var attemptsSeen = new List<int>();
        var messages = new List<string>();
        var runner = new RetryRunner(
            new RetryPolicy(3, TimeSpan.Zero),
            new ManualDelayStrategy(),
            (attempt, ex) =>
            {
                attemptsSeen.Add(attempt);
                messages.Add(ex.Message);
            });
        int attempts = 0;

        runner.Execute(() =>
        {
            attempts++;
            if (attempts < 3)
                throw new InvalidOperationException($"failure {attempts}");
        });

        Assert.Equal(new[] { 1, 2 }, attemptsSeen);
        Assert.Equal(new[] { "failure 1", "failure 2" }, messages);
    }

    [Fact]
    public void Execute_VoidOverloadReturnsAfterSuccess()
    {
        int attempts = 0;
        var runner = new RetryRunner(new RetryPolicy(2, TimeSpan.Zero));

        runner.Execute(() =>
        {
            attempts++;
            if (attempts < 2)
                throw new InvalidOperationException("transient");
        });

        Assert.Equal(2, attempts);
    }

    [Fact]
    public void Execute_NullAction_Throws()
    {
        var runner = new RetryRunner(new RetryPolicy());

        Assert.Throws<ArgumentNullException>(() => runner.Execute((Action)null!));
        Assert.Throws<ArgumentNullException>(() => runner.Execute<int>((Func<int>)null!));
    }

    [Fact]
    public void Constructor_NullPolicy_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new RetryRunner(null!));
    }

    [Fact]
    public void Policy_InvalidValues_Throw()
    {
        var policy = new RetryPolicy();

        Assert.Throws<ArgumentOutOfRangeException>(() => policy.MaxAttempts = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => policy.Delay = TimeSpan.FromMilliseconds(-1));
    }

    [Fact]
    public void Policy_DefaultsToSingleAttemptWithoutDelay()
    {
        var policy = new RetryPolicy();

        Assert.Equal(1, policy.MaxAttempts);
        Assert.Equal(TimeSpan.Zero, policy.Delay);
    }
}
