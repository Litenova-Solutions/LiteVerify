using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Discovery;
using LiteVerify.Abstractions.Execution;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Abstractions.Outcomes;
using LiteVerify.Randomness;
using LiteVerify.Simulation;

namespace LiteVerify.Execution;

/// <summary>
///     Executes <c>[Simulation]</c> sweeps across seeded universes and binary-shrinks failing step budgets.
/// </summary>
internal sealed class SimulationTestExecutor
{
    /// <summary>
    ///     Minimum universe count before fanning a <c>[Simulation]</c> sweep across multiple CPU cores.
    /// </summary>
    private const int ParallelSimulationThreshold = 8;

    /// <summary>
    ///     Maximum shrink attempts when minimizing a failing simulation horizon.
    /// </summary>
    private const int MaximumShrinkAttempts = 32;

    /// <summary>
    ///     Fixed deterministic origin timestamp for virtual simulation clocks.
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
    ///     Creates a simulation test executor.
    /// </summary>
    /// <param name="fixtures">The session fixture registry.</param>
    /// <param name="serviceFactories">Typed service factories.</param>
    /// <param name="epochUtc">Fixed deterministic epoch for virtual simulation clocks.</param>
    public SimulationTestExecutor(
        IFixtureRegistry fixtures,
        IReadOnlyDictionary<Type, Func<object>> serviceFactories,
        DateTimeOffset epochUtc)
    {
        _fixtures = fixtures;
        _serviceFactories = serviceFactories;
        _epochUtc = epochUtc;
    }

    /// <summary>
    ///     Executes a <c>[Simulation]</c> sweep across seeded universes and binary-shrinks failing step budgets.
    /// </summary>
    /// <param name="descriptor">The simulation descriptor.</param>
    /// <param name="rootSeed">The root seed.</param>
    /// <param name="singleSeedReplay">Whether the caller pinned one exact failing seed.</param>
    /// <param name="failOnSkip">Whether skips fail the test under strict mode.</param>
    /// <param name="maxConcurrency">Maximum degree of parallelism for parallel simulation sweeps.</param>
    /// <param name="cancellationToken">Cancels remaining simulation universes or shrinking when signaled.</param>
    /// <returns>The simulation outcome paired with captured logs and artifacts.</returns>
    public async ValueTask<(TestOutcome Outcome, IReadOnlyList<string> Logs, IReadOnlyList<TestArtifact> Artifacts)> ExecuteAsync(
        TestDescriptor descriptor,
        Seed rootSeed,
        bool singleSeedReplay,
        bool failOnSkip,
        int maxConcurrency,
        CancellationToken cancellationToken)
    {
        var totalRuns = singleSeedReplay ? 1 : Math.Max(1, descriptor.Runs);
        var configuredMaxSteps = Math.Max(1, descriptor.MaxSteps);

        var failedRunIndex = -1;
        Seed failedSeed = default;
        Exception? firstFailure = null;
        SimulationTrace? firstTrace = null;
        IReadOnlyList<string> failedLogs = [];
        IReadOnlyList<TestArtifact> failedArtifacts = [];

        if (totalRuns >= ParallelSimulationThreshold && !singleSeedReplay)
        {
            var sync = new Lock();
            using var stopCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            try
            {
                await Parallel.ForAsync(
                    0,
                    totalRuns,
                    new ParallelOptions
                    {
                        MaxDegreeOfParallelism = Math.Max(1, maxConcurrency),
                        CancellationToken = stopCts.Token,
                    },
                    async (runIndex, ct) =>
                    {
                        var runSeed = rootSeed.Derive((ulong)runIndex);
                        var (failure, trace, logs, artifacts) = await TryRunUniverseAsync(
                                descriptor,
                                runSeed,
                                runIndex,
                                configuredMaxSteps,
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
                                (isRealFailure == !currentIsSkip && runIndex < failedRunIndex))
                            {
                                failedRunIndex = runIndex;
                                failedSeed = runSeed;
                                Volatile.Write(ref firstFailure, failure);
                                firstTrace = trace;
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
            for (var runIndex = 0; runIndex < totalRuns; runIndex++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var runSeed = singleSeedReplay ? rootSeed : rootSeed.Derive((ulong)runIndex);

                var (failure, trace, logs, artifacts) = await TryRunUniverseAsync(
                        descriptor,
                        runSeed,
                        runIndex,
                        configuredMaxSteps,
                        cancellationToken)
                    .ConfigureAwait(false);

                if (failure is not null)
                {
                    var isRealFailure = failure is not TestSkippedException;
                    if (firstFailure is null || (isRealFailure && firstFailure is TestSkippedException))
                    {
                        failedRunIndex = runIndex;
                        failedSeed = runSeed;
                        firstFailure = failure;
                        firstTrace = trace;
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

        if (firstFailure is null || firstTrace is null)
        {
            return (
                new TestOutcome.Passed
                {
                    Summary = $"Simulated {totalRuns} universes x up to {configuredMaxSteps} steps (root seed {rootSeed}).",
                },
                [],
                []);
        }

        if (firstFailure is TestSkippedException skipEx)
        {
            return (TestExecutor.CreateSkippedOutcome(skipEx, failOnSkip), failedLogs, failedArtifacts);
        }

        if (firstFailure is SimulationFalsifiedException alreadyShrunk)
        {
            return (
                new TestOutcome.Falsified
                {
                    Seed = alreadyShrunk.Seed,
                    Message = alreadyShrunk.Message,
                    ShrinkSteps = alreadyShrunk.ShrinkSteps,
                    TraceLines = alreadyShrunk.MinimalTrace,
                    Exception = alreadyShrunk.InnerException ?? alreadyShrunk,
                },
                failedLogs,
                failedArtifacts);
        }

        // Binary-shrink the step horizon on the exact failing seed to find the shortest failing trace.
        var shrunkFailure = firstFailure;
        var shrunkTrace = firstTrace;
        var bestLogs = failedLogs;
        var bestArtifacts = failedArtifacts;
        var shrinkSteps = 0;
        var low = 1;
        var high = configuredMaxSteps;

        while (low < high && shrinkSteps < MaximumShrinkAttempts)
        {
            shrinkSteps++;
            var mid = low + ((high - low) / 2);
            var (candidateFailure, candidateTrace, candidateLogs, candidateArtifacts) = await TryRunUniverseAsync(
                    descriptor,
                    failedSeed,
                    failedRunIndex,
                    mid,
                    cancellationToken)
                .ConfigureAwait(false);

            if (candidateFailure is not null && candidateFailure is not TestSkippedException)
            {
                shrunkFailure = candidateFailure;
                shrunkTrace = candidateTrace;
                bestLogs = candidateLogs;
                bestArtifacts = candidateArtifacts;
                high = mid;
            }
            else
            {
                low = mid + 1;
            }
        }

        return (
            new TestOutcome.Falsified
            {
                Seed = failedSeed,
                Message = shrunkFailure.Message,
                ShrinkSteps = shrinkSteps,
                TraceLines = shrunkTrace.FormatTail(30),
                Exception = shrunkFailure,
            },
            bestLogs,
            bestArtifacts);
    }

    /// <summary>
    ///     Runs one deterministic simulation universe with its own virtual clock, scheduler, and fault profile.
    /// </summary>
    /// <param name="descriptor">The simulation descriptor.</param>
    /// <param name="seed">The universe seed.</param>
    /// <param name="runIndex">The run index.</param>
    /// <param name="maxSteps">The step budget for this execution.</param>
    /// <param name="cancellationToken">Cancels the simulation universe invocation when signaled.</param>
    /// <returns>Any thrown failure exception paired with the recorded simulation trace, logs, and artifacts.</returns>
    private async ValueTask<(Exception? Failure, SimulationTrace Trace, IReadOnlyList<string> Logs, IReadOnlyList<TestArtifact> Artifacts)> TryRunUniverseAsync(
        TestDescriptor descriptor,
        Seed seed,
        int runIndex,
        int maxSteps,
        CancellationToken cancellationToken)
    {
        var clock = new DeterministicClock(_epochUtc);
        var random = new PcgRandom(seed);
        var faults = FaultProfileSampler.Sample(random, runIndex);
        var trace = new SimulationTrace(clock);
        var scheduler = new DeterministicScheduler(clock, random, faults, trace);

        var context = new TestExecutionContext(_fixtures, seed, trace, _serviceFactories, cancellationToken, clock)
        {
            Simulation = new SimulationContext
            {
                Seed = seed,
                Clock = clock,
                Random = random,
                Scheduler = scheduler,
                Faults = faults,
                RunIndex = runIndex,
                MaxSteps = maxSteps,
                Trace = trace,
            },
        };

        try
        {
            await descriptor.InvokeAsync(context).ConfigureAwait(false);
            return (null, trace, context.Logs, context.Artifacts);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return (ex, trace, context.Logs, context.Artifacts);
        }
    }
}
