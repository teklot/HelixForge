using System;

namespace HelixForge;

/// <summary>
/// Snapshot of GPS receiver data at a specific point in time.
/// </summary>
public readonly struct GpsData : IEquatable<GpsData>
{
    /// <summary>Latitude in decimal degrees (positive = North).</summary>
    public double Latitude { get; }

    /// <summary>Longitude in decimal degrees (positive = East).</summary>
    public double Longitude { get; }

    /// <summary>Altitude above mean sea level in meters.</summary>
    public double Altitude { get; }

    /// <summary>3D velocity vector in meters per second, with components (north, east, up).</summary>
    public Vector3 Velocity { get; }

    /// <summary>Time of this reading.</summary>
    public TimeSpan Timestamp { get; }

    /// <summary>Quality of the position fix at this reading.</summary>
    public GpsFixStatus FixStatus { get; }

    /// <summary>
    /// Number of satellites used in the fix. Zero when there is no fix or the
    /// receiver does not report a count.
    /// </summary>
    public int SatelliteCount { get; }

    /// <summary>Creates a new GPS data snapshot.</summary>
    /// <param name="latitude">Latitude in decimal degrees.</param>
    /// <param name="longitude">Longitude in decimal degrees.</param>
    /// <param name="altitude">Altitude in meters.</param>
    /// <param name="velocity">Velocity vector in meters per second.</param>
    /// <param name="timestamp">Time of this reading.</param>
    /// <param name="fixStatus">Quality of the position fix. Defaults to a full 3D fix.</param>
    /// <param name="satelliteCount">Number of satellites used in the fix. Defaults to zero.</param>
    public GpsData(
        double latitude,
        double longitude,
        double altitude,
        Vector3 velocity,
        TimeSpan timestamp,
        GpsFixStatus fixStatus = GpsFixStatus.Fix3D,
        int satelliteCount = 0)
    {
        Latitude = latitude;
        Longitude = longitude;
        Altitude = altitude;
        Velocity = velocity;
        Timestamp = timestamp;
        FixStatus = fixStatus;
        SatelliteCount = satelliteCount;
    }

    /// <summary>An empty GPS reading with zero values and no fix.</summary>
    public static readonly GpsData Empty = new GpsData(0, 0, 0, Vector3.Zero, TimeSpan.Zero, GpsFixStatus.NoFix);

    /// <inheritdoc />
    public bool Equals(GpsData other)
    {
        return Latitude.Equals(other.Latitude)
            && Longitude.Equals(other.Longitude)
            && Altitude.Equals(other.Altitude)
            && Velocity.Equals(other.Velocity)
            && Timestamp.Equals(other.Timestamp)
            && FixStatus == other.FixStatus
            && SatelliteCount == other.SatelliteCount;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is GpsData other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + Latitude.GetHashCode();
            hash = hash * 31 + Longitude.GetHashCode();
            hash = hash * 31 + Altitude.GetHashCode();
            hash = hash * 31 + Velocity.GetHashCode();
            hash = hash * 31 + Timestamp.GetHashCode();
            hash = hash * 31 + FixStatus.GetHashCode();
            hash = hash * 31 + SatelliteCount.GetHashCode();
            return hash;
        }
    }

    /// <inheritdoc />
    public override string ToString() =>
        $"GpsData[Lat={Latitude:F6}, Lon={Longitude:F6}, Alt={Altitude:F2}m, Fix={FixStatus}, Sats={SatelliteCount}, T={Timestamp.TotalMilliseconds:F1}ms]";
}
