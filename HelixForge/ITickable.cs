using System;

namespace HelixForge;

/// <summary>
/// Represents a device whose internal state advances with time. Sensors and
/// stateful actuators are tickable so a runtime backend can drive them on a
/// deterministic update schedule.
/// </summary>
public interface ITickable
{
    /// <summary>
    /// Advances the device's internal state by the specified elapsed time.
    /// </summary>
    /// <param name="deltaTime">The elapsed time since the device's previous update.</param>
    void Update(TimeSpan deltaTime);
}
