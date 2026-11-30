using System;

namespace HelixForge;

/// <summary>
/// Represents a motor or ESC actuator that accepts throttle commands.
/// </summary>
public interface IMotorDevice : IActuator
{
    /// <summary>
    /// Gets the current throttle setting (0.0 to 1.0).
    /// </summary>
    double Throttle { get; }

    /// <summary>
    /// Gets whether the motor is armed and accepting throttle commands.
    /// </summary>
    bool IsArmed { get; }

    /// <summary>
    /// Arms the motor so it accepts throttle commands.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the device is not initialized.</exception>
    void Arm();

    /// <summary>
    /// Disarms the motor, stops it, and rejects further throttle commands until armed again.
    /// </summary>
    void Disarm();

    /// <summary>
    /// Sets the throttle level for this motor.
    /// </summary>
    /// <param name="normalizedThrottle">Throttle value clamped to [0.0, 1.0].</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="normalizedThrottle"/> is outside [0.0, 1.0].
    /// </exception>
    /// <exception cref="InvalidOperationException">Thrown when the motor is not initialized or not armed.</exception>
    void SetThrottle(double normalizedThrottle);
}
