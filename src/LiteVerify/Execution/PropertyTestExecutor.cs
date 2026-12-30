using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Discovery;
using LiteVerify.Abstractions.Execution;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Abstractions.Outcomes;
using LiteVerify.Randomness;
using LiteVerify.Simulation;

namespace LiteVerify.Execution;

/// <summary>
///     Executes <c>[Property]</c> sweeps across generated inputs and shrinks failing counterexamples.
/// </summary>
internal sealed class PropertyTestExecutor
{
    /// <summary>
    ///     Minimum case count before fanning a <c>[Property]</c> sweep across multiple CPU cores.
    /// </summary>
    private const int ParallelPropertyThreshold = 64;

    /// <summary>
    ///     Maximum shrink attempts when minimizing a failing property size.
    /// </summary>
    private const int MaximumShrinkAttempts = 32;

    /// <summary>
    ///     Maximum choice-sequence shrink attempts when minimizing a failing property draw tape.
    /// </summary>
    private const int MaximumChoiceShrinkAttempts = 64;

    /// <summary>
    ///     Fixed deterministic origin timestamp for virtual clocks inside property cases.
    /// </summary>
    private readonly DateTimeOffset _epochUtc;

    /// <summary>
    ///     Session fixture registry.
    /// </summary>
    private readonly IFixtureRegistry _fixtures;

    /// <summary>
    ///     Registered typed service factories.
    /// </summary>
    private readonly IReadOnlyDictionary<Type, Func<object>> _serviceFactories;

    /// <summary>
    ///     Creates a property test executor.
    /// </summary>
    /// <param name="fixtures">The session fixture registry.</param>
    /// <param name="serviceFactories">Typed service factories.</param>
    /// <param name="epochUtc">Fixed deterministic epoch for virtual clocks.</param>
    public PropertyTestExecutor(
        IFixtureRegistry fixtures,
        IReadOnlyDictionary<Type, Func<object>> serviceFactories,
        DateTimeOffset epochUtc)
    {
        _fixtures = fixtures;
        _serviceFactories = serviceFactories;
        _epochUtc = epochUtc;
    }

    /// <summary>
    ///     Executes a <c>[Property]</c> sweep across generated inputs and shrinks the first counterexample.
    /// </summary>
    /// <param name="descriptor">The property descriptor.</param>
    /// <param name="rootSeed">The root seed.</param>
    /// <param name="singleSeedReplay">Whether the caller pinned a single failing seed to replay directly.</param>
    /// <param name="failOnSkip">Whether skips fail the test under strict mode.</param>
    /// <param name="maxConcurrency">Maximum degree of parallelism for parallel property sweeps.</param>
    /// <param name="cancellationToken">Cancels remaining property cases or shrinking when signaled.</param>
    /// <returns>The property outcome paired with captured logs and artifacts.</returns>
    public async ValueTask<(TestOutcome Outcome, IReadOnlyList<string> Logs, IReadOnlyList<TestArtifact> Artifacts)> ExecuteAsync(
        TestDescriptor descriptor,
        Seed rootSeed,
        bool singleSeedReplay,
        bool failOnSkip,
        int maxConcurrency,
        CancellationToken cancellationToken)
    {
        var totalCases = singleSeedReplay ? 1 : Math.Max(1, descriptor.Runs);

        var failedIndex = -1;
        Seed failedSeed = default;
        var failedSize = 0;
        Exception? firstFailure = null;
        IReadOnlyList<ulong> failedDraws = [];
        IReadOnlyList<string> failedLogs = [];
        IReadOnlyList<TestArtifact> failedArtifacts = [];

        if (totalCases >= ParallelPropertyThreshold && !singleSeedReplay)
        {
            var sync = new Lock();
            using var stopCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            try
            {
                await Parallel.ForAsync(
                    0,
                    totalCases,
                    new ParallelOptions
                    {
                        MaxDegreeOfParallelism = Math.Max(1, maxConcurrency),
                        CancellationToken = stopCts.Token,
                    },
                    async (caseIndex, ct) =>
                    {
                        var caseSeed = rootSeed.Derive((ulong)caseIndex);
                        var size = Math.Min(100, 1 + (caseIndex * 100 / Math.Max(1, totalCases)));
                        var (failure, draws, logs, artifacts) = await TryRunCaseAsync(
                                descriptor,
                                caseSeed,
                                caseIndex,
                                size,
                                ct)
                            .ConfigureAwait(false);
                        if (failure is null)
                        {
                            return;
                        }

                        var isRealFailure = failure is not TestSkippedException;
                        var shouldCancel = false;

                        lock (sync)
                        {
                            var currentIsSkip = firstFailure is TestSkippedException;
                            if (firstFailure is null ||
                                (isRealFailure && currentIsSkip) ||
                                (isRealFailure == !currentIsSkip && caseIndex < failedIndex))
                            {
                                failedIndex = caseIndex;
                                failedSeed = caseSeed;
                                failedSize = size;
                                Volatile.Write(ref firstFailure, failure);
                                failedDraws = draws;
                                failedLogs = logs;
                                failedArtifacts = artifacts;
                            }

                            if (isRealFailure)
                            {
                                shouldCancel = true;
                            }
                        }

                        if (shouldCancel)
                        {
                            await stopCts.CancelAsync().ConfigureAwait(false);
                        }
                    }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && Volatile.Read(ref firstFailure) is not null)
            {
            }
        }
        else
        {
            for (var caseIndex = 0; caseIndex < totalCases; caseIndex++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var caseSeed = singleSeedReplay ? rootSeed : rootSeed.Derive((ulong)caseIndex);
                var size = singleSeedReplay ? 100 : Math.Min(100, 1 + (caseIndex * 100 / Math.Max(1, totalCases)));

                var (failure, draws, logs, artifacts) = await TryRunCaseAsync(
                        descriptor,
                        caseSeed,
                        caseIndex,
                        size,
                        cancellationToken)
                    .ConfigureAwait(false);
                if (failure is not null)
                {
                    var isRealFailure = failure is not TestSkippedException;
                    if (firstFailure is null || (isRealFailure && firstFailure is TestSkippedException))
                    {
                        failedIndex = caseIndex;
                        failedSeed = caseSeed;
                        failedSize = size;
                        firstFailure = failure;
                        failedDraws = draws;
                        failedLogs = logs;
                        failedArtifacts = artifacts;
                    }

                    if (isRealFailure)
                    {
                        break;
                    }
                }
            }
        }

        if (firstFailure is null)
        {
            return (new TestOutcome.Passed { Summary = $"Verified {totalCases} generated cases (seed {rootSeed})." }, [], []);
        }

        if (firstFailure is TestSkippedException skipEx)
        {
            return (TestExecutor.CreateSkippedOutcome(skipEx, failOnSkip), failedLogs, failedArtifacts);
        }

        // First binary-shrink the complexity size so the reported shrunkSeed always reproduces the failure on its own.
        var shrunkSeed = failedSeed;
        var shrunkSize = failedSize;
        var shrunkFailure = firstFailure;
        var bestTape = failedDraws;
        var bestLogs = failedLogs;
        var bestArtifacts = failedArtifacts;

        var sizeShrinkSteps = 0;
        var low = 1;
        var high = failedSize;

        while (low < high && sizeShrinkSteps < MaximumShrinkAttempts)
        {
            sizeShrinkSteps++;
            var mid = low + ((high - low) / 2);
            var candidateSeed = failedSeed.Derive((ulong)(sizeShrinkSteps + 1000));
            var (candidateFailure, candidateDraws, candidateLogs, candidateArtifacts) = await TryRunCaseAsync(
                    descriptor,
                    candidateSeed,
                    failedIndex,
                    mid,
                    cancellationToken)
                .ConfigureAwait(false);

            if (candidateFailure is not null && candidateFailure is not TestSkippedException)
            {
                shrunkSeed = candidateSeed;
                shrunkSize = mid;
                shrunkFailure = candidateFailure;
                bestTape = candidateDraws;
                bestLogs = candidateLogs;
                bestArtifacts = candidateArtifacts;
                high = mid;
            }
            else
            {
                low = mid + 1;
            }
        }

        // Next try reducing the recorded choice sequence while keeping shrunkSeed reproducible.
        var choiceShrinkSteps = 0;
        while (choiceShrinkSteps < MaximumChoiceShrinkAttempts && bestTape.Count > 0)
        {
            var improved = false;
            foreach (var candidateTape in ShrinkableRandom.GenerateShrinkCandidates(bestTape))
            {
                if (choiceShrinkSteps >= MaximumChoiceShrinkAttempts)
                {
                    break;
                }

                choiceShrinkSteps++;
                var (candidateFailure, candidateDraws, candidateLogs, candidateArtifacts) = await TryRunCaseAsync(
                        descriptor,
                        shrunkSeed,
                        failedIndex,
                        shrunkSize,
                        cancellationToken,
                        candidateTape)
                    .ConfigureAwait(false);

                if (candidateFailure is not null && candidateFailure is not TestSkippedException)
                {
                    bestTape = candidateDraws;
                    shrunkFailure = candidateFailure;
                    bestLogs = candidateLogs;
                    bestArtifacts = candidateArtifacts;
                    improved = true;
                    break;
                }
            }

            if (!improved)
            {
                break;
            }
        }

        // Keep reported Seed consistent with direct --seed replay (singleSeedReplay executes with size 100).
        var (directReplayFailure, _, _, _) = await TryRunCaseAsync(
                descriptor,
                shrunkSeed,
                0,
                100,
                cancellationToken)
            .ConfigureAwait(false);
        if (directReplayFailure is null || directReplayFailure is TestSkippedException)
        {
            var (shrunkSizeReplayFailure, _, _, _) = await TryRunCaseAsync(
                    descriptor,
                    shrunkSeed,
                    failedIndex,
                    shrunkSize,
                    cancellationToken)
                .ConfigureAwait(false);
            if (shrunkSizeReplayFailure is null || shrunkSizeReplayFailure is TestSkippedException)
            {
                shrunkSeed = failedSeed;
                shrunkFailure = firstFailure;
                bestLogs = failedLogs;
                bestArtifacts = failedArtifacts;
            }
        }

        return (
            new TestOutcome.Falsified
            {
                Seed = shrunkSeed,
                Message = shrunkFailure.Message,
                ShrinkSteps = sizeShrinkSteps + choiceShrinkSteps,
                Exception = shrunkFailure,
            },
            bestLogs,
            bestArtifacts);
    }

    /// <summary>
    ///     Executes a single property case and copies recorded draws only when the case fails.
    /// </summary>
    /// <param name="descriptor">The property descriptor.</param>
    /// <param name="seed">The case seed.</param>
    /// <param name="caseIndex">The case index.</param>
    /// <param name="size">The complexity scale.</param>
    /// <param name="cancellationToken">Cancels the property case invocation when signaled.</param>
    /// <param name="replayTape">Optional choice sequence replayed before falling back to <paramref name="seed" />.</param>
    /// <returns>The failure exception (if any), recorded draws on failure, logs, and artifacts.</returns>
    private async ValueTask<(Exception? Failure, IReadOnlyList<ulong> Draws, IReadOnlyList<string> Logs, IReadOnlyList<TestArtifact> Artifacts)> TryRunCaseAsync(
        TestDescriptor descriptor,
        Seed seed,
        int caseIndex,
        int size,
        CancellationToken cancellationToken,
        IReadOnlyList<ulong>? replayTape = null)
    {
        var clock = new DeterministicClock(_epochUtc);
        var trace = new SimulationTrace(clock);
        var random = replayTape is null
            ? new ShrinkableRandom(seed)
            : new ShrinkableRandom(seed, replayTape);

        var context = new TestExecutionContext(_fixtures, seed, trace, _serviceFactories, cancellationToken, clock)
        {
            Property = new PropertyContext
            {
                Seed = seed,
                Random = random,
                CaseIndex = caseIndex,
                Size = size,
            },
        };

        try
        {
            await descriptor.InvokeAsync(context).ConfigureAwait(false);
            return (null, [], context.Logs, context.Artifacts);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return (ex, [.. random.RecordedDraws], context.Logs, context.Artifacts);
        }
    }
}
