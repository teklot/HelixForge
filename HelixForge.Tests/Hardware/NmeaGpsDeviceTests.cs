using System;
using System.Globalization;
using HelixForge.Hardware.Drivers;
using HelixForge.Hardware.Transports;

namespace HelixForge.Tests.Hardware;

public class NmeaGpsDeviceTests
{
    private const string GgaSentence = "$GPGGA,123519,4807.038,N,01131.000,E,1,08,0.9,545.4,M,46.9,M,,*47\r\n";
    private const string RmcSentence = "$GPRMC,123519,A,4807.038,N,01131.000,E,022.4,084.4,230394,003.1,W*6A\r\n";

    [Fact]
    public void Initialize_OpensTransport()
    {
        var transport = new FakeSerialTransport();
        using var device = new NmeaGpsDevice("gps-01", transport);

        device.Initialize();

        Assert.True(transport.IsOpen);
        Assert.True(device.IsInitialized);
    }

    [Fact]
    public void Read_ParsesGgaPositionAndAltitude()
    {
        var (device, transport) = CreateDevice();
        transport.Feed(GgaSentence);

        GpsData reading = device.Read();

        Assert.Equal(48.1173, reading.Latitude, 4);
        Assert.Equal(11.5166667, reading.Longitude, 4);
        Assert.Equal(545.4, reading.Altitude, 3);
    }

    [Theory]
    [InlineData(0, GpsFixStatus.NoFix)]
    [InlineData(1, GpsFixStatus.Fix3D)]
    [InlineData(2, GpsFixStatus.Fix3D)]
    [InlineData(4, GpsFixStatus.Fix3D)]
    [InlineData(5, GpsFixStatus.Fix3D)]
    public void Read_MapsGgaFixQualityToFixStatus(int quality, GpsFixStatus expected)
    {
        var (device, transport) = CreateDevice();
        transport.Feed(GgaLine(quality));

        GpsData reading = device.Read();

        Assert.Equal(expected, reading.FixStatus);
    }

    [Fact]
    public void Read_ParsesSatelliteCountFromGga()
    {
        var (device, transport) = CreateDevice();
        transport.Feed(GgaSentence);

        GpsData reading = device.Read();

        Assert.Equal(8, reading.SatelliteCount);
    }

    [Fact]
    public void Read_RmcPreservesSatelliteCount()
    {
        var (device, transport) = CreateDevice();
        transport.Feed(GgaSentence);
        transport.Feed(RmcSentence);

        GpsData reading = device.Read();

        Assert.Equal(8, reading.SatelliteCount);
    }

    [Fact]
    public void Read_RejectsSentenceWithBadChecksum()
    {
        var (device, transport) = CreateDevice();
        transport.Feed("$GPGGA,123519,4807.038,N,01131.000,E,1,08,0.9,545.4,M,46.9,M,,*00\r\n");

        GpsData reading = device.Read();

        Assert.Equal(GpsData.Empty, reading);
    }

    [Fact]
    public void Read_RejectsSentenceWithoutChecksumByDefault()
    {
        var (device, transport) = CreateDevice();
        transport.Feed("$GPGGA,123519,4807.038,N,01131.000,E,1,08,0.9,545.4,M,46.9,M,,\r\n");

        GpsData reading = device.Read();

        Assert.Equal(GpsData.Empty, reading);
    }

    [Fact]
    public void Read_AcceptsSentenceWithoutChecksumWhenNotRequired()
    {
        var transport = new FakeSerialTransport();
        using var device = new NmeaGpsDevice("gps-01", transport, requireChecksum: false);
        device.Initialize();
        transport.Feed("$GPGGA,123519,4807.038,N,01131.000,E,1,08,0.9,545.4,M,46.9,M,,\r\n");

        GpsData reading = device.Read();

        Assert.Equal(48.1173, reading.Latitude, 4);
        Assert.Equal(8, reading.SatelliteCount);
    }

    [Fact]
    public void Read_ParsesRmcSpeedAndCourseAsNorthEastVelocity()
    {
        var (device, transport) = CreateDevice();
        transport.Feed(GgaSentence);
        transport.Feed(RmcSentence);

        GpsData reading = device.Read();

        double speedMps = 22.4 * 0.514444;
        double courseRadians = 84.4 * Math.PI / 180.0;
        Assert.Equal(speedMps * Math.Cos(courseRadians), reading.Velocity.X, 4);
        Assert.Equal(speedMps * Math.Sin(courseRadians), reading.Velocity.Y, 4);
        Assert.Equal(0.0, reading.Velocity.Z, 3);
    }

    [Theory]
    [InlineData(0.0, 11.5235, 0.0)]
    [InlineData(90.0, 0.0, 11.5235)]
    [InlineData(180.0, -11.5235, 0.0)]
    [InlineData(270.0, 0.0, -11.5235)]
    public void Read_ConvertsRmcCourseToNorthEastVelocity(double course, double expectedNorth, double expectedEast)
    {
        var (device, transport) = CreateDevice();
        transport.Feed(RmcLine(course));

        GpsData reading = device.Read();

        Assert.Equal(expectedNorth, reading.Velocity.X, 3);
        Assert.Equal(expectedEast, reading.Velocity.Y, 3);
    }

    [Fact]
    public void Read_GgaAfterRmc_PreservesVelocity()
    {
        var (device, transport) = CreateDevice();
        transport.Feed(RmcLine(90.0));
        GpsData afterRmc = device.Read();

        transport.Feed(GgaLine(1));
        GpsData afterGga = device.Read();

        Assert.Equal(afterRmc.Velocity, afterGga.Velocity);
        Assert.Equal(GpsFixStatus.Fix3D, afterGga.FixStatus);
    }

    [Fact]
    public void Read_RmcWithoutCourse_LeavesReadingUnchanged()
    {
        var (device, transport) = CreateDevice();
        transport.Feed(GgaLine(1));
        GpsData before = device.Read();

        transport.Feed(BuildSentence("GPRMC,123519,A,4807.038,N,01131.000,E,022.4,,230394,003.1,W"));
        GpsData after = device.Read();

        Assert.Equal(before.Velocity, after.Velocity);
        Assert.Equal(before.FixStatus, after.FixStatus);
    }

    [Fact]
    public void Read_HandlesSentenceSplitAcrossReads()
    {
        var (device, transport) = CreateDevice();
        transport.Feed("$GNGGA,123519,4807.038,N,0");

        GpsData partial = device.Read();
        Assert.Equal(0.0, partial.Latitude);

        transport.Feed("1131.000,E,1,08,0.9,545.4,M,46.9,M,,*59\r\n");
        GpsData complete = device.Read();

        Assert.Equal(48.1173, complete.Latitude, 4);
        Assert.Equal(11.5166667, complete.Longitude, 4);
    }

    [Fact]
    public void Read_IgnoresUnknownAndMalformedSentences()
    {
        var (device, transport) = CreateDevice();
        transport.Feed("$GPGSV,3,1,11,03,03,111,00*4A\r\n");
        transport.Feed("$GPGGA,bad,data\n");

        GpsData reading = device.Read();

        Assert.Equal(GpsData.Empty, reading);
    }

    [Fact]
    public void Read_SouthAndWestDirectionsAreNegative()
    {
        var (device, transport) = CreateDevice();
        transport.Feed("$GPGGA,123519,4807.038,S,01131.000,W,1,08,0.9,545.4,M,46.9,M,,*48\r\n");

        GpsData reading = device.Read();

        Assert.Equal(-48.1173, reading.Latitude, 4);
        Assert.Equal(-11.5166667, reading.Longitude, 4);
    }

    [Fact]
    public void Read_BeforeInitialize_Throws()
    {
        var transport = new FakeSerialTransport();
        using var device = new NmeaGpsDevice("gps-01", transport);

        Assert.Throws<InvalidOperationException>(() => device.Read());
    }

    [Fact]
    public void Initialize_Twice_Throws()
    {
        var (device, _) = CreateDevice();

        Assert.Throws<InvalidOperationException>(() => device.Initialize());
    }

    [Fact]
    public void Reset_ClearsReadingAndDisposesTransport()
    {
        var (device, transport) = CreateDevice();
        transport.Feed(GgaSentence);
        device.Read();

        device.Reset();

        Assert.Equal(GpsData.Empty, device.LatestReading);
        Assert.False(device.IsInitialized);
        Assert.True(transport.Disposed);
    }

    [Fact]
    public void Read_UsesTimestampRelativeToInitialize()
    {
        var transport = new FakeSerialTransport();
        var clock = new ManualClock();
        using var device = new NmeaGpsDevice("gps-01", transport, clock);
        device.Initialize();
        transport.Feed(GgaSentence);

        clock.Advance(TimeSpan.FromMilliseconds(500));
        GpsData reading = device.Read();

        Assert.Equal(TimeSpan.FromMilliseconds(500), reading.Timestamp);
    }

    [Fact]
    public void Initialize_MarksHealthyAndSelfTestPasses()
    {
        var (device, _) = CreateDevice();

        Assert.Equal(DeviceHealthState.Healthy, device.Health.State);
        Assert.True(device.SelfTest());

        device.Dispose();

        Assert.False(device.SelfTest());
        Assert.Equal(DeviceHealthState.Unknown, device.Health.State);
    }

    [Fact]
    public void Initialize_TransportFailure_MarksFaulted()
    {
        var transport = new FlakySerialTransport(failures: 0, throwOnOpen: true);
        using var device = new NmeaGpsDevice("gps-01", transport);

        Assert.Throws<InvalidOperationException>(() => device.Initialize());

        Assert.Equal(DeviceHealthState.Faulted, device.Health.State);
        Assert.Equal("open failed", device.Health.LastError);
    }

    [Fact]
    public void Read_TransientFailure_RetriesAndRecovers()
    {
        var transport = new FlakySerialTransport(failures: 1);
        transport.Feed(GgaSentence);
        var clock = new ManualClock();
        using var device = new NmeaGpsDevice(
            "gps-01",
            transport,
            clock,
            new RetryPolicy(2, TimeSpan.Zero),
            new ManualDelayStrategy());
        device.Initialize();

        GpsData reading = device.Read();

        Assert.Equal(48.1173, reading.Latitude, 4);
        Assert.Equal(1, device.Health.RetryCount);
        Assert.Equal(DeviceHealthState.Healthy, device.Health.State);
    }

    [Fact]
    public void Read_PersistentFailure_RetriesExhaustedAndMarksFaulted()
    {
        var transport = new FlakySerialTransport(failures: 5);
        transport.Feed(GgaSentence);
        using var device = new NmeaGpsDevice(
            "gps-01",
            transport,
            clock: null,
            retryPolicy: new RetryPolicy(2, TimeSpan.Zero),
            delay: new ManualDelayStrategy());
        device.Initialize();

        Assert.Throws<IOException>(() => device.Read());

        Assert.Equal(DeviceHealthState.Faulted, device.Health.State);
        Assert.Equal("read failed", device.Health.LastError);
        Assert.Equal(1, device.Health.RetryCount);
    }

    private static string GgaLine(int fixQuality) =>
        BuildSentence(FormattableString.Invariant(
            $"GPGGA,123519,4807.038,N,01131.000,E,{fixQuality},08,0.9,545.4,M,46.9,M,,"));

    private static string RmcLine(double courseDegrees) =>
        BuildSentence(FormattableString.Invariant(
            $"GPRMC,123519,A,4807.038,N,01131.000,E,022.4,{courseDegrees:000.0},230394,003.1,W"));

    private static string BuildSentence(string body)
    {
        int checksum = 0;
        foreach (char value in body)
            checksum ^= value;

        return "$" + body + "*" + checksum.ToString("X2") + "\r\n";
    }

    private static (NmeaGpsDevice Device, FakeSerialTransport Transport) CreateDevice()
    {
        var transport = new FakeSerialTransport();
        var device = new NmeaGpsDevice("gps-01", transport);
        device.Initialize();
        return (device, transport);
    }

    private sealed class FlakySerialTransport : ISerialTransport
    {
        private readonly FakeSerialTransport _inner = new FakeSerialTransport();
        private readonly bool _throwOnOpen;
        private int _failuresLeft;

        public FlakySerialTransport(int failures, bool throwOnOpen = false)
        {
            _failuresLeft = failures;
            _throwOnOpen = throwOnOpen;
        }

        public bool IsOpen => _inner.IsOpen;

        public int BytesToRead => _inner.BytesToRead;

        public void Feed(string text) => _inner.Feed(text);

        public void Open()
        {
            if (_throwOnOpen)
                throw new InvalidOperationException("open failed");

            _inner.Open();
        }

        public void Close() => _inner.Close();

        public byte[] ReadAvailable()
        {
            if (_failuresLeft > 0)
            {
                _failuresLeft--;
                throw new IOException("read failed");
            }

            return _inner.ReadAvailable();
        }

        public void Write(byte[] bytes) => _inner.Write(bytes);

        public void Dispose() => _inner.Dispose();
    }
}
