using System;
using HelixForge.Runtime;

namespace HelixForge.Testing;

/// <summary>
/// Configurable <see cref="IDevice"/> used by composition and runtime tests.
/// </summary>
public sealed class FakeDevice : IDevice
{
    private readonly Action? _onInitialize;
    private readonly Action? _onDispose;
    private readonly bool _throwOnInitialize;
    private bool _initialized;

    /// <summary>
    /// Creates a fake device.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="onInitialize">Optional callback invoked during <see cref="Initialize"/>.</param>
    /// <param name="onDispose">Optional callback invoked during <see cref="Dispose"/>.</param>
    /// <param name="throwOnInitialize">When true, <see cref="Initialize"/> throws after invoking the callback.</param>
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

    /// <inheritdoc />
    public string DeviceId { get; }

    /// <inheritdoc />
    public bool IsInitialized => _initialized;

    /// <summary>Gets the number of times <see cref="Initialize"/> was called.</summary>
    public int InitializeCount { get; private set; }

    /// <summary>Gets the number of times <see cref="Dispose"/> was called.</summary>
    public int DisposeCount { get; private set; }

    /// <summary>Gets the number of times <see cref="Reset"/> was called.</summary>
    public int ResetCount { get; private set; }

    /// <inheritdoc />
    public void Initialize()
    {
        InitializeCount++;
        _onInitialize?.Invoke();

        if (_throwOnInitialize)
            throw new InvalidOperationException($"Fake initialization failure for '{DeviceId}'.");

        _initialized = true;
    }

    /// <inheritdoc />
    public void Reset()
    {
        ResetCount++;
    }

    /// <inheritdoc />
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

    /// <summary>
    /// Creates a recording tickable device.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="throwOnUpdate">When true, <see cref="Update"/> throws.</param>
    public RecordingTickable(string deviceId, bool throwOnUpdate = false)
    {
        DeviceId = deviceId;
        _throwOnUpdate = throwOnUpdate;
    }

    /// <inheritdoc />
    public string DeviceId { get; }

    /// <inheritdoc />
    public bool IsInitialized { get; private set; }

    /// <summary>Gets the number of update calls.</summary>
    public int UpdateCount { get; private set; }

    /// <summary>Gets the delta passed to the most recent update.</summary>
    public TimeSpan LastDelta { get; private set; }

    /// <summary>Gets the accumulated update time.</summary>
    public TimeSpan TotalTime { get; private set; }

    /// <inheritdoc />
    public void Initialize()
    {
        IsInitialized = true;
    }

    /// <inheritdoc />
    public void Reset()
    {
        UpdateCount = 0;
        LastDelta = TimeSpan.Zero;
        TotalTime = TimeSpan.Zero;
    }

    /// <inheritdoc />
    public void Update(TimeSpan deltaTime)
    {
        if (_throwOnUpdate)
            throw new InvalidOperationException($"Fake update failure for '{DeviceId}'.");

        UpdateCount++;
        LastDelta = deltaTime;
        TotalTime += deltaTime;
    }

    /// <inheritdoc />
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

    /// <summary>
    /// Creates a fake runtime backend.
    /// </summary>
    /// <param name="timeStep">Fixed time step. Must be positive.</param>
    /// <param name="onStep">Optional callback invoked before each step advances time.</param>
    public FakeBackend(TimeSpan timeStep, Action<TimeSpan>? onStep = null)
    {
        if (timeStep <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(timeStep));

        TimeStep = timeStep;
        _onStep = onStep;
    }

    /// <inheritdoc />
    public TimeSpan CurrentTime { get; private set; }

    /// <inheritdoc />
    public TimeSpan TimeStep { get; }

    /// <inheritdoc />
    public int StepCount { get; private set; }

    /// <summary>Gets the number of times <see cref="Reset"/> was called.</summary>
    public int ResetCount { get; private set; }

    /// <inheritdoc />
    public void Step(TimeSpan deltaTime)
    {
        _onStep?.Invoke(deltaTime);
        CurrentTime += deltaTime;
        StepCount++;
    }

    /// <inheritdoc />
    public void Reset()
    {
        CurrentTime = TimeSpan.Zero;
        StepCount = 0;
        ResetCount++;
    }
}
