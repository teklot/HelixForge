namespace HelixForge;

/// <summary>
/// Represents a sensor device that produces data and advances
/// its internal state via time-step updates.
/// </summary>
public interface ISensor : IDevice, ITickable
{
}
