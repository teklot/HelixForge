using System;

namespace HelixForge;

/// <summary>
/// Executes an operation according to a <see cref="RetryPolicy"/>, waiting between
/// attempts through an injectable <see cref="IDelayStrategy"/>.
/// </summary>
public sealed class RetryRunner
{
    private readonly RetryPolicy _policy;
    private readonly IDelayStrategy _delay;
    private readonly Action<int, Exception>? _onRetry;

    /// <summary>
    /// Creates a retry runner.
    /// </summary>
    /// <param name="policy">Retry policy to apply.</param>
    /// <param name="delay">Optional delay strategy; defaults to <see cref="ThreadDelayStrategy"/>.</param>
    /// <param name="onRetry">Optional callback invoked before each retry with the failed attempt number and exception.</param>
    public RetryRunner(RetryPolicy policy, IDelayStrategy? delay = null, Action<int, Exception>? onRetry = null)
    {
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        _delay = delay ?? new ThreadDelayStrategy();
        _onRetry = onRetry;
    }

    /// <summary>
    /// Executes a function, retrying transient failures until the policy is exhausted.
    /// </summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="action">Operation to execute.</param>
    /// <returns>The first successful result.</returns>
    public T Execute<T>(Func<T> action)
    {
        if (action == null)
            throw new ArgumentNullException(nameof(action));

        int attempt = 0;
        while (true)
        {
            attempt++;
            try
            {
                return action();
            }
            catch (Exception ex)
            {
                if (attempt >= _policy.MaxAttempts)
                    throw;

                _onRetry?.Invoke(attempt, ex);
                if (_policy.Delay > TimeSpan.Zero)
                    _delay.Wait(_policy.Delay);
            }
        }
    }

    /// <summary>
    /// Executes an action, retrying transient failures until the policy is exhausted.
    /// </summary>
    /// <param name="action">Operation to execute.</param>
    public void Execute(Action action)
    {
        if (action == null)
            throw new ArgumentNullException(nameof(action));

        Execute(() =>
        {
            action();
            return true;
        });
    }
}
