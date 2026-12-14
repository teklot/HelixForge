using System;

namespace HelixForge.Hardware.Drivers;

/// <summary>
/// Configuration for a Bosch BME280/BMP280 barometer driver.
/// </summary>
public sealed class Bme280Config
{
    /// <summary>Gets or sets the 7-bit I2C address. Default is 0x76.</summary>
    public int DeviceAddress { get; set; } = 0x76;

    /// <summary>Gets or sets the sea-level reference pressure in hPa used to derive altitude. Default is 1013.25.</summary>
    public double SeaLevelPressureHpa { get; set; } = 1013.25;

    /// <summary>Gets or sets a value indicating whether BMP280 chip ID 0x58 is accepted. Default is true.</summary>
    public bool AllowBmp280 { get; set; } = true;

    internal void Validate()
    {
        if (DeviceAddress < 0x08 || DeviceAddress > 0x77)
            throw new ArgumentOutOfRangeException(nameof(DeviceAddress), "The I2C address must be a valid 7-bit address.");
        if (SeaLevelPressureHpa <= 0.0)
            throw new ArgumentOutOfRangeException(nameof(SeaLevelPressureHpa), "Sea-level pressure must be positive.");
    }
}
