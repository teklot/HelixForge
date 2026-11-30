using System;
using System.Threading;

namespace HelixForge.Runtime;

/// <summary>
/// Drives an <see cref="IRuntimeBackend"/> with cancellation, pause/resume,
/// optional wall-clock pacing, and a backend-level error policy.
/// </summary>
public sealed class RuntimeHost : IDisposable
{
    private readonly IRuntimeBackend _backend;
    private readonly RuntimeHostOptions _options;
    private readonly IDelayStrategy _delay;
    private readonly ManualResetEventSlim _runGate = new ManualResetEventSlim(true);
    private volatile bool _paused;
    private volatile bool _stopRequested;
    private bool _disposed;

    /// <summary>
    /// Creates a runtime host.
    /// </summary>
    /// <param name="backend">Backend to drive.</param>
    /// <param name="options">Optional host options; defaults are used when omitted.</param>
    public RuntimeHost(IRuntimeBackend backend, RuntimeHostOptions? options = null)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _options = options ?? new RuntimeHostOptions();
        _delay = _options.DelayStrategy ?? new ThreadDelayStrategy();
    }

    /// <summary>
    /// Gets the driven backend.
    /// </summary>
    public IRuntimeBackend Backend => _backend;

    /// <summary>
    /// Gets the host options.
    /// </summary>
    public RuntimeHostOptions Options => _options;

    /// <summary>
    /// Gets whether the run loop is currently paused.
    /// </summary>
    public bool IsPaused => _paused;

    /// <summary>
    /// Gets whether the run loop is currently executing.
    /// </summary>
    public bool IsRunning { get; private set; }

    /// <summary>
    /// Gets the backend's current time.
    /// </summary>
    public TimeSpan CurrentTime => _backend.CurrentTime;

    /// <summary>
    /// Gets the backend's executed step count.
    /// </summary>
    public int StepCount => _backend.StepCount;

    /// <summary>
    /// Pauses the run loop before the next step.
    /// </summary>
    public void Pause()
    {
        ThrowIfDisposed();
        _paused = true;
        _runGate.Reset();
    }

    /// <summary>
    /// Resumes a paused run loop.
    /// </summary>
    public void Resume()
    {
        ThrowIfDisposed();
        _paused = false;
        _runGate.Set();
    }

    /// <summary>
    /// Requests the run loop to stop after the current step.
    /// </summary>
    public void Stop()
    {
        _stopRequested = true;
        _runGate.Set();
    }

    /// <summary>
    /// Executes exactly one backend step, honoring the configured error policy.
    /// </summary>
    public void StepOnce()
    {
        ThrowIfDisposed();

        try
        {
            _backend.Step(_backend.TimeStep);
        }
        catch (Exception) when (_options.ErrorPolicy == DeviceErrorPolicy.IsolateAndContinue)
        {
            // A backend-level failure is isolated according to policy.
        }
    }

    /// <summary>
    /// Runs the backend until the duration or step budget is reached, the loop is
    /// stopped, or the cancellation token is triggered.
    /// </summary>
    /// <param name="onStep">Optional callback invoked after each completed step with the backend time.</param>
    /// <param name="cancellationToken">Token that cancels the run loop.</param>
    /// <exception cref="InvalidOperationException">Thrown when the host is already running.</exception>
    public void Run(Action<TimeSpan>? onStep = null, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        if (IsRunning)
            throw new InvalidOperationException("The runtime host is already running.");

        IsRunning = true;
        _stopRequested = false;

        TimeSpan startTime = _backend.CurrentTime;
        int stepsThisRun = 0;

        try
        {
            while (true)
            {
                if (cancellationToken.IsCancellationRequested || _stopRequested)
                    break;

                _runGate.Wait(cancellationToken);

                if (cancellationToken.IsCancellationRequested || _stopRequested)
                    break;

                if (_options.Duration.HasValue
                    && _backend.CurrentTime - startTime >= _options.Duration.Value)
                {
                    break;
                }

                if (_options.MaxSteps > 0 && stepsThisRun >= _options.MaxSteps)
                    break;

                if (_options.PaceWithWallClock)
                    _delay.Wait(_backend.TimeStep);

                StepOnce();
                stepsThisRun++;
                onStep?.Invoke(_backend.CurrentTime);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cancellation is a clean stop.
        }
        finally
        {
            IsRunning = false;
        }
    }

    /// <summary>
    /// Stops the run loop and releases host resources.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        Stop();
        _disposed = true;

        if (!IsRunning)
            _runGate.Dispose();
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(RuntimeHost));
    }
}
