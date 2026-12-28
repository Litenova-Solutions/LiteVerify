using System.Diagnostics;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Discovery;
using LiteVerify.Abstractions.Execution;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Abstractions.Outcomes;
using LiteVerify.Randomness;
using LiteVerify.Simulation;

namespace LiteVerify.Execution;

/// <summary>
///     Executes a single <see cref="TestDescriptor" /> according to its <see cref="TestKind" />
///     (single test, shrinking property sweep, deterministic simulation sweep, or SMT theorem).
/// </summary>
internal sealed class TestExecutor
{
    /// <summary>
    ///     Minimum case count before fanning a <c>[Property]</c> sweep across multiple CPU cores.
    /// </summary>
    private const int ParallelPropertyThreshold = 64;

    /// <summary>
    ///     Minimum universe count before fanning a <c>[Simulation]</c> sweep across multiple CPU cores.
    /// </summary>
    private const int ParallelSimulationThreshold = 8;

    /// <summary>
    ///     Maximum shrink attempts when minimizing a failing property or simulation run.
    /// </summary>
    private const int MaximumShrinkAttempts = 32;

    /// <summary>
    ///     Fixed deterministic origin timestamp for virtual simulation clocks.
    /// </summary>
    private static readonly DateTimeOffset SimulationEpochUtc = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    ///     Session fixture registry.
    /// </summary>
    private readonly IFixtureRegistry _fixtures;

    /// <summary>
    ///     Registered typed service factories.
    /// </summary>
    private readonly IReadOnlyDictionary<Type, Func<object>> _serviceFactories;

    /// <summary>
    ///     Initializes a new instance of the <see cref="TestExecutor" /> class.
    /// </summary>
    /// <param name="fixtures">The session fixture registry.</param>
    /// <param name="serviceFactories">Typed service factories.</param>
    public TestExecutor(
        IFixtureRegistry fixtures,
        IReadOnlyDictionary<Type, Func<object>> serviceFactories)
    {
        _fixtures = fixtures ?? throw new ArgumentNullException(nameof(fixtures));
        _serviceFactories = serviceFactories ?? throw new ArgumentNullException(nameof(serviceFactories));
    }

    /// <summary>
    ///     Executes <paramref name="descriptor" /> and returns its structured <see cref="TestReport" />.
    /// </summary>
    /// <param name="descriptor">The descriptor to execute.</param>
    /// <param name="explicitSeed">Optional explicit seed overriding default seed generation.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The completed test report.</returns>
    public async ValueTask<TestReport> ExecuteAsync(
        TestDescriptor descriptor,
        Seed? explicitSeed,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        var startedAt = DateTimeOffset.UtcNow;
        var stopwatch = Stopwatch.StartNew();

        if (!string.IsNullOrWhiteSpace(descriptor.SkipReason))
        {
            return new TestReport
            {
                Descriptor = descriptor,
                Outcome = new TestOutcome.Skipped { Reason = descriptor.SkipReason },
                StartedAtUtc = startedAt,
                Duration = TimeSpan.Zero,
            };
        }

        using var timeoutCts = descriptor.TimeoutMilliseconds > 0
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
            : null;
        if (timeoutCts is not null)
        {
            timeoutCts.CancelAfter(descriptor.TimeoutMilliseconds);
        }

        var effectiveToken = timeoutCts?.Token ?? cancellationToken;
        var rootSeed = explicitSeed ?? DeriveDefaultSeed(descriptor.Id);

        var outcome = descriptor.Kind switch
        {
            TestKind.Test => await ExecuteSingleAsync(descriptor, rootSeed, effectiveToken).ConfigureAwait(false),
            TestKind.Property => await ExecutePropertyAsync(descriptor, rootSeed, explicitSeed.HasValue, effectiveToken).ConfigureAwait(false),
            TestKind.Simulation => await ExecuteSimulationAsync(descriptor, rootSeed, explicitSeed.HasValue, effectiveToken).ConfigureAwait(false),
            TestKind.Theorem => await ExecuteTheoremAsync(descriptor, rootSeed, effectiveToken).ConfigureAwait(false),
            _ => new TestOutcome.Failed { Message = $"Unsupported test kind: {descriptor.Kind}." },
        };

        stopwatch.Stop();
        return new TestReport
        {
            Descriptor = descriptor,
            Outcome = outcome,
            StartedAtUtc = startedAt,
            Duration = stopwatch.Elapsed,
            RootSeed = descriptor.Kind is TestKind.Property or TestKind.Simulation ? rootSeed : null,
            StandardOutput = FormatOutcomeSummary(outcome),
        };
    }

    /// <summary>
    ///     Executes one deterministic <c>[Test]</c> descriptor.
    /// </summary>
    /// <param name="descriptor">The descriptor.</param>
    /// <param name="rootSeed">The deterministic seed.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The test outcome.</returns>
    private async ValueTask<TestOutcome> ExecuteSingleAsync(
        TestDescriptor descriptor,
        Seed rootSeed,
        CancellationToken cancellationToken)
    {
        var clock = new DeterministicClock(SimulationEpochUtc);
        var trace = new SimulationTrace(clock);
        var context = new TestExecutionContext(_fixtures, rootSeed, trace, _serviceFactories, cancellationToken);

        try
        {
            await descriptor.InvokeAsync(context).ConfigureAwait(false);
            return new TestOutcome.Passed();
        }
        catch (AssertionException ex)
        {
            return new TestOutcome.Failed { Message = ex.Message, Exception = ex };
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new TestOutcome.Failed { Message = $"{ex.GetType().Name}: {ex.Message}", Exception = ex };
        }
    }

    /// <summary>
    ///     Executes a <c>[Property]</c> sweep across generated inputs and shrinks the first counterexample.
    /// </summary>
    /// <param name="descriptor">The descriptor.</param>
    /// <param name="rootSeed">The root seed.</param>
    /// <param name="singleSeedReplay">Whether the caller pinned a single failing seed to replay directly.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The property outcome.</returns>
    private async ValueTask<TestOutcome> ExecutePropertyAsync(
        TestDescriptor descriptor,
        Seed rootSeed,
        bool singleSeedReplay,
        CancellationToken cancellationToken)
    {
        var totalCases = singleSeedReplay ? 1 : Math.Max(1, descriptor.Runs);

        int failedIndex = -1;
        Seed failedSeed = default;
        int failedSize = 0;
        Exception? firstFailure = null;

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
                        MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount),
                        CancellationToken = stopCts.Token,
                    },
                    async (caseIndex, ct) =>
                    {
                        var caseSeed = rootSeed.Derive((ulong)caseIndex);
                        var size = Math.Min(100, 1 + (caseIndex * 100 / Math.Max(1, totalCases)));
                        var failure = await TryRunPropertyCaseAsync(descriptor, caseSeed, caseIndex, size, ct)
                            .ConfigureAwait(false);
                        if (failure is not null)
                        {
                            lock (sync)
                            {
                                if (failedIndex == -1 || caseIndex < failedIndex)
                                {
                                    failedIndex = caseIndex;
                                    failedSeed = caseSeed;
                                    failedSize = size;
                                    firstFailure = failure;
                                }
                            }

                            await stopCts.CancelAsync().ConfigureAwait(false);
                        }
                    }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && firstFailure is not null)
            {
            }
        }
        else
        {
            for (var caseIndex = 0; caseIndex < totalCases; caseIndex++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var caseSeed = singleSeedReplay ? rootSeed : rootSeed.Derive((ulong)caseIndex);
                var size = Math.Min(100, 1 + (caseIndex * 100 / Math.Max(1, totalCases)));

                var failure = await TryRunPropertyCaseAsync(descriptor, caseSeed, caseIndex, size, cancellationToken)
                    .ConfigureAwait(false);
                if (failure is not null)
                {
                    failedIndex = caseIndex;
                    failedSeed = caseSeed;
                    failedSize = size;
                    firstFailure = failure;
                    break;
                }
            }
        }

        if (firstFailure is null)
        {
            return new TestOutcome.Passed { Summary = $"Verified {totalCases} generated cases (seed {rootSeed})." };
        }

        // Shrink by reducing the complexity size proxy until the minimal failing size is found.
        var shrunkSeed = failedSeed;
        var shrunkFailure = firstFailure;
        var shrinkSteps = 0;
        var low = 1;
        var high = failedSize;

        while (low < high && shrinkSteps < MaximumShrinkAttempts)
        {
            shrinkSteps++;
            var mid = low + ((high - low) / 2);
            var candidateSeed = failedSeed.Derive((ulong)(shrinkSteps + 1000));
            var candidateFailure = await TryRunPropertyCaseAsync(descriptor, candidateSeed, failedIndex, mid, cancellationToken)
                .ConfigureAwait(false);
            if (candidateFailure is not null)
            {
                shrunkSeed = candidateSeed;
                shrunkFailure = candidateFailure;
                high = mid;
            }
            else
            {
                low = mid + 1;
            }
        }

        return new TestOutcome.Falsified
        {
            Seed = shrunkSeed,
            Message = shrunkFailure.Message,
            ShrinkSteps = shrinkSteps,
            Exception = shrunkFailure,
        };
    }

    /// <summary>
    ///     Executes a single property case and returns any thrown failure exception.
    /// </summary>
    /// <param name="descriptor">The property descriptor.</param>
    /// <param name="seed">The case seed.</param>
    /// <param name="caseIndex">The case index.</param>
    /// <param name="size">The complexity scale.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The failure exception, or <see langword="null" /> when the case passed.</returns>
    private async ValueTask<Exception?> TryRunPropertyCaseAsync(
        TestDescriptor descriptor,
        Seed seed,
        int caseIndex,
        int size,
        CancellationToken cancellationToken)
    {
        var clock = new DeterministicClock(SimulationEpochUtc);
        var trace = new SimulationTrace(clock);
        var context = new TestExecutionContext(_fixtures, seed, trace, _serviceFactories, cancellationToken)
        {
            Property = new PropertyContext
            {
                Seed = seed,
                Random = new PcgRandom(seed),
                CaseIndex = caseIndex,
                Size = size,
            },
        };

        try
        {
            await descriptor.InvokeAsync(context).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return ex;
        }
    }

    /// <summary>
    ///     Executes a <c>[Simulation]</c> sweep across seeded universes and binary-shrinks failing step budgets.
    /// </summary>
    /// <param name="descriptor">The descriptor.</param>
    /// <param name="rootSeed">The root seed.</param>
    /// <param name="singleSeedReplay">Whether the caller pinned one exact failing seed.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The simulation outcome.</returns>
    private async ValueTask<TestOutcome> ExecuteSimulationAsync(
        TestDescriptor descriptor,
        Seed rootSeed,
        bool singleSeedReplay,
        CancellationToken cancellationToken)
    {
        var totalRuns = singleSeedReplay ? 1 : Math.Max(1, descriptor.Runs);
        var configuredMaxSteps = Math.Max(1, descriptor.MaxSteps);

        var failedRunIndex = -1;
        Seed failedSeed = default;
        Exception? firstFailure = null;
        SimulationTrace? firstTrace = null;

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
                        MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount),
                        CancellationToken = stopCts.Token,
                    },
                    async (runIndex, ct) =>
                    {
                        var runSeed = rootSeed.Derive((ulong)runIndex);
                        var (failure, trace) = await TryRunSimulationUniverseAsync(
                                descriptor,
                                runSeed,
                                runIndex,
                                configuredMaxSteps,
                                ct)
                            .ConfigureAwait(false);

                        if (failure is not null)
                        {
                            lock (sync)
                            {
                                if (failedRunIndex == -1 || runIndex < failedRunIndex)
                                {
                                    failedRunIndex = runIndex;
                                    failedSeed = runSeed;
                                    firstFailure = failure;
                                    firstTrace = trace;
                                }
                            }

                            await stopCts.CancelAsync().ConfigureAwait(false);
                        }
                    }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && firstFailure is not null)
            {
            }
        }
        else
        {
            for (var runIndex = 0; runIndex < totalRuns; runIndex++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var runSeed = singleSeedReplay ? rootSeed : rootSeed.Derive((ulong)runIndex);

                var (failure, trace) = await TryRunSimulationUniverseAsync(
                        descriptor,
                        runSeed,
                        runIndex,
                        configuredMaxSteps,
                        cancellationToken)
                    .ConfigureAwait(false);

                if (failure is not null)
                {
                    failedRunIndex = runIndex;
                    failedSeed = runSeed;
                    firstFailure = failure;
                    firstTrace = trace;
                    break;
                }
            }
        }

        if (firstFailure is null || firstTrace is null)
        {
            return new TestOutcome.Passed
            {
                Summary = $"Simulated {totalRuns} universes x up to {configuredMaxSteps} steps (root seed {rootSeed}).",
            };
        }

        if (firstFailure is SimulationFalsifiedException alreadyShrunk)
        {
            return new TestOutcome.Falsified
            {
                Seed = alreadyShrunk.Seed,
                Message = alreadyShrunk.Message,
                ShrinkSteps = alreadyShrunk.ShrinkSteps,
                TraceLines = alreadyShrunk.MinimalTrace,
                Exception = alreadyShrunk.InnerException ?? alreadyShrunk,
            };
        }

        // Binary-shrink the step horizon on the exact failing seed to find the shortest failing trace.
        var shrunkFailure = firstFailure;
        var shrunkTrace = firstTrace;
        var shrinkSteps = 0;
        var low = 1;
        var high = configuredMaxSteps;

        while (low < high && shrinkSteps < MaximumShrinkAttempts)
        {
            shrinkSteps++;
            var mid = low + ((high - low) / 2);
            var (candidateFailure, candidateTrace) = await TryRunSimulationUniverseAsync(
                    descriptor,
                    failedSeed,
                    failedRunIndex,
                    mid,
                    cancellationToken)
                .ConfigureAwait(false);

            if (candidateFailure is not null)
            {
                shrunkFailure = candidateFailure;
                shrunkTrace = candidateTrace;
                high = mid;
            }
            else
            {
                low = mid + 1;
            }
        }

        return new TestOutcome.Falsified
        {
            Seed = failedSeed,
            Message = shrunkFailure.Message,
            ShrinkSteps = shrinkSteps,
            TraceLines = shrunkTrace.FormatTail(30),
            Exception = shrunkFailure,
        };
    }

    /// <summary>
    ///     Runs one deterministic simulation universe with its own virtual clock, scheduler, and fault profile.
    /// </summary>
    /// <param name="descriptor">The simulation descriptor.</param>
    /// <param name="seed">The universe seed.</param>
    /// <param name="runIndex">The run index.</param>
    /// <param name="maxSteps">The step budget for this execution.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Any thrown failure exception paired with the recorded simulation trace.</returns>
    private async ValueTask<(Exception? Failure, SimulationTrace Trace)> TryRunSimulationUniverseAsync(
        TestDescriptor descriptor,
        Seed seed,
        int runIndex,
        int maxSteps,
        CancellationToken cancellationToken)
    {
        var clock = new DeterministicClock(SimulationEpochUtc);
        var random = new PcgRandom(seed);
        var faults = FaultProfileSampler.Sample(random, runIndex);
        var trace = new SimulationTrace(clock);
        var scheduler = new DeterministicScheduler(clock, random, faults, trace);

        var context = new TestExecutionContext(_fixtures, seed, trace, _serviceFactories, cancellationToken)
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
            return (null, trace);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return (ex, trace);
        }
    }

    /// <summary>
    ///     Executes a <c>[Theorem]</c> descriptor and classifies SMT refutations structurally.
    /// </summary>
    /// <param name="descriptor">The theorem descriptor.</param>
    /// <param name="rootSeed">The deterministic seed.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The theorem outcome.</returns>
    private async ValueTask<TestOutcome> ExecuteTheoremAsync(
        TestDescriptor descriptor,
        Seed rootSeed,
        CancellationToken cancellationToken)
    {
        var clock = new DeterministicClock(SimulationEpochUtc);
        var trace = new SimulationTrace(clock);
        var context = new TestExecutionContext(_fixtures, rootSeed, trace, _serviceFactories, cancellationToken);

        try
        {
            await descriptor.InvokeAsync(context).ConfigureAwait(false);
            return new TestOutcome.Passed { Summary = "Proved (UNSAT)." };
        }
        catch (TheoremRefutedException ex)
        {
            return new TestOutcome.Refuted
            {
                Message = ex.Message,
                Counterexample = ex.Counterexample,
            };
        }
        catch (AssertionException ex)
        {
            return new TestOutcome.Failed { Message = ex.Message, Exception = ex };
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new TestOutcome.Failed { Message = $"{ex.GetType().Name}: {ex.Message}", Exception = ex };
        }
    }

    /// <summary>
    ///     Derives a stable default seed from a test identifier using 64-bit FNV-1a hashing.
    /// </summary>
    /// <param name="id">The test identifier.</param>
    /// <returns>A deterministic default seed.</returns>
    private static Seed DeriveDefaultSeed(TestId id)
    {
        var hash = 14695981039346656037UL;
        foreach (var ch in id.Value)
        {
            hash ^= ch;
            hash *= 1099511628211UL;
        }

        return new Seed(hash);
    }

    /// <summary>
    ///     Formats an optional concise output summary for a completed outcome.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The summary text, or <see langword="null" />.</returns>
    private static string? FormatOutcomeSummary(TestOutcome outcome)
    {
        return outcome switch
        {
            TestOutcome.Passed passed => passed.Summary,
            TestOutcome.Falsified falsified =>
                $"Falsified [seed={falsified.Seed}, shrinkSteps={falsified.ShrinkSteps}]: {falsified.Message}" +
                (falsified.TraceLines.Count > 0
                    ? Environment.NewLine + string.Join(Environment.NewLine, falsified.TraceLines)
                    : string.Empty),
            TestOutcome.Refuted refuted => refuted.Message,
            _ => null,
        };
    }
}
