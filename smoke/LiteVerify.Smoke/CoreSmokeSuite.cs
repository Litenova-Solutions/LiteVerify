using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Concurrency;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Outcomes;
using LiteVerify.Simulation;
using LiteVerify.Theorems.Z3.Solving;

namespace LiteVerify.Smoke;

[Tag("smoke")]
public sealed class CoreSmokeSuite
{
    [Test]
    [Case(1000, 2100, 210)]
    [Case(101, 2100, 21)]
    [Case(999, 900, 90)]
    [Case(0, 2100, 0)]
    public void HalfUpVatRounding_MatchesExpectedCents(long netCents, long vatRateBps, long expectedVatCents)
    {
        var vatCents = ((netCents * vatRateBps) + 5000) / 10000;
        Expect.That(vatCents).IsEqualTo(expectedVatCents);
    }

    [Property(Cases = 500)]
    public void RefundSplit_NeverExceedsCapturedAmount(PropertyContext property)
    {
        var captured = property.Random.NextInt64(1, 100_000 * property.Size);
        var partA = property.Random.NextInt64(0, captured + 1);
        var remaining = captured - partA;
        var partB = property.Random.NextInt64(0, remaining + 1);

        Expect.All(all =>
        {
            all.That(partA + partB).IsAtMost(captured);
            all.That(captured - partA - partB).IsAtLeast(0L);
        });
    }

    [Simulation(Runs = 250, MaxSteps = 400)]
    public async ValueTask VirtualClockAndOutboxDeduplication_PreservesExactCount(
        SimulationContext sim,
        CancellationToken cancellationToken)
    {
        var processed = new HashSet<int>();
        var totalAppliedCents = 0L;
        var expectedAppliedCents = 0L;
        var nextId = 1;

        for (var step = 0; step < sim.MaxSteps; step++)
        {
            var action = sim.Random.NextInt(0, 3);
            if (action == 0)
            {
                var id = nextId++;
                var amount = sim.Random.NextInt64(100, 5_000);
                expectedAppliedCents += amount;
                var delay = TimeSpan.FromMinutes(sim.Random.NextInt(1, 180));

                sim.Scheduler.ScheduleAfter($"deliver:{id}", delay, _ =>
                {
                    if (processed.Add(id))
                    {
                        totalAppliedCents += amount;
                    }

                    return ValueTask.CompletedTask;
                });

                if (sim.Random.NextBool(sim.Faults.DuplicateDeliveryRate))
                {
                    sim.Scheduler.ScheduleAfter($"dup:{id}", delay + TimeSpan.FromMinutes(1), _ =>
                    {
                        if (processed.Add(id))
                        {
                            totalAppliedCents += amount;
                        }

                        return ValueTask.CompletedTask;
                    });
                }
            }
            else if (action == 1)
            {
                sim.Clock.Advance(TimeSpan.FromHours(sim.Random.NextInt(1, 24)));
                await sim.Scheduler.RunDueAsync(cancellationToken);
            }
            else
            {
                await sim.Scheduler.StepNextAsync(cancellationToken);
            }
        }

        await sim.Scheduler.RunUntilIdleAsync(sim.MaxSteps * 4, cancellationToken);
        Expect.That(totalAppliedCents).IsEqualTo(expectedAppliedCents);
    }

    [Theorem]
    public void CreditNoteVat_NeverExceedsInvoiceVat_ForAllValidAmounts(SmtSolver solver)
    {
        var invoiceNet = solver.Variable("invoice_net_cents");
        var creditNet = solver.Variable("credit_net_cents");
        var vatRateBps = solver.Variable("vat_rate_bps");

        solver.Assume(invoiceNet > 0 & invoiceNet <= 10_000_000_000L);
        solver.Assume(creditNet > 0 & creditNet <= invoiceNet);
        solver.Assume(vatRateBps >= 0 & vatRateBps <= 3000);

        var invoiceVat = ((invoiceNet * vatRateBps) + 5000) / 10000;
        var creditVat = ((creditNet * vatRateBps) + 5000) / 10000;
        var creditGross = creditNet + creditVat;

        solver.Prove(
            creditVat >= 0 &
            creditVat <= invoiceVat &
            creditGross.Eq(creditNet + creditVat),
            "Credit note VAT must never exceed invoiced VAT and gross must balance net + VAT.");
    }

    [Theorem]
    public void MutantDetection_Z3FindsExactCounterexampleForBrokenFeeFormula(SmtSolver solver)
    {
        var captured = solver.Variable("captured_cents");
        var fee = solver.Variable("fee_cents");

        solver.Assume(captured >= 100 & captured <= 1_000_000);
        // Deliberately buggy formula: fee = captured + 1 can exceed captured!
        solver.Assume(fee.Eq(captured + 1));

        var outcome = solver.Check(fee <= captured);
        Expect.That(outcome is ProofOutcome.Counterexample).IsTrue();
        var counterexample = (ProofOutcome.Counterexample)outcome;
        Expect.That(counterexample.Assignments.ContainsKey("captured_cents")).IsTrue();
    }

    [Test]
    [Tag("concurrency")]
    public async ValueTask VerifyRaceAsync_SynchronizesAllParticipantsCleanly(CancellationToken cancellationToken)
    {
        var sharedCounter = 0;
        var results = await Verify.RaceAsync(
            8,
            (_, _) => ValueTask.FromResult(Interlocked.Increment(ref sharedCounter)),
            cancellationToken);

        Expect.All(all =>
        {
            all.That(results.Count).IsEqualTo(8);
            all.That(sharedCounter).IsEqualTo(8);
        });
    }

    [Simulation(Runs = 1, MaxSteps = 200)]
    [Tag("shrinker")]
    public async ValueTask StateMachineDeltaShrinker_Reduces200StepFailureToMinimalCausalSteps(
        SimulationContext sim,
        CancellationToken cancellationToken)
    {
        // Hidden 3-step bug: Activate -> Charge -> DoubleRefund violates Balance >= 0 amidst noisy NoOp steps.
        var machine = new StateMachine<BuggyAccountState>(
            createInitialState: static () => new BuggyAccountState(),
            actions:
            [
                new StateAction<BuggyAccountState>("noop", static (_, _, _) => ValueTask.CompletedTask),
                new StateAction<BuggyAccountState>("activate", static (s, _, _) =>
                {
                    s.IsActive = true;
                    return ValueTask.CompletedTask;
                }),
                new StateAction<BuggyAccountState>("charge", static (s, _, _) =>
                {
                    if (s.IsActive && !s.Charged)
                    {
                        s.Charged = true;
                        s.Balance += 100;
                    }

                    return ValueTask.CompletedTask;
                }),
                new StateAction<BuggyAccountState>("buggy-refund", static (s, _, _) =>
                {
                    if (s.Charged)
                    {
                        s.Balance -= 100; // Deliberately allows double refund!
                    }

                    return ValueTask.CompletedTask;
                }),
            ],
            invariants:
            [
                new StateInvariant<BuggyAccountState>("non-negative-balance", static s => Expect.That(s.Balance).IsAtLeast(0)),
            ]);

        var falsified = await Expect.ThrowsAsync<SimulationFalsifiedException>(
            () => machine.RunAsync(sim, cancellationToken));

        Expect.All(all =>
        {
            all.That(falsified.MinimalTrace.Count).IsAtMost(4);
            all.That(falsified.OriginalSteps).IsGreaterThan(falsified.MinimalTrace.Count);
        });
    }

    private sealed class BuggyAccountState
    {
        public bool IsActive { get; set; }

        public bool Charged { get; set; }

        public int Balance { get; set; }
    }
}
