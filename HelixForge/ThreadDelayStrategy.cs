using System;
using System.Threading;

namespace HelixForge;

/// <summary>
/// Default <see cref="IDelayStrategy"/> that blocks the current thread.
/// </summary>
public sealed class ThreadDelayStrategy : IDelayStrategy
{
    /// <inheritdoc />
    public void Wait(TimeSpan duration)
    {
        if (duration > TimeSpan.Zero)
            Thread.Sleep(duration);
    }
}
