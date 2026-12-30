namespace LiteVerify.Abstractions.Determinism;

/// <summary>
///     Cooperative discrete-event scheduler driving virtual time, delayed work, and deterministic interleavings.
/// </summary>
public interface IDeterministicScheduler
{
    /// <summary>
    ///     Number of scheduled work items currently queued.
    /// </summary>
    int PendingCount { get; }

    /// <summary>
    ///     Schedules an asynchronous action to run after <paramref name="delay" /> on the simulated clock.
    /// </summary>
    /// <param name="label">A short diagnostic label describing the scheduled event.</param>
    /// <param name="delay">The non-negative virtual delay before execution.</param>
    /// <param name="action">The asynchronous work item.</param>
    void ScheduleAfter(string label, TimeSpan delay, Func<CancellationToken, ValueTask> action);

    /// <summary>
    ///     Executes the next due work item, advancing the simulated clock to its timestamp when needed.
    /// </summary>
    /// <param name="cancellationToken">Stops waiting or cancels the scheduled work item if signaled before completion.</param>
    /// <returns><see langword="true" /> when an item executed; <see langword="false" /> when the queue was empty.</returns>
    ValueTask<bool> StepNextAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Executes every work item whose scheduled instant is less than or equal to the current virtual clock.
    /// </summary>
    /// <param name="cancellationToken">Stops running remaining due items when signaled; completed items remain committed.</param>
    /// <returns>The number of work items executed.</returns>
    ValueTask<int> RunDueAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Drains the queue until empty or <paramref name="maxSteps" /> items have executed.
    /// </summary>
    /// <param name="maxSteps">Upper bound preventing unbounded re-scheduling loops.</param>
    /// <param name="cancellationToken">Stops draining the queue when signaled; previously executed items remain committed.</param>
    /// <returns>The number of work items executed.</returns>
    ValueTask<int> RunUntilIdleAsync(int maxSteps, CancellationToken cancellationToken);
}
