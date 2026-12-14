using System;

namespace HelixForge.Runtime;

/// <summary>
/// Publishes the standard telemetry snapshot for every registered device. Shared by
/// the simulation and hardware backends so both modes emit identical metrics.
/// </summary>
public static class DeviceTelemetryPublisher
{
    /// <summary>
    /// Publishes telemetry for all devices currently in the registry.
    /// </summary>
    /// <param name="registry">Device registry to read from.</param>
    /// <param name="telemetry">Telemetry publisher, or <c>null</c> to skip publishing.</param>
    /// <param name="timestamp">Timestamp applied to every metric.</param>
    public static void Publish(DeviceRegistry registry, ITelemetryPublisher? telemetry, TimeSpan timestamp)
    {
        if (registry == null)
            throw new ArgumentNullException(nameof(registry));
        if (telemetry == null)
            return;

        IImuDevice[] imus = registry.GetAllByType<IImuDevice>();
        for (int i = 0; i < imus.Length; i++)
        {
            IImuDevice imu = imus[i];
            ImuData data = imu.LatestReading;
            telemetry.Publish(imu.DeviceId, "orientation.x", data.Orientation.X, timestamp);
            telemetry.Publish(imu.DeviceId, "orientation.y", data.Orientation.Y, timestamp);
            telemetry.Publish(imu.DeviceId, "orientation.z", data.Orientation.Z, timestamp);
            Vector3 angularVelocity = data.AngularVelocity;
            Vector3 acceleration = data.Acceleration;
            telemetry.Publish(imu.DeviceId, "angular_velocity", in angularVelocity, timestamp);
            telemetry.Publish(imu.DeviceId, "acceleration", in acceleration, timestamp);
        }

        IMotorDevice[] motors = registry.GetAllByType<IMotorDevice>();
        for (int i = 0; i < motors.Length; i++)
            telemetry.Publish(motors[i].DeviceId, "throttle", motors[i].Throttle, timestamp);

        IServoDevice[] servos = registry.GetAllByType<IServoDevice>();
        for (int i = 0; i < servos.Length; i++)
            telemetry.Publish(servos[i].DeviceId, "angle", servos[i].Angle, timestamp);

        IGpsDevice[] gpsDevices = registry.GetAllByType<IGpsDevice>();
        for (int i = 0; i < gpsDevices.Length; i++)
        {
            IGpsDevice gps = gpsDevices[i];
            GpsData data = gps.LatestReading;
            telemetry.Publish(gps.DeviceId, "latitude", data.Latitude, timestamp);
            telemetry.Publish(gps.DeviceId, "longitude", data.Longitude, timestamp);
            telemetry.Publish(gps.DeviceId, "altitude", data.Altitude, timestamp);
            telemetry.Publish(gps.DeviceId, "fix_status", (double)data.FixStatus, timestamp);
            telemetry.Publish(gps.DeviceId, "satellite_count", data.SatelliteCount, timestamp);
        }

        IMagnetometerDevice[] magnetometers = registry.GetAllByType<IMagnetometerDevice>();
        for (int i = 0; i < magnetometers.Length; i++)
        {
            IMagnetometerDevice magnetometer = magnetometers[i];
            Vector3 field = magnetometer.LatestReading.MagneticField;
            telemetry.Publish(magnetometer.DeviceId, "magnetic_field", in field, timestamp);
        }

        IBarometerDevice[] barometers = registry.GetAllByType<IBarometerDevice>();
        for (int i = 0; i < barometers.Length; i++)
        {
            IBarometerDevice barometer = barometers[i];
            BarometerData data = barometer.LatestReading;
            telemetry.Publish(barometer.DeviceId, "pressure", data.Pressure, timestamp);
            telemetry.Publish(barometer.DeviceId, "altitude", data.Altitude, timestamp);
        }

        IBatteryDevice[] batteries = registry.GetAllByType<IBatteryDevice>();
        for (int i = 0; i < batteries.Length; i++)
        {
            IBatteryDevice battery = batteries[i];
            BatteryData data = battery.LatestReading;
            telemetry.Publish(battery.DeviceId, "voltage", data.Voltage, timestamp);
            telemetry.Publish(battery.DeviceId, "current", data.Current, timestamp);
            telemetry.Publish(battery.DeviceId, "soc", data.ChargeFraction, timestamp);
        }

        IDifferentialDriveDevice[] drives = registry.GetAllByType<IDifferentialDriveDevice>();
        for (int i = 0; i < drives.Length; i++)
        {
            IDifferentialDriveDevice drive = drives[i];
            DifferentialDriveData data = drive.LatestReading;
            telemetry.Publish(drive.DeviceId, "pose.x", data.Pose.X, timestamp);
            telemetry.Publish(drive.DeviceId, "pose.y", data.Pose.Y, timestamp);
            telemetry.Publish(drive.DeviceId, "pose.yaw", data.Pose.Yaw, timestamp);
            telemetry.Publish(drive.DeviceId, "linear_speed", data.LinearSpeed, timestamp);
            telemetry.Publish(drive.DeviceId, "angular_speed", data.AngularSpeed, timestamp);
        }
    }
}
