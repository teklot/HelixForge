# HelixForge — Hardware Abstraction and Simulation for .NET

[![CI](https://github.com/teklot/HelixForge/actions/workflows/ci.yml/badge.svg)](https://github.com/teklot/HelixForge/actions)
[![NuGet Version](https://img.shields.io/nuget/v/HelixForge)](https://www.nuget.org/packages/HelixForge)
[![.NET](https://img.shields.io/badge/.NET-net10.0%20%7C%20netstandard2.0-blue)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/License-Apache%202.0-blue)](LICENSE)

Every hardware-focused team eventually builds the same thing: a sensor class, a motor class, a way to read IMU data, a way to command ESCs, some telemetry pipeline. Usually scattered across projects, each with different interfaces, none composable, all tied to specific hardware. Testing requires physical devices.

HelixForge is a shared abstraction layer for hardware on .NET — **the vocabulary that makes real and simulated hardware interchangeable.** Not a driver framework, not a telemetry database, not a control library. A common device interface that sits between your application and your hardware, giving every IMU reading, every motor command, every GPS fix the same shape regardless of source.

**Guiding principle:** Simulation must never depend on telemetry. Telemetry must never affect behavior.

## Table of Contents

- [The Problem](#the-problem)
- [How It Works](#how-it-works)
  - [Devices? No Magic Strings](#devices-no-magic-strings)
  - [Simulation Without Coupling](#simulation-without-coupling)
  - [Telemetry as a Side-Channel](#telemetry-as-a-side-channel)
  - [Deterministic Execution](#deterministic-execution)
- [Use Cases](#use-cases)
  - [Control Algorithm Development](#control-algorithm-development)
  - [Hardware-in-the-Loop Testing](#hardware-in-the-loop-testing)
  - [Regression Testing](#regression-testing)
  - [Telemetry Archival](#telemetry-archival)
- [Technical Differentiators](#technical-differentiators)
- [Packages](#packages)
- [Installation](#installation)
- [Quick Start](#quick-start)
- [Domain Model](#domain-model)
  - [`IDevice`](#idevice)
  - [`ISensor`](#isensor)
  - [`ITickable`](#itickable)
  - [`IImuDevice`](#iimuDevice)
  - [`IMotorDevice`](#imotordevice)
  - [`IGpsDevice`](#igpsdevice)
  - [`IMagnetometerDevice`](#imagnetometerdevice)
  - [`IBarometerDevice`](#ibarometerdevice)
  - [`IServoDevice`](#iservodevice)
  - [`IBatteryDevice`](#ibatterydevice)
  - [`IDifferentialDriveDevice`](#idifferentialdrivedevice)
  - [`PidController`](#pidcontroller)
  - [`Attitude Estimation`](#attitude-estimation)
  - [`ScalarKalmanFilter`](#scalarkalmanfilter)
  - [`TrapezoidalProfile`](#trapezoidalprofile)
  - [`Vector3`](#vector3)
  - [`DeviceRegistry`](#deviceregistry)
  - [`SimulationEngine`](#simulationengine)
  - [`RuntimeHost`](#runtimehost)
  - [`DeviceComposition`](#devicecomposition)
  - [`IClock`](#iclock)
  - [`Device Health and Retry`](#device-health-and-retry)
  - [`TelemetryBus`](#telemetrybus)
  - [`CsvSink`](#csvsink)
  - [`BufferedSink`](#bufferedsink)
- [Instruments (SCPI Wire Seam)](#instruments-scpi-wire-seam)
  - [`SimScpiInstrument`](#simscpiinstrument)
  - [`ScpiInstrument`](#scpiinstrument)
  - [`RigolDp832PowerSupply`](#rigoldp832powersupply)
  - [`IOscilloscopeDevice`](#ioscilloscopedevice)
  - [`IDaqDevice`](#idaqdevice)
  - [`IPlcDevice`](#iplcdevice)
  - [`IBenchPowerSupply`](#ibenchpowersupply)
  - [`IBatteryCycler`](#ibatterycycler)
- [Hardware Drivers](#hardware-drivers)
  - [`Bmi160ImuDevice`](#bmi160imudevice)
  - [`Bmi160SpiImuDevice`](#bmi160spiimudevice)
  - [`NmeaGpsDevice`](#nmeagpsdevice)
  - [`UbxGpsDevice`](#ubxgpsdevice)
  - [`Bme280BarometerDevice`](#bme280barometerdevice)
  - [`Ina219BatteryMonitor`](#ina219batterymonitor)
  - [`Pca9685Controller` / `Pca9685ServoDevice`](#pca9685controller--pca9685servodevice)
  - [`PwmMotorDevice`](#pwmmotordevice)
  - [`DShotMotorDevice` / `DShotCodec`](#dshotmotordevice--dshotcodec)
- [Testing Fakes](#testing-fakes)
- [Tutorials](#tutorials)
- [API Stability and Thread Safety](#api-stability-and-thread-safety)
- [Supported Frameworks](#supported-frameworks)

## The Problem

```csharp
// Typical codebase — every project reinvents:
class MyImu { public double[] ReadAccel(); }              // no orientation
class DroneMotor { public void SetPower(double p); }      // no throttle model
struct GpsReading { public double Lat, Lon; }             // no altitude, no velocity
interface ISensor { void Update(); }                       // no time step, no reset
```

No two implementations agree. IMUs return raw arrays in different orders. Motors have no response model. GPS readings mix altitude and velocity inconsistently. Simulation is either a separate executable or tightly coupled to the real driver. Switching from real to simulated hardware requires rewriting control logic.

**HelixForge eliminates the seam.** It provides the shared interfaces that acquisition, simulation, and telemetry all agree on, so your control code runs identically on a desk test bench or on real hardware.

## How It Works

The entire domain model lives in `HelixForge` — **core abstractions with zero simulation or telemetry dependencies.** Everything else ships in sibling packages: `HelixForge.Control` (algorithms), `HelixForge.Simulation` / `HelixForge.Hardware` (device implementations), and `HelixForge.Telemetry` (observability).

```
┌───────────────────────────────────────────────────────────────────────┐
│                         Your Application                              │
│                control code written against contracts                 │
└───────────────────────────────────┬───────────────────────────────────┘
                                    ▼
┌───────────────────────────────────────────────────────────────────────┐
│                    HelixForge (core contracts)                        │
│   IDevice · ISensor · ITickable · IActuator · ICurrentConsumer        │
│   IImuDevice · IGpsDevice · IMotorDevice · IServoDevice               │
│   IMagnetometerDevice · IBarometerDevice · IBatteryDevice             │
│   IDifferentialDriveDevice · Vector3 · DeviceRegistry                 │
│   IClock · IDeviceHealth · RuntimeHost · DeviceComposition            │
│   ITelemetryPublisher · ExecutionMode                                 │
└───────────────────────────────────┬───────────────────────────────────┘
                                    │
         ┌──────────────────────────┼──────────────────────────┐
         ▼                          ▼                          ▼
┌────────────────┐      ┌──────────────────────────┐      ┌────────────────┐
│ HelixForge.    │      │ HelixForge.Simulation    │      │ HelixForge.    │
│ Control        │      │ Sim*Device classes       │      │ Telemetry      │
│ PidController  │      │ SimulationEngine         │      │ TelemetryBus   │
│ Complementary  │      │ HelixForge.Hardware      │      │ ConsoleSink    │
│ Filter         │      │ I2C / UART / PWM drivers │      │ DelegateSink   │
│ MadgwickFilter │      └──────────────────────────┘      └────────────────┘
│ ScalarKalman   │
│ Filter         │
│ Trapezoidal    │
│ Profile        │
│ Quaternion     │
└────────────────┘
```

Every data type is **`readonly struct`** — zero-allocation on hot paths. `ImuData`, `GpsData`, and `Vector3` are all value types with structural equality, `IEquatable<T>`, and `GetHashCode`.

### Devices? No Magic Strings

Instead of casting, type-checking, or passing string identifiers through your pipeline:

```csharp
// HelixForge uses typed interfaces — compile-time checked, IntelliSense discoverable
var imu = registry.GetByType<IImuDevice>();
var motor = registry.GetByType<IMotorDevice>();
var gps = registry.GetByType<IGpsDevice>();
```

The registry is type-safe. `GetByType<T>()` returns the first registered device of that interface type. No string-based service locator pattern.

### Simulation Without Coupling

The simulation engine is a separate assembly. It implements `ISensor.Update(TimeSpan)` on each simulated device:

```csharp
var imu = new SimImuDevice("imu-01", new ImuSimConfig
{
    AccelerometerNoise = 0.005,
    GyroscopeNoise = 0.002,
    RandomSeed = 42
});
var motor = new SimMotorDevice("motor-01", new MotorSimConfig
{
    MaxRpm = 10000,
    ResponseTimeConstant = 0.05
});

registry.Register(imu);
registry.Register(motor);
imu.Initialize();
motor.Initialize();
```

Your control code never knows whether `IImuDevice` is real or simulated. The interface is the contract.

### Telemetry as a Side-Channel

Telemetry is injected as an `ITelemetryPublisher` — never a dependency:

```csharp
var telemetry = new TelemetryBus();
telemetry.AddSink(new ConsoleSink());
telemetry.AddSink(new DelegateSink(e => logger.Log(e.ToString())));

var engine = new SimulationEngine(registry, telemetry, config);
```

The simulation engine publishes device state each step. Telemetry sinks receive events but never influence simulation behavior. The PRD enforces this: **Simulation → Telemetry is one-way.**

### Deterministic Execution

Randomness lives in each device's simulation config, not in the engine:

```csharp
var imu = new SimImuDevice("imu-01", new ImuSimConfig
{
    AccelerometerNoise = 0.005,
    GyroscopeNoise = 0.002,
    RandomSeed = 42
});

var config = new SimulationConfig
{
    TimeStep = TimeSpan.FromMilliseconds(10)
};
```

Same device seed, same noise, same orientation trajectory, same motor response. The engine itself owns no RNG, so determinism is explicit at the device boundary and control algorithms stay regression-testable.

### Runtime and Safety

One runtime host drives both execution modes. A device composition resolves the simulated or real implementation for each slot, so the control loop never branches on mode:

```csharp
var composition = new DeviceComposition(ExecutionMode.Simulation);
composition.Add(
    new DelegateDeviceFactory("imu-01", () => new SimImuDevice("imu-01", imuConfig)),
    new DelegateDeviceFactory("imu-01", () => new Bmi160ImuDevice("imu-01", 1, 0x68)));

IReadOnlyList<IDevice> devices = composition.Build(registry);
```

`RuntimeHost` owns the loop: cancellation, pause/resume, optional wall-clock pacing, and a fail-fast or isolate-and-continue error policy. Devices that implement `ITickable` are scheduled at per-device intervals, so sensors can run faster than actuator updates. In hardware mode, motor commands are additionally protected by arm/disarm state, an optional command watchdog, and a throttle slew-rate limit.

See [RuntimeHost](#runtimehost), [DeviceComposition](#devicecomposition), and [Device Health and Retry](#device-health-and-retry) for the full surface.

## Use Cases

### Control Algorithm Development

```
SimImuDevice → PID Controller → SimMotorDevice → Observe
```

Develop and tune PID, LQR, or MPC controllers entirely in simulation. The same `IImuDevice` interface runs on real hardware when you're ready to deploy.

### Hardware-in-the-Loop Testing

```
Real IMU → ISensor.Update() → Control Loop → IMotorDevice.SetThrottle()
                         ↓
                    TelemetryBus → ConsoleSink / DelegateSink
```

Swap `SimImuDevice` for a real driver without changing a single line of control code.

### Regression Testing

```
Run 1: seed=42, 5 seconds, assert orientation converges
Run 2: seed=42, 5 seconds, assert identical trajectory
```

Deterministic simulation enables bit-exact regression tests for safety-critical control logic.

### Telemetry Archival

```
SimulationEngine → TelemetryBus → BufferedSink → CsvSink → CSV file
```

`CsvSink` persists telemetry as tidy long rows (`timestamp_ms,device_id,metric,value`), expanding vector metrics into `.x`/`.y`/`.z` rows. Wrap it in a `BufferedSink` to keep file I/O off the control loop: the bounded queue drops events (oldest or newest, your choice) instead of blocking behavior, and reports what it dropped.

```csharp
var csv = new CsvSink("telemetry.csv");
using var buffered = new BufferedSink(csv, capacity: 8192, TelemetryDropPolicy.DropOldest);

var bus = new TelemetryBus();
bus.AddSink(buffered);

var engine = new SimulationEngine(registry, bus, config);
engine.Run(TimeSpan.FromSeconds(10));

buffered.Flush();
Console.WriteLine($"{csv.RowsWritten} rows, {buffered.DroppedCount} dropped");
```

The delegate sink pattern remains available for consumer-owned backends; HelixForge does not ship durable stores or replay.

## Technical Differentiators

| vs. | HelixForge |
|---|---|
| **Homemade sensor classes** | Typed interfaces, simulation models, telemetry side-channel, zero-allocation value types |
| **Simulink / Modelica** | .NET-native, no MATLAB license, runs in CI/CD, composes with existing .NET tooling |
| **Robotics Middleware (ROS)** | No external process broker, no message serialization overhead, in-process simulation |
| **Hardware vendor SDKs** | Tied to specific hardware. HelixForge normalizes any source into one interface |
| **Python simulation** | No static typing, no .NET interop. HelixForge brings the same concept to .NET with `readonly struct`, `Span<T>`, compile-time safety |

## Packages

| Package | Description |
|---|---|
| **HelixForge** | Core abstractions: `IDevice`, `ISensor`, `ITickable`, `IActuator`, `IImuDevice`, `IGpsDevice`, `IMagnetometerDevice`, `IBarometerDevice`, `IMotorDevice`, `IServoDevice`, `IBatteryDevice`, `IDifferentialDriveDevice`, `Vector3`, `ImuData`, `GpsData`, `MagData`, `BarometerData`, `BatteryData`, `Pose2D`, `GpsFixStatus`, `DeviceRegistry`, `ITelemetryPublisher`, `IClock`, `IDeviceHealth`, `DeviceComposition`, `RuntimeHost` |
| **HelixForge.Simulation** | Deterministic simulation engine: `SimulationEngine` with multi-rate scheduling, `SimImuDevice`, `SimMotorDevice`, `SimServoDevice`, `SimGpsDevice`, `SimMagDevice`, `SimBarometerDevice`, `SimBatteryDevice`, `SimDifferentialDriveDevice`, `MotorMixer`, `SimulationConfig`, configurable noise, drift, dropout, and environment models |
| **HelixForge.Control** | Control library: `PidController`, `ComplementaryFilter`, `MadgwickFilter`, `ScalarKalmanFilter`, `TrapezoidalProfile`, `Quaternion` — allocation-free control logic for any backend |
| **HelixForge.Telemetry** | Telemetry bus and sinks: `TelemetryBus` with latest-value snapshots and typed subscriptions, `TelemetryEvent`, `TelemetrySinkStats`, `ITelemetrySubscription`, `ConsoleSink`, `DelegateSink`, `CsvSink`, `BufferedSink`, `TelemetryDropPolicy`, `ITelemetrySink` |
| **HelixForge.Hardware** | Real hardware device drivers: BMI160 IMU (I2C/SPI), NMEA and UBX GPS (UART, including satellite count), BME280/BMP280 barometer, INA219 battery monitor, PCA9685 servo controller, PWM and DShot motor ESCs — each behind a small transport seam (`II2cBus`, `ISpiBus`, `ISerialTransport`, `IPwmChannel`, `IDShotTransport`) for hardware-free unit testing. Motors support arm/disarm, command watchdogs, and slew limiting; drivers expose health and retry through `IDeviceHealth` |
| **HelixForge.Instruments** | Instrument & industrial device models: `SimOscilloscopeDevice`, `SimDaqDevice`, `SimPlcDevice`, `SimBenchPsuDevice`, `SimBatteryCyclerDevice` — deterministic sims with a standalone SCPI wire seam (`SimScpiInstrument`, `ScpiInstrument`, IEEE-488.2 block framing). Includes the `RigolDp832PowerSupply` driver over `IInstrumentStreamConnection` |
| **HelixForge.Testing** | Reusable transport and runtime fakes for hardware-free tests: `FakeI2cBus` / `FakeI2cDevice` (byte- and register-addressed variants), `FakeSpiBus`, `FakeSerialTransport`, `FakePwmChannel`, `FakeDShotTransport`, `FakeDevice`, `RecordingTickable`, `FakeBackend`, `ScriptedInstrumentConnection` |

## Installation

```shell
dotnet add package HelixForge
dotnet add package HelixForge.Simulation
dotnet add package HelixForge.Control
dotnet add package HelixForge.Telemetry
dotnet add package HelixForge.Instruments
dotnet add package HelixForge.Testing
```

## Quick Start

```csharp
using HelixForge;
using HelixForge.Simulation;
using HelixForge.Telemetry;

// Configure simulation
var config = new SimulationConfig
{
    TimeStep = TimeSpan.FromMilliseconds(10) // 100Hz
};

// Register devices
var registry = new DeviceRegistry();
var imu = new SimImuDevice("imu-01", new ImuSimConfig
{
    AccelerometerNoise = 0.005,
    GyroscopeNoise = 0.002,
    InitialOrientation = new Vector3(0.2, 0.1, 0.0),
    RandomSeed = 42
});
var motor = new SimMotorDevice("motor-01", new MotorSimConfig
{
    MaxRpm = 10000,
    ResponseTimeConstant = 0.05
});

registry.Register(imu);
registry.Register(motor);
imu.Initialize();
motor.Initialize();

// Set up telemetry
var telemetry = new TelemetryBus();
telemetry.AddSink(new ConsoleSink());

// Run simulation with closed-loop control
var engine = new SimulationEngine(registry, telemetry, config);
engine.Run(TimeSpan.FromSeconds(5), time =>
{
    var reading = imu.Read();
    double error = 0.0 - reading.Orientation.X;
    motor.SetThrottle(Math.Clamp(0.5 + error, 0.0, 1.0));
});
```

## Domain Model

### `IDevice`
Base interface for all devices. Provides identity, lifecycle, and reset.

```csharp
public interface IDevice
{
    string DeviceId { get; }
    bool IsInitialized { get; }
    void Initialize();
    void Reset();
}
```

### `ISensor`
Extends `IDevice` and `ITickable`. Adds time-stepped data acquisition.

```csharp
public interface ISensor : IDevice, ITickable
{
}

public interface ITickable
{
    void Update(TimeSpan deltaTime);
}
```

### `ITickable`
Any device whose internal state advances with time, including stateful actuators such as motors and servos. A runtime backend schedules every tickable device, so actuator dynamics do not depend on a separate motor-update loop.

### `IImuDevice`
Specialized sensor: orientation, angular velocity, and acceleration.

```csharp
var imu = registry.GetByType<IImuDevice>();
ImuData data = imu.Read();
Vector3 orientation = data.Orientation;    // radians
Vector3 angVel = data.AngularVelocity;     // rad/s
Vector3 accel = data.Acceleration;         // m/s^2
```

### `IMotorDevice`
Specialized actuator: throttle control with explicit arm/disarm safety.

```csharp
var motor = registry.GetByType<IMotorDevice>();
motor.Initialize();          // arms on successful initialization
motor.SetThrottle(0.75);     // 0.0 to 1.0
double t = motor.Throttle;   // current throttle
motor.Disarm();              // zeroes output and rejects new commands
motor.Arm();                 // re-enables commands
```

`Initialize()` arms a motor, `Dispose()` disarms it, and `Reset()` re-arms it if the device is initialized. A disarmed motor rejects `SetThrottle` with `InvalidOperationException` and drives a neutral/disarmed signal.

### `IGpsDevice`
Specialized sensor: position, velocity, and fix quality.

```csharp
var gps = registry.GetByType<IGpsDevice>();
GpsData data = gps.Read();
double lat = data.Latitude;          // decimal degrees
double lon = data.Longitude;
double alt = data.Altitude;          // meters
Vector3 vel = data.Velocity;         // m/s
GpsFixStatus fix = data.FixStatus;   // NoFix / Fix2D / Fix3D
```

### `IMagnetometerDevice`
Specialized sensor: magnetic field strength in the body frame.

```csharp
var mag = registry.GetByType<IMagnetometerDevice>();
MagData data = mag.Read();
Vector3 field = data.MagneticField;  // microteslas (µT)
```

### `IBarometerDevice`
Specialized sensor: atmospheric pressure and barometric altitude.

```csharp
var baro = registry.GetByType<IBarometerDevice>();
BarometerData data = baro.Read();
double pressure = data.Pressure;     // hPa
double altitude = data.Altitude;     // meters (barometric)
```

### `IServoDevice`
Specialized actuator: positional angle control with slew-rate dynamics.

```csharp
var servo = registry.GetByType<IServoDevice>();
servo.SetAngle(90.0);   // degrees (clamped to limits)
double a = servo.Angle; // current achieved angle
```

### `IBatteryDevice`
Specialized sensor: terminal voltage, current draw, and state of charge.

```csharp
var battery = registry.GetByType<IBatteryDevice>();
BatteryData data = battery.Read();
double v = data.Voltage;          // volts (includes sag)
double soc = data.ChargeFraction; // 0.0 .. 1.0
```

Consumers that implement `ICurrentConsumer` (e.g. `SimMotorDevice`) drive the
battery's sag and capacity drain.

### `IDifferentialDriveDevice`
Specialized actuator: differential-drive kinematic odometry from wheel speeds.

```csharp
var drive = registry.GetByType<IDifferentialDriveDevice>();
drive.SetTargetSpeeds(0.5, 0.5);   // left / right wheel speed (m/s)
Pose2D pose = drive.Read().Pose;   // X, Y, Yaw
```

### `PidController`
Allocation-free PID with output clamps, clamped-integral anti-windup, and an optionally
filtered derivative (on error or on measurement). Runs identically against simulated or
real devices.

```csharp
using HelixForge.Control;

var pid = new PidController(new PidConfig
{
    Kp = 2.0, Ki = 0.1, Kd = 0.5,
    OutputMin = -0.5, OutputMax = 0.5,
    IntegralLimit = 0.2,
    DerivativeMode = DerivativeMode.OnMeasurement
});

// Inside the control loop:
double correction = pid.Step(setpoint: 0.0, measurement: imu.Read().Orientation.X, dt: 0.01);
```

### Attitude Estimation
Fuse raw accelerometer + gyroscope (and optionally magnetometer) into orientation when the
hardware does not provide it directly. `ComplementaryFilter` is a cheap per-axis blend;
`MadgwickFilter` is the quaternion-based industry standard.

```csharp
var attitude = new ComplementaryFilter(new ComplementaryFilterConfig { Alpha = 0.98 });
attitude.Update(dt, reading.AngularVelocity, reading.Acceleration);
Vector3 rollPitchYaw = attitude.Orientation;

var est = new MadgwickFilter(new MadgwickFilterConfig { Beta = 0.1 });
est.Update(dt, reading.AngularVelocity, reading.Acceleration, magData.MagneticField);
```

### `ScalarKalmanFilter`
Deterministic constant-state Kalman filter for smoothing noisy scalar measurements.

```csharp
var filter = new ScalarKalmanFilter(new ScalarKalmanConfig
{
    ProcessNoise = 0.01,
    MeasurementNoise = 1.0
});
double estimate = filter.Update(measurement: 11.2, dt: 0.1);
```

### `TrapezoidalProfile`
Accel-cruise-decel trajectory profile that folds to a triangle for short moves.

```csharp
var profile = new TrapezoidalProfile(new TrapezoidalProfileConfig
{
    MaxVelocity = 1.0,
    MaxAcceleration = 1.0,
    MaxDeceleration = 1.0
});
profile.SetTarget(start: 0.0, target: 2.0);
TrapezoidalProfileState s = profile.Evaluate(TimeSpan.FromSeconds(1.5));
// s.Position, s.Velocity, s.Acceleration, s.IsComplete
```

### `Vector3`
Immutable 3D vector with arithmetic, dot product, cross product, lerp, and normalization.

```csharp
var a = new Vector3(1.0, 2.0, 3.0);
var b = new Vector3(4.0, 5.0, 6.0);
double dot = Vector3.Dot(a, b);       // 32.0
var cross = Vector3.Cross(a, b);      // (-3, 6, -3)
var mid = Vector3.Lerp(a, b, 0.5);    // (2.5, 3.5, 4.5)
```

### `DeviceRegistry`
Type-safe container for all registered devices.

```csharp
var registry = new DeviceRegistry();
registry.Register(imu);
IDevice? found = registry.GetById("imu-01");
IImuDevice? byType = registry.GetByType<IImuDevice>();
IImuDevice[] all = registry.GetAllByType<IImuDevice>();       // cached snapshot array
ITickable[] tickables = registry.GetAllImplementing<ITickable>();
IReadOnlyList<IDevice> devices = registry.GetAllDevices();      // registration order
```

`GetAllByType<T>()` and `GetAllImplementing<T>()` return cached snapshot arrays in registration order; the array is invalidated by the next registration change and must not be mutated. `GetAllImplementing<T>()` also matches optional capability interfaces such as `ITickable` and `IDeviceHealth`.

**Thread-safety contract:** registration and unregistration are composition-time operations and must finish before the runtime loop starts. Once composition is complete, all read methods (`GetById`, `GetByType<T>`, `GetAllByType<T>`, `GetAllImplementing<T>`, `GetAllDevices`, `Contains`, `Count`) are safe to call concurrently from readers. Typed lookups use cached snapshot arrays invalidated by later registration changes and must not be mutated. Capability lookups use runtime `is T` checks rather than `Type.GetInterfaces()`, so they are trimming- and Native AOT-safe.

### `SimulationEngine`
Deterministic time-step coordinator. Advances virtual time and drives every registered `ITickable` device through a multi-rate scheduler.

```csharp
var engine = new SimulationEngine(registry, telemetry, config);
engine.Step();                                    // one configured time step
engine.Step(TimeSpan.FromMilliseconds(5));        // explicit elapsed time
engine.Run(TimeSpan.FromSeconds(10));             // run for duration
engine.Run(TimeSpan.FromSeconds(10), t => { });   // with callback
engine.Reset();                                   // return to initial state
```

The engine implements `IRuntimeBackend`, so `RuntimeHost` can drive it. Per-device update intervals come from `SimulationConfig.SetDeviceUpdateInterval`; devices without an interval update at `TimeStep`. The default error policy is `FailFast`.

### `RuntimeHost`
Drives either backend with one loop: cancellation, pause/resume, optional wall-clock pacing, and an error policy.

```csharp
using HelixForge.Runtime;

using var host = new RuntimeHost(engine, new RuntimeHostOptions
{
    Duration = TimeSpan.FromSeconds(30),
    ErrorPolicy = DeviceErrorPolicy.FailFast,
    PaceWithWallClock = false
});

host.Run(currentTime => controlLoop(currentTime), cancellationToken);
host.StepOnce();   // single step, useful in tests
host.Pause();
host.Resume();
host.Stop();
```

`DeviceErrorPolicy.FailFast` rethrows the first device failure. `IsolateAndContinue` records the failure in the health monitor and keeps the loop running. Pacing uses an injectable `IDelayStrategy`, so tests never need to sleep.

### `DeviceComposition`
Resolves one logical device set for simulation or real hardware from a single configuration.

```csharp
var composition = new DeviceComposition(ExecutionMode.Real);
composition.AddSimulationOnly(new DelegateDeviceFactory("imu-01", () => new SimImuDevice("imu-01", imuConfig)));
composition.AddHardwareOnly(new DelegateDeviceFactory("imu-01", () => new Bmi160ImuDevice("imu-01", 1, 0x68)));
composition.AddShared(new DelegateDeviceFactory("battery-01", () => new SimBatteryDevice("battery-01", batteryConfig)));

IReadOnlyList<IDevice> devices = composition.Build(registry);
```

`Build` creates devices in registration order, validates that each factory returns the advertised device ID, registers each device before creating the next (so later factories can resolve earlier devices), and initializes them. On failure it disposes and unregisters everything it created.

### `IClock`
Injectable monotonic clock used for timestamps, watchdogs, and health snapshots.

```csharp
public interface IClock
{
    TimeSpan Elapsed { get; }
}
```

`StopwatchClock` is the production default. `ManualClock` advances only when a test calls `Advance` or `Set`. `IDelayStrategy` pairs with it: `ThreadDelayStrategy` sleeps, `ManualDelayStrategy` records requested delays instead. Drivers accept both, so timestamp, arming, watchdog, and retry behavior are fully deterministic in tests.

### `Device Health and Retry`
`IDeviceHealth` is an optional interface implemented by hardware drivers:

```csharp
DeviceHealthSnapshot health = device.Health;
// health.State       Unknown | Healthy | Degraded | Faulted
// health.LastError
// health.RetryCount
// health.Timestamp
bool ok = device.SelfTest();
```

`DeviceHealthTracker` records the transitions; `DeviceHealthMonitor` aggregates per-device outcomes from the runtime scheduler. `RetryPolicy` (max attempts plus delay) drives `RetryRunner`, which retries synchronously on the calling thread — there is no background reconnect thread. A retry increments the health retry count and marks the device degraded; exhaustion rethrows the last failure.

The registry can find health-capable devices by capability:

```csharp
IDeviceHealth[] healthDevices = registry.GetAllImplementing<IDeviceHealth>();
```

**Threading:** health snapshots are plain immutable values. The monitor is intended to be written by the runtime loop and read after a step, not shared across unsynchronized threads.

### `TelemetryBus`
Central bus that routes events to registered sinks.

```csharp
var bus = new TelemetryBus();
bus.AddSink(new ConsoleSink());
bus.AddSink(new DelegateSink(e => processEvent(e)));
bus.Publish("imu-01", "orientation.x", 1.5, TimeSpan.FromSeconds(1));
bus.RemoveSink(sink);
bus.Dispose();
```

Publishing fans out synchronously on the calling thread. Slow sinks belong behind a `BufferedSink`, which moves their work to a background thread without blocking the producer.

`TelemetryBus` also exposes an in-process read side. The latest value for every device/metric pair is cached, and typed subscriptions deliver live events without a sink:

```csharp
bus.TryGetLatestScalar("imu-01", "orientation.x", out double roll, out TimeSpan stamp);
bus.TryGetLatestVector("imu-01", "acceleration", out Vector3 accel, out _);
bus.TryGetLatest("gps-01", "satellite_count", out TelemetryEvent latest);
TelemetryEvent[] snapshot = bus.GetLatestSnapshot();   // ordered by device, then metric

using ITelemetrySubscription sub =
    bus.SubscribeScalar(deviceId: null, metricName: "throttle", (value, at) => Console.WriteLine(value));
using ITelemetrySubscription vectors =
    bus.SubscribeVector("imu-01", metricName: null, (vector, at) => { /* ... */ });
using ITelemetrySubscription all =
    bus.Subscribe(null, null, e => { /* every event */ });
```

A `null` device ID or metric name is a wildcard. Subscriptions receive live events only; nothing is replayed. Disposing the handle stops delivery and removes it from `SubscriptionCount`. `SinkCount`, `SubscriptionCount`, and `LatestCount` report the current sizes, `GetSinkStats()` returns per-sink failure counts, and `FailedPublishCount` / `LastFailure` aggregate sink and subscription failures without ever aborting `Publish`.

**Thread-safety contract:** publishing, sink/subscription registration and removal, latest-value reads, and `Dispose` may all be called concurrently. Registration changes take effect on subsequent publishes; disposal stops new publishes without interrupting an in-flight fan-out. A snapshot is a point-in-time copy, not a transactional one. Steady-state publishing (including the latest-value cache update) is allocation-free.

### `CsvSink`
Persists events as tidy-long CSV: `timestamp_ms,device_id,metric,value`. Vector metrics expand into `.x`, `.y`, and `.z` rows; values use invariant culture and `\n` line endings, and fields are RFC 4180 escaped.

```csharp
var csv = new CsvSink("telemetry.csv");   // creates/truncates the file and writes the header
csv.OnEvent(new TelemetryEvent("imu-01", "throttle", 0.5, TimeSpan.FromMilliseconds(10)));
// -> 10,imu-01,throttle,0.5

csv.RowsWritten;   // data rows written (a vector event counts as three)
csv.Flush();       // push buffered rows to disk
csv.Dispose();
```

### `BufferedSink`
Bounded queue that forwards events to an inner sink on a background thread, so slow archival never blocks the producer. When the queue is full it applies a `TelemetryDropPolicy` instead of growing without bound.

```csharp
var sink = new BufferedSink(new CsvSink("telemetry.csv"), capacity: 8192,
    TelemetryDropPolicy.DropOldest);
bus.AddSink(sink);

sink.PendingCount;   // events queued but not yet handed to the inner sink
sink.DroppedCount;   // events discarded because the queue was full
sink.FailedCount;    // events the inner sink rejected
sink.Flush();        // wait until everything published so far reached the inner sink
sink.Dispose();      // drain, stop the worker, dispose the inner sink
```

## Instruments (SCPI Wire Seam)

The `HelixForge.Instruments` package models lab and industrial instrumentation with
**deterministic simulation backends** and a **standalone byte-stream seam**. Every instrument
ships as a wire-facing contract plus a seeded sim model that emits telemetry metrics.

Interop is deliberately **wire-level only**: HelixForge.Instruments holds zero references to
any transport or data-plane library. A controller talks to these sims the same way it would
talk to physical gear — by writing SCPI command bytes and reading framed responses.

```csharp
using HelixForge.Instruments;

var scope = new SimOscilloscopeDevice("scope-01", new OscilloscopeSimConfig
{
    ChannelCount = 4,
    Amplitude = 3.3,
    FrequencyHz = 1000.0,
    WaveformShape = OscilloscopeWaveformShape.Sine,
    NoiseAmplitude = 0.02,
    RandomSeed = 42
});
scope.Initialize();

var connection = new InMemoryInstrumentConnection();
var responder = new SimScpiInstrument(connection, scope);

connection.Write(System.Text.Encoding.ASCII.GetBytes("*IDN?\r\n"));
responder.ProcessAvailable();
byte[] reply = connection.ReadAvailable(); // "HelixForge,SimScpiInstrument,1.0\r\n"
```

### `SimScpiInstrument`
Wire-facing SCPI responder. Reads CRLF-terminated query bytes off an
`IInstrumentStreamConnection`, dispatches to the backend device, and writes
IEEE-488.2 definite-length (`#<n>`...) or indefinite (`#0`) framed responses.
By construction it references no external library types — the wire protocol is the seam.

### `ScpiInstrument`
Thin device-scoped SCPI helper over `IInstrumentStreamConnection`. It writes
CRLF-terminated commands, pumps `ReadAvailable` until a complete response line
arrives, and parses numeric replies with invariant culture. Transport setup,
timeouts, and reconnect remain the host's responsibility; this is a driver helper,
not a general SCPI codec.

### `RigolDp832PowerSupply`
Real bench-power-supply driver for the Rigol DP800 series (`IBenchPowerSupply` +
`IDeviceHealth`) over `IInstrumentStreamConnection`. `Initialize` sends `*IDN?`,
`*RST`, disables the output, and programs the current limit plus initial voltage.
Setpoints are clamped to the configured maxima, and `UpdateClock` polls
`:MEAS:VOLT?` / `:MEAS:CURR?` while the output is enabled, publishing
`psu.voltage` and `psu.current`.

```csharp
using HelixForge.Instruments;

using var psu = new RigolDp832PowerSupply("psu-01", hostProvidedConnection);
psu.Initialize();
psu.SetVoltage(12.0);
psu.SetOutputEnabled(true);
psu.UpdateClock();
```

### `IOscilloscopeDevice`
Full-capture waveform instrument: configurable channel count, sample rate, amplitude,
frequency, and waveform shape (sine / square / triangle / sawtooth) with seeded additive
noise. `ReadCapture()` returns `OscilloscopeData` of per-channel samples. Served over SCPI
via `:WAV:DATA?` block queries.

### `IDaqDevice`
Multichannel analog input device. `SimDaqDevice` streams seeded, clock-driven samples per
channel (voltage, signal, optional noise) and publishes `daq.c<N>.voltage` metrics.

### `IPlcDevice`
Discrete digital I/O controller with a cyclic scan model. `SimPlcDevice` evaluates a
deterministic AND/OR rung program each `ScanOnce()` and publishes output states.

### `IBenchPowerSupply`
Bench power supply with output enable, clamped V-setpoints, slew-limited ramping, and
load-derived current readback. Publishes `psu.voltage` / `psu.current` metrics.

### `IBatteryCycler`
Battery cycle-charging instrument. `SimBatteryCyclerDevice` integrates applied current into
state-of-charge and reports open-circuit-voltage-based cell voltage, publishing
`cycler.soc` / `cycler.voltage` / `cycler.current` metrics.

Each sim is deterministic: identical config + identical call sequence → identical data and
identical telemetry. See `HelixForge.Tests/Instruments` for unit and determinism tests.

## Hardware Drivers

`HelixForge.Hardware` ships real drivers for common robotics peripherals. Every driver
talks to a small HelixForge-owned transport interface instead of a vendor SDK, so the same
driver code runs on a board or against an in-memory fake in unit tests.

| Transport | Purpose | System adapter |
|---|---|---|
| `II2cBus` / `II2cDevice` | register and burst transfers | `I2cBusAdapter` |
| `ISpiBus` / `ISpiDevice` | full-duplex SPI transfers | `SpiBusAdapter` |
| `ISerialTransport` | byte-stream UART | `SerialPortTransport` |
| `IPwmChannel` | duty-cycle PWM output | `PwmChannelAdapter` |
| `IDShotTransport` | encoded DShot frames | timing co-processor integration |

`II2cBusExtensions.Scan(first, last)` probes a 7-bit address range, disposes every probe device immediately, and returns the addresses that acknowledged. Pass `first`/`last` to narrow the scan; the default range is `0x08`–`0x77`.

```csharp
using HelixForge.Hardware.Drivers;

using var imu = new Bmi160ImuDevice("imu-01", 1, 0x68); // I2C bus 1, address 0x68
imu.Initialize();
ImuData reading = imu.Read();
```

### `Bmi160ImuDevice`
BMI160 IMU over I2C. Reads a single 12-byte burst covering gyroscope (`0x0C–0x11`) and
accelerometer (`0x12–0x17`) data, scales it to rad/s and m/s², and stamps readings from an
injectable `IClock` (a monotonic `StopwatchClock` by default). Construction accepts a retry
policy and delay strategy; reads record health and retries. A driver built from a bus ID owns
and disposes that bus; a driver built from a supplied `II2cBus` only disposes its own device.

### `Bmi160SpiImuDevice`
The same chip over SPI (mode 0 or 3, up to 10 MHz). A read of `0x7F` switches the chip into
SPI mode, after which register reads set the read bit (`0x80`) and discard the two leading
dummy bytes. Gyro and accelerometer parsing, clock injection, health, and retry match the I2C
driver.

### `NmeaGpsDevice`
Parses `$--GGA` (position, altitude, fix quality, and satellite count) and `$--RMC` (speed
plus course over ground) NMEA 0183 sentences from a byte stream, buffering partial lines
across reads. GGA quality `0` maps to `GpsFixStatus.NoFix`; any higher quality maps to
`Fix3D`, and the GGA satellite field populates `GpsData.SatelliteCount`. RMC speed and
course become a north/east velocity vector, preserving the existing vertical component and
fix status. Any two-character talker ID (`GP`, `GN`, `GL`, ...) is accepted, and malformed
checksums are rejected. Timestamps are relative to `Initialize`, and reads use an optional
clock, retry policy, and health tracker.

### `UbxGpsDevice`
Parses u-blox UBX `NAV-PVT` (class `0x01`, id `0x07`, 92-byte payload) frames. Sync bytes,
length, and the Fletcher-8 checksum are validated; garbage and partial frames are retained
or skipped without losing the next valid frame. UBX velocities are NED in millimetres per
second and map to `GpsData.Velocity` as north/east/up with the down component negated, and
the NAV-PVT satellite field populates `GpsData.SatelliteCount`. Like the NMEA driver, it
supports an injected clock, retries, health, and self-test.

### `Bme280BarometerDevice`
Bosch BME280 / BMP280 barometer over I2C, exposed as `IBarometerDevice` and
`IDeviceHealth`. Reads the chip ID (`0x60` for BME280, `0x58` for BMP280), parses the
factory calibration block at `0x88`, and applies the datasheet temperature and pressure
compensation before reporting pressure in hPa and altitude relative to sea level. The
driver configures humidity/oversampling registers only for the BME280 and can be told to
reject BMP280 parts. Reads support clock injection, retry, health, and self-test.

### `Ina219BatteryMonitor`
Texas Instruments INA219 high-side current/voltage monitor over I2C, exposed as
`IBatteryDevice` and `IDeviceHealth`. Programs the configuration and calibration registers
from the configured shunt resistance and maximum expected current, scales the bus-voltage
and current registers, and derives state of charge from bus voltage between the configured
empty and full thresholds (the part has no coulomb counter). The shunt gain range is chosen
automatically, samples are signed, and reads support clock injection, retry, and self-test.

### `Pca9685Controller` / `Pca9685ServoDevice`
NXP PCA9685 16-channel, 12-bit PWM controller over I2C. The controller computes the prescale
for a target frequency (121 for 50 Hz), programs `MODE1`/`MODE2`, and writes per-channel
on/off counts. `Pca9685ServoDevice` maps a mechanical angle to a pulse width and applies a
slew-rate limit per `Update`, sharing one controller across up to 16 servo instances. Servos
are `IServoDevice` + `IDeviceHealth`, clamp angles to their configured range, and write a
neutral pulse on initialization.

### `PwmMotorDevice`
Drives a conventional hobby ESC with 50 Hz PWM: throttle `[0, 1]` maps to 1000–2000 µs
pulses, and initialization holds the disarmed pulse for the arming delay (2 s by default).
The motor arms on successful initialization and supports explicit `Arm()` / `Disarm()`.
`MaxThrottleSlewRate` limits how fast throttle can change per update, and an optional
`CommandTimeout` watchdog disarms the motor when commands stop arriving.

### `DShotMotorDevice` / `DShotCodec`
Builds 16-bit DShot frames: 11 throttle bits (0 disarms; 48–2047 is the throttle band), a
telemetry-request bit, and a 4-bit CRC (`v ^ (v >> 4) ^ (v >> 8)`). The motor driver sends
frames through `IDShotTransport`, which is expected to run on a timing-capable co-processor
— managed code cannot meet DShot's microsecond timing. It shares the PWM driver's
arm/disarm, slew-rate, and watchdog safety behavior.

```csharp
using HelixForge.Hardware.Drivers;

using var esc = new DShotMotorDevice("esc-01", coProcessorTransport);
esc.Initialize();
esc.SetThrottle(0.4); // encodes and sends a CRC-checked frame
```

## Testing Fakes

`HelixForge.Testing` packages the transport and runtime fakes used by the HelixForge test
suite so consumers can exercise their own drivers without hardware. It is a library package,
not a test framework, and targets `net8.0` and `net10.0`.

```csharp
using System.Collections.Generic;
using HelixForge;
using HelixForge.Hardware.Drivers;
using HelixForge.Testing;

var bus = new FakeI2cBus(new Dictionary<int, byte>
{
    [0xD0] = 0x60, // chip ID; seed calibration/data registers too for meaningful readings
});
using var barometer = new Bme280BarometerDevice("baro-01", bus);
barometer.Initialize();
BarometerData reading = barometer.Read();
```

| Fake | Replaces |
|---|---|
| `FakeI2cBus` / `FakeI2cDevice` | byte-addressed I2C bus and device |
| `FakeI2cRegisterBus` / `FakeI2cRegisterDevice` | 16-bit big-endian register I2C device |
| `FakeSpiBus` / `FakeSpiDevice` | full-duplex SPI bus and device |
| `FakeSerialTransport` | byte-stream UART |
| `FakePwmChannel` | duty-cycle PWM output |
| `FakeDShotTransport` | encoded DShot frame sink |
| `FakeDevice` / `RecordingTickable` / `FakeBackend` | runtime host and scheduling |
| `ScriptedInstrumentConnection` | queued-response instrument byte stream |

`ManualClock` and `ManualDelayStrategy` live in the core `HelixForge` package so they are
available to any consumer that needs deterministic time.

## Tutorials

### 10-minute golden path (no hardware required)

```shell
dotnet build HelixForge.slnx --configuration Debug
dotnet run --project HelixForge.Demo -- --duration 5
```

This runs the full UAV stabilization control system (`DeviceComposition` → `RuntimeHost` → `SimulationEngine` → `PidController` → `TelemetryBus`) with simulated IMU, differential motors, and battery. Periodic status lines query roll and voltage directly from the telemetry bus, so you can see real-time debugging data without attaching hardware.

To verify the same control law against physical devices without changing application code:

```shell
dotnet run --project HelixForge.Demo -- --mode real --duration 5
```

Explore individual device samples with `--sample <mag|baro|servo|gps|control|instruments|telemetry>`, or run `HelixForge.Demo` with no arguments for the interactive menu.

### Verify stability contracts

```shell
dotnet test HelixForge.Tests/HelixForge.Tests.csproj --configuration Debug
dotnet run --project HelixForge.Benchmark -- --budget
```

The budget check asserts exact zero allocations per simulation step (with and without telemetry) plus generous time ceilings. CI additionally runs Release tests, budget assertions, and a Native AOT/trimming publish and smoke test of the demo on both Linux and Windows.

## API Stability and Thread Safety

- **Semantic versioning:** breaking changes require a major version; additive changes land in minor releases and fixes in patches.
- **Packaging:** SourceLink (`Microsoft.SourceLink.GitHub`) and deterministic CI builds are enabled for all libraries.
- **Thread-safety contracts:** see [`DeviceRegistry`](#deviceregistry) (compose up front, read concurrently) and [`TelemetryBus`](#telemetrybus) (concurrent publishing, registration, reads, and disposal). `DeviceHealthMonitor` remains runtime-loop owned; `SimulationEngine` is a single-threaded step coordinator.
- **Boundary commitment:** HelixForge and SignalFlux are standalone libraries that interoperate only through bytes on the wire. HelixForge adds no application-facing transport stacks, stores/replay, general protocol codecs, visualization, or data-plane types. Automated boundary review tests enforce this in `HelixForge.Tests`.

## Supported Frameworks

- **.NET 10+**: Optimized for maximum performance and Native AOT/trimming compatibility (verified in CI).
- **.NET Standard 2.0**: Broad compatibility across legacy .NET platforms.
