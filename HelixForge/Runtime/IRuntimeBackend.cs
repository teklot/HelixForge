using System;

namespace HelixForge.Runtime;

/// <summary>
/// Execution backend driven by <see cref="RuntimeHost"/>. Simulation and hardware
/// backends implement the same contract so the control loop does not change.
/// </summary>
public interface IRuntimeBackend
{
    /// <summary>
    /// Gets the current backend time.
    /// </summary>
    TimeSpan CurrentTime { get; }

    /// <summary>
    /// Gets the fixed time step used per step.
    /// </summary>
    TimeSpan TimeStep { get; }

    /// <summary>
    /// Gets the number of steps executed so far.
    /// </summary>
    int StepCount { get; }

    /// <summary>
    /// Advances the backend by one step.
    /// </summary>
    /// <param name="deltaTime">Elapsed time for this step.</param>
    void Step(TimeSpan deltaTime);

    /// <summary>
    /// Resets backend time, step count, and all registered devices.
    /// </summary>
    void Reset();
}
