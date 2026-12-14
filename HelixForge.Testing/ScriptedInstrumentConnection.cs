using System;
using System.Collections.Generic;
using System.Text;
using HelixForge.Instruments;

namespace HelixForge.Testing;

/// <summary>
/// Scripted <see cref="IInstrumentStreamConnection"/> for instrument driver tests.
/// Writes are recorded, and queued responses are returned from <see cref="ReadAvailable"/>.
/// </summary>
public sealed class ScriptedInstrumentConnection : IInstrumentStreamConnection
{
    private readonly Queue<byte> _responses = new Queue<byte>();
    private readonly List<byte[]> _writes = new List<byte[]>();
    private readonly List<string> _commands = new List<string>();

    /// <inheritdoc />
    public bool IsOpen { get; private set; } = true;

    /// <summary>Gets a value indicating whether the connection has been disposed.</summary>
    public bool Disposed { get; private set; }

    /// <summary>Gets the raw byte arrays written since the connection was created.</summary>
    public IReadOnlyList<byte[]> Writes => _writes;

    /// <summary>Gets the ASCII command text written since the connection was created.</summary>
    public IReadOnlyList<string> Commands => _commands;

    /// <summary>Closes the connection so subsequent writes fail.</summary>
    public void Close() => IsOpen = false;

    /// <summary>Queues ASCII response bytes for the next read.</summary>
    /// <param name="text">Response text to enqueue.</param>
    public void EnqueueResponse(string text) => EnqueueResponse(Encoding.ASCII.GetBytes(text));

    /// <summary>Queues a CRLF-terminated ASCII response for the next read.</summary>
    /// <param name="text">Response text to enqueue without a terminator.</param>
    public void EnqueueResponseLine(string text) => EnqueueResponse(text + "\r\n");

    /// <summary>Queues response bytes for the next read.</summary>
    /// <param name="bytes">Response bytes to enqueue.</param>
    public void EnqueueResponse(byte[] bytes)
    {
        if (bytes == null)
            throw new ArgumentNullException(nameof(bytes));

        foreach (byte value in bytes)
            _responses.Enqueue(value);
    }

    /// <inheritdoc />
    public void Write(byte[] bytes)
    {
        if (bytes == null)
            throw new ArgumentNullException(nameof(bytes));
        if (!IsOpen)
            throw new InvalidOperationException("The scripted instrument connection is closed.");

        _writes.Add((byte[])bytes.Clone());
        _commands.Add(Encoding.ASCII.GetString(bytes));
    }

    /// <inheritdoc />
    public byte[] ReadAvailable()
    {
        byte[] data = _responses.ToArray();
        _responses.Clear();
        return data;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        IsOpen = false;
        Disposed = true;
    }
}
