using System.Diagnostics;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Determinism;

namespace LiteVerify.Abstractions.Concurrency;

/// <summary>
///     Synchronized concurrency helpers releasing multiple participants simultaneously to expose real lock,
///     optimistic-concurrency, and unique-constraint races.
/// </summary>
/// <remarks>
///     Use <see cref="RaceAsync{TResult}(int, Func{int, CancellationToken, ValueTask{TResult}}, CancellationToken)" />
///     inside boundary tests (such as <see cref="Fixtures.IsolationMode.ClonedDatabase" /> checks) where each
///     participant opens its own connection and contends on the same database row or unique constraint.
/// </remarks>
public static class Verify
{
    /// <summary>
    ///     Holds <paramref name="participants" /> concurrent invocations on a shared start gate and releases
    ///     all of them simultaneously once every participant has reached the barrier.
    /// </summary>
    /// <typeparam name="TResult">The result type produced by each participant.</typeparam>
    /// <param name="participants">The number of concurrent participants (at least 2).</param>
    /// <param name="action">The delegate receiving the zero-based participant index and cancellation token.</param>
    /// <param name="cancellationToken">Cancels waiting on the barrier or executing the participants.</param>
    /// <returns>The results of all participants ordered by participant index.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="participants" /> is less than 2.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="action" /> is <see langword="null" />.
    /// </exception>
    public static async ValueTask<IReadOnlyList<TResult>> RaceAsync<TResult>(
        int participants,
        Func<int, CancellationToken, ValueTask<TResult>> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(participants, 2);
        ArgumentNullException.ThrowIfNull(action);

        var remaining = participants;
        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = new Task<TResult>[participants];

        for (var i = 0; i < participants; i++)
        {
            var participantIndex = i;
            tasks[i] = Task.Run(
                async () =>
                {
                    if (Interlocked.Decrement(ref remaining) == 0)
                    {
                        startGate.TrySetResult();
                    }

                    await startGate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                    return await action(participantIndex, cancellationToken).ConfigureAwait(false);
                },
                cancellationToken);
        }

        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        return results;
    }

    /// <summary>
    ///     Releases two heterogeneous asynchronous operations simultaneously and returns both results.
    /// </summary>
    /// <typeparam name="TFirst">First result type.</typeparam>
    /// <typeparam name="TSecond">Second result type.</typeparam>
    /// <param name="first">First concurrent delegate.</param>
    /// <param name="second">Second concurrent delegate.</param>
    /// <param name="cancellationToken">Cancels waiting on the barrier or executing the participants.</param>
    /// <returns>A tuple containing both outcomes.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="first" /> or <paramref name="second" /> is <see langword="null" />.
    /// </exception>
    public static async ValueTask<(TFirst First, TSecond Second)> RaceAsync<TFirst, TSecond>(
        Func<CancellationToken, ValueTask<TFirst>> first,
        Func<CancellationToken, ValueTask<TSecond>> second,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        var remaining = 2;
        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var firstTask = Task.Run(
            async () =>
            {
                if (Interlocked.Decrement(ref remaining) == 0)
                {
                    startGate.TrySetResult();
                }

                await startGate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                return await first(cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);

        var secondTask = Task.Run(
            async () =>
            {
                if (Interlocked.Decrement(ref remaining) == 0)
                {
                    startGate.TrySetResult();
                }

                await startGate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                return await second(cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);

        await Task.WhenAll(firstTask, secondTask).ConfigureAwait(false);
        return (await firstTask.ConfigureAwait(false), await secondTask.ConfigureAwait(false));
    }

    /// <summary>
    ///     Waits until <paramref name="condition" /> returns <see langword="true" /> or <paramref name="timeout" />
    ///     elapses, advancing <paramref name="clock" /> deterministically when a <see cref="SimulatedClock" /> is
    ///     supplied so timer-driven background loops settle without wall-clock sleeps.
    /// </summary>
    /// <param name="condition">Asynchronous predicate evaluated repeatedly until satisfied.</param>
    /// <param name="timeout">Maximum virtual or wall-clock duration to wait.</param>
    /// <param name="clock">Optional clock; when a <see cref="SimulatedClock" />, virtual time advances in deterministic steps.</param>
    /// <param name="pollInterval">Step size between checks. Defaults to 10 milliseconds.</param>
    /// <param name="because">Optional diagnostic message reported if the condition never becomes true.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>Completes when <paramref name="condition" /> returns <see langword="true" />.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="condition" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="timeout" /> is negative or <paramref name="pollInterval" /> is zero or negative.
    /// </exception>
    /// <exception cref="AssertionException">Thrown when <paramref name="timeout" /> elapses before the condition holds.</exception>
    [AssertionMethod]
    public static async ValueTask WaitUntilAsync(
        Func<CancellationToken, ValueTask<bool>> condition,
        TimeSpan timeout,
        TimeProvider? clock = null,
        TimeSpan? pollInterval = null,
        string? because = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero);

        var step = pollInterval ?? TimeSpan.FromMilliseconds(10);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(step, TimeSpan.Zero);

        if (await condition(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        if (clock is SimulatedClock simulatedClock)
        {
            var elapsed = TimeSpan.Zero;
            while (elapsed < timeout)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var delta = timeout - elapsed < step ? timeout - elapsed : step;
                simulatedClock.Advance(delta);
                elapsed += delta;
                await Task.Yield();
                if (await condition(cancellationToken).ConfigureAwait(false))
                {
                    return;
                }
            }

            throw new AssertionException(new AssertionFailure
            {
                Expression = "Verify.WaitUntilAsync",
                Message = because ?? $"Condition was not satisfied within {timeout.TotalMilliseconds:F0} ms of virtual time.",
                Actual = "False",
                Expected = "True",
            });
        }

        var startTimestamp = Stopwatch.GetTimestamp();
        TimeSpan elapsedTime;
        while ((elapsedTime = Stopwatch.GetElapsedTime(startTimestamp)) < timeout)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var remaining = timeout - elapsedTime;
            var delay = remaining < step ? remaining : step;
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }

            if (await condition(cancellationToken).ConfigureAwait(false))
            {
                return;
            }
        }

        throw new AssertionException(new AssertionFailure
        {
            Expression = "Verify.WaitUntilAsync",
            Message = because ?? $"Condition was not satisfied within {timeout.TotalMilliseconds:F0} ms.",
            Actual = "False",
            Expected = "True",
        });
    }

    /// <summary>
    ///     Synchronous predicate overload of <see cref="WaitUntilAsync(Func{CancellationToken, ValueTask{bool}}, TimeSpan, TimeProvider?, TimeSpan?, string?, CancellationToken)" />.
    /// </summary>
    /// <param name="condition">Synchronous predicate evaluated until satisfied.</param>
    /// <param name="timeout">Maximum virtual or wall-clock duration to wait.</param>
    /// <param name="clock">Optional virtual or system clock.</param>
    /// <param name="pollInterval">Step size between checks. Defaults to 10 milliseconds.</param>
    /// <param name="because">Optional diagnostic message reported on timeout.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>Completes when <paramref name="condition" /> returns <see langword="true" />.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="condition" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="timeout" /> is negative or <paramref name="pollInterval" /> is zero or negative.
    /// </exception>
    /// <exception cref="AssertionException">Thrown when <paramref name="timeout" /> elapses before the condition holds.</exception>
    [AssertionMethod]
    public static ValueTask WaitUntilAsync(
        Func<bool> condition,
        TimeSpan timeout,
        TimeProvider? clock = null,
        TimeSpan? pollInterval = null,
        string? because = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return WaitUntilAsync(_ => ValueTask.FromResult(condition()), timeout, clock, pollInterval, because, cancellationToken);
    }
}
