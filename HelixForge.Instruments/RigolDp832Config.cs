using System;

namespace HelixForge.Instruments;

/// <summary>
/// Configuration for a Rigol DP832 (DP800 series) bench power supply driver.
/// </summary>
public sealed class RigolDp832Config
{
    /// <summary>Gets or sets the output channel, 1 through 3. Default is 1.</summary>
    public int Channel { get; set; } = 1;

    /// <summary>Gets or sets the maximum settable voltage in volts. Default is 30.0.</summary>
    public double MaxVoltage { get; set; } = 30.0;

    /// <summary>Gets or sets the maximum settable current in amperes. Default is 3.0.</summary>
    public double MaxCurrent { get; set; } = 3.0;

    /// <summary>Gets or sets the current limit programmed at initialization, in amperes. Default is 3.0.</summary>
    public double CurrentLimit { get; set; } = 3.0;

    /// <summary>Gets or sets the initial output voltage target in volts. Default is 0.0.</summary>
    public double DefaultVoltage { get; set; } = 0.0;

    internal void Validate()
    {
        if (Channel < 1 || Channel > 3)
            throw new ArgumentOutOfRangeException(nameof(Channel), "The DP832 channel must be 1, 2, or 3.");
        if (MaxVoltage <= 0.0)
            throw new ArgumentOutOfRangeException(nameof(MaxVoltage), "Maximum voltage must be positive.");
        if (MaxCurrent <= 0.0)
            throw new ArgumentOutOfRangeException(nameof(MaxCurrent), "Maximum current must be positive.");
        if (CurrentLimit <= 0.0 || CurrentLimit > MaxCurrent)
            throw new ArgumentOutOfRangeException(nameof(CurrentLimit), "Current limit must be positive and no greater than the maximum current.");
        if (DefaultVoltage < 0.0 || DefaultVoltage > MaxVoltage)
            throw new ArgumentOutOfRangeException(nameof(DefaultVoltage), "Default voltage must be within the configured range.");
    }
}
