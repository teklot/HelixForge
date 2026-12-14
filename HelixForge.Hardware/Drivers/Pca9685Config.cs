using System;

namespace HelixForge.Hardware.Drivers;

/// <summary>
/// Configuration for a PCA9685 16-channel PWM controller.
/// </summary>
public sealed class Pca9685Config
{
    /// <summary>Gets or sets the 7-bit I2C address. Default is 0x40.</summary>
    public int DeviceAddress { get; set; } = 0x40;

    /// <summary>Gets or sets the PWM frequency in hertz. Default is 50.</summary>
    public double FrequencyHz { get; set; } = 50.0;

    /// <summary>Gets or sets the controller oscillator frequency in hertz. Default is 25 MHz.</summary>
    public double OscillatorFrequencyHz { get; set; } = 25_000_000.0;

    internal int ComputePrescale()
    {
        if (DeviceAddress < 0x08 || DeviceAddress > 0x77)
            throw new ArgumentOutOfRangeException(nameof(DeviceAddress), "The I2C address must be a valid 7-bit address.");
        if (FrequencyHz <= 0.0)
            throw new ArgumentOutOfRangeException(nameof(FrequencyHz), "Frequency must be positive.");
        if (OscillatorFrequencyHz <= 0.0)
            throw new ArgumentOutOfRangeException(nameof(OscillatorFrequencyHz), "Oscillator frequency must be positive.");

        int prescale = (int)Math.Round(OscillatorFrequencyHz / (4096.0 * FrequencyHz)) - 1;
        if (prescale < 3 || prescale > 255)
            throw new ArgumentOutOfRangeException(nameof(FrequencyHz), "The frequency is outside the PCA9685 prescale range.");

        return prescale;
    }
}
