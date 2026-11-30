using System;
using System.Collections.Generic;
using HelixForge;
using HelixForge.Control;
using HelixForge.Hardware;
using HelixForge.Hardware.Drivers;
using HelixForge.Runtime;
using HelixForge.Telemetry;

namespace HelixForge.Demo;

/// <summary>
/// Golden-path UAV stabilization demo running against physical hardware.
/// </summary>
internal static class HardwareDemo
{
    /// <summary>
    /// Runs the hardware-mode stabilization demo.
    /// </summary>
    /// <param name="telemetry">Telemetry bus for observation output.</param>
    /// <param name="timeStep">Control-loop time step.</param>
    /// <param name="duration">Total demo duration.</param>
    public static void Run(TelemetryBus telemetry, TimeSpan timeStep, TimeSpan duration)
    {
        System.Console.WriteLine("Initializing hardware devices...");
        System.Console.WriteLine();

        var registry = new DeviceRegistry();
        var composition = new DeviceComposition(ExecutionMode.Real);

        composition.AddHardwareOnly(new DelegateDeviceFactory(
            "imu-01",
            () => new Bmi160ImuDevice(
                "imu-01",
                busId: 1,
                deviceAddress: 0x68,
                retryPolicy: new RetryPolicy(maxAttempts: 3, delay: TimeSpan.FromMilliseconds(20)))));

        composition.AddHardwareOnly(new DelegateDeviceFactory(
            "motor-left",
            () => new PwmMotorDevice("motor-left", chip: 0, channel: 0)
            {
                CommandTimeout = TimeSpan.FromMilliseconds(250),
                MaxThrottleSlewRate = 4.0
            }));

        composition.AddHardwareOnly(new DelegateDeviceFactory(
            "motor-right",
            () => new PwmMotorDevice("motor-right", chip: 0, channel: 1)
            {
                CommandTimeout = TimeSpan.FromMilliseconds(250),
                MaxThrottleSlewRate = 4.0
            }));

        IReadOnlyList<IDevice> devices;
        try
        {
            devices = composition.Build(registry);
        }
        catch (Exception ex)
        {
            System.Console.WriteLine($"Hardware initialization failed: {ex.Message}");
            System.Console.WriteLine("Ensure hardware is connected and try again.");
            return;
        }

        var imu = UavDemo.Require<Bmi160ImuDevice>(registry, "imu-01");
        var motorLeft = UavDemo.Require<PwmMotorDevice>(registry, "motor-left");
        var motorRight = UavDemo.Require<PwmMotorDevice>(registry, "motor-right");

        var backendOptions = new HardwareRuntimeOptions
        {
            TimeStep = timeStep,
            ErrorPolicy = DeviceErrorPolicy.IsolateAndContinue
        };
        backendOptions.SetDeviceUpdateInterval("motor-left", TimeSpan.FromMilliseconds(20));
        backendOptions.SetDeviceUpdateInterval("motor-right", TimeSpan.FromMilliseconds(20));

        var backend = new HardwareRuntimeBackend(registry, telemetry, backendOptions);
        using var host = new RuntimeHost(backend, new RuntimeHostOptions
        {
            Duration = duration,
            PaceWithWallClock = true,
            ErrorPolicy = DeviceErrorPolicy.IsolateAndContinue
        });

        // Real-hardware gap closure: the IMU exposes raw accel/gyro, not orientation.
        // A complementary filter turns those into a usable roll/pitch/yaw estimate.
        var attitude = new ComplementaryFilter(new ComplementaryFilterConfig { Alpha = 0.98 });
        var pid = new PidController(new PidConfig
        {
            Kp = 2.0,
            Ki = 0.1,
            Kd = 0.5,
            OutputMin = -0.5,
            OutputMax = 0.5,
            IntegralLimit = 0.2,
            DerivativeMode = DerivativeMode.OnMeasurement
        });

        System.Console.WriteLine("Hardware initialized. Reading sensors...");
        System.Console.WriteLine();

        try
        {
            UavDemo.Run(
                host,
                pid,
                motorLeft,
                motorRight,
                baseThrottle: 0.3,
                measureRoll: () =>
                {
                    var reading = imu.LatestReading;
                    attitude.Update(timeStep, reading.AngularVelocity, reading.Acceleration);
                    return attitude.Orientation.X;
                },
                afterControl: _ => { },
                describeStatus: () =>
                {
                    var reading = imu.LatestReading;
                    return $"Accel=({reading.Acceleration.X,6:F2},{reading.Acceleration.Y,6:F2},{reading.Acceleration.Z,6:F2}) m/s² | " +
                        $"Gyro=({reading.AngularVelocity.X,6:F2},{reading.AngularVelocity.Y,6:F2},{reading.AngularVelocity.Z,6:F2}) rad/s";
                });
        }
        finally
        {
            UavDemo.DisposeAll(devices);
        }

        System.Console.WriteLine();
        System.Console.WriteLine("=== Hardware Demo Complete ===");
        System.Console.WriteLine($"Steps executed: {host.StepCount}");
    }
}
