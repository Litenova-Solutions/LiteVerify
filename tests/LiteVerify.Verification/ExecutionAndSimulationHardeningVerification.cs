using System.Diagnostics.Metrics;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Discovery;
using LiteVerify.Abstractions.Execution;
using LiteVerify.Abstractions.Outcomes;
using LiteVerify.Diagnostics;
using LiteVerify.Execution;
using LiteVerify.Simulation;
using LiteVerify.Streams;

namespace LiteVerify.Verification;

/// <summary>
///     Hardening verification for property seed replay, parallel skip masking, timeout diagnostics,
///     <see cref="StateMachine{TState}" /> disposal and guard errors, <see cref="DeterministicClock" /> ordering
///     and atomicity, <see cref="FaultInjectingDuplexStream" /> concurrent limits, and <see cref="ScopedMetricCapture" />.
/// </summary>
[Tag("determinism")]
[Tag("execution")]
public sealed class ExecutionAndSimulationHardeningVerification
{
    /// <summary>
    ///     Verifies a shrunk property's reported <see cref="TestOutcome.Falsified.Seed" /> reproduces
    ///     the failure on direct replay without needing a choice tape.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask PropertyShrinking_ReturnedSeedReproducesFailure(CancellationToken cancellationToken)
    {
        var descriptor = CreateDescriptor(
            "Property.SeedReplay",
            TestKind.Property,
            ctx =>
            {
                var value = ctx.Property!.Random.NextInt(0, 100);
                Expect.That(value).IsLessThan(50);
                return ValueTask.CompletedTask;
            },
            runs: 200);

        var builder = new LiteVerifyBuilder().AddManifest(new InlineManifest([descriptor]));
        await using var runner = builder.Build();
        var reports = await runner.RunAsync(
            [descriptor],
            new RunOptions { ExplicitSeed = new Seed(424242UL), MaxConcurrency = 1 },
            cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(reports[0].Outcome).IsTypeOf<TestOutcome.Falsified>();
        var falsified = (TestOutcome.Falsified)reports[0].Outcome;

        var replayReports = await runner.RunAsync(
            [descriptor],
            new RunOptions { ExplicitSeed = falsified.Seed, MaxConcurrency = 1 },
            cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(replayReports[0].Outcome).IsTypeOf<TestOutcome.Falsified>();
    }

    /// <summary>
    ///     Verifies a <see cref="TestSkippedException" /> on an earlier case index in a parallel property sweep
    ///     does not mask a real <see cref="AssertionException" /> on another case.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask ParallelPropertySweep_SkipDoesNotMaskFailure(CancellationToken cancellationToken)
    {
        foreach (var runs in new[] { 6, 80 })
        {
            var descriptor = CreateDescriptor(
                $"Property.SkipAndFail.{runs}",
                TestKind.Property,
                ctx =>
                {
                    if (ctx.Property!.CaseIndex == 0)
                    {
                        Skip.Always("skip first index");
                    }

                    if (ctx.Property!.CaseIndex == 3)
                    {
                        Expect.Fail("real failure on index 3");
                    }

                    return ValueTask.CompletedTask;
                },
                runs: runs);

            var builder = new LiteVerifyBuilder().AddManifest(new InlineManifest([descriptor]));
            await using var runner = builder.Build();
            var reports = await runner.RunAsync(
                [descriptor],
                new RunOptions { MaxConcurrency = 4 },
                cancellationToken: cancellationToken).ConfigureAwait(false);

            Expect.That(reports[0].Outcome).IsTypeOf<TestOutcome.Falsified>();
            var falsified = (TestOutcome.Falsified)reports[0].Outcome;
            Expect.That(falsified.Message).Contains("real failure");
        }
    }

    /// <summary>
    ///     Verifies logs and artifacts emitted before a test timeout are preserved on the resulting report.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask Timeout_PreservesLogsAndArtifacts(CancellationToken cancellationToken)
    {
        var descriptor = CreateDescriptor(
            "Timeout.Diagnostics",
            TestKind.Test,
            async ctx =>
            {
                ctx.Log("before-timeout-log");
                ctx.AttachText("before.txt", "before-timeout-artifact", "diagnostic");
                await Task.Delay(TimeSpan.FromSeconds(5), ctx.CancellationToken).ConfigureAwait(false);
            },
            timeoutMs: 100);

        var builder = new LiteVerifyBuilder().AddManifest(new InlineManifest([descriptor]));
        await using var runner = builder.Build();
        var reports = await runner.RunAsync([descriptor], cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(reports[0].Outcome).IsTypeOf<TestOutcome.Failed>();
        Expect.That(reports[0].Logs).ContainsItem("before-timeout-log");
        Expect.That(reports[0].Artifacts.Any(a => a.Name == "before.txt")).IsTrue();
    }

    /// <summary>
    ///     Verifies <see cref="StateMachine{TState}" /> disposes <see cref="IDisposable" /> and
    ///     <see cref="IAsyncDisposable" /> states across shrinking replays.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask StateMachine_DisposesStatesAcrossShrinkingReplays(CancellationToken cancellationToken)
    {
        var created = 0;
        var disposed = 0;

        var machine = new StateMachine<TrackedState>(
            () =>
            {
                Interlocked.Increment(ref created);
                return new TrackedState(() => Interlocked.Increment(ref disposed));
            },
            [
                new StateAction<TrackedState>("inc", (state, _, _) =>
                {
                    state.Count++;
                    return ValueTask.CompletedTask;
                }),
            ],
            [
                new StateInvariant<TrackedState>("lt3", state => Expect.That(state.Count).IsLessThan(3)),
            ]);

        var descriptor = CreateDescriptor(
            "StateMachine.DisposeReplay",
            TestKind.Simulation,
            async ctx =>
            {
                await machine.RunAsync(ctx.Simulation!, ctx.CancellationToken).ConfigureAwait(false);
            },
            runs: 1,
            maxSteps: 10);

        var builder = new LiteVerifyBuilder().AddManifest(new InlineManifest([descriptor]));
        await using var runner = builder.Build();
        var reports = await runner.RunAsync(
            [descriptor],
            new RunOptions { ExplicitSeed = new Seed(99UL), MaxConcurrency = 1 },
            cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(reports[0].Outcome).IsTypeOf<TestOutcome.Falsified>();
        Expect.That(created).IsGreaterThan(1);
        Expect.That(disposed).IsEqualTo(created);
    }

    /// <summary>
    ///     Verifies <see cref="StateMachine{TState}" /> passes through <see cref="TestSkippedException" />
    ///     and captures the failing step when <c>CanExecute</c> throws.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask StateMachine_SkipPassesThroughAndCanExecuteThrowIsCaptured(CancellationToken cancellationToken)
    {
        var skipMachine = new StateMachine<object>(
            () => new object(),
            [
                new StateAction<object>("skip", (_, _, _) =>
                {
                    Skip.Always("skip-me");
                    return ValueTask.CompletedTask;
                }),
            ],
            [
                new StateInvariant<object>("ok", _ => { }),
            ]);

        var skipDescriptor = CreateDescriptor(
            "StateMachine.Skip",
            TestKind.Simulation,
            async ctx =>
            {
                await skipMachine.RunAsync(ctx.Simulation!, ctx.CancellationToken).ConfigureAwait(false);
            },
            runs: 1,
            maxSteps: 3);

        var guardMachine = new StateMachine<object>(
            () => new object(),
            [
                new StateAction<object>(
                    "guarded",
                    (_, _, _) => ValueTask.CompletedTask,
                    canExecute: _ => throw new InvalidOperationException("guard-boom")),
            ],
            [
                new StateInvariant<object>("ok", _ => { }),
            ]);

        var guardDescriptor = CreateDescriptor(
            "StateMachine.GuardThrow",
            TestKind.Simulation,
            async ctx =>
            {
                await guardMachine.RunAsync(ctx.Simulation!, ctx.CancellationToken).ConfigureAwait(false);
            },
            runs: 1,
            maxSteps: 3);

        var builder = new LiteVerifyBuilder().AddManifest(new InlineManifest([skipDescriptor, guardDescriptor]));
        await using var runner = builder.Build();
        var reports = await runner.RunAsync(
            [skipDescriptor, guardDescriptor],
            new RunOptions { ExplicitSeed = new Seed(1UL), MaxConcurrency = 1 },
            cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(reports[0].Outcome).IsTypeOf<TestOutcome.Skipped>();
        Expect.That(reports[1].Outcome).IsTypeOf<TestOutcome.Falsified>();
        var falsified = (TestOutcome.Falsified)reports[1].Outcome;
        Expect.That(falsified.Message).Contains("guard-boom");
    }

    /// <summary>
    ///     Verifies equal-due-time timer tie-breaking matches across <c>AdvanceTo</c> and
    ///     <c>AdvanceToNextTimer</c>, and concurrent <c>Advance</c> calls update time atomically.
    /// </summary>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask DeterministicClock_TieBreakingAndConcurrentAdvance_AreConsistent()
    {
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        var orderAdvanceTo = new List<string>();
        var clockA = new DeterministicClock(start);
        using var tA1 = clockA.CreateTimer(_ => orderAdvanceTo.Add("first"), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
        using var tA2 = clockA.CreateTimer(_ => orderAdvanceTo.Add("second"), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
        clockA.AdvanceTo(start.AddSeconds(5));

        var orderNext = new List<string>();
        var clockB = new DeterministicClock(start);
        using var tB1 = clockB.CreateTimer(_ => orderNext.Add("first"), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
        using var tB2 = clockB.CreateTimer(_ => orderNext.Add("second"), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
        _ = clockB.AdvanceToNextTimer();
        _ = clockB.AdvanceToNextTimer();

        Expect.That(orderAdvanceTo).SequenceEqual(orderNext);

        var concurrentClock = new DeterministicClock(start);
        var tasks = Enumerable.Range(0, 16)
            .Select(_ => Task.Run(() =>
            {
                for (var i = 0; i < 50; i++)
                {
                    concurrentClock.Advance(TimeSpan.FromTicks(10));
                }
            }))
            .ToArray();

        await Task.WhenAll(tasks).ConfigureAwait(false);
        Expect.That(concurrentClock.GetUtcNow()).IsEqualTo(start + TimeSpan.FromTicks(16 * 50 * 10));
        Expect.That(concurrentClock.GetTimestamp()).IsEqualTo(16 * 50 * 10);
    }

    /// <summary>
    ///     Verifies concurrent writes on <see cref="FaultInjectingDuplexStream" /> strictly obey <c>FailAfterBytes</c>.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask FaultInjectingDuplexStream_ConcurrentWrites_ObeyFailAfterBytes(CancellationToken cancellationToken)
    {
        var (left, right) = FaultInjectingDuplexStream.CreatePair(new StreamFaultOptions
        {
            FailAfterBytes = 100,
            FaultExceptionFactory = () => new IOException("limit-exceeded"),
        });

        using (left)
        using (right)
        {
            var payload = new byte[10];
            var succeeded = 0;
            var failed = 0;

            var writers = Enumerable.Range(0, 20)
                .Select(_ => Task.Run(async () =>
                {
                    try
                    {
                        await left.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
                        Interlocked.Increment(ref succeeded);
                    }
                    catch (IOException)
                    {
                        Interlocked.Increment(ref failed);
                    }
                }, cancellationToken))
                .ToArray();

            await Task.WhenAll(writers).ConfigureAwait(false);
            Expect.That(succeeded).IsAtMost(10);
            Expect.That(failed).IsGreaterThan(0);
            Expect.That(succeeded + failed).IsEqualTo(20);
        }
    }

    /// <summary>
    ///     Verifies <see cref="ScopedMetricCapture" /> double-dispose idempotency, instance-isolated scopes,
    ///     and capture of <see cref="float" />, <see cref="short" />, <see cref="byte" />, and <see cref="decimal" /> instruments.
    /// </summary>
    [Test]
    public void ScopedMetricCapture_ScopeIsolationIdempotencyAndNumericTypes_Work()
    {
        var meterName = $"LiteVerify.Hardening.{Guid.NewGuid():N}";
        using var meter = new Meter(meterName);
        var floatHist = meter.CreateHistogram<float>("lv.float");
        var shortCounter = meter.CreateCounter<short>("lv.short");
        var byteCounter = meter.CreateCounter<byte>("lv.byte");
        var decimalHist = meter.CreateHistogram<decimal>("lv.decimal");

        using var captureA = new ScopedMetricCapture(meterName);
        using var captureB = new ScopedMetricCapture(meterName);

        var scopeA = captureA.EnterScope("scope", "A");
        scopeA.Dispose();
        scopeA.Dispose();

        using (captureA.EnterScope("scope", "A"))
        using (captureB.EnterScope("scope", "B"))
        {
            floatHist.Record(1.5f, new KeyValuePair<string, object?>("scope", "A"));
            shortCounter.Add(2, new KeyValuePair<string, object?>("scope", "A"));
            byteCounter.Add(3, new KeyValuePair<string, object?>("scope", "B"));
            decimalHist.Record(4.25m, new KeyValuePair<string, object?>("scope", "A"));
        }

        Expect.That(captureA.Measurements.Any(m => m.InstrumentName == "lv.float")).IsTrue();
        Expect.That(captureA.Measurements.Any(m => m.InstrumentName == "lv.short")).IsTrue();
        Expect.That(captureA.Measurements.Any(m => m.InstrumentName == "lv.decimal")).IsTrue();
        Expect.That(captureA.Measurements.Any(m => m.InstrumentName == "lv.byte")).IsFalse();

        Expect.That(captureB.Measurements.Any(m => m.InstrumentName == "lv.byte")).IsTrue();
        Expect.That(captureB.Measurements.Any(m => m.InstrumentName == "lv.short")).IsFalse();
    }

    private static TestDescriptor CreateDescriptor(
        string name,
        TestKind kind,
        Func<TestExecutionContext, ValueTask> invokeAsync,
        int runs = 1,
        int timeoutMs = 0,
        int maxSteps = 0)
    {
        return new TestDescriptor
        {
            Id = new TestId($"LiteVerify.Verification.{name}"),
            DisplayName = name,
            Kind = kind,
            AssemblyFullName = typeof(ExecutionAndSimulationHardeningVerification).Assembly.FullName ?? string.Empty,
            AssemblyName = typeof(ExecutionAndSimulationHardeningVerification).Assembly.GetName().Name ?? string.Empty,
            Namespace = "LiteVerify.Verification",
            TypeName = nameof(ExecutionAndSimulationHardeningVerification),
            MethodName = name.Replace('.', '_'),
            ParameterTypeFullNames = [],
            ReturnTypeFullName = typeof(ValueTask).FullName ?? "System.Threading.Tasks.ValueTask",
            Location = new SourceLocation("ExecutionAndSimulationHardeningVerification.cs", 1, 1),
            InvokeAsync = invokeAsync,
            Runs = runs,
            MaxSteps = maxSteps,
            TimeoutMilliseconds = timeoutMs,
        };
    }

    private sealed class InlineManifest : IVerificationManifest
    {
        public InlineManifest(IReadOnlyList<TestDescriptor> tests)
        {
            Tests = tests;
        }

        public IReadOnlyList<TestDescriptor> Tests { get; }
    }

    private sealed class TrackedState : IAsyncDisposable, IDisposable
    {
        private readonly Action _onDispose;
        private int _disposed;

        public TrackedState(Action onDispose)
        {
            _onDispose = onDispose;
        }

        public int Count { get; set; }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                _onDispose();
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
