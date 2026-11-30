using System;
using System.Threading;
using System.Threading.Tasks;
using HelixForge;
using HelixForge.Runtime;

namespace HelixForge.Tests.Runtime;

public class RuntimeHostTests
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(10);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Run_ExecutesUntilDurationReached()
    {
        var backend = new FakeBackend(Step);
        using var host = new RuntimeHost(backend, new RuntimeHostOptions { Duration = TimeSpan.FromMilliseconds(50) });

        host.Run(null, Token);

        Assert.Equal(5, backend.StepCount);
        Assert.Equal(TimeSpan.FromMilliseconds(50), backend.CurrentTime);
    }

    [Fact]
    public void Run_MaxStepsLimitsSteps()
    {
        var backend = new FakeBackend(Step);
        using var host = new RuntimeHost(backend, new RuntimeHostOptions { MaxSteps = 3 });

        host.Run(null, Token);

        Assert.Equal(3, backend.StepCount);
    }

    [Fact]
    public void Run_InvokesCallbackForEveryStep()
    {
        var backend = new FakeBackend(Step);
        using var host = new RuntimeHost(backend, new RuntimeHostOptions { MaxSteps = 4 });
        var times = new List<TimeSpan>();

        host.Run(times.Add, Token);

        Assert.Equal(4, times.Count);
        Assert.Equal(TimeSpan.FromMilliseconds(40), times[3]);
    }

    [Fact]
    public void Run_PreCancelledToken_DoesNotStep()
    {
        var backend = new FakeBackend(Step);
        using var host = new RuntimeHost(backend, new RuntimeHostOptions { MaxSteps = 5 });
        using var source = new CancellationTokenSource();
        source.Cancel();

        host.Run(null, source.Token);

        Assert.Equal(0, backend.StepCount);
        Assert.False(host.IsRunning);
    }

    [Fact]
    public void Run_CancellationDuringRun_StopsLoop()
    {
        var backend = new FakeBackend(Step);
        using var host = new RuntimeHost(backend, new RuntimeHostOptions());
        using var source = new CancellationTokenSource();

        host.Run(_ =>
        {
            if (backend.StepCount >= 3)
                source.Cancel();
        }, source.Token);

        Assert.Equal(3, backend.StepCount);
    }

    [Fact]
    public void Run_StopRequest_StopsLoopAndStaysRunnable()
    {
        var backend = new FakeBackend(Step);
        using var host = new RuntimeHost(backend, new RuntimeHostOptions());

        host.Run(_ =>
        {
            if (backend.StepCount >= 2)
                host.Stop();
        }, Token);

        Assert.Equal(2, backend.StepCount);

        host.Run(null, new CancellationToken(true));
        Assert.Equal(2, backend.StepCount);
    }

    [Fact]
    public void Run_PacingWaitsForEachStep()
    {
        var delay = new ManualDelayStrategy();
        var backend = new FakeBackend(Step);
        using var host = new RuntimeHost(backend, new RuntimeHostOptions
        {
            MaxSteps = 3,
            PaceWithWallClock = true,
            DelayStrategy = delay
        });

        host.Run(null, Token);

        Assert.Equal(3, delay.WaitCount);
        Assert.All(delay.Delays, d => Assert.Equal(Step, d));
    }

    [Fact]
    public void Run_WithoutPacing_DoesNotWait()
    {
        var delay = new ManualDelayStrategy();
        var backend = new FakeBackend(Step);
        using var host = new RuntimeHost(backend, new RuntimeHostOptions { MaxSteps = 3, DelayStrategy = delay });

        host.Run(null, Token);

        Assert.Equal(0, delay.WaitCount);
    }

    [Fact]
    public void StepOnce_AdvancesBackendExactlyOnce()
    {
        var backend = new FakeBackend(Step);
        using var host = new RuntimeHost(backend);

        host.StepOnce();

        Assert.Equal(1, backend.StepCount);
        Assert.Equal(Step, host.CurrentTime);
    }

    [Fact]
    public void StepOnce_IsolateAndContinue_SwallowsBackendFailure()
    {
        var backend = new FakeBackend(Step, _ => throw new InvalidOperationException("backend failure"));
        using var host = new RuntimeHost(backend, new RuntimeHostOptions { ErrorPolicy = DeviceErrorPolicy.IsolateAndContinue });

        host.StepOnce();

        Assert.Equal(0, backend.StepCount);
    }

    [Fact]
    public void StepOnce_FailFast_Rethrows()
    {
        var backend = new FakeBackend(Step, _ => throw new InvalidOperationException("backend failure"));
        using var host = new RuntimeHost(backend, new RuntimeHostOptions { ErrorPolicy = DeviceErrorPolicy.FailFast });

        Assert.Throws<InvalidOperationException>(() => host.StepOnce());
    }

    [Fact]
    public void Run_NestedRun_Throws()
    {
        var backend = new FakeBackend(Step);
        using var host = new RuntimeHost(backend, new RuntimeHostOptions { MaxSteps = 1 });

        Assert.Throws<InvalidOperationException>(() => host.Run(_ => host.Run(null, Token), Token));
        Assert.False(host.IsRunning);
    }

    [Fact]
    public void Pause_Resume_TogglesState()
    {
        using var host = new RuntimeHost(new FakeBackend(Step));

        host.Pause();
        Assert.True(host.IsPaused);

        host.Resume();
        Assert.False(host.IsPaused);
    }

    [Fact]
    public async Task Run_PausedWaitsUntilResumedAndCompletesBudget()
    {
        CancellationToken token = Token;
        var backend = new FakeBackend(Step);
        using var host = new RuntimeHost(backend, new RuntimeHostOptions { MaxSteps = 5 });
        using var paused = new ManualResetEventSlim(false);

        Task run = Task.Run(() => host.Run(_ =>
        {
            if (backend.StepCount == 2)
            {
                host.Pause();
                paused.Set();
            }
        }, token), token);

        Assert.True(paused.Wait(TimeSpan.FromSeconds(5), token), "The run loop did not pause.");
        Assert.True(host.IsPaused);
        Assert.Equal(2, backend.StepCount);

        host.Resume();

        await run.WaitAsync(TimeSpan.FromSeconds(5), token);
        Assert.Equal(5, backend.StepCount);
        Assert.False(host.IsPaused);
    }

    [Fact]
    public void Dispose_ThenRun_Throws()
    {
        var host = new RuntimeHost(new FakeBackend(Step));
        host.Dispose();

        Assert.Throws<ObjectDisposedException>(() => host.Run(null, Token));
        Assert.Throws<ObjectDisposedException>(() => host.StepOnce());
        Assert.Throws<ObjectDisposedException>(() => host.Pause());
    }

    [Fact]
    public async Task Dispose_RequestsStop()
    {
        CancellationToken token = Token;
        var backend = new FakeBackend(Step);
        var host = new RuntimeHost(backend, new RuntimeHostOptions { MaxSteps = 100 });
        using var paused = new ManualResetEventSlim(false);

        Task run = Task.Run(() => host.Run(_ =>
        {
            if (backend.StepCount == 1)
            {
                host.Pause();
                paused.Set();
            }
        }, token), token);

        Assert.True(paused.Wait(TimeSpan.FromSeconds(5), token));
        host.Dispose();

        await run.WaitAsync(TimeSpan.FromSeconds(5), token);
        Assert.Equal(1, backend.StepCount);
    }

    [Fact]
    public void Constructor_NullBackend_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new RuntimeHost(null!));
    }
}
