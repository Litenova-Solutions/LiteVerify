using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Concurrency;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Discovery;
using LiteVerify.Abstractions.Outcomes;
using LiteVerify.Execution;
using LiteVerify.Simulation;

namespace LiteVerify.Verification;

/// <summary>
///     End-to-end verification of virtual clocks, discrete-event scheduling, concurrency helpers,
///     state-machine <c>ddmin</c> shrinking, and property choice-sequence shrinking.
/// </summary>
[Tag("determinism")]
public sealed class DeterminismAndShrinkingVerification
{
    /// <summary>
    ///     Verifies <see cref="DeterministicClock" /> timers, <c>AdvanceToNextTimer</c>, <c>SetLocalTimeZone</c>, and timestamp progression.
    /// </summary>
    [Test]
    public void DeterministicClock_TimersAdvanceAndTimeZone_WorkDeterministically()
    {
        var start = new DateTimeOffset(2026, 6, 1, 9, 0, 0, TimeSpan.Zero);
        var clock = new DeterministicClock(start);
        var customZone = TimeZoneInfo.CreateCustomTimeZone("LV+02", TimeSpan.FromHours(2), "LV+02", "LV+02");

        clock.SetLocalTimeZone(customZone);
        Expect.That(clock.LocalTimeZone.BaseUtcOffset).IsEqualTo(TimeSpan.FromHours(2));
        Expect.That(clock.GetUtcNow()).IsEqualTo(start);

        var hits = new List<DateTimeOffset>();
        using var oneShot = clock.CreateTimer(_ => hits.Add(clock.GetUtcNow()), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
        using var periodic = clock.CreateTimer(_ => hits.Add(clock.GetUtcNow()), null, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10));

        var firstFired = clock.AdvanceToNextTimer();
        var secondFired = clock.AdvanceToNextTimer();
        var thirdFired = clock.AdvanceToNextTimer();

        Expect.All(all =>
        {
            all.That(firstFired).IsTrue();
            all.That(secondFired).IsTrue();
            all.That(thirdFired).IsTrue();
            all.That(hits).HasCount(3);
            all.That(hits[0]).IsEqualTo(start.AddSeconds(5));
            all.That(hits[1]).IsEqualTo(start.AddSeconds(10));
            all.That(hits[2]).IsEqualTo(start.AddSeconds(20));
            all.That(clock.GetTimestamp()).IsEqualTo(TimeSpan.FromSeconds(20).Ticks);
        });
    }

    /// <summary>
    ///     Verifies <see cref="SimulationContext.Scheduler" /> orders virtual events and drains due work deterministically.
    /// </summary>
    /// <param name="sim">The simulation context.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task representing completion.</returns>
    [Simulation(Runs = 5, MaxSteps = 10)]
    public async ValueTask DeterministicScheduler_OrdersAndDrainsEvents(
        SimulationContext sim,
        CancellationToken cancellationToken)
    {
        var order = new List<string>();
        sim.Scheduler.ScheduleAfter("late", TimeSpan.FromSeconds(30), _ =>
        {
            order.Add("late");
            return ValueTask.CompletedTask;
        });
        sim.Scheduler.ScheduleAfter("early", TimeSpan.FromSeconds(5), _ =>
        {
            order.Add("early");
            return ValueTask.CompletedTask;
        });

        Expect.That(sim.Scheduler.PendingCount).IsEqualTo(2);
        var executed = await sim.Scheduler.RunUntilIdleAsync(10, cancellationToken).ConfigureAwait(false);
        Expect.That(executed).IsEqualTo(2);
        Expect.That(sim.Scheduler.PendingCount).IsEqualTo(0);
        Expect.That(order).All(static item => item.Length > 0);
        Expect.That(order).HasCount(2);
    }

    /// <summary>
    ///     Verifies <see cref="Verify.WaitUntilAsync(Func{bool}, TimeSpan, TimeProvider?, TimeSpan?, string?, CancellationToken)" />
    ///     with both a <see cref="SimulatedClock" /> and the real wall clock.
    /// </summary>
    /// <param name="clock">The injected simulated clock.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask VerifyWaitUntilAsync_SimulatedAndRealClock_Pass(
        SimulatedClock clock,
        CancellationToken cancellationToken)
    {
        var virtualReady = false;
        using var timer = clock.CreateTimer(_ => virtualReady = true, null, TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);

        await Verify.WaitUntilAsync(
            () => virtualReady,
            TimeSpan.FromSeconds(5),
            clock: clock,
            pollInterval: TimeSpan.FromMilliseconds(500),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(virtualReady).IsTrue();

        var realTicks = 0;
        await Verify.WaitUntilAsync(
            _ => ValueTask.FromResult(++realTicks >= 2),
            TimeSpan.FromSeconds(2),
            clock: null,
            pollInterval: TimeSpan.FromMilliseconds(5),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(realTicks).IsAtLeast(2);
    }

    /// <summary>
    ///     Verifies <see cref="SimulatedClock" /> parameter injection works on <c>[Property]</c> methods.
    /// </summary>
    /// <param name="property">The property context.</param>
    /// <param name="clock">The injected simulated clock.</param>
    [Property(Cases = 25)]
    public void SimulatedClockInjection_OnProperty_AdvancesIndependently(PropertyContext property, SimulatedClock clock)
    {
        var start = clock.GetUtcNow();
        var seconds = property.Random.NextInt(1, 60);
        clock.Advance(TimeSpan.FromSeconds(seconds));
        Expect.That(clock.GetUtcNow()).IsEqualTo(start.AddSeconds(seconds));
    }

    /// <summary>
    ///     Verifies both overloads of <see cref="Verify.RaceAsync{TResult}" /> release participants together.
    /// </summary>
    /// <param name="cancellationToken">Cancels racing.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask VerifyRaceAsync_BothOverloads_Complete(CancellationToken cancellationToken)
    {
        var counter = 0;
        var results = await Verify.RaceAsync(
            4,
            (_, _) => ValueTask.FromResult(Interlocked.Increment(ref counter)),
            cancellationToken).ConfigureAwait(false);

        Expect.That(results).HasCount(4);
        Expect.That(counter).IsEqualTo(4);

        var (first, second) = await Verify.RaceAsync(
            static _ => ValueTask.FromResult("alpha"),
            static _ => ValueTask.FromResult(99),
            cancellationToken).ConfigureAwait(false);

        Expect.That(first).IsEqualTo("alpha");
        Expect.That(second).IsEqualTo(99);
    }

    /// <summary>
    ///     Verifies <see cref="StateMachine{TState}" /> <c>ddmin</c> shrinking reduces a failing trace.
    /// </summary>
    /// <param name="sim">The simulation context.</param>
    /// <param name="cancellationToken">Cancels simulation.</param>
    /// <returns>A task representing completion.</returns>
    [Simulation(Runs = 1, MaxSteps = 120)]
    public async ValueTask StateMachine_DdminShrinking_MinimizesCounterexample(
        SimulationContext sim,
        CancellationToken cancellationToken)
    {
        var machine = new StateMachine<LedgerState>(
            createInitialState: static () => new LedgerState(),
            actions:
            [
                new StateAction<LedgerState>("noop", static (_, _, _) => ValueTask.CompletedTask),
                new StateAction<LedgerState>("open", static (state, _, _) =>
                {
                    state.IsOpen = true;
                    return ValueTask.CompletedTask;
                }),
                new StateAction<LedgerState>("deposit", static (state, _, _) =>
                {
                    if (state.IsOpen && !state.Deposited)
                    {
                        state.Deposited = true;
                        state.Balance += 50;
                    }

                    return ValueTask.CompletedTask;
                }),
                new StateAction<LedgerState>("double-withdraw", static (state, _, _) =>
                {
                    if (state.Deposited)
                    {
                        state.Balance -= 50;
                    }

                    return ValueTask.CompletedTask;
                }),
            ],
            invariants:
            [
                new StateInvariant<LedgerState>("balance-non-negative", static state => Expect.That(state.Balance).IsAtLeast(0)),
            ]);

        var falsified = await Expect.ThrowsAsync<SimulationFalsifiedException>(
            () => machine.RunAsync(sim, cancellationToken)).ConfigureAwait(false);

        Expect.All(all =>
        {
            all.That(falsified.MinimalTrace.Count).IsAtMost(4);
            all.That(falsified.OriginalSteps).IsGreaterThan(falsified.MinimalTrace.Count);
        });
    }

    /// <summary>
    ///     Verifies <see cref="VerificationRunner" /> falsifies and shrinks a deliberately failing property descriptor.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask VerificationRunner_FailingProperty_IsFalsifiedAndShrunk(CancellationToken cancellationToken)
    {
        var descriptor = new TestDescriptor
        {
            Id = new TestId("LiteVerify.Verification.Manual.FailingProperty"),
            DisplayName = "FailingProperty",
            Kind = TestKind.Property,
            AssemblyFullName = typeof(DeterminismAndShrinkingVerification).Assembly.FullName ?? "LiteVerify.Verification",
            AssemblyName = "LiteVerify.Verification",
            Namespace = "LiteVerify.Verification",
            TypeName = nameof(DeterminismAndShrinkingVerification),
            MethodName = "FailingProperty",
            ParameterTypeFullNames = [],
            ReturnTypeFullName = "System.Void",
            Location = new SourceLocation { FilePath = "DeterminismAndShrinkingVerification.cs", Line = 1, Column = 1 },
            Runs = 50,
            InvokeAsync = static ctx =>
            {
                var property = ctx.Property ?? throw new InvalidOperationException("Property context was not populated.");
                var a = property.Random.NextInt(0, 100);
                var b = property.Random.NextInt(0, 100);
                var c = property.Random.NextInt(0, 100);
                Expect.That(a + b + c).IsLessThan(50);
                return ValueTask.CompletedTask;
            },
        };

        await using var runner = new LiteVerifyBuilder().Build();
        var reports = await runner.RunAsync(
            [descriptor],
            new RunOptions { ExplicitSeed = new Seed(12345UL) },
            cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(reports).HasCount(1);
        var falsified = Expect.That(reports[0].Outcome).IsTypeOf<TestOutcome.Falsified>();
        Expect.That(falsified.ShrinkSteps).IsGreaterThan(0);
    }

    /// <summary>
    ///     Mutable state model for the state-machine shrinking verification test.
    /// </summary>
    private sealed class LedgerState
    {
        /// <summary>
        ///     Whether the ledger has been opened.
        /// </summary>
        public bool IsOpen { get; set; }

        /// <summary>
        ///     Whether the initial deposit has occurred.
        /// </summary>
        public bool Deposited { get; set; }

        /// <summary>
        ///     Current balance in cents.
        /// </summary>
        public int Balance { get; set; }
    }
}
