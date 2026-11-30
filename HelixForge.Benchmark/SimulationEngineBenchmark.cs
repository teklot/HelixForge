using BenchmarkDotNet.Attributes;
using HelixForge;
using HelixForge.Simulation;
using HelixForge.Telemetry;

namespace HelixForge.Benchmark;

[MemoryDiagnoser]
public class SimulationEngineBenchmark
{
    private SimulationEngine _engine = null!;
    private SimulationEngine _engineWithTelemetry = null!;
    private SimulationEngine _engineMultiRate = null!;
    private DeviceRegistry _registry = null!;

    [GlobalSetup]
    public void Setup()
    {
        _registry = new DeviceRegistry();
        var imu = new SimImuDevice("imu-01", new ImuSimConfig());
        var motor = new SimMotorDevice("motor-01", new MotorSimConfig());
        _registry.Register(imu);
        _registry.Register(motor);
        imu.Initialize();
        motor.Initialize();

        var config = new SimulationConfig
        {
            TimeStep = TimeSpan.FromMilliseconds(0.01) // 100kHz for benchmark
        };

        _engine = new SimulationEngine(_registry, null, config);

        var telemetry = new TelemetryBus();
        telemetry.AddSink(new DelegateSink(_ => { }));
        _engineWithTelemetry = new SimulationEngine(_registry, telemetry, config);

        var multiRateConfig = new SimulationConfig
        {
            TimeStep = TimeSpan.FromMilliseconds(0.01)
        };
        multiRateConfig.SetDeviceUpdateInterval("motor-01", TimeSpan.FromMilliseconds(0.05));
        _engineMultiRate = new SimulationEngine(_registry, null, multiRateConfig);
    }

    [Benchmark]
    public void Step()
    {
        _engine.Step();
    }

    [Benchmark]
    public void Run1000Steps()
    {
        for (int i = 0; i < 1000; i++)
        {
            _engine.Step();
        }
    }

    [Benchmark]
    public void StepWithTelemetry()
    {
        _engineWithTelemetry.Step();
    }

    [Benchmark]
    public void StepMultiRate()
    {
        _engineMultiRate.Step();
    }

    [Benchmark]
    public void Run1000StepsMultiRate()
    {
        for (int i = 0; i < 1000; i++)
        {
            _engineMultiRate.Step();
        }
    }
}
