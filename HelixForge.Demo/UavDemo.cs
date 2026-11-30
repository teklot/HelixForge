using System;
using System.Collections.Generic;
using HelixForge;
using HelixForge.Control;
using HelixForge.Runtime;

namespace HelixForge.Demo;

/// <summary>
/// Shared UAV stabilization loop. Both execution modes drive the same control law
/// through a <see cref="RuntimeHost"/>; mode-specific work is supplied as delegates
/// so the simulation and hardware demos no longer duplicate the run loop.
/// </summary>
internal static class UavDemo
{
    private static readonly TimeSpan StatusInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Runs the stabilization loop until the runtime host stops.
    /// </summary>
    /// <param name="host">Configured runtime host driving the selected backend.</param>
    /// <param name="pid">Roll controller.</param>
    /// <param name="motorLeft">Left motor.</param>
    /// <param name="motorRight">Right motor.</param>
    /// <param name="baseThrottle">Throttle added to each side of the differential.</param>
    /// <param name="measureRoll">Reads the current roll angle for this step.</param>
    /// <param name="afterControl">Mode-specific work executed after commands are applied.</param>
    /// <param name="describeStatus">Returns mode-specific status text for periodic output.</param>
    public static void Run(
        RuntimeHost host,
        PidController pid,
        IMotorDevice motorLeft,
        IMotorDevice motorRight,
        double baseThrottle,
        Func<double> measureRoll,
        Action<double> afterControl,
        Func<string> describeStatus)
    {
        if (host == null)
            throw new ArgumentNullException(nameof(host));
        if (pid == null)
            throw new ArgumentNullException(nameof(pid));

        double deltaSeconds = host.Backend.TimeStep.TotalSeconds;
        TimeSpan nextStatus = StatusInterval;

        host.Run(currentTime =>
        {
            double roll = measureRoll();
            double correction = pid.Step(setpoint: 0.0, measurement: roll, deltaSeconds);

            double leftThrottle = Math.Clamp(baseThrottle + correction, 0.0, 1.0);
            double rightThrottle = Math.Clamp(baseThrottle - correction, 0.0, 1.0);

            motorLeft.SetThrottle(leftThrottle);
            motorRight.SetThrottle(rightThrottle);

            afterControl(correction);

            if (currentTime >= nextStatus)
            {
                nextStatus += StatusInterval;
                System.Console.WriteLine(
                    $"[{currentTime.TotalSeconds,6:F2}s] " +
                    $"Roll={roll,8:F4} rad | " +
                    $"Correction={correction,7:F4} | " +
                    $"L={leftThrottle,5:F3} R={rightThrottle,5:F3} | " +
                    describeStatus());
            }
        });
    }

    /// <summary>
    /// Resolves a device created by a composition, failing fast when it is missing.
    /// </summary>
    /// <typeparam name="T">Device type to resolve.</typeparam>
    /// <param name="registry">Registry populated by the composition.</param>
    /// <param name="deviceId">Unique device identifier.</param>
    /// <returns>The resolved device.</returns>
    public static T Require<T>(DeviceRegistry registry, string deviceId) where T : class, IDevice
    {
        if (registry.GetById(deviceId) is T device)
            return device;

        throw new InvalidOperationException($"Device '{deviceId}' was not created by the composition.");
    }

    /// <summary>
    /// Disposes every device created by a composition, preserving the first failure.
    /// </summary>
    /// <param name="devices">Devices to dispose.</param>
    public static void DisposeAll(IReadOnlyList<IDevice> devices)
    {
        if (devices == null)
            return;

        for (int i = 0; i < devices.Count; i++)
            devices[i].Dispose();
    }
}
