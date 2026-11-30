using System;
using System.Collections.Generic;

namespace HelixForge.Runtime;

/// <summary>
/// Aggregates per-device health reported by a runtime backend or device scheduler.
/// Thread-safe.
/// </summary>
public sealed class DeviceHealthMonitor
{
    private readonly object _gate = new object();
    private readonly Dictionary<string, DeviceHealthTracker> _trackers =
        new Dictionary<string, DeviceHealthTracker>(StringComparer.OrdinalIgnoreCase);
    private readonly IClock _clock;

    /// <summary>
    /// Creates a health monitor.
    /// </summary>
    /// <param name="clock">Optional clock used to timestamp state changes.</param>
    public DeviceHealthMonitor(IClock? clock = null)
    {
        _clock = clock ?? new StopwatchClock();
    }

    /// <summary>
    /// Records a successful device update.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    public void RecordSuccess(string deviceId)
    {
        GetTracker(deviceId).MarkHealthy();
    }

    /// <summary>
    /// Records a failed device update.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="error">Failure that occurred.</param>
    public void RecordFailure(string deviceId, Exception error)
    {
        if (error == null)
            throw new ArgumentNullException(nameof(error));

        GetTracker(deviceId).MarkFaulted(error.Message);
    }

    /// <summary>
    /// Records a retry attempt for a device.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    public void RecordRetry(string deviceId)
    {
        GetTracker(deviceId).RecordRetry();
    }

    /// <summary>
    /// Gets the latest snapshot for a device. Unknown devices report
    /// <see cref="DeviceHealthState.Unknown"/>.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <returns>The latest health snapshot.</returns>
    public DeviceHealthSnapshot GetSnapshot(string deviceId)
    {
        if (deviceId == null)
            throw new ArgumentNullException(nameof(deviceId));

        lock (_gate)
        {
            return _trackers.TryGetValue(deviceId, out DeviceHealthTracker? tracker)
                ? tracker.Snapshot
                : DeviceHealthSnapshot.Unknown(deviceId);
        }
    }

    /// <summary>
    /// Gets a snapshot of every tracked device in registration order.
    /// </summary>
    /// <returns>All tracked health snapshots.</returns>
    public IReadOnlyList<DeviceHealthSnapshot> GetSnapshots()
    {
        lock (_gate)
        {
            var snapshots = new List<DeviceHealthSnapshot>(_trackers.Count);
            foreach (DeviceHealthTracker tracker in _trackers.Values)
                snapshots.Add(tracker.Snapshot);
            return snapshots;
        }
    }

    /// <summary>
    /// Clears all tracked health.
    /// </summary>
    public void Clear()
    {
        lock (_gate)
        {
            _trackers.Clear();
        }
    }

    private DeviceHealthTracker GetTracker(string deviceId)
    {
        if (deviceId == null)
            throw new ArgumentNullException(nameof(deviceId));

        lock (_gate)
        {
            if (!_trackers.TryGetValue(deviceId, out DeviceHealthTracker? tracker))
            {
                tracker = new DeviceHealthTracker(deviceId, _clock);
                _trackers[deviceId] = tracker;
            }

            return tracker;
        }
    }
}
