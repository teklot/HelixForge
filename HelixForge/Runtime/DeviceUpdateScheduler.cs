using System;
using System.Collections.Generic;

namespace HelixForge.Runtime;

/// <summary>
/// Deterministic multi-rate update scheduler. Entries are invoked in registration
/// order and only when their accumulated time reaches the configured interval.
/// </summary>
public sealed class DeviceUpdateScheduler
{
    private readonly List<Entry> _entries = new List<Entry>();
    private readonly DeviceErrorPolicy _errorPolicy;
    private readonly DeviceHealthMonitor? _healthMonitor;

    /// <summary>
    /// Creates a scheduler.
    /// </summary>
    /// <param name="errorPolicy">Per-device error handling policy.</param>
    /// <param name="healthMonitor">Optional health monitor that records update outcomes.</param>
    public DeviceUpdateScheduler(
        DeviceErrorPolicy errorPolicy = DeviceErrorPolicy.FailFast,
        DeviceHealthMonitor? healthMonitor = null)
    {
        if (errorPolicy != DeviceErrorPolicy.FailFast && errorPolicy != DeviceErrorPolicy.IsolateAndContinue)
            throw new ArgumentOutOfRangeException(nameof(errorPolicy), "Unknown device error policy.");

        _errorPolicy = errorPolicy;
        _healthMonitor = healthMonitor;
    }

    /// <summary>
    /// Gets the number of scheduled entries.
    /// </summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Adds or replaces a scheduled update.
    /// </summary>
    /// <param name="deviceId">Unique device identifier used for ordering and health.</param>
    /// <param name="interval">Update interval. Must be greater than zero.</param>
    /// <param name="update">Update delegate receiving the elapsed time since its previous update.</param>
    public void Add(string deviceId, TimeSpan interval, Action<TimeSpan> update)
    {
        if (string.IsNullOrEmpty(deviceId))
            throw new ArgumentException("Device ID is required.", nameof(deviceId));
        if (interval <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(interval), "Update interval must be greater than zero.");
        if (update == null)
            throw new ArgumentNullException(nameof(update));

        Remove(deviceId);
        _entries.Add(new Entry(deviceId, interval, update));
    }

    /// <summary>
    /// Removes a scheduled update.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <returns>True when the entry was found and removed.</returns>
    public bool Remove(string deviceId)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (string.Equals(_entries[i].DeviceId, deviceId, StringComparison.OrdinalIgnoreCase))
            {
                _entries.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Clears all scheduled updates.
    /// </summary>
    public void Clear()
    {
        _entries.Clear();
    }

    /// <summary>
    /// Clears accumulated time for every entry.
    /// </summary>
    public void Reset()
    {
        for (int i = 0; i < _entries.Count; i++)
            _entries[i].Accumulated = TimeSpan.Zero;
    }

    /// <summary>
    /// Advances all entries by the specified elapsed time and invokes due updates
    /// in registration order.
    /// </summary>
    /// <param name="elapsed">Elapsed time since the previous scheduler update.</param>
    public void Update(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(elapsed), "Elapsed time cannot be negative.");

        for (int i = 0; i < _entries.Count; i++)
        {
            Entry entry = _entries[i];
            entry.Accumulated += elapsed;
            if (entry.Accumulated < entry.Interval)
                continue;

            TimeSpan delta = entry.Accumulated;
            entry.Accumulated = TimeSpan.Zero;

            try
            {
                entry.Update(delta);
                _healthMonitor?.RecordSuccess(entry.DeviceId);
            }
            catch (Exception ex)
            {
                if (_errorPolicy == DeviceErrorPolicy.FailFast)
                    throw;

                _healthMonitor?.RecordFailure(entry.DeviceId, ex);
            }
        }
    }

    private sealed class Entry
    {
        public Entry(string deviceId, TimeSpan interval, Action<TimeSpan> update)
        {
            DeviceId = deviceId;
            Interval = interval;
            Update = update;
        }

        public string DeviceId { get; }

        public TimeSpan Interval { get; }

        public Action<TimeSpan> Update { get; }

        public TimeSpan Accumulated { get; set; }
    }
}
