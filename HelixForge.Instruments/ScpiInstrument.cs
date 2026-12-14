using System;
using System.Globalization;
using System.Text;

namespace HelixForge.Instruments;

/// <summary>
/// Thin, device-scoped SCPI command/response helper over an
/// <see cref="IInstrumentStreamConnection"/>. Handles ASCII framing and invariant
/// numeric parsing only; it does not implement a command tree, transport
/// discovery, reconnect, or IEEE-488.2 block decoding. Those concerns belong to
/// the host connection or to SignalFlux.
/// </summary>
/// <remarks>
/// The host connection is responsible for making a query response available from
/// <see cref="IInstrumentStreamConnection.ReadAvailable"/>. Queries pump that method
/// up to <see cref="ReadAttempts"/> times and fail with <see cref="TimeoutException"/>
/// when no complete line arrives. The helper does not dispose the connection.
/// </remarks>
public sealed class ScpiInstrument : IDisposable
{
    private readonly IInstrumentStreamConnection _connection;
    private readonly StringBuilder _pending = new StringBuilder();
    private bool _disposed;

    /// <summary>
    /// Creates a SCPI helper over a connection.
    /// </summary>
    /// <param name="connection">Byte-stream connection to the instrument.</param>
    /// <param name="readAttempts">Maximum number of non-blocking reads performed while waiting for a response line.</param>
    public ScpiInstrument(IInstrumentStreamConnection connection, int readAttempts = 32)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        if (readAttempts < 1)
            throw new ArgumentOutOfRangeException(nameof(readAttempts), "Read attempts must be at least 1.");

        ReadAttempts = readAttempts;
    }

    /// <summary>Gets the maximum number of non-blocking reads performed while waiting for a response line.</summary>
    public int ReadAttempts { get; }

    /// <summary>Gets a value indicating whether the underlying connection is open and this helper is not disposed.</summary>
    public bool IsOpen => !_disposed && _connection.IsOpen;

    /// <summary>
    /// Writes a command terminated with CRLF.
    /// </summary>
    /// <param name="command">Command text without a terminator.</param>
    /// <exception cref="ArgumentNullException">Thrown when command is null.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the helper has been disposed.</exception>
    public void Send(string command)
    {
        if (command == null)
            throw new ArgumentNullException(nameof(command));
        ThrowIfDisposed();

        _connection.Write(Encoding.ASCII.GetBytes(command + "\r\n"));
    }

    /// <summary>
    /// Reads the next CRLF-terminated response line without blocking indefinitely.
    /// </summary>
    /// <returns>The response text without its terminator.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the helper has been disposed.</exception>
    /// <exception cref="TimeoutException">Thrown when no complete response line becomes available.</exception>
    public string ReadLine()
    {
        ThrowIfDisposed();

        for (int attempt = 0; attempt < ReadAttempts; attempt++)
        {
            byte[] available = _connection.ReadAvailable();
            if (available != null && available.Length > 0)
                _pending.Append(Encoding.ASCII.GetString(available));

            if (TryConsumeLine(out string line))
                return line;
        }

        throw new TimeoutException("No complete SCPI response line was available from the instrument connection.");
    }

    /// <summary>
    /// Sends a query and returns the next response line.
    /// </summary>
    /// <param name="command">Query text without a terminator.</param>
    /// <returns>The response text without its terminator.</returns>
    public string Query(string command)
    {
        Send(command);
        return ReadLine();
    }

    /// <summary>
    /// Sends a query and parses the response as an invariant-culture number.
    /// </summary>
    /// <param name="command">Query text without a terminator.</param>
    /// <returns>The parsed numeric value.</returns>
    /// <exception cref="FormatException">Thrown when the response is not a number.</exception>
    public double QueryDouble(string command)
    {
        string response = Query(command);
        if (!double.TryParse(
                response.Trim(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out double value))
        {
            throw new FormatException($"SCPI response '{response}' for '{command}' was not a number.");
        }

        return value;
    }

    /// <summary>
    /// Discards any buffered response text.
    /// </summary>
    public void ClearBuffer() => _pending.Clear();

    private bool TryConsumeLine(out string line)
    {
        string buffered = _pending.ToString();
        int newline = buffered.IndexOf('\n');
        if (newline < 0)
        {
            line = string.Empty;
            return false;
        }

        int length = newline;
        if (length > 0 && buffered[length - 1] == '\r')
            length--;

        line = buffered.Substring(0, length);
        _pending.Remove(0, newline + 1);
        return true;
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(ScpiInstrument));
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _disposed = true;
        _pending.Clear();
    }
}
