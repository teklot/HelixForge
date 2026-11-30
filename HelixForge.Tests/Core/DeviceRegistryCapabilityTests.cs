using System;
using HelixForge;
using HelixForge.Simulation;

namespace HelixForge.Tests.Core;

public class DeviceRegistryCapabilityTests
{
    [Fact]
    public void GetAllImplementing_ReturnsCapabilityMatchesInRegistrationOrder()
    {
        var registry = new DeviceRegistry();
        var motor = new SimMotorDevice("motor-01", new MotorSimConfig());
        var imu = new SimImuDevice("imu-01", new ImuSimConfig());
        registry.Register(motor);
        registry.Register(new NonTickableDevice("logger-01"));
        registry.Register(imu);

        ITickable[] tickables = registry.GetAllImplementing<ITickable>();

        Assert.Equal(2, tickables.Length);
        Assert.Same(motor, tickables[0]);
        Assert.Same(imu, tickables[1]);
    }

    [Fact]
    public void GetAllImplementing_NoMatches_ReturnsEmptyArray()
    {
        var registry = new DeviceRegistry();
        registry.Register(new NonTickableDevice("logger-01"));

        Assert.Empty(registry.GetAllImplementing<ITickable>());
        Assert.Empty(registry.GetAllImplementing<IDeviceHealth>());
    }

    [Fact]
    public void GetAllImplementing_IndexesOptionalCapabilities()
    {
        var registry = new DeviceRegistry();
        var healthDevice = new HealthOnlyDevice("imu-01");
        registry.Register(healthDevice);

        IDeviceHealth[] healthDevices = registry.GetAllImplementing<IDeviceHealth>();

        Assert.Single(healthDevices);
        Assert.Same(healthDevice, healthDevices[0]);
    }

    [Fact]
    public void GetAllByType_ReturnsSnapshotArray()
    {
        var registry = new DeviceRegistry();
        registry.Register(new SimImuDevice("imu-01", new ImuSimConfig()));
        registry.Register(new SimImuDevice("imu-02", new ImuSimConfig()));

        IImuDevice[] first = registry.GetAllByType<IImuDevice>();
        IImuDevice[] second = registry.GetAllByType<IImuDevice>();

        Assert.Equal(2, first.Length);
        Assert.Same(first, second);
    }

    [Fact]
    public void GetAllByType_SnapshotInvalidatedByRegistration()
    {
        var registry = new DeviceRegistry();
        registry.Register(new SimImuDevice("imu-01", new ImuSimConfig()));
        IImuDevice[] before = registry.GetAllByType<IImuDevice>();

        registry.Register(new SimImuDevice("imu-02", new ImuSimConfig()));
        IImuDevice[] after = registry.GetAllByType<IImuDevice>();

        Assert.Single(before);
        Assert.Equal(2, after.Length);
    }

    [Fact]
    public void GetAllDevices_ReturnsRegistrationOrder()
    {
        var registry = new DeviceRegistry();
        var first = new NonTickableDevice("first");
        var second = new NonTickableDevice("second");
        var third = new NonTickableDevice("third");
        registry.Register(first);
        registry.Register(second);
        registry.Register(third);

        var devices = registry.GetAllDevices();

        Assert.Equal(new[] { "first", "second", "third" }, devices.Select(d => d.DeviceId));
    }

    [Fact]
    public void Unregister_RemovesDeviceFromOrderedSnapshot()
    {
        var registry = new DeviceRegistry();
        registry.Register(new NonTickableDevice("first"));
        registry.Register(new NonTickableDevice("second"));

        registry.Unregister("first");

        var devices = registry.GetAllDevices();
        Assert.Single(devices);
        Assert.Equal("second", devices[0].DeviceId);
    }

    private sealed class NonTickableDevice : IDevice
    {
        public NonTickableDevice(string deviceId)
        {
            DeviceId = deviceId;
        }

        public string DeviceId { get; }

        public bool IsInitialized => true;

        public void Initialize()
        {
        }

        public void Reset()
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class HealthOnlyDevice : IDevice, IDeviceHealth
    {
        public HealthOnlyDevice(string deviceId)
        {
            DeviceId = deviceId;
        }

        public string DeviceId { get; }

        public bool IsInitialized => true;

        public DeviceHealthSnapshot Health => DeviceHealthSnapshot.Unknown(DeviceId);

        public void Initialize()
        {
        }

        public void Reset()
        {
        }

        public bool SelfTest() => true;

        public void Dispose()
        {
        }
    }
}
