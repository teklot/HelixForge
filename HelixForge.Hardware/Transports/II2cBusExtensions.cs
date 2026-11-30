using System;
using System.Collections.Generic;

namespace HelixForge.Hardware.Transports;

/// <summary>
/// Convenience helpers for <see cref="II2cBus"/>.
/// </summary>
public static class II2cBusExtensions
{
    /// <summary>First 7-bit address probed by <see cref="Scan"/>.</summary>
    public const int FirstAddress = 0x08;

    /// <summary>Last 7-bit address probed by <see cref="Scan"/>.</summary>
    public const int LastAddress = 0x77;

    /// <summary>
    /// Probes a range of 7-bit addresses and returns those that acknowledge.
    /// Each probe device is disposed immediately after the attempt.
    /// </summary>
    /// <param name="bus">Bus to scan.</param>
    /// <param name="firstAddress">First address to probe. Defaults to <see cref="FirstAddress"/>.</param>
    /// <param name="lastAddress">Last address to probe. Defaults to <see cref="LastAddress"/>.</param>
    /// <returns>Addresses that responded, in ascending order.</returns>
    public static IReadOnlyList<int> Scan(
        this II2cBus bus,
        int firstAddress = FirstAddress,
        int lastAddress = LastAddress)
    {
        if (bus == null)
            throw new ArgumentNullException(nameof(bus));
        if (firstAddress < 0 || firstAddress > 0x7F)
            throw new ArgumentOutOfRangeException(nameof(firstAddress), "Address must be a 7-bit value.");
        if (lastAddress < 0 || lastAddress > 0x7F)
            throw new ArgumentOutOfRangeException(nameof(lastAddress), "Address must be a 7-bit value.");
        if (lastAddress < firstAddress)
            throw new ArgumentOutOfRangeException(nameof(lastAddress), "Last address must not precede first address.");

        var found = new List<int>();
        for (int address = firstAddress; address <= lastAddress; address++)
        {
            try
            {
                using (II2cDevice device = bus.OpenDevice(address))
                {
                    found.Add(address);
                }
            }
            catch
            {
                // No device acknowledged at this address.
            }
        }

        return found;
    }
}
