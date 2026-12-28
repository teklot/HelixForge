using System;
using System.Linq;
using System.Threading.Tasks;
using HelixForge;
using HelixForge.Simulation;

namespace HelixForge.Tests.Core;

/// <summary>
/// Verifies the published threading contract: compose up front, read concurrently.
/// </summary>
public class DeviceRegistryThreadingTests
{
    [Fact]
    public async Task ConcurrentReaders_AfterComposition_AllSeeConsistentSnapshots()
    {
        var registry = new DeviceRegistry();
        for (int i = 0; i < 8; i++)
        {
            registry.Register(new SimImuDevice($"imu-{i:00}", new ImuSimConfig { RandomSeed = i }));
            registry.Register(new SimMotorDevice($"motor-{i:00}", new MotorSimConfig()));
        }

        Task[] readers = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (int n = 0; n < 200; n++)
            {
                Assert.Equal(16, registry.Count);
                Assert.NotNull(registry.GetById("imu-03"));
                Assert.NotNull(registry.GetByType<IImuDevice>());
                Assert.Equal(8, registry.GetAllByType<IImuDevice>().Length);
                Assert.Equal(16, registry.GetAllImplementing<ITickable>().Length);
                Assert.Equal(16, registry.GetAllDevices().Count);
                Assert.True(registry.Contains("motor-07"));
                Assert.False(registry.Contains("missing"));
            }
        }, TestContext.Current.CancellationToken)).ToArray();

        await Task.WhenAll(readers);
    }

    [Fact]
    public void TypedLookups_ReturnCachedSnapshots_InvalidatedOnRegistrationChange()
    {
        var registry = new DeviceRegistry();
        var first = new SimImuDevice("imu-01", new ImuSimConfig());
        registry.Register(first);

        IImuDevice[] before = registry.GetAllByType<IImuDevice>();
        ITickable[] tickablesBefore = registry.GetAllImplementing<ITickable>();
        Assert.Same(before, registry.GetAllByType<IImuDevice>());
        Assert.Same(tickablesBefore, registry.GetAllImplementing<ITickable>());

        var second = new SimImuDevice("imu-02", new ImuSimConfig());
        registry.Register(second);

        IImuDevice[] after = registry.GetAllByType<IImuDevice>();
        Assert.NotSame(before, after);
        Assert.Single(before);
        Assert.Equal(new IDevice[] { first, second }, after);
        Assert.Equal(2, registry.GetAllImplementing<ITickable>().Length);
        Assert.Single(tickablesBefore);
    }

    [Fact]
    public void RegistrationOrder_IsPreservedAcrossAllReads()
    {
        var registry = new DeviceRegistry();
        registry.Register(new SimMotorDevice("motor-b", new MotorSimConfig()));
        registry.Register(new SimImuDevice("imu-a", new ImuSimConfig()));
        registry.Register(new SimMotorDevice("motor-a", new MotorSimConfig()));

        Assert.Equal(
            new[] { "motor-b", "imu-a", "motor-a" },
            registry.GetAllDevices().Select(d => d.DeviceId).ToArray());
        Assert.Equal(
            new[] { "motor-b", "motor-a" },
            registry.GetAllByType<IMotorDevice>().Select(d => d.DeviceId).ToArray());
        Assert.Equal("motor-b", registry.GetByType<IMotorDevice>()!.DeviceId);

        Assert.True(registry.Unregister("motor-b"));
        Assert.Equal(
            new[] { "motor-a" },
            registry.GetAllByType<IMotorDevice>().Select(d => d.DeviceId).ToArray());
    }

    [Fact]
    public void GetAllImplementing_MatchesCustomCapabilityInterface()
    {
        var registry = new DeviceRegistry();
        registry.Register(new CapableDevice("cap-01"));
        registry.Register(new FakeDevice("plain-01"));

        ICapability[] capabilities = registry.GetAllImplementing<ICapability>();
        Assert.Single(capabilities);
        Assert.Equal("cap-01", capabilities[0].DeviceId);
    }

    private interface ICapability
    {
        string DeviceId { get; }
    }

    private sealed class CapableDevice : IDevice, ICapability
    {
        public CapableDevice(string id) => DeviceId = id;

        public string DeviceId { get; }
        public bool IsInitialized { get; private set; }
        public void Initialize() => IsInitialized = true;
        public void Reset() { }
        public void Dispose() => IsInitialized = false;
    }
}
