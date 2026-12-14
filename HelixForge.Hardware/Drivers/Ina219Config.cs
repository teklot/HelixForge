using System;

namespace HelixForge.Hardware.Drivers;

/// <summary>
/// Configuration for a Texas Instruments INA219 battery monitor.
/// </summary>
public sealed class Ina219Config
{
    /// <summary>Gets or sets the 7-bit I2C address. Default is 0x40.</summary>
    public int DeviceAddress { get; set; } = 0x40;

    /// <summary>Gets or sets the shunt resistor value in ohms. Default is 0.1.</summary>
    public double ShuntResistanceOhms { get; set; } = 0.1;

    /// <summary>Gets or sets the maximum expected current in amperes. Default is 3.2.</summary>
    public double MaxExpectedCurrentAmps { get; set; } = 3.2;

    /// <summary>Gets or sets the voltage mapped to an empty battery, in volts. Default is 3.0.</summary>
    public double EmptyVoltage { get; set; } = 3.0;

    /// <summary>Gets or sets the voltage mapped to a full battery, in volts. Default is 4.2.</summary>
    public double FullVoltage { get; set; } = 4.2;

    internal int SelectPga()
    {
        const double tolerance = 1e-9;
        double maxShuntVoltage = MaxExpectedCurrentAmps * ShuntResistanceOhms;
        if (maxShuntVoltage <= 0.04 + tolerance)
            return 0;
        if (maxShuntVoltage <= 0.08 + tolerance)
            return 1;
        if (maxShuntVoltage <= 0.16 + tolerance)
            return 2;
        if (maxShuntVoltage <= 0.32 + tolerance)
            return 3;

        throw new ArgumentOutOfRangeException(
            nameof(MaxExpectedCurrentAmps),
            "Max expected current times shunt resistance must not exceed 320 mV.");
    }

    internal void Validate()
    {
        if (DeviceAddress < 0x08 || DeviceAddress > 0x77)
            throw new ArgumentOutOfRangeException(nameof(DeviceAddress), "The I2C address must be a valid 7-bit address.");
        if (ShuntResistanceOhms <= 0.0)
            throw new ArgumentOutOfRangeException(nameof(ShuntResistanceOhms), "Shunt resistance must be positive.");
        if (MaxExpectedCurrentAmps <= 0.0)
            throw new ArgumentOutOfRangeException(nameof(MaxExpectedCurrentAmps), "Maximum expected current must be positive.");
        if (EmptyVoltage < 0.0)
            throw new ArgumentOutOfRangeException(nameof(EmptyVoltage), "Empty voltage must be non-negative.");
        if (FullVoltage <= EmptyVoltage)
            throw new ArgumentOutOfRangeException(nameof(FullVoltage), "Full voltage must be greater than empty voltage.");

        SelectPga();
    }
}
