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
}
