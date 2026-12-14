using System.Text;
using HelixForge.Instruments;
using HelixForge.Testing;

namespace HelixForge.Tests.Instruments;

public class ScpiInstrumentTests
{
    [Fact]
    public void Query_WritesCrLfTerminatedCommandAndReturnsLine()
    {
        var connection = new ScriptedInstrumentConnection();
        connection.EnqueueResponseLine("RIGOL TECHNOLOGIES,DP832,SN123,00.01.14");
        using var scpi = new ScpiInstrument(connection);

        string response = scpi.Query("*IDN?");

        Assert.Equal("RIGOL TECHNOLOGIES,DP832,SN123,00.01.14", response);
        Assert.Single(connection.Writes);
        Assert.Equal("*IDN?\r\n", Encoding.ASCII.GetString(connection.Writes[0]));
    }

    [Fact]
    public void QueryDouble_ParsesInvariantNumber()
    {
        var connection = new ScriptedInstrumentConnection();
        connection.EnqueueResponseLine("5.250000");
        using var scpi = new ScpiInstrument(connection);

        double value = scpi.QueryDouble(":MEAS:VOLT? CH1");

        Assert.Equal(5.25, value, 6);
    }

    [Fact]
    public void QueryDouble_InvalidResponse_ThrowsFormatException()
    {
        var connection = new ScriptedInstrumentConnection();
        connection.EnqueueResponseLine("NOT_A_NUMBER");
        using var scpi = new ScpiInstrument(connection);

        Assert.Throws<FormatException>(() => scpi.QueryDouble(":MEAS:VOLT? CH1"));
    }

    [Fact]
    public void Query_NoResponse_ThrowsTimeoutException()
    {
        var connection = new ScriptedInstrumentConnection();
        using var scpi = new ScpiInstrument(connection, readAttempts: 2);

        Assert.Throws<TimeoutException>(() => scpi.Query("*IDN?"));
    }

    [Fact]
    public void ReadLine_SplitsBufferedLines()
    {
        var connection = new ScriptedInstrumentConnection();
        connection.EnqueueResponse("1.0\r\n2.0\r\n");
        using var scpi = new ScpiInstrument(connection);

        Assert.Equal("1.0", scpi.ReadLine());
        Assert.Equal("2.0", scpi.ReadLine());
    }

    [Fact]
    public void Send_AfterDispose_ThrowsObjectDisposedException()
    {
        var connection = new ScriptedInstrumentConnection();
        var scpi = new ScpiInstrument(connection);
        scpi.Dispose();

        Assert.Throws<ObjectDisposedException>(() => scpi.Send("*IDN?"));
    }

    [Fact]
    public void Dispose_DoesNotDisposeConnection()
    {
        var connection = new ScriptedInstrumentConnection();
        var scpi = new ScpiInstrument(connection);

        scpi.Dispose();

        Assert.False(connection.Disposed);
    }

    [Fact]
    public void Constructor_NullConnection_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new ScpiInstrument(null!));
    }

    [Fact]
    public void Constructor_InvalidReadAttempts_Throws()
    {
        var connection = new ScriptedInstrumentConnection();

        Assert.Throws<ArgumentOutOfRangeException>(() => new ScpiInstrument(connection, readAttempts: 0));
    }
}
