using System;
using System.Collections.Generic;
using HelixForge.Runtime;

namespace HelixForge.Simulation;

/// <summary>
/// Configuration for the simulation engine.
/// </summary>
public sealed class SimulationConfig
{
    /// <summary>Time step for each simulation iteration. Default is 10ms (100Hz).</summary>
    public TimeSpan TimeStep { get; set; } = TimeSpan.FromMilliseconds(10);

    /// <summary>Maximum number of steps per <c>Run</c> call. 0 = unlimited.</summary>
    public int MaxIterations { get; set; }

    /// <summary>Initial simulation time. Default is zero.</summary>
    public TimeSpan StartTime { get; set; } = TimeSpan.Zero;

    /// <summary>
    /// Gets or sets how a throwing device update is handled. Default is
    /// <see cref="DeviceErrorPolicy.FailFast"/>.
    /// </summary>
    public DeviceErrorPolicy ErrorPolicy { get; set; } = DeviceErrorPolicy.FailFast;

    /// <summary>
    /// Gets per-device update interval overrides. Devices without an override update
    /// at <see cref="TimeStep"/>.
    /// </summary>
    public IDictionary<string, TimeSpan> DeviceUpdateIntervals { get; } =
        new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Sets a device-specific update interval.
    /// </summary>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <param name="interval">Update interval. Must be greater than zero.</param>
    public void SetDeviceUpdateInterval(string deviceId, TimeSpan interval)
    {
        if (string.IsNullOrEmpty(deviceId))
            throw new ArgumentException("Device ID is required.", nameof(deviceId));
        if (interval <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(interval), "Update interval must be greater than zero.");

        DeviceUpdateIntervals[deviceId] = interval;
    }
}
