using System.Runtime.ExceptionServices;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Execution;
using LiteVerify.Abstractions.Outcomes;
using LiteVerify.Randomness;

namespace LiteVerify.Simulation;

/// <summary>
///     Deterministic action-space state-machine runner with automatic delta-debugging (<c>ddmin</c>) shrinking
///     that reduces a failing multi-step universe to a minimal causal step sequence.
/// </summary>
/// <remarks>
///     Each run builds a seeded plan of up to <see cref="SimulationContext.MaxSteps" /> transitions, invokes
///     <c>createInitialState</c> for clean replay isolation, and evaluates every registered
///     <see cref="StateInvariant{TState}" /> after each transition. When a transition or invariant fails, the
///     runner minimizes the failing step prefix and throws <see cref="SimulationFalsifiedException" /> containing
///     the exact seed and shrunk trace.
/// </remarks>
/// <typeparam name="TState">The simulated state type.</typeparam>
/// <example>
///     <code>
///     var machine = new StateMachine&lt;List&lt;int&gt;&gt;(
///         createInitialState: () =&gt; [],
///         actions:
///         [
///             new StateAction&lt;List&lt;int&gt;&gt;(
///                 "add",
///                 (state, ctx, _) =&gt;
///                 {
///                     state.Add(ctx.Random.NextInt(1, 10));
///                     return ValueTask.CompletedTask;
///                 }),
///         ],
///         invariants:
///         [
///             new StateInvariant&lt;List&lt;int&gt;&gt;("non-negative", state =&gt; Expect.That(state.Count).IsAtLeast(0)),
///         ]);
///
///     await machine.RunAsync(simulation, cancellationToken);
///     </code>
/// </example>
public sealed class StateMachine<TState>
{
    /// <summary>
    ///     Maximum delta-debugging replay evaluations before returning the shortest trace found so far.
    /// </summary>
    private const int MaximumDeltaShrinkEvaluations = 128;

    /// <summary>
    ///     Fixed epoch used when replaying shrunk candidate sequences deterministically.
    /// </summary>
    private static readonly DateTimeOffset ReplayEpochUtc = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    ///     Factory constructing a fresh initial state for each run and each shrink replay.
    /// </summary>
    private readonly Func<TState> _createInitialState;

    /// <summary>
    ///     Available state transitions.
    /// </summary>
    private readonly IReadOnlyList<StateAction<TState>> _actions;

    /// <summary>
    ///     Invariants checked after every executed step.
    /// </summary>
    private readonly IReadOnlyList<StateInvariant<TState>> _invariants;

    /// <summary>
    ///     Creates a state-machine runner over an initial-state factory, action space, and invariant set.
    /// </summary>
    /// <param name="createInitialState">Creates a clean initial state for each run and shrink replay.</param>
    /// <param name="actions">The non-empty action space explored during simulation.</param>
    /// <param name="invariants">The non-empty set of invariants verified after every step.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="createInitialState" />, <paramref name="actions" />, or
    ///     <paramref name="invariants" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="actions" /> or <paramref name="invariants" /> is empty.
    /// </exception>
    public StateMachine(
        Func<TState> createInitialState,
        IReadOnlyList<StateAction<TState>> actions,
        IReadOnlyList<StateInvariant<TState>> invariants)
    {
        _createInitialState = createInitialState ?? throw new ArgumentNullException(nameof(createInitialState));
        _actions = actions ?? throw new ArgumentNullException(nameof(actions));
        _invariants = invariants ?? throw new ArgumentNullException(nameof(invariants));

        if (_actions.Count == 0)
        {
            throw new ArgumentException("At least one state action is required.", nameof(actions));
        }

        if (_invariants.Count == 0)
        {
            throw new ArgumentException("At least one state invariant is required.", nameof(invariants));
        }
    }

    /// <summary>
    ///     Executes up to <see cref="SimulationContext.MaxSteps" /> deterministic steps, verifying every
    ///     invariant after every step.
    /// </summary>
    /// <remarks>
    ///     On failure, the runner applies delta-debugging shrinking against the failing prefix and throws
    ///     <see cref="SimulationFalsifiedException" /> carrying the minimal causal trace and replay seed.
    /// </remarks>
    /// <param name="simulation">The active simulation context.</param>
    /// <param name="cancellationToken">Stops simulation or shrinking when signaled.</param>
    /// <returns>Completes once all planned steps and invariants pass.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="simulation" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="SimulationFalsifiedException">
    ///     Thrown when any action or invariant fails during execution.
    /// </exception>
    public async ValueTask RunAsync(SimulationContext simulation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(simulation);

        var stepPlan = new List<PlannedStep>(simulation.MaxSteps);
        for (var i = 0; i < simulation.MaxSteps; i++)
        {
            var actionIndex = simulation.Random.NextInt(0, _actions.Count);
            var stepSeed = simulation.Seed.Derive((ulong)(i + 1));
            stepPlan.Add(new PlannedStep(actionIndex, stepSeed));
        }

        var (failure, executedSteps, _) = await ReplaySequenceAsync(
                stepPlan,
                simulation.Seed,
                simulation.Faults,
                simulation.RunIndex,
                cancellationToken)
            .ConfigureAwait(false);

        if (failure is null)
        {
            return;
        }

        if (failure is TestSkippedException)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }

        // Truncate to the prefix that actually triggered the failure, then delta-shrink individual/chunk steps.
        var failingPrefix = stepPlan.GetRange(0, Math.Max(1, executedSteps));
        var (minimalSequence, minimalFailure, minimalTrace, shrinkSteps) = await DeltaShrinkAsync(
                failingPrefix,
                failure,
                simulation.Seed,
                simulation.Faults,
                simulation.RunIndex,
                cancellationToken)
            .ConfigureAwait(false);

        throw new SimulationFalsifiedException(
            seed: simulation.Seed,
            message: $"StateMachine falsified (shrunk {executedSteps} -> {minimalSequence.Count} steps): {minimalFailure.Message}",
            originalSteps: executedSteps,
            shrinkSteps: shrinkSteps,
            minimalTrace: minimalTrace,
            innerException: minimalFailure);
    }

    /// <summary>
    ///     Minimizes <paramref name="failingSequence" /> via <c>ddmin</c> chunk removal followed by single-step removal.
    /// </summary>
    /// <param name="failingSequence">The initial failing step prefix.</param>
    /// <param name="initialFailure">The initial thrown failure.</param>
    /// <param name="rootSeed">The universe seed.</param>
    /// <param name="faults">The active fault profile.</param>
    /// <param name="runIndex">The universe run index.</param>
    /// <param name="cancellationToken">Cancels shrinking.</param>
    /// <returns>The minimal failing sequence, exception, formatted trace, and shrink attempt count.</returns>
    private async ValueTask<(List<PlannedStep> Sequence, Exception Failure, IReadOnlyList<string> Trace, int Attempts)> DeltaShrinkAsync(
        List<PlannedStep> failingSequence,
        Exception initialFailure,
        Seed rootSeed,
        FaultProfile faults,
        int runIndex,
        CancellationToken cancellationToken)
    {
        var best = failingSequence;
        var bestFailure = initialFailure;
        var attempts = 0;
        var granularity = 2;

        while (best.Count > 1 && attempts < MaximumDeltaShrinkEvaluations)
        {
            var chunkSize = Math.Max(1, best.Count / granularity);
            var reduced = false;

            for (var start = 0; start < best.Count && attempts < MaximumDeltaShrinkEvaluations; start += chunkSize)
            {
                var length = Math.Min(chunkSize, best.Count - start);
                var candidate = new List<PlannedStep>(best.Count - length);
                for (var i = 0; i < best.Count; i++)
                {
                    if (i < start || i >= start + length)
                    {
                        candidate.Add(best[i]);
                    }
                }

                if (candidate.Count == 0)
                {
                    continue;
                }

                attempts++;
                var (candidateFailure, executedCount, _) = await ReplaySequenceAsync(
                        candidate,
                        rootSeed,
                        faults,
                        runIndex,
                        cancellationToken)
                    .ConfigureAwait(false);

                if (candidateFailure is not null)
                {
                    best = candidate.GetRange(0, Math.Max(1, executedCount));
                    bestFailure = candidateFailure;
                    granularity = Math.Max(2, granularity - 1);
                    reduced = true;
                    break;
                }
            }

            if (!reduced)
            {
                if (granularity >= best.Count)
                {
                    break;
                }

                granularity = Math.Min(best.Count, granularity * 2);
            }
        }

        // Capture the clean formatted trace of the final minimal reproducer.
        var (finalFailure, _, finalTrace) = await ReplaySequenceAsync(
                best,
                rootSeed,
                faults,
                runIndex,
                cancellationToken)
            .ConfigureAwait(false);

        return (best, finalFailure ?? bestFailure, finalTrace, attempts);
    }

    /// <summary>
    ///     Replays a planned step sequence from a fresh initial state and checks every invariant after each step.
    /// </summary>
    /// <param name="sequence">The planned steps to replay.</param>
    /// <param name="rootSeed">The universe seed.</param>
    /// <param name="faults">The fault profile.</param>
    /// <param name="runIndex">The run index.</param>
    /// <param name="cancellationToken">Cancels replay.</param>
    /// <returns>Any failure exception, how many steps executed, and the formatted trace.</returns>
    private async ValueTask<(Exception? Failure, int ExecutedSteps, IReadOnlyList<string> Trace)> ReplaySequenceAsync(
        IReadOnlyList<PlannedStep> sequence,
        Seed rootSeed,
        FaultProfile faults,
        int runIndex,
        CancellationToken cancellationToken)
    {
        var state = _createInitialState();
        var clock = new DeterministicClock(ReplayEpochUtc);
        var trace = new SimulationTrace(clock);
        var schedulerRandom = new PcgRandom(rootSeed);
        var scheduler = new DeterministicScheduler(clock, schedulerRandom, faults, trace);

        var executed = 0;
        try
        {
            for (var i = 0; i < sequence.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var step = sequence[i];
                var action = _actions[step.ActionIndex];

                executed = i + 1;
                if (action.CanExecute is not null && !action.CanExecute(state))
                {
                    continue;
                }

                var stepContext = new SimulationContext
                {
                    Seed = step.StepSeed,
                    Clock = clock,
                    Random = new PcgRandom(step.StepSeed),
                    Scheduler = scheduler,
                    Faults = faults,
                    RunIndex = runIndex,
                    MaxSteps = sequence.Count,
                    Trace = trace,
                };

                trace.Record(action.Name);
                await action.ExecuteAsync(state, stepContext, cancellationToken).ConfigureAwait(false);

                foreach (var invariant in _invariants)
                {
                    invariant.Assert(state);
                }
            }

            await scheduler.RunUntilIdleAsync(Math.Max(16, sequence.Count * 2), cancellationToken).ConfigureAwait(false);
            foreach (var invariant in _invariants)
            {
                invariant.Assert(state);
            }

            return (null, executed, trace.FormatTail(30));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return (ex, executed, trace.FormatTail(30));
        }
        finally
        {
            if (state is IAsyncDisposable asyncDisposable)
            {
                await asyncDisposable.DisposeAsync().ConfigureAwait(false);
            }
            else if (state is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }

    /// <summary>
    ///     One planned deterministic transition in a state-machine run.
    /// </summary>
    /// <param name="ActionIndex">Index into the action list.</param>
    /// <param name="StepSeed">Deterministic per-step seed preserved across delta-shrink replays.</param>
    private readonly record struct PlannedStep(int ActionIndex, Seed StepSeed);
}
