using System;
using HelixForge;
using HelixForge.Runtime;

namespace HelixForge.Tests.Runtime;

public class DeviceCompositionTests
{
    [Fact]
    public void Build_SelectsSimulationFactory()
    {
        var composition = new DeviceComposition(ExecutionMode.Simulation);
        composition.Add(
            new DelegateDeviceFactory("device-01", () => new FakeDevice("device-01")),
            new DelegateDeviceFactory("device-01", () => throw new InvalidOperationException("hardware factory used")));
        var registry = new DeviceRegistry();

        var built = composition.Build(registry);

        Assert.Single(built);
        Assert.NotNull(registry.GetById("device-01"));
    }

    [Fact]
    public void Build_SelectsHardwareFactory()
    {
        var composition = new DeviceComposition(ExecutionMode.Real);
        composition.Add(
            new DelegateDeviceFactory("device-01", () => throw new InvalidOperationException("simulation factory used")),
            new DelegateDeviceFactory("device-01", () => new FakeDevice("device-01")));
        var registry = new DeviceRegistry();

        var built = composition.Build(registry);

        Assert.Single(built);
        Assert.NotNull(registry.GetById("device-01"));
    }

    [Fact]
    public void Build_SkipsDevicesWithoutFactoryForSelectedMode()
    {
        var composition = new DeviceComposition(ExecutionMode.Real);
        composition.AddSimulationOnly(new DelegateDeviceFactory("sim-only", () => new FakeDevice("sim-only")));
        composition.AddHardwareOnly(new DelegateDeviceFactory("hardware-only", () => new FakeDevice("hardware-only")));
        var registry = new DeviceRegistry();

        var built = composition.Build(registry);

        Assert.Single(built);
        Assert.Null(registry.GetById("sim-only"));
        Assert.NotNull(registry.GetById("hardware-only"));
    }

    [Fact]
    public void Build_AddShared_IsAvailableInBothModes()
    {
        var composition = new DeviceComposition(ExecutionMode.Simulation);
        composition.AddShared(new DelegateDeviceFactory("shared", () => new FakeDevice("shared")));
        var registry = new DeviceRegistry();

        var built = composition.Build(registry);

        Assert.Single(built);
    }

    [Fact]
    public void Build_InitializesInRegistrationOrder()
    {
        var order = new List<string>();
        var composition = new DeviceComposition(ExecutionMode.Simulation);
        composition.AddSimulationOnly(new DelegateDeviceFactory(
            "first", () => new FakeDevice("first", () => order.Add("first"))));
        composition.AddSimulationOnly(new DelegateDeviceFactory(
            "second", () => new FakeDevice("second", () => order.Add("second"))));
        composition.AddSimulationOnly(new DelegateDeviceFactory(
            "third", () => new FakeDevice("third", () => order.Add("third"))));

        composition.Build(new DeviceRegistry());

        Assert.Equal(new[] { "first", "second", "third" }, order);
    }

    [Fact]
    public void Build_InitializeFalse_SkipsInitialization()
    {
        var composition = new DeviceComposition(ExecutionMode.Simulation);
        var device = new FakeDevice("device-01");
        composition.AddSimulationOnly(new DelegateDeviceFactory("device-01", () => device));

        composition.Build(new DeviceRegistry(), initialize: false);

        Assert.Equal(0, device.InitializeCount);
    }

    [Fact]
    public void Build_FactoriesCanResolveEarlierDevicesFromRegistry()
    {
        var composition = new DeviceComposition(ExecutionMode.Simulation);
        composition.AddSimulationOnly(new DelegateDeviceFactory("motor", () => new FakeDevice("motor")));
        composition.AddSimulationOnly(new DelegateDeviceFactory(
            "battery",
            registry =>
            {
                Assert.NotNull(registry.GetById("motor"));
                return new FakeDevice("battery");
            }));

        composition.Build(new DeviceRegistry());

        Assert.Equal(2, composition.Count);
    }

    [Fact]
    public void Build_DuplicateIds_Throws()
    {
        var composition = new DeviceComposition(ExecutionMode.Simulation);
        composition.AddSimulationOnly(new DelegateDeviceFactory("device-01", () => new FakeDevice("device-01")));
        composition.AddSimulationOnly(new DelegateDeviceFactory("device-01", () => new FakeDevice("device-01")));

        Assert.Throws<InvalidOperationException>(() => composition.Build(new DeviceRegistry()));
    }

    [Fact]
    public void Build_FactoryIdMismatch_ThrowsAndDisposesCreatedDevices()
    {
        var created = new FakeDevice("actual");
        var composition = new DeviceComposition(ExecutionMode.Simulation);
        composition.AddSimulationOnly(new DelegateDeviceFactory("declared", () => created));

        Assert.Throws<InvalidOperationException>(() => composition.Build(new DeviceRegistry()));
        Assert.Equal(1, created.DisposeCount);
    }

    [Fact]
    public void Build_InitializationFailure_DisposesCreatedDevicesAndClearsRegistry()
    {
        var first = new FakeDevice("first");
        var failing = new FakeDevice("second", throwOnInitialize: true);
        var composition = new DeviceComposition(ExecutionMode.Simulation);
        composition.AddSimulationOnly(new DelegateDeviceFactory("first", () => first));
        composition.AddSimulationOnly(new DelegateDeviceFactory("second", () => failing));
        var registry = new DeviceRegistry();

        Assert.Throws<InvalidOperationException>(() => composition.Build(registry));

        Assert.Equal(1, first.DisposeCount);
        Assert.Equal(0, registry.Count);
    }

    [Fact]
    public void Build_NullRegistry_Throws()
    {
        var composition = new DeviceComposition(ExecutionMode.Simulation);

        Assert.Throws<ArgumentNullException>(() => composition.Build(null!));
    }

    [Fact]
    public void Constructor_UnknownMode_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceComposition((ExecutionMode)42));
    }

    [Fact]
    public void Add_NullFactory_Throws()
    {
        var composition = new DeviceComposition(ExecutionMode.Simulation);

        Assert.Throws<ArgumentNullException>(() => composition.Add(null!, new DelegateDeviceFactory("a", () => new FakeDevice("a"))));
        Assert.Throws<ArgumentNullException>(() => composition.AddSimulationOnly(null!));
        Assert.Throws<ArgumentNullException>(() => composition.AddHardwareOnly(null!));
        Assert.Throws<ArgumentNullException>(() => composition.AddShared(null!));
    }

    [Fact]
    public void DelegateDeviceFactory_NullResult_Throws()
    {
        var factory = new DelegateDeviceFactory("device-01", () => (IDevice)null!);

        Assert.Throws<InvalidOperationException>(() => factory.Create(new DeviceRegistry()));
    }

    [Fact]
    public void DelegateDeviceFactory_RegistryOverload_ReceivesRegistry()
    {
        var registry = new DeviceRegistry();
        DeviceRegistry? received = null;
        var factory = new DelegateDeviceFactory("device-01", r =>
        {
            received = r;
            return new FakeDevice("device-01");
        });

        factory.Create(registry);

        Assert.Same(registry, received);
        Assert.Equal("device-01", factory.DeviceId);
    }
}
