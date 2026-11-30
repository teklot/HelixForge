using System;
using HelixForge.Hardware.Transports;

namespace HelixForge.Tests.Hardware;

public class I2cScanTests
{
    [Fact]
    public void Scan_ReturnsOnlyRespondingAddressesInAscendingOrder()
    {
        var bus = new SelectiveI2cBus(0x10, 0x3C, 0x68);

        IReadOnlyList<int> found = bus.Scan(0x08, 0x77);

        Assert.Equal(new[] { 0x10, 0x3C, 0x68 }, found);
    }

    [Fact]
    public void Scan_DisposesEveryProbedDevice()
    {
        var bus = new SelectiveI2cBus(0x68);

        bus.Scan(0x60, 0x6F);

        Assert.Equal(16, bus.ProbedAddresses.Count);
        Assert.Single(bus.OpenedDevices);
        Assert.All(bus.OpenedDevices, device => Assert.True(device.Disposed));
    }

    [Fact]
    public void Scan_DefaultRangeProbesEveryUsableAddress()
    {
        var bus = new SelectiveI2cBus();

        bus.Scan();

        Assert.Equal(II2cBusExtensions.LastAddress - II2cBusExtensions.FirstAddress + 1, bus.ProbedAddresses.Count);
        Assert.Equal(II2cBusExtensions.FirstAddress, bus.ProbedAddresses[0]);
        Assert.Equal(II2cBusExtensions.LastAddress, bus.ProbedAddresses[^1]);
    }

    [Fact]
    public void Scan_EmptyBus_ReturnsEmptyList()
    {
        var bus = new SelectiveI2cBus();

        Assert.Empty(bus.Scan(0x20, 0x2F));
    }

    [Fact]
    public void Scan_FirstAddressAfterLast_Throws()
    {
        var bus = new SelectiveI2cBus();

        Assert.Throws<ArgumentOutOfRangeException>(() => bus.Scan(0x70, 0x60));
    }

    [Theory]
    [InlineData(-1, 0x77)]
    [InlineData(0x08, 0x80)]
    public void Scan_AddressOutsideSevenBitRange_Throws(int first, int last)
    {
        var bus = new SelectiveI2cBus();

        Assert.Throws<ArgumentOutOfRangeException>(() => bus.Scan(first, last));
    }

    [Fact]
    public void Scan_NullBus_Throws()
    {
        II2cBus? bus = null;

        Assert.Throws<ArgumentNullException>(() => bus!.Scan());
    }

    private sealed class SelectiveI2cBus : II2cBus
    {
        private readonly HashSet<int> _addresses;

        public SelectiveI2cBus(params int[] addresses)
        {
            _addresses = new HashSet<int>(addresses);
        }

        public List<int> ProbedAddresses { get; } = new List<int>();

        public List<ScanDevice> OpenedDevices { get; } = new List<ScanDevice>();

        public II2cDevice OpenDevice(int deviceAddress)
        {
            ProbedAddresses.Add(deviceAddress);

            if (!_addresses.Contains(deviceAddress))
                throw new InvalidOperationException($"No device acknowledged at 0x{deviceAddress:X2}.");

            var device = new ScanDevice(deviceAddress);
            OpenedDevices.Add(device);
            return device;
        }

        public void Dispose()
        {
        }
    }

    private sealed class ScanDevice : II2cDevice
    {
        public ScanDevice(int deviceAddress)
        {
            DeviceAddress = deviceAddress;
        }

        public int DeviceAddress { get; }

        public bool Disposed { get; private set; }

        public void Read(Span<byte> buffer)
        {
        }

        public void Write(ReadOnlySpan<byte> buffer)
        {
        }

        public void WriteRead(ReadOnlySpan<byte> writeBuffer, Span<byte> readBuffer)
        {
        }

        public void Dispose()
        {
            Disposed = true;
        }
    }
}
