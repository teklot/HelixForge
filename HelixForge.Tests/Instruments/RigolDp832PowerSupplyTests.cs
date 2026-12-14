using HelixForge;
using HelixForge.Instruments;
using HelixForge.Telemetry;
using HelixForge.Testing;

namespace HelixForge.Tests.Instruments;

public class RigolDp832PowerSupplyTests
{
    private static ScriptedInstrumentConnection CreateConnection()
    {
        var connection = new ScriptedInstrumentConnection();
        connection.EnqueueResponseLine("RIGOL TECHNOLOGIES,DP832,SN123,00.01.14");
        return connection;
    }

    [Fact]
    public void Initialize_SendsIdentityResetAndProgrammingCommands()
    {
        var connection = CreateConnection();
        using var psu = new RigolDp832PowerSupply("psu-01", connection);

        psu.Initialize();

        Assert.True(psu.IsInitialized);
        Assert.False(psu.OutputEnabled);
        Assert.Collection(
            connection.Commands,
            command => Assert.Equal("*IDN?\r\n", command),
            command => Assert.Equal("*RST\r\n", command),
            command => Assert.Equal(":OUTP CH1,OFF\r\n", command),
            command => Assert.Equal(":CURR CH1,3.000\r\n", command),
            command => Assert.Equal(":VOLT CH1,0.000\r\n", command));
        Assert.Equal(DeviceHealthState.Healthy, psu.Health.State);
    }

    [Fact]
    public void Initialize_ConnectionClosed_Throws()
    {
        var connection = CreateConnection();
        connection.Close();
        using var psu = new RigolDp832PowerSupply("psu-01", connection);

        Assert.Throws<InvalidOperationException>(() => psu.Initialize());
        Assert.False(psu.IsInitialized);
    }

    [Fact]
    public void Initialize_Twice_Throws()
    {
        var connection = CreateConnection();
        using var psu = new RigolDp832PowerSupply("psu-01", connection);
        psu.Initialize();

        Assert.Throws<InvalidOperationException>(() => psu.Initialize());
    }

    [Fact]
    public void Initialize_EmptyIdentity_MarksFaulted()
    {
        var connection = new ScriptedInstrumentConnection();
        connection.EnqueueResponseLine(string.Empty);
        using var psu = new RigolDp832PowerSupply("psu-01", connection);

        Assert.Throws<InvalidOperationException>(() => psu.Initialize());
        Assert.Equal(DeviceHealthState.Faulted, psu.Health.State);
    }

    [Fact]
    public void SetVoltage_ClampsAndFormatsInvariantly()
    {
        var connection = CreateConnection();
        using var psu = new RigolDp832PowerSupply(
            "psu-01",
            connection,
            new RigolDp832Config { MaxVoltage = 30.0 });
        psu.Initialize();

        psu.SetVoltage(60.0);

        Assert.Equal(30.0, psu.TargetVoltage, 6);
        Assert.Equal(":VOLT CH1,30.000\r\n", connection.Commands[connection.Commands.Count - 1]);
    }

    [Fact]
    public void SetOutputEnabled_WritesState()
    {
        var connection = CreateConnection();
        using var psu = new RigolDp832PowerSupply("psu-01", connection);
        psu.Initialize();

        psu.SetOutputEnabled(true);
        Assert.True(psu.OutputEnabled);
        Assert.Equal(":OUTP CH1,ON\r\n", connection.Commands[connection.Commands.Count - 1]);

        psu.SetOutputEnabled(false);
        Assert.False(psu.OutputEnabled);
        Assert.Equal(":OUTP CH1,OFF\r\n", connection.Commands[connection.Commands.Count - 1]);
    }

    [Fact]
    public void SetOutputEnabled_BeforeInitialize_Throws()
    {
        var connection = CreateConnection();
        using var psu = new RigolDp832PowerSupply("psu-01", connection);

        Assert.Throws<InvalidOperationException>(() => psu.SetOutputEnabled(true));
    }

    [Fact]
    public void UpdateClock_QueriesMeasurementsAndPublishesTelemetry()
    {
        var connection = CreateConnection();
        using var bus = new TelemetryBus();
        var clock = new ManualClock(TimeSpan.FromSeconds(3));
        using var psu = new RigolDp832PowerSupply("psu-01", connection, telemetry: bus, clock: clock);
        psu.Initialize();
        psu.SetOutputEnabled(true);
        connection.EnqueueResponseLine("12.250000");
        connection.EnqueueResponseLine("0.750000");

        psu.UpdateClock();

        Assert.Equal(12.25, psu.OutputVoltage, 6);
        Assert.Equal(0.75, psu.OutputCurrent, 6);
        Assert.Equal(":MEAS:VOLT? CH1\r\n", connection.Commands[connection.Commands.Count - 2]);
        Assert.Equal(":MEAS:CURR? CH1\r\n", connection.Commands[connection.Commands.Count - 1]);

        Assert.True(bus.TryGetLatestScalar("psu-01", "psu.voltage", out double voltage, out TimeSpan voltageTimestamp));
        Assert.Equal(12.25, voltage, 6);
        Assert.Equal(TimeSpan.FromSeconds(3), voltageTimestamp);
        Assert.True(bus.TryGetLatestScalar("psu-01", "psu.current", out double current, out _));
        Assert.Equal(0.75, current, 6);
    }

    [Fact]
    public void UpdateClock_OutputDisabled_PublishesZeroWithoutQuerying()
    {
        var connection = CreateConnection();
        using var bus = new TelemetryBus();
        using var psu = new RigolDp832PowerSupply("psu-01", connection, telemetry: bus);
        psu.Initialize();
        int commandsBefore = connection.Commands.Count;

        psu.UpdateClock();

        Assert.Equal(commandsBefore, connection.Commands.Count);
        Assert.True(bus.TryGetLatestScalar("psu-01", "psu.voltage", out double voltage, out _));
        Assert.Equal(0.0, voltage);
        Assert.True(bus.TryGetLatestScalar("psu-01", "psu.current", out double current, out _));
        Assert.Equal(0.0, current);
    }

    [Fact]
    public void UpdateClock_MeasurementFailure_MarksDegradedAndThrows()
    {
        var connection = CreateConnection();
        using var psu = new RigolDp832PowerSupply("psu-01", connection);
        psu.Initialize();
        psu.SetOutputEnabled(true);

        Assert.Throws<TimeoutException>(() => psu.UpdateClock());
        Assert.Equal(DeviceHealthState.Degraded, psu.Health.State);
    }

    [Fact]
    public void UpdateClock_BeforeInitialize_Throws()
    {
        var connection = CreateConnection();
        using var psu = new RigolDp832PowerSupply("psu-01", connection);

        Assert.Throws<InvalidOperationException>(() => psu.UpdateClock());
    }

    [Fact]
    public void SelfTest_ReturnsFalseBeforeInitialize()
    {
        var connection = CreateConnection();
        using var psu = new RigolDp832PowerSupply("psu-01", connection);

        Assert.False(psu.SelfTest());
    }

    [Fact]
    public void SelfTest_ReturnsTrueWhenInstrumentResponds()
    {
        var connection = CreateConnection();
        using var psu = new RigolDp832PowerSupply("psu-01", connection);
        psu.Initialize();
        connection.EnqueueResponseLine("RIGOL TECHNOLOGIES,DP832,SN123,00.01.14");

        Assert.True(psu.SelfTest());
        Assert.Equal(DeviceHealthState.Healthy, psu.Health.State);
    }

    [Fact]
    public void Dispose_DisposesConnection()
    {
        var connection = CreateConnection();
        var psu = new RigolDp832PowerSupply("psu-01", connection);

        psu.Dispose();

        Assert.True(connection.Disposed);
        Assert.False(psu.IsInitialized);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void Config_InvalidChannel_Throws(int channel)
    {
        var connection = CreateConnection();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RigolDp832PowerSupply("psu-01", connection, new RigolDp832Config { Channel = channel }));
    }

    [Fact]
    public void Config_CurrentLimitAboveMax_Throws()
    {
        var connection = CreateConnection();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RigolDp832PowerSupply(
                "psu-01",
                connection,
                new RigolDp832Config { MaxCurrent = 1.0, CurrentLimit = 2.0 }));
    }
}
