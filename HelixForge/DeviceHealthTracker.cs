using System;

namespace HelixForge;

/// <summary>
/// Mutable health accumulator used by device drivers to record success, failure,
/// and retry outcomes. Thread-safe.
/// </summary>
public sealed class DeviceHealthTracker
{
    private readonly object _gate = new object();
    private readonly string _deviceId;
    private readonly IClock _clock;
    private DeviceHealthState _state = DeviceHealthState.Unknown;
    private string? _lastError;
    private int _retryCount;
    private TimeSpan _timestamp;

    /// <summary>
    /// Creates a tracker for a device.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="clock">Optional clock used to timestamp state changes.</param>
    public DeviceHealthTracker(string deviceId, IClock? clock = null)
    {
        _deviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
        _clock = clock ?? new StopwatchClock();
    }

    /// <summary>
    /// Gets an immutable snapshot of the current health.
    /// </summary>
    public DeviceHealthSnapshot Snapshot
    {
        get
        {
            lock (_gate)
            {
                return new DeviceHealthSnapshot(_deviceId, _state, _lastError, _retryCount, _timestamp);
            }
        }
    }

    /// <summary>
    /// Records a successful operation and clears the last error.
    /// </summary>
    public void MarkHealthy()
    {
        lock (_gate)
        {
            _state = DeviceHealthState.Healthy;
            _lastError = null;
            _timestamp = _clock.Elapsed;
        }
    }

    /// <summary>
    /// Records a transient failure without declaring the device faulted.
    /// </summary>
    /// <param name="reason">Human-readable failure description.</param>
    public void MarkDegraded(string reason)
    {
        lock (_gate)
        {
            _state = DeviceHealthState.Degraded;
            _lastError = reason;
            _timestamp = _clock.Elapsed;
        }
    }

    /// <summary>
    /// Records an unrecoverable failure.
    /// </summary>
    /// <param name="reason">Human-readable failure description.</param>
    public void MarkFaulted(string reason)
    {
        lock (_gate)
        {
            _state = DeviceHealthState.Faulted;
            _lastError = reason;
            _timestamp = _clock.Elapsed;
        }
    }

    /// <summary>
    /// Increments the retry counter and marks the device degraded.
    /// </summary>
    public void RecordRetry()
    {
        lock (_gate)
        {
            _retryCount++;
            _state = DeviceHealthState.Degraded;
            _timestamp = _clock.Elapsed;
        }
    }

    /// <summary>
    /// Clears all health information.
    /// </summary>
    public void Reset()
    {
        lock (_gate)
        {
            _state = DeviceHealthState.Unknown;
            _lastError = null;
            _retryCount = 0;
            _timestamp = TimeSpan.Zero;
        }
    }
}
