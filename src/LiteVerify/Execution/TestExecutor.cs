using System.Diagnostics;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Discovery;
using LiteVerify.Abstractions.Execution;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Abstractions.Outcomes;
using LiteVerify.Simulation;

namespace LiteVerify.Execution;

/// <summary>
///     Executes a single <see cref="TestDescriptor" /> according to its <see cref="TestKind" />
///     (single test, shrinking property sweep, deterministic simulation sweep, or SMT theorem).
/// </summary>
internal sealed class TestExecutor
{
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
    ///     Executor for <c>[Property]</c> descriptors.
    /// </summary>
    private readonly PropertyTestExecutor _propertyExecutor;

    /// <summary>
    ///     Executor for <c>[Simulation]</c> descriptors.
    /// </summary>
    private readonly SimulationTestExecutor _simulationExecutor;

    /// <summary>
    ///     Creates an executor using the supplied fixture registry and typed service factories.
    /// </summary>
    /// <param name="fixtures">The session fixture registry.</param>
    /// <param name="serviceFactories">Typed service factories.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="fixtures" /> or <paramref name="serviceFactories" /> is <see langword="null" />.
    /// </exception>
    public TestExecutor(
        IFixtureRegistry fixtures,
        IReadOnlyDictionary<Type, Func<object>> serviceFactories)
    {
        _fixtures = fixtures ?? throw new ArgumentNullException(nameof(fixtures));
        _serviceFactories = serviceFactories ?? throw new ArgumentNullException(nameof(serviceFactories));
        _propertyExecutor = new PropertyTestExecutor(_fixtures, _serviceFactories, SimulationEpochUtc);
        _simulationExecutor = new SimulationTestExecutor(_fixtures, _serviceFactories, SimulationEpochUtc);
    }

    /// <summary>
    ///     Executes <paramref name="descriptor" /> and returns its structured <see cref="TestReport" />.
    /// </summary>
    /// <param name="descriptor">The descriptor to execute.</param>
    /// <param name="explicitSeed">Optional explicit seed overriding default seed generation.</param>
    /// <param name="cancellationToken">Cancels execution of <paramref name="descriptor" /> when signaled.</param>
    /// <returns>The completed test report.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="descriptor" /> is <see langword="null" />.
    /// </exception>
    public ValueTask<TestReport> ExecuteAsync(
        TestDescriptor descriptor,
        Seed? explicitSeed,
        CancellationToken cancellationToken)
    {
        return ExecuteAsync(
            descriptor,
            explicitSeed,
            failOnSkip: false,
            maxConcurrency: Math.Max(1, Environment.ProcessorCount),
            cancellationToken);
    }

    /// <summary>
    ///     Executes <paramref name="descriptor" /> and returns its structured <see cref="TestReport" />.
    /// </summary>
    /// <param name="descriptor">The descriptor to execute.</param>
    /// <param name="explicitSeed">Optional explicit seed overriding default seed generation.</param>
    /// <param name="failOnSkip">Whether compile-time, runtime, or unavailable-fixture skips fail the run.</param>
    /// <param name="cancellationToken">Cancels execution of <paramref name="descriptor" /> when signaled.</param>
    /// <returns>The completed test report.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="descriptor" /> is <see langword="null" />.
    /// </exception>
    public ValueTask<TestReport> ExecuteAsync(
        TestDescriptor descriptor,
        Seed? explicitSeed,
        bool failOnSkip,
        CancellationToken cancellationToken)
    {
        return ExecuteAsync(
            descriptor,
            explicitSeed,
            failOnSkip,
            maxConcurrency: Math.Max(1, Environment.ProcessorCount),
            cancellationToken);
    }

    /// <summary>
    ///     Executes <paramref name="descriptor" /> and returns its structured <see cref="TestReport" />.
    /// </summary>
    /// <param name="descriptor">The descriptor to execute.</param>
    /// <param name="explicitSeed">Optional explicit seed overriding default seed generation.</param>
    /// <param name="failOnSkip">Whether compile-time, runtime, or unavailable-fixture skips fail the run.</param>
    /// <param name="maxConcurrency">Maximum degree of parallelism for property and simulation sweeps.</param>
    /// <param name="cancellationToken">Cancels execution of <paramref name="descriptor" /> when signaled.</param>
    /// <returns>The completed test report.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="descriptor" /> is <see langword="null" />.
    /// </exception>
    public async ValueTask<TestReport> ExecuteAsync(
        TestDescriptor descriptor,
        Seed? explicitSeed,
        bool failOnSkip,
        int maxConcurrency,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        var startedAt = DateTimeOffset.UtcNow;
        var startTimestamp = Stopwatch.GetTimestamp();

        if (!string.IsNullOrWhiteSpace(descriptor.SkipReason))
        {
            var skipOutcome = failOnSkip
                ? new TestOutcome.Failed { Message = $"Test skipped under strict mode: {descriptor.SkipReason}" }
                : (TestOutcome)new TestOutcome.Skipped { Reason = descriptor.SkipReason };

            return new TestReport
            {
                Descriptor = descriptor,
                Outcome = skipOutcome,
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
        var effectiveConcurrency = Math.Max(1, maxConcurrency);

        TestExecutionContext? singleContext = null;

        (TestOutcome Outcome, IReadOnlyList<string> Logs, IReadOnlyList<TestArtifact> Artifacts) result;
        try
        {
            if (descriptor.Kind == TestKind.Test)
            {
                var clock = new DeterministicClock(SimulationEpochUtc);
                var trace = new SimulationTrace(clock);
                singleContext = new TestExecutionContext(_fixtures, rootSeed, trace, _serviceFactories, effectiveToken, clock);
                result = await ExecuteSingleAsync(descriptor, singleContext, failOnSkip, effectiveToken).ConfigureAwait(false);
            }
            else if (descriptor.Kind == TestKind.Theorem)
            {
                var clock = new DeterministicClock(SimulationEpochUtc);
                var trace = new SimulationTrace(clock);
                singleContext = new TestExecutionContext(_fixtures, rootSeed, trace, _serviceFactories, effectiveToken, clock);
                result = await TheoremTestExecutor.ExecuteAsync(descriptor, singleContext, failOnSkip, effectiveToken).ConfigureAwait(false);
            }
            else
            {
                result = descriptor.Kind switch
                {
                    TestKind.Property => await _propertyExecutor.ExecuteAsync(descriptor, rootSeed, explicitSeed.HasValue, failOnSkip, effectiveConcurrency, effectiveToken).ConfigureAwait(false),
                    TestKind.Simulation => await _simulationExecutor.ExecuteAsync(descriptor, rootSeed, explicitSeed.HasValue, failOnSkip, effectiveConcurrency, effectiveToken).ConfigureAwait(false),
                    _ => (new TestOutcome.Failed { Message = $"Unsupported test kind: {descriptor.Kind}." }, [], []),
                };
            }
        }
        catch (OperationCanceledException) when (timeoutCts is not null && timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            result = (
                new TestOutcome.Failed
                {
                    Message = $"Verification item timed out after {descriptor.TimeoutMilliseconds} ms.",
                },
                singleContext?.Logs ?? [],
                singleContext?.Artifacts ?? []);
        }

        return new TestReport
        {
            Descriptor = descriptor,
            Outcome = result.Outcome,
            StartedAtUtc = startedAt,
            Duration = Stopwatch.GetElapsedTime(startTimestamp),
            RootSeed = descriptor.Kind is TestKind.Property or TestKind.Simulation ? rootSeed : null,
            StandardOutput = FormatOutcomeSummary(result.Outcome),
            Logs = result.Logs,
            Artifacts = result.Artifacts,
        };
    }

    /// <summary>
    ///     Maps a <see cref="TestSkippedException" /> to a skipped outcome or a strict-mode failure.
    /// </summary>
    /// <param name="exception">The skip exception.</param>
    /// <param name="failOnSkip">Whether skips fail under strict mode.</param>
    /// <returns>The resulting test outcome.</returns>
    internal static TestOutcome CreateSkippedOutcome(TestSkippedException exception, bool failOnSkip)
    {
        return failOnSkip
            ? new TestOutcome.Failed { Message = $"Test skipped under strict mode: {exception.Reason}", Exception = exception }
            : new TestOutcome.Skipped { Reason = exception.Reason };
    }

    /// <summary>
    ///     Executes one deterministic <c>[Test]</c> descriptor.
    /// </summary>
    /// <param name="descriptor">The descriptor.</param>
    /// <param name="context">The active test execution context.</param>
    /// <param name="failOnSkip">Whether skips fail the test under strict mode.</param>
    /// <param name="cancellationToken">Cancels the test invocation when signaled.</param>
    /// <returns>The test outcome paired with captured logs and artifacts.</returns>
    private static async ValueTask<(TestOutcome Outcome, IReadOnlyList<string> Logs, IReadOnlyList<TestArtifact> Artifacts)> ExecuteSingleAsync(
        TestDescriptor descriptor,
        TestExecutionContext context,
        bool failOnSkip,
        CancellationToken cancellationToken)
    {
        try
        {
            await descriptor.InvokeAsync(context).ConfigureAwait(false);
            return (new TestOutcome.Passed(), context.Logs, context.Artifacts);
        }
        catch (TestSkippedException ex)
        {
            return (CreateSkippedOutcome(ex, failOnSkip), context.Logs, context.Artifacts);
        }
        catch (AssertionException ex)
        {
            return (new TestOutcome.Failed { Message = ex.Message, Exception = ex }, context.Logs, context.Artifacts);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return (new TestOutcome.Failed { Message = $"{ex.GetType().Name}: {ex.Message}", Exception = ex }, context.Logs, context.Artifacts);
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
    ///     Formats an optional concise output summary for a completed outcome without duplicating captured logs.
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
