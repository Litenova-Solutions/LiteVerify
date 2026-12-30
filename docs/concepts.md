# Core Concepts

LiteVerify is a .NET 11 test and verification framework built around four primitives: concrete examples, generated properties, deterministic simulations, and optional mathematical proofs. This page defines each concept for developers who already write unit or integration tests and want to know what bugs each technique catches and when to apply it.

You do not need all four primitives on day one. Most teams start with `[Test]` and `[Case]` methods, add database or broker fixtures when they need real boundary checks, and adopt `[Property]`, `[Simulation]`, and `[Theorem]` where each one removes bugs or repetitive setup.

## Four Verification Primitives

Traditional test frameworks give you one shape: pick an input by hand, run your code, and assert the output. That shape fits specific contracts and regressions, but it leaves gaps when a rule must hold across millions of inputs, when behavior depends on timers and retries, or when a rounding formula must hold for every amount in a range. LiteVerify assigns each job to its own attribute.

| Primitive | Meaning | What It Catches | When to Use It |
| :--- | :--- | :--- | :--- |
| `[Test]` + `[Case]` | Check specific inputs and expected outputs | Contract mismatches, error codes, SQL constraints, regressions | Every project from day one |
| `[Property]` | Generate hundreds of random inputs and check a rule | Boundary bugs, rounding edge cases, round-trip failures | Rules that hold for every valid input |
| `[Simulation]` | Run stateful code under a virtual clock and injected faults | Retry storms, duplicate deliveries, clock skew, illegal states | Timers, queues, outboxes, leases, workflows |
| `[Theorem]` | Ask the Z3 solver to check every valid input symbolically | Arithmetic or policy violations that sampling misses | Money, tax, fee, or quota formulas |

The examples below apply all four primitives to one invoicing rule: calculating value-added tax (VAT) in integer cents and applying partial refunds.

### Example Testing With Test and Case

An example test verifies one concrete scenario chosen by hand. You pass exact inputs, call production code, and check exact outputs with `Expect.That(...)`. Adding `[Case(...)]` runs the method once for each row of inputs.

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;

public sealed class RefundExamples
{
    [Test]
    [Case(1000, 2100, 210)]
    [Case(101, 2100, 21)]
    public void HalfUpVatRounding_MatchesExpectedCents(long netCents, long vatRateBps, long expectedVatCents)
    {
        var vatCents = ((netCents * vatRateBps) + 5000) / 10000;
        Expect.That(vatCents).IsEqualTo(expectedVatCents);
    }
}
```

Example tests are fast and readable, and they fit concrete specifications, error messages, serialization snapshots, and real database checks. Their limit is input coverage: if a rounding bug occurs only when `netCents` ends in `99` at a `7.5%` rate, the suite misses it unless someone writes that row.

### Property-Based Testing With Property

Property-based testing reverses that workflow. Instead of writing input-output pairs by hand, you state a **property** (an invariant that holds for every valid input) and let LiteVerify generate hundreds of inputs from a deterministic random generator (`PropertyContext.Random`).

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Determinism;

public sealed class RefundProperties
{
    [Property(Cases = 500)]
    public void TwoPartRefund_NeverExceedsCapturedAmount(PropertyContext property)
    {
        var captured = property.Random.NextInt64(1, 100_000 * property.Size);
        var first = property.Random.NextInt64(0, captured + 1);
        var second = property.Random.NextInt64(0, captured - first + 1);

        Expect.That(first + second).IsAtMost(captured);
    }
}
```

Two mechanisms keep property failures debuggable:

1. **Seeded reproducibility:** Each sweep starts from a 64-bit hexadecimal `Seed` printed on failure (for example `0x4A91F2C018B3E705`). Passing `--seed 0x4A91F2C018B3E705` replays the exact failing input sequence on any machine.
2. **Automatic shrinking:** A raw failure often uses large inputs such as `captured = 9_482_117`. LiteVerify shrinks failing cases by searching downward on `property.Size` (which scales from `1` to `100` during sweeps) and minimizing random choices through `ShrinkableRandom`, reducing a large failure to a small case such as `captured = 1` or `captured = 3`.

### Deterministic Simulation Testing With Simulation

Many production bugs unfold across time rather than in one method call: a retry executes twice, a message arrives out of order, a lease expires while a worker stalls, or a clock crosses midnight. Tests built on real threads, Docker containers, and `Task.Delay(500)` run slowly and fail intermittently.

Deterministic Simulation Testing (DST) runs the same stateful workflow in one process and replaces unpredictable runtime inputs with deterministic controls on `SimulationContext`:

- **Virtual clock (`SimulatedClock`):** Inherits .NET's `System.TimeProvider`. Calling `sim.Clock.Advance(TimeSpan.FromHours(6))` jumps 6 virtual hours in microseconds and fires due `ITimer` callbacks in deterministic timestamp order with no wall-clock wait.
- **Cooperative scheduler (`IDeterministicScheduler`):** Runs delayed work from a deterministic priority queue (`ScheduleAfter`, `RunUntilIdleAsync`) instead of racing OS thread-pool timers.
- **Per-seed fault profiles (`FaultProfile`):** Each simulation seed samples distinct probabilities for duplicate delivery, dropped messages, transient errors, reordering, and lease expiry, so one `[Simulation(Runs = 100)]` covers both quiet periods and failure bursts.
- **State-machine shrinking (`StateMachine<TState>`):** When a multi-step run breaks an invariant after 150 random actions, LiteVerify's delta-debugging (`ddmin`) shrinker replays subsets against fresh initial states and drops unrelated middle steps until only the minimal failing sequence remains (for example, `deposit -> withdraw -> retry-withdraw`).

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Determinism;

public sealed class RetrySimulation
{
    [Simulation(Runs = 64, MaxSteps = 50)]
    public async ValueTask DeduplicatedDelivery_PreservesLedgerTotal(
        SimulationContext sim,
        CancellationToken cancellationToken)
    {
        var seen = new HashSet<int>();
        var applied = 0L;
        var expected = 0L;

        for (var step = 0; step < sim.MaxSteps; step++)
        {
            var id = step + 1;
            var amount = sim.Random.NextInt64(100, 5_000);
            expected += amount;

            var delay = TimeSpan.FromMinutes(sim.Random.NextInt(1, 30));
            sim.Scheduler.ScheduleAfter($"deliver:{id}", delay, _ =>
            {
                if (seen.Add(id))
                {
                    applied += amount;
                }

                return ValueTask.CompletedTask;
            });

            if (sim.Random.NextBool(sim.Faults.DuplicateDeliveryRate))
            {
                sim.Scheduler.ScheduleAfter($"dup:{id}", delay + TimeSpan.FromMinutes(1), _ =>
                {
                    if (seen.Add(id))
                    {
                        applied += amount;
                    }

                    return ValueTask.CompletedTask;
                });
            }
        }

        await sim.Scheduler.RunUntilIdleAsync(sim.MaxSteps * 4, cancellationToken);
        Expect.That(applied).IsEqualTo(expected);
    }
}
```

To keep simulations replayable, `LiteVerify.SourceGen` enforces rule `LV1001` at compile time: calling `DateTime.UtcNow`, `Task.Delay`, `Thread.Sleep`, `Random.Shared`, `Guid.NewGuid`, or `Stopwatch.StartNew` inside a `[Simulation]` fails the build. See [Determinism and Simulation](determinism.md) for the full API and rules.

### Formal Verification With Theorem

Property tests sample hundreds or thousands of inputs. Formal verification with an SMT (Satisfiability Modulo Theories) solver checks every input permitted by your preconditions mathematically without enumerating values one by one.

`LiteVerify.Theorems.Z3` is an optional package that calls Microsoft's native `Z3` theorem prover (`libz3`). Inside a `[Theorem]` method, you declare symbolic integer variables with `solver.Variable`, constrain valid bounds with `solver.Assume`, write the formula under test, and pass the claim to `solver.Prove(...)`:

```csharp
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Theorems.Z3.Solving;

public sealed class PricingTheorems
{
    [Theorem]
    public void CreditNoteVat_NeverExceedsInvoiceVat(SmtSolver solver)
    {
        var invoiceNet = solver.Variable("invoice_net_cents");
        var creditNet = solver.Variable("credit_net_cents");
        var vatRateBps = solver.Variable("vat_rate_bps");

        solver.Assume(invoiceNet > 0 & invoiceNet <= 10_000_000_000L);
        solver.Assume(creditNet > 0 & creditNet <= invoiceNet);
        solver.Assume(vatRateBps >= 0 & vatRateBps <= 3000);

        var invoiceVat = ((invoiceNet * vatRateBps) + 5000) / 10000;
        var creditVat = ((creditNet * vatRateBps) + 5000) / 10000;

        solver.Prove(creditVat >= 0 & creditVat <= invoiceVat);
    }
}
```

Z3 searches for any assignment of `invoiceNet`, `creditNet`, and `vatRateBps` inside the assumed bounds that violates the claim:

- If no violating assignment exists (`UNSAT` in solver terminology), Z3 returns `ProofOutcome.Proved`, confirming the rule holds for every combination of values inside the assumed bounds.
- If a violating assignment exists (`SAT`), Z3 returns `ProofOutcome.Counterexample` with the concrete values that break the formula, and `solver.Prove` fails the test with those values printed.

Use `[Theorem]` for integer arithmetic, VAT and fee rounding, discount caps, quota limits, inventory conservation laws, and state-transition inequalities. Do not model HTTP controllers, EF Core queries, JSON parsing, or arbitrary string manipulation in Z3; use `[Test]`, `[Property]`, and `[Simulation]` for those. See [Formal Verification](formal-verification.md) for installation and solver controls.

## Supporting Mechanics

Three implementation choices sit under the four primitives and explain why LiteVerify projects differ from older .NET test projects.

### Compile-Time Discovery and Zero Reflection

Test runners built on VSTest (xUnit, NUnit, MSTest) load the test assembly at runtime, scan types and methods with `System.Reflection`, and invoke tests dynamically. That scan adds startup cost on every run and prevents ahead-of-time compilation (`PublishAot=true`).

LiteVerify moves discovery to build time. `LiteVerify.SourceGen` reads your syntax tree during `dotnet build` and emits a static `IVerificationManifest` containing direct compiled delegates for every test method, case row, fixture binding, and injected parameter. When the test binary starts on `Microsoft.Testing.Platform`, the sorted test table is already compiled in with zero reflection.

### Pre-Baked Database Templates and Savepoints

Integration suites slow down when each test class starts its own Docker container, runs schema migrations again, or deletes rows across dozens of tables with a reset tool such as `Respawn`.

LiteVerify separates schema setup from per-test isolation:

1. One shared host (`PostgresHost`, `SqlServerHost`, `MySqlHost`, or `SqliteTemplate<TState>`) starts once per test session, or connects to an existing local or CI server through an environment variable such as `LITEVERIFY_POSTGRES_URL`.
2. Your template subclass runs migrations and baseline seed inserts once into a template database.
3. Each test requests an isolated lease via `[UseFixture<TFixture>(Isolation = ...)]`:
   - `IsolationMode.Savepoint` checks out a warm pooled clone, begins a transaction, and rolls it back on disposal (single-digit milliseconds on warm PostgreSQL 18).
   - `IsolationMode.ClonedDatabase` clones an independent database from the template (PostgreSQL 18 `FILE_COPY`, SQL Server backup/restore, MySQL DDL/row copy, or SQLite `/dev/shm` file copy) for multi-connection concurrency tests and drops it in the background on disposal.
   - `IsolationMode.ReadOnly` serves read-only queries against one shared seeded copy.

See [Database and Container Isolation](database-isolation.md) for every database and broker fixture.

### Compile-Time Integrity Analyzers

Tests break silently when a refactor removes the last assertion, when code compares a value to itself (`Expect.That(total).IsEqualTo(total)`), when an `async void` test never awaits, or when a `private` test method is ignored by discovery.

`LiteVerify.SourceGen` ships seven Roslyn diagnostics (`LV1001` through `LV1007`) that fail or warn during compilation:

- `LV1001` rejects wall-clock reads, sleeps, unseeded randomness, and random GUIDs inside `[Simulation]`.
- `LV1002` rejects test methods that contain no assertion, proof, or `[AssertionMethod]` helper call.
- `LV1003` optionally enforces that a verification assembly references production code.
- `LV1004` rejects tautological expectations comparing an expression to itself.
- `LV1005` rejects invalid test return types such as `async void`, `Task<T>`, or `ValueTask<T>`.
- `LV1006` warns when a test attribute appears on an inaccessible, `file`-local, or open-generic method or type that discovery ignores.
- `LV1007` rejects a `FixtureLease<TState>` parameter with no matching `[UseFixture<TFixture>]` attribute.

See [Compile-Time Analyzers](analyzers.md) for examples and configuration.

## Glossary

| Term | Meaning in LiteVerify |
| :--- | :--- |
| `ddmin` | Delta-debugging algorithm that removes irrelevant steps from a failing `StateMachine<TState>` trace until only the minimal failing sequence remains. |
| DST | Deterministic Simulation Testing: running stateful code in one process under virtual time, seeded randomness, and controlled fault injection. |
| `FILE_COPY` | PostgreSQL 18 template clone strategy (`CREATE DATABASE ... STRATEGY = FILE_COPY`) used by `IsolationMode.ClonedDatabase` for fast database copies. |
| MTP | `Microsoft.Testing.Platform`, .NET's executable test runner that replaces the legacy VSTest host. |
| NativeAOT | Ahead-of-time compilation (`PublishAot=true`) producing a native binary with fast startup and no runtime reflection. |
| `PCG64` | Deterministic 64-bit pseudorandom number generator backing `PropertyContext.Random` and `SimulationContext.Random`. |
| `SAT` / `UNSAT` | SMT solver outcomes: `SAT` means an input broke your rule (counterexample found); `UNSAT` means no breaking input exists (theorem proved). |
| Savepoint | Database transaction scope opened before a test and rolled back on disposal so writes disappear without re-migrating or deleting tables. |
| `Seed` | 64-bit hexadecimal value (passed via `--seed`) that makes a `[Property]` or `[Simulation]` failure replay identically on any machine. |
| Shrinking | Automatic minimization of a failing random input or action trace into the smallest input that still triggers the failure. |
| SMT | Satisfiability Modulo Theories: mathematical decision procedure used by `Z3` to prove formulas over constrained symbolic variables. |
| `WAL` | SQLite Write-Ahead Logging mode; LiteVerify checkpoints and quiesces the template before copying so clones are binary-consistent. |

## Next Steps

- Coming from xUnit, NUnit, MSTest, FluentAssertions, or Moq? Read [Coming From xUnit, NUnit, and MSTest](from-legacy-testing.md).
- Ready to create a project with no Z3 or Docker setup? Follow [Getting Started](getting-started.md).
- Organizing a multi-module test suite? Read [Writing and Organizing Tests](writing-and-organizing-tests.md).
