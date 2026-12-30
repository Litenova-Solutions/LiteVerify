using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Outcomes;

namespace LiteVerify.Simulation;

/// <summary>
///     Single-threaded cooperative discrete-event scheduler driving virtual delays, randomized reordering,
///     and deterministic step-by-step execution.
/// </summary>
internal sealed class DeterministicScheduler : IDeterministicScheduler
{
    /// <summary>
    ///     Virtual clock advanced as scheduled items become due.
    /// </summary>
    private readonly SimulatedClock _clock;

    /// <summary>
    ///     Seeded PRNG used for deterministic tie-breaks and fault reordering.
    /// </summary>
    private readonly IRandomGenerator _random;

    /// <summary>
    ///     Active fault profile controlling reordering probability.
    /// </summary>
    private readonly FaultProfile _faults;

    /// <summary>
    ///     Trace sink recording executed events.
    /// </summary>
    private readonly ITraceSink _trace;

    /// <summary>
    ///     Priority queue ordered by virtual timestamp and deterministic tie-break sequence.
    /// </summary>
    private readonly PriorityQueue<ScheduledItem, ScheduledKey> _queue = new();

    /// <summary>
    ///     Monotonic insertion counter.
    /// </summary>
    private long _nextSequence;

    /// <summary>
    ///     Creates a discrete-event scheduler bound to a clock, PRNG, fault profile, and trace sink.
    /// </summary>
    /// <param name="clock">The simulated clock.</param>
    /// <param name="random">The deterministic PRNG.</param>
    /// <param name="faults">The active fault profile.</param>
    /// <param name="trace">The trace sink.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when any argument is <see langword="null" />.
    /// </exception>
    public DeterministicScheduler(
        SimulatedClock clock,
        IRandomGenerator random,
        FaultProfile faults,
        ITraceSink trace)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _random = random ?? throw new ArgumentNullException(nameof(random));
        _faults = faults ?? throw new ArgumentNullException(nameof(faults));
        _trace = trace ?? throw new ArgumentNullException(nameof(trace));
    }

    /// <inheritdoc />
    public int PendingCount => _queue.Count;

    /// <inheritdoc />
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="label" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="action" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="delay" /> is negative.
    /// </exception>
    public void ScheduleAfter(string label, TimeSpan delay, Func<CancellationToken, ValueTask> action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(action);
        if (delay < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(delay), "Scheduled delay cannot be negative.");
        }

        var dueAt = _clock.GetUtcNow().Add(delay);
        if (_faults.ReorderRate > 0.0 && _random.NextBool(_faults.ReorderRate))
        {
            dueAt = dueAt.AddMilliseconds(_random.NextInt(1, 25));
        }

        var sequence = ++_nextSequence;
        var tieBreak = _faults.ReorderRate > 0.0 ? _random.NextUInt64() : (ulong)sequence;
        _queue.Enqueue(new ScheduledItem(label, dueAt, action), new ScheduledKey(dueAt.UtcTicks, tieBreak));
    }

    /// <inheritdoc />
    public async ValueTask<bool> StepNextAsync(CancellationToken cancellationToken)
    {
        if (!_queue.TryDequeue(out var item, out _))
        {
            return false;
        }

        if (item.DueAtUtc > _clock.GetUtcNow())
        {
            _clock.AdvanceTo(item.DueAtUtc);
        }

        _trace.Record("scheduler.step", item.Label);
        await item.Action(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async ValueTask<int> RunDueAsync(CancellationToken cancellationToken)
    {
        var executed = 0;
        while (_queue.TryPeek(out var item, out _) && item.DueAtUtc <= _clock.GetUtcNow())
        {
            _ = _queue.Dequeue();
            _trace.Record("scheduler.due", item.Label);
            await item.Action(cancellationToken).ConfigureAwait(false);
            executed++;
        }

        return executed;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="maxSteps" /> is zero or negative.
    /// </exception>
    public async ValueTask<int> RunUntilIdleAsync(int maxSteps, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSteps);
        var executed = 0;
        while (executed < maxSteps && await StepNextAsync(cancellationToken).ConfigureAwait(false))
        {
            executed++;
        }

        return executed;
    }

    /// <summary>
    ///     One scheduled event in the priority queue.
    /// </summary>
    /// <param name="Label">Short diagnostic label.</param>
    /// <param name="DueAtUtc">Target virtual UTC timestamp.</param>
    /// <param name="Action">The asynchronous delegate to execute.</param>
    private readonly record struct ScheduledItem(
        string Label,
        DateTimeOffset DueAtUtc,
        Func<CancellationToken, ValueTask> Action);

    /// <summary>
    ///     Ordering key sorting primarily by UTC ticks and secondarily by deterministic tie-break.
    /// </summary>
    /// <param name="UtcTicks">Target UTC ticks.</param>
    /// <param name="TieBreak">Deterministic tie-breaking rank.</param>
    private readonly record struct ScheduledKey(long UtcTicks, ulong TieBreak) : IComparable<ScheduledKey>
    {
        /// <inheritdoc />
        public int CompareTo(ScheduledKey other)
        {
            var tickCompare = UtcTicks.CompareTo(other.UtcTicks);
            return tickCompare != 0 ? tickCompare : TieBreak.CompareTo(other.TieBreak);
        }
    }
}
