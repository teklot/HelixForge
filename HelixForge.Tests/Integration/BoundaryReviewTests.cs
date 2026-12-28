using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HelixForge;
using HelixForge.Control;
using HelixForge.Hardware;
using HelixForge.Hardware.Drivers;
using HelixForge.Hardware.Transports;
using HelixForge.Instruments;
using HelixForge.Simulation;
using HelixForge.Telemetry;
using HelixForge.Testing;

namespace HelixForge.Tests.Integration;

/// <summary>
/// Automated boundary review for the 1.0 API freeze. HelixForge and SignalFlux are
/// standalone libraries that interoperate only through bytes on the wire; HelixForge
/// must not gain application-facing transports, stores/replay, general protocol
/// codecs, visualization, or data-plane types.
/// </summary>
public class BoundaryReviewTests
{
    private static readonly Assembly[] ProductionAssemblies =
    {
        typeof(IDevice).Assembly,
        typeof(SimulationEngine).Assembly,
        typeof(PidController).Assembly,
        typeof(TelemetryBus).Assembly,
        typeof(Bmi160ImuDevice).Assembly,
        typeof(SimScpiInstrument).Assembly,
        typeof(FakeI2cBus).Assembly,
    };

    private static readonly string[] ForbiddenNameFragments =
    {
        "SignalFlux", "Tcp", "Udp", "NamedPipe", "HttpClient", "WebSocket",
        "Sqlite", "Parquet", "Replay", "Dashboard", "Plot", "Chart",
        "Modbus", "Opcua", "Mavlink", "Arinc", "Ccsds", "Canbus",
        "Measurement", "Experiment", "Timestamp",
    };

    [Fact]
    public void PublicApi_ContainsNoGeneralTransportStorageCodecOrDataPlaneTypes()
    {
        var violations = new List<string>();

        foreach (Assembly assembly in ProductionAssemblies)
        {
            foreach (Type type in assembly.GetExportedTypes())
            {
                string fullName = type.FullName ?? type.Name;
                foreach (string fragment in ForbiddenNameFragments)
                {
                    if (fullName.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0)
                        violations.Add($"{assembly.GetName().Name}: {fullName} (matched '{fragment}')");
                }
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void AssemblyReferences_RespectLayeringAndStandaloneLibraries()
    {
        foreach (Assembly assembly in ProductionAssemblies)
        {
            foreach (AssemblyName reference in assembly.GetReferencedAssemblies())
            {
                Assert.DoesNotContain("SignalFlux", reference.Name, StringComparison.OrdinalIgnoreCase);
            }
        }

        var core = typeof(IDevice).Assembly.GetName().Name!;
        var simulation = typeof(SimulationEngine).Assembly.GetName().Name!;
        var telemetry = typeof(TelemetryBus).Assembly.GetName().Name!;

        Assert.DoesNotContain(simulation, NamesOf(core));
        Assert.DoesNotContain(telemetry, NamesOf(core));
        Assert.DoesNotContain(telemetry, NamesOf(simulation));
    }

    [Fact]
    public void DeviceScopedSeams_RemainDocumentedAsSuch()
    {
        // Allowed seams are narrow, synchronous, and device-scoped — not general stacks.
        Assert.True(typeof(IInstrumentStreamConnection).IsPublic);
        Assert.True(typeof(InMemoryInstrumentConnection).IsPublic);
        Assert.True(typeof(SimScpiInstrument).IsPublic);
        Assert.True(typeof(ScpiInstrument).IsPublic);
        Assert.True(typeof(II2cBus).IsPublic);
        Assert.True(typeof(ISpiBus).IsPublic);
        Assert.True(typeof(ISerialTransport).IsPublic);
        Assert.True(typeof(IPwmChannel).IsPublic);
        Assert.True(typeof(IDShotTransport).IsPublic);
        Assert.True(typeof(ITelemetryPublisher).IsPublic);
        Assert.True(typeof(ITelemetrySink).IsPublic);

        // Telemetry CSV is a tidy-long side-channel archival sink with no reader/store/replay.
        Assert.True(typeof(CsvSink).IsPublic);
        Assert.DoesNotContain("Read", typeof(CsvSink).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(m => m.Name));
    }

    private static string[] NamesOf(string assemblySimpleName)
    {
        Assembly assembly = ProductionAssemblies.Single(a => a.GetName().Name == assemblySimpleName);
        return assembly.GetReferencedAssemblies().Select(r => r.Name!).ToArray();
    }
}
