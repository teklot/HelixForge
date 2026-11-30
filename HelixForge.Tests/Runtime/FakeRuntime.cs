using System;
using HelixForge;
using HelixForge.Runtime;

namespace HelixForge.Tests.Runtime;

/// <summary>
/// Configurable device used by composition and runtime tests.
/// </summary>
public sealed class FakeDevice : IDevice
{
    private readonly Action? _onInitialize;
    private readonly Action? _onDispose;
    private readonly bool _throwOnInitialize;
    private bool _initialized;

    public FakeDevice(
        string deviceId,
        Action? onInitialize = null,
        Action? onDispose = null,
        bool throwOnInitialize = false)
    {
        DeviceId = deviceId;
        _onInitialize = onInitialize;
        _onDispose = onDispose;
        _throwOnInitialize = throwOnInitialize;
    }

    public string DeviceId { get; }

    public bool IsInitialized => _initialized;

    public int InitializeCount { get; private set; }

    public int DisposeCount { get; private set; }

    public int ResetCount { get; private set; }

    public void Initialize()
    {
        InitializeCount++;
        _onInitialize?.Invoke();

        if (_throwOnInitialize)
            throw new InvalidOperationException($"Fake initialization failure for '{DeviceId}'.");

        _initialized = true;
    }

    public void Reset()
    {
        ResetCount++;
    }

    public void Dispose()
    {
        DisposeCount++;
        _initialized = false;
        _onDispose?.Invoke();
    }
}

/// <summary>
/// Device that records scheduler and backend updates.
/// </summary>
public sealed class RecordingTickable : IDevice, ITickable
{
    private readonly bool _throwOnUpdate;

    public RecordingTickable(string deviceId, bool throwOnUpdate = false)
    {
        DeviceId = deviceId;
        _throwOnUpdate = throwOnUpdate;
    }

    public string DeviceId { get; }

    public bool IsInitialized { get; private set; }

    public int UpdateCount { get; private set; }

    public TimeSpan LastDelta { get; private set; }

    public TimeSpan TotalTime { get; private set; }

    public void Initialize()
    {
        IsInitialized = true;
    }

    public void Reset()
    {
        UpdateCount = 0;
        LastDelta = TimeSpan.Zero;
        TotalTime = TimeSpan.Zero;
    }

    public void Update(TimeSpan deltaTime)
    {
        if (_throwOnUpdate)
            throw new InvalidOperationException($"Fake update failure for '{DeviceId}'.");

        UpdateCount++;
        LastDelta = deltaTime;
        TotalTime += deltaTime;
    }

    public void Dispose()
    {
        IsInitialized = false;
    }
}

/// <summary>
/// Minimal runtime backend that records step calls.
/// </summary>
public sealed class FakeBackend : IRuntimeBackend
{
    private readonly Action<TimeSpan>? _onStep;

    public FakeBackend(TimeSpan timeStep, Action<TimeSpan>? onStep = null)
    {
        if (timeStep <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(timeStep));

        TimeStep = timeStep;
        _onStep = onStep;
    }

    public TimeSpan CurrentTime { get; private set; }

    public TimeSpan TimeStep { get; }

    public int StepCount { get; private set; }

    public int ResetCount { get; private set; }

    public void Step(TimeSpan deltaTime)
    {
        _onStep?.Invoke(deltaTime);
        CurrentTime += deltaTime;
        StepCount++;
    }

    public void Reset()
    {
        CurrentTime = TimeSpan.Zero;
        StepCount = 0;
        ResetCount++;
    }
}
