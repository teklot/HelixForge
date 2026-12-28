using System;
using System.Collections.Generic;
using System.Threading;

namespace HelixForge.Telemetry;

/// <summary>
/// Central telemetry bus that routes events to registered sinks and subscriptions,
/// and retains the latest value for each device/metric pair.
/// Implements <see cref="ITelemetryPublisher"/> to integrate with the simulation engine.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Thread-safety contract:</strong> publishing, sink/subscription
/// registration and removal, latest-value reads, and <see cref="Dispose"/> may all be
/// called concurrently from multiple threads. Publishing fans out synchronously on
/// the calling thread; the latest-value cache is per metric, not a global
/// transactional snapshot, and no history is retained. Callback exceptions are
/// isolated and counted; one failing sink or subscription never blocks the others.
/// </para>
/// <para>
/// Registration and removal take effect on subsequent publishes. Disposing the bus
/// does not interrupt an in-flight fan-out, but no new publishes are accepted once
/// disposal begins.
/// </para>
/// </remarks>
public sealed class TelemetryBus : ITelemetryPublisher, IDisposable
{
    private readonly object _gate = new object();
    private readonly Dictionary<TelemetryKey, TelemetryEvent> _latest =
        new Dictionary<TelemetryKey, TelemetryEvent>();
    private SinkEntry[] _sinks = Array.Empty<SinkEntry>();
    private SubscriptionEntry[] _subscriptions = Array.Empty<SubscriptionEntry>();
    private long _failedPublishCount;
    private Exception? _lastFailure;
    private volatile bool _disposed;

    /// <summary>
    /// Gets the number of registered sinks. Subscriptions are counted separately.
    /// </summary>
    public int SinkCount => Volatile.Read(ref _sinks).Length;

    /// <summary>
    /// Gets the number of active subscriptions.
    /// </summary>
    public int SubscriptionCount => Volatile.Read(ref _subscriptions).Length;

    /// <summary>
    /// Gets the number of distinct device/metric pairs currently tracked.
    /// </summary>
    public int LatestCount
    {
        get
        {
            lock (_gate)
                return _latest.Count;
        }
    }

    /// <summary>
    /// Gets the number of sink or subscription callbacks that threw while handling
    /// telemetry. A failing callback never prevents delivery to the remaining callbacks.
    /// </summary>
    public long FailedPublishCount => Interlocked.Read(ref _failedPublishCount);

    /// <summary>
    /// Gets the most recent exception thrown by a sink or subscription, or <c>null</c>.
    /// </summary>
    public Exception? LastFailure => Volatile.Read(ref _lastFailure);

    /// <summary>
    /// Registers a telemetry sink to receive events.
    /// </summary>
    /// <param name="sink">The sink to add.</param>
    /// <exception cref="ArgumentNullException">Thrown when sink is null.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the bus has been disposed.</exception>
    public void AddSink(ITelemetrySink sink)
    {
        if (sink == null)
            throw new ArgumentNullException(nameof(sink));

        lock (_gate)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(TelemetryBus));

            var next = new SinkEntry[_sinks.Length + 1];
            Array.Copy(_sinks, next, _sinks.Length);
            next[_sinks.Length] = new SinkEntry(sink);
            Volatile.Write(ref _sinks, next);
        }
    }

    /// <summary>
    /// Removes a telemetry sink.
    /// </summary>
    /// <param name="sink">The sink to remove.</param>
    /// <returns>True if the sink was found and removed.</returns>
    public bool RemoveSink(ITelemetrySink sink)
    {
        if (sink == null)
            return false;

        lock (_gate)
        {
            int index = Array.FindIndex(_sinks, entry => ReferenceEquals(entry.Sink, sink));
            if (index < 0)
                return false;

            var next = new SinkEntry[_sinks.Length - 1];
            Array.Copy(_sinks, 0, next, 0, index);
            Array.Copy(_sinks, index + 1, next, index, _sinks.Length - index - 1);
            Volatile.Write(ref _sinks, next);
            return true;
        }
    }

    /// <summary>
    /// Gets an immutable snapshot of the failure counters for every registered sink.
    /// </summary>
    public TelemetrySinkStats[] GetSinkStats()
    {
        SinkEntry[] sinks = Volatile.Read(ref _sinks);
        var stats = new TelemetrySinkStats[sinks.Length];
        for (int i = 0; i < sinks.Length; i++)
        {
            stats[i] = new TelemetrySinkStats(
                sinks[i].Sink,
                sinks[i].FailedCount,
                sinks[i].LastFailure);
        }

        return stats;
    }

    /// <summary>
    /// Subscribes to live telemetry events. A <c>null</c> device ID or metric name
    /// acts as a wildcard. No historical events are replayed.
    /// </summary>
    /// <param name="deviceId">Device ID to match, or <c>null</c> for any device.</param>
    /// <param name="metricName">Metric name to match, or <c>null</c> for any metric.</param>
    /// <param name="handler">Callback invoked for each matching event.</param>
    /// <returns>A handle that stops delivery when disposed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when handler is null.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the bus has been disposed.</exception>
    public ITelemetrySubscription Subscribe(
        string? deviceId,
        string? metricName,
        Action<TelemetryEvent> handler)
    {
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));

        return AddSubscription(new SubscriptionEntry(this, deviceId, metricName, handler, vectorFilter: null));
    }

    /// <summary>
    /// Subscribes to live scalar telemetry events. Vector events are ignored.
    /// </summary>
    /// <param name="deviceId">Device ID to match, or <c>null</c> for any device.</param>
    /// <param name="metricName">Metric name to match, or <c>null</c> for any metric.</param>
    /// <param name="handler">Callback receiving the value and timestamp.</param>
    /// <returns>A handle that stops delivery when disposed.</returns>
    public ITelemetrySubscription SubscribeScalar(
        string? deviceId,
        string? metricName,
        Action<double, TimeSpan> handler)
    {
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));

        return AddSubscription(new SubscriptionEntry(
            this,
            deviceId,
            metricName,
            telemetryEvent => handler(telemetryEvent.DoubleValue, telemetryEvent.Timestamp),
            vectorFilter: false));
    }

    /// <summary>
    /// Subscribes to live vector telemetry events. Scalar events are ignored.
    /// </summary>
    /// <param name="deviceId">Device ID to match, or <c>null</c> for any device.</param>
    /// <param name="metricName">Metric name to match, or <c>null</c> for any metric.</param>
    /// <param name="handler">Callback receiving the vector and timestamp.</param>
    /// <returns>A handle that stops delivery when disposed.</returns>
    public ITelemetrySubscription SubscribeVector(
        string? deviceId,
        string? metricName,
        Action<Vector3, TimeSpan> handler)
    {
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));

        return AddSubscription(new SubscriptionEntry(
            this,
            deviceId,
            metricName,
            telemetryEvent => handler(telemetryEvent.VectorValue, telemetryEvent.Timestamp),
            vectorFilter: true));
    }

    /// <summary>
    /// Attempts to read the latest event for a device/metric pair.
    /// </summary>
    /// <param name="deviceId">Device ID.</param>
    /// <param name="metricName">Metric name.</param>
    /// <param name="latest">The latest event, when present.</param>
    /// <returns>True when a value has been published for this pair.</returns>
    public bool TryGetLatest(string deviceId, string metricName, out TelemetryEvent latest)
    {
        if (deviceId == null)
            throw new ArgumentNullException(nameof(deviceId));
        if (metricName == null)
            throw new ArgumentNullException(nameof(metricName));

        lock (_gate)
            return _latest.TryGetValue(new TelemetryKey(deviceId, metricName), out latest);
    }

    /// <summary>
    /// Attempts to read the latest scalar value for a device/metric pair.
    /// </summary>
    /// <param name="deviceId">Device ID.</param>
    /// <param name="metricName">Metric name.</param>
    /// <param name="value">The latest scalar value, when present.</param>
    /// <param name="timestamp">The timestamp of the latest value, when present.</param>
    /// <returns>True when a scalar value has been published for this pair.</returns>
    public bool TryGetLatestScalar(
        string deviceId,
        string metricName,
        out double value,
        out TimeSpan timestamp)
    {
        if (TryGetLatest(deviceId, metricName, out TelemetryEvent latest) && !latest.IsVector)
        {
            value = latest.DoubleValue;
            timestamp = latest.Timestamp;
            return true;
        }

        value = 0;
        timestamp = TimeSpan.Zero;
        return false;
    }

    /// <summary>
    /// Attempts to read the latest vector value for a device/metric pair.
    /// </summary>
    /// <param name="deviceId">Device ID.</param>
    /// <param name="metricName">Metric name.</param>
    /// <param name="value">The latest vector value, when present.</param>
    /// <param name="timestamp">The timestamp of the latest value, when present.</param>
    /// <returns>True when a vector value has been published for this pair.</returns>
    public bool TryGetLatestVector(
        string deviceId,
        string metricName,
        out Vector3 value,
        out TimeSpan timestamp)
    {
        if (TryGetLatest(deviceId, metricName, out TelemetryEvent latest) && latest.IsVector)
        {
            value = latest.VectorValue;
            timestamp = latest.Timestamp;
            return true;
        }

        value = Vector3.Zero;
        timestamp = TimeSpan.Zero;
        return false;
    }

    /// <summary>
    /// Gets a point-in-time copy of every latest event, ordered by device ID and
    /// then metric name.
    /// </summary>
    public TelemetryEvent[] GetLatestSnapshot()
    {
        var snapshot = new List<TelemetryEvent>();
        lock (_gate)
        {
            foreach (KeyValuePair<TelemetryKey, TelemetryEvent> pair in _latest)
                snapshot.Add(pair.Value);
        }

        snapshot.Sort(static (left, right) =>
        {
            int deviceComparison = string.CompareOrdinal(left.DeviceId, right.DeviceId);
            return deviceComparison != 0
                ? deviceComparison
                : string.CompareOrdinal(left.MetricName, right.MetricName);
        });
        return snapshot.ToArray();
    }

    /// <summary>
    /// Publishes a scalar telemetry value to all registered sinks and subscriptions.
    /// </summary>
    public void Publish(string deviceId, string metricName, double value, TimeSpan timestamp)
    {
        if (_disposed)
            return;

        var telemetryEvent = new TelemetryEvent(deviceId, metricName, value, timestamp);
        PublishCore(in telemetryEvent);
    }

    /// <summary>
    /// Publishes a vector telemetry value to all registered sinks and subscriptions.
    /// </summary>
    public void Publish(string deviceId, string metricName, in Vector3 value, TimeSpan timestamp)
    {
        if (_disposed)
            return;

        var telemetryEvent = new TelemetryEvent(deviceId, metricName, in value, timestamp);
        PublishCore(in telemetryEvent);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        SinkEntry[] sinks;
        SubscriptionEntry[] subscriptions;

        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            sinks = _sinks;
            subscriptions = _subscriptions;
            Volatile.Write(ref _sinks, Array.Empty<SinkEntry>());
            Volatile.Write(ref _subscriptions, Array.Empty<SubscriptionEntry>());
            _latest.Clear();
        }

        for (int i = 0; i < sinks.Length; i++)
            sinks[i].Sink.Dispose();

        for (int i = 0; i < subscriptions.Length; i++)
            subscriptions[i].Deactivate();
    }

    private ITelemetrySubscription AddSubscription(SubscriptionEntry entry)
    {
        lock (_gate)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(TelemetryBus));

            var next = new SubscriptionEntry[_subscriptions.Length + 1];
            Array.Copy(_subscriptions, next, _subscriptions.Length);
            next[_subscriptions.Length] = entry;
            Volatile.Write(ref _subscriptions, next);
        }

        return entry;
    }

    private void RemoveSubscription(SubscriptionEntry entry)
    {
        lock (_gate)
        {
            int index = Array.IndexOf(_subscriptions, entry);
            if (index < 0)
                return;

            var next = new SubscriptionEntry[_subscriptions.Length - 1];
            Array.Copy(_subscriptions, 0, next, 0, index);
            Array.Copy(_subscriptions, index + 1, next, index, _subscriptions.Length - index - 1);
            Volatile.Write(ref _subscriptions, next);
        }
    }

    private void PublishCore(in TelemetryEvent telemetryEvent)
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _latest[new TelemetryKey(telemetryEvent.DeviceId, telemetryEvent.MetricName)] = telemetryEvent;
        }

        SinkEntry[] sinks = Volatile.Read(ref _sinks);
        for (int i = 0; i < sinks.Length; i++)
        {
            Exception? failure = sinks[i].Invoke(in telemetryEvent);
            if (failure != null)
                RecordFailure(failure);
        }

        SubscriptionEntry[] subscriptions = Volatile.Read(ref _subscriptions);
        for (int i = 0; i < subscriptions.Length; i++)
        {
            Exception? failure = subscriptions[i].Invoke(in telemetryEvent);
            if (failure != null)
                RecordFailure(failure);
        }
    }

    private void RecordFailure(Exception exception)
    {
        Interlocked.Increment(ref _failedPublishCount);
        Volatile.Write(ref _lastFailure, exception);
    }

    private sealed class SinkEntry
    {
        private long _failedCount;
        private Exception? _lastFailure;

        public SinkEntry(ITelemetrySink sink)
        {
            Sink = sink;
        }

        public ITelemetrySink Sink { get; }

        public long FailedCount => Interlocked.Read(ref _failedCount);

        public Exception? LastFailure => Volatile.Read(ref _lastFailure);

        public Exception? Invoke(in TelemetryEvent telemetryEvent)
        {
            try
            {
                Sink.OnEvent(in telemetryEvent);
                return null;
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref _failedCount);
                Volatile.Write(ref _lastFailure, ex);
                return ex;
            }
        }
    }

    private sealed class SubscriptionEntry : ITelemetrySubscription
    {
        private readonly TelemetryBus _owner;
        private readonly string? _deviceId;
        private readonly string? _metricName;
        private readonly Action<TelemetryEvent> _handler;
        private readonly bool? _vectorFilter;
        private long _failedCount;
        private Exception? _lastFailure;
        private int _active = 1;

        public SubscriptionEntry(
            TelemetryBus owner,
            string? deviceId,
            string? metricName,
            Action<TelemetryEvent> handler,
            bool? vectorFilter)
        {
            _owner = owner;
            _deviceId = deviceId;
            _metricName = metricName;
            _handler = handler;
            _vectorFilter = vectorFilter;
        }

        public bool IsActive => Volatile.Read(ref _active) != 0;

        public long FailedCount => Interlocked.Read(ref _failedCount);

        public Exception? LastFailure => Volatile.Read(ref _lastFailure);

        public Exception? Invoke(in TelemetryEvent telemetryEvent)
        {
            if (!IsActive || !Matches(in telemetryEvent))
                return null;

            try
            {
                _handler(telemetryEvent);
                return null;
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref _failedCount);
                Volatile.Write(ref _lastFailure, ex);
                return ex;
            }
        }

        public void Deactivate() => Interlocked.Exchange(ref _active, 0);

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _active, 0) == 0)
                return;

            _owner.RemoveSubscription(this);
        }

        private bool Matches(in TelemetryEvent telemetryEvent)
        {
            if (_deviceId != null && !string.Equals(_deviceId, telemetryEvent.DeviceId, StringComparison.Ordinal))
                return false;
            if (_metricName != null && !string.Equals(_metricName, telemetryEvent.MetricName, StringComparison.Ordinal))
                return false;
            if (_vectorFilter.HasValue && telemetryEvent.IsVector != _vectorFilter.Value)
                return false;

            return true;
        }
    }
}
