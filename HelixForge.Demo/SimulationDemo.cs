using System;
using System.Collections.Generic;
using HelixForge;
using HelixForge.Control;
using HelixForge.Runtime;
using HelixForge.Simulation;
using HelixForge.Telemetry;

namespace HelixForge.Demo;

/// <summary>
/// Golden-path UAV stabilization demo running entirely in simulation.
/// </summary>
internal static class SimulationDemo
{
    /// <summary>
    /// Runs the simulation-mode stabilization demo.
    /// </summary>
    /// <param name="telemetry">Telemetry bus for observation output.</param>
    /// <param name="timeStep">Simulation time step.</param>
    /// <param name="duration">Total simulation duration.</param>
    public static void Run(TelemetryBus telemetry, TimeSpan timeStep, TimeSpan duration)
    {
        var imuConfig = new ImuSimConfig
        {
            AccelerometerNoise = 0.005,
            GyroscopeNoise = 0.002,
            InitialOrientation = new Vector3(0.2, 0.1, 0.0) // Starting tilted
        };

        var motorConfig = new MotorSimConfig
        {
            MaxRpm = 10000,
            ResponseTimeConstant = 0.05,
            MaxCurrentAmps = 15.0
        };

        var batteryConfig = new BatterySimConfig
        {
            FullVoltage = 12.6,
            EmptyVoltage = 9.0,
            InternalResistance = 0.05,
            CapacityAh = 5.0,
            InitialCharge = 1.0
        };

        var registry = new DeviceRegistry();
        var composition = new DeviceComposition(ExecutionMode.Simulation);

        composition.AddSimulationOnly(new DelegateDeviceFactory(
            "imu-01", () => new SimImuDevice("imu-01", imuConfig)));
        composition.AddSimulationOnly(new DelegateDeviceFactory(
            "motor-left", () => new SimMotorDevice("motor-left", motorConfig)));
        composition.AddSimulationOnly(new DelegateDeviceFactory(
            "motor-right", () => new SimMotorDevice("motor-right", motorConfig)));
        composition.AddSimulationOnly(new DelegateDeviceFactory(
            "battery-01",
            created => new SimBatteryDevice(
                "battery-01",
                batteryConfig,
                created.GetAllImplementing<ICurrentConsumer>())));

        IReadOnlyList<IDevice> devices;
        try
        {
            devices = composition.Build(registry);
        }
        catch (Exception ex)
        {
            System.Console.WriteLine($"Simulation setup failed: {ex.Message}");
            return;
        }

        var imu = UavDemo.Require<SimImuDevice>(registry, "imu-01");
        var motorLeft = UavDemo.Require<SimMotorDevice>(registry, "motor-left");
        var motorRight = UavDemo.Require<SimMotorDevice>(registry, "motor-right");
        var battery = UavDemo.Require<SimBatteryDevice>(registry, "battery-01");

        var engine = new SimulationEngine(registry, telemetry, new SimulationConfig { TimeStep = timeStep });
        using var host = new RuntimeHost(engine, new RuntimeHostOptions { Duration = duration });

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

        // The simulation is device-scoped (no global physics engine), so the plant that
        // connects motor torque back to vehicle attitude is expressed here as a simple
        // first-order angular-rate response on the IMU.
        double angularRate = 0.0;
        const double torqueGain = 5.0;  // rad/s^2 per unit of differential throttle
        const double damping = 0.5;     // rad/s per rad/s of angular rate
        double deltaSeconds = timeStep.TotalSeconds;

        System.Console.WriteLine("Starting simulation...");
        System.Console.WriteLine($"Time step: {timeStep.TotalMilliseconds}ms");
        System.Console.WriteLine("Target angle: 0 rad");
        System.Console.WriteLine();

        ImuData finalReading;
        try
        {
            UavDemo.Run(
                host,
                pid,
                motorLeft,
                motorRight,
                baseThrottle: 0.5,
                measureRoll: () => imu.LatestReading.Orientation.X,
                afterControl: correction =>
                {
                    angularRate += (torqueGain * correction - damping * angularRate) * deltaSeconds;
                    imu.SetAngularVelocity(new Vector3(angularRate, 0.0, 0.0));
                },
                describeStatus: () =>
                {
                    var b = battery.LatestReading;
                    telemetry.TryGetLatestScalar("imu-01", "orientation.x", out double busRoll, out _);
                    telemetry.TryGetLatestScalar("battery-01", "voltage", out double busVoltage, out _);
                    return $"Tel(roll)={busRoll,7:F4} | " +
                        $"RPM L={motorLeft.CurrentRpm,7:F0} R={motorRight.CurrentRpm,7:F0} | " +
                        $"V={busVoltage,5:F2} SoC={b.ChargeFraction,4:P1}";
                });

            finalReading = imu.LatestReading;
        }
        finally
        {
            UavDemo.DisposeAll(devices);
        }

        System.Console.WriteLine();
        System.Console.WriteLine("=== Simulation Complete ===");
        System.Console.WriteLine($"Final orientation: {finalReading.Orientation}");
        System.Console.WriteLine($"Steps executed: {host.StepCount}");
    }
}
