using System;

namespace HelixForge.Hardware.Drivers;

/// <summary>
/// Configuration for one servo channel driven by a PCA9685 controller.
/// </summary>
public sealed class Pca9685ServoConfig
{
    /// <summary>Gets or sets the PCA9685 channel, 0 through 15. Default is 0.</summary>
    public int Channel { get; set; }

    /// <summary>Gets or sets the minimum mechanical angle in degrees. Default is 0.</summary>
    public double MinAngle { get; set; } = 0.0;

    /// <summary>Gets or sets the maximum mechanical angle in degrees. Default is 180.</summary>
    public double MaxAngle { get; set; } = 180.0;

    /// <summary>Gets or sets the initial angle in degrees. Default is 90.</summary>
    public double InitialAngle { get; set; } = 90.0;

    /// <summary>Gets or sets the maximum travel rate in degrees per second. Default is 180.</summary>
    public double SlewRate { get; set; } = 180.0;

    /// <summary>Gets or sets the pulse width at <see cref="MinAngle"/> in microseconds. Default is 500.</summary>
    public double MinPulseMicroseconds { get; set; } = 500.0;

    /// <summary>Gets or sets the pulse width at <see cref="MaxAngle"/> in microseconds. Default is 2500.</summary>
    public double MaxPulseMicroseconds { get; set; } = 2500.0;

    internal void Validate()
    {
        if (Channel < 0 || Channel > 15)
            throw new ArgumentOutOfRangeException(nameof(Channel), "The PCA9685 channel must be between 0 and 15.");
        if (MinAngle >= MaxAngle)
            throw new ArgumentOutOfRangeException(nameof(MaxAngle), "Maximum angle must be greater than minimum angle.");
        if (InitialAngle < MinAngle || InitialAngle > MaxAngle)
            throw new ArgumentOutOfRangeException(nameof(InitialAngle), "Initial angle must be within the configured range.");
        if (SlewRate <= 0.0)
            throw new ArgumentOutOfRangeException(nameof(SlewRate), "Slew rate must be positive.");
        if (MinPulseMicroseconds < 0.0)
            throw new ArgumentOutOfRangeException(nameof(MinPulseMicroseconds), "Minimum pulse width must be non-negative.");
        if (MaxPulseMicroseconds <= MinPulseMicroseconds)
            throw new ArgumentOutOfRangeException(nameof(MaxPulseMicroseconds), "Maximum pulse width must be greater than minimum pulse width.");
    }
}
