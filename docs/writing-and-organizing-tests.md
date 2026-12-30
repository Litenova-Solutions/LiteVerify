# Writing and Organizing Tests

LiteVerify replaces Arrange-Act-Assert (AAA) test classes, shared mutable lifecycle hooks, and dynamic mocking with four verification primitives, stateless test classes, compiled parameter injection, and pre-baked database fixtures. This guide explains how to choose each primitive, structure a verification project, and write tests that stay fast and shrink cleanly.

## Choose the Primitive by Defect Class

Legacy test suites put every check into one shape: create mocks in a constructor, call a method, and assert one hand-picked output. In LiteVerify, match the primitive to the class of defect:

| Defect Class | Primitive | When to Use It |
| :--- | :--- | :--- |
| Concrete contract, refusal code, wire format, or SQL constraint | `[Test]` (with optional `[Case(...)]` and `[UseFixture<TFixture>]`) | Checking specific domain refusals, serialization formats, unique and foreign-key constraints, and concurrency races (`Verify.RaceAsync`) |
| Universal rule across an input space | `[Property]` | Rounding, parsing, encoding round-trips, bounds, idempotency, and invariants that hold for any generated input |
| Stateful workflow over time, retries, or faults | `[Simulation]` (with `StateMachine<TState>` or `SimulatedClock`) | Outbox delivery, recurring jobs, lease expiry, duplicate delivery, reordering, and multi-step lifecycles |
| Exact mathematical or policy law | `[Theorem]` (`SmtSolver`) | Financial conservation laws, VAT and tax bounds, fee and discount inequalities, quotas, and authorization rules |

Use `[Test]` for boundary checks and concrete examples. Move universal rules to `[Property]` or `[Theorem]` instead of duplicating near-identical example methods, and move time-dependent or retry-heavy workflows to `[Simulation]` instead of calling `Task.Delay` in integration tests.

## Separate Protocol Semantics From Boundary Fidelity

Suites slow down when every domain edge case runs through HTTP and Docker, and miss real SQL bugs when tests mock away the database. LiteVerify separates verification along two axes:

1. **In-process protocol and domain verification (`Theorems/`, `Properties/`, `Simulations/`):** Run real domain types, state machines, and message handlers in memory under virtual time (`SimulatedClock`) and seeded fault profiles (`FaultProfile`), with no containers, network hops, or wall-clock sleeps.
2. **Real boundary verification (`Contracts/` + `Fixtures/`):** Run real PostgreSQL 18 or SQLite schemas, constraints, query plans, locks, optimistic-concurrency races (`Verify.RaceAsync`), and serialization against pre-baked template fixtures. Do not substitute SQLite for PostgreSQL when verifying PostgreSQL behavior.

## Recommended Project and Folder Layout

Organize verification projects by domain or capability slice instead of separate "UnitTests" and "IntegrationTests" projects. Within a slice, group files by verification role so contributors can see what each file checks:

```text
Ledger.Verification/
  Program.cs                  # Composes manifests, fixtures, Z3, and RunOptions
  Fixtures/
    LedgerPostgresTemplate.cs # Pre-baked PostgresTemplate<TState> with TemplateCacheKey
  Theorems/
    VatAndFeeTheorems.cs      # [Theorem] Z3 proofs (no DB, < 20 ms)
  Properties/
    AllocationProperties.cs   # [Property] PCG64 invariants scaled by property.Size
  Simulations/
    SettlementSimulations.cs  # [Simulation] StateMachine<TState>, virtual clock, faults
  Contracts/
    LedgerPostgresContracts.cs # [Test] + [UseFixture] constraints and Verify.RaceAsync
```

In multi-module repositories, keep one verification library per module (compiling its own `IVerificationManifest`) and compose those manifests into one or more executable hosts with `builder.AddManifest(...)`.

## Stateless Suites and Compiled Parameter Injection

`LiteVerify.SourceGen` generates a direct invocation delegate for every annotated public method. For instance methods, the runner allocates a fresh instance (`new MySuite()`) per invocation; for `static` methods, it calls the method directly with zero suite allocation.

Follow three design rules in place of `[SetUp]`, `[TearDown]`, `IClassFixture`, and `BaseIntegrationTest` hierarchies:

1. **Keep suite classes stateless:** Do not store mutable fields, connections, or clocks on a test class. Tests run in parallel by default.
2. **Declare capabilities as method parameters:** The generated delegate wires and disposes supported parameters with zero reflection:
   - `FixtureLease<TState>` (leased via `[UseFixture<TFixture>]` and released via `await using`)
   - `PropertyContext` (for `[Property]` methods)
   - `SimulationContext` (for `[Simulation]` methods)
   - `TestExecutionContext` (low-level access to seed, trace, fixtures, and registered services)
   - `CancellationToken` (wired to runner cancellation and per-test `TimeoutMilliseconds`)
   - `[Case(...)]` positional values (for parameterized `[Test]` methods)
   - Registered services such as `SmtSolver` (resolved via `GetRequiredService<T>()` and wrapped in `using` or `await using` when disposable)
3. **Compose instead of inheriting:** Share baseline database state by registering reusable `PostgresTemplate<TState>` or `SqliteTemplate<TState>` subclasses instead of building deep test base classes.

## Choosing Fixture Isolation Modes

Attach `[UseFixture<TFixture>(Isolation = ...)]` on a method or class (method-level attributes override class-level defaults) and pick the narrowest isolation mode the test needs:

| Mode | Use For | Behavior |
| :--- | :--- | :--- |
| `IsolationMode.Savepoint` (default) | Single-connection CRUD, foreign keys, `CHECK` constraints, triggers, and query assertions | Leases a pooled warm database, opens one transaction, and rolls back automatically on disposal |
| `IsolationMode.ClonedDatabase` | Multi-connection tests, `Verify.RaceAsync` races, `SKIP LOCKED`, RLS, and real commit/rollback behavior | Clones an independent database from the template (`STRATEGY = FILE_COPY` on PG 18; `/dev/shm` file copy on SQLite) and deletes it on disposal |
| `IsolationMode.ReadOnly` | Pure read and index/query checks with no writes | Leases an isolated read-only handle backed by the pre-baked template |

When running PostgreSQL suites repeatedly during local development or CI with `LITEVERIFY_POSTGRES_URL`, override `TemplateCacheKey` on your `PostgresTemplate<TState>` subclass with a deterministic schema-and-seed hash so templates and warm savepoint pools persist across runs.

## Writing Shrink-Friendly Properties and Simulations

Two conventions help LiteVerify's shrinkers produce minimal failing inputs.

### Scale `[Property]` Generators by `property.Size`

During a `[Property]` sweep, `TestExecutor` ramps `property.Size` linearly from `1` to `100`. When a case fails, the runner binary-searches `Size` downward (up to 32 attempts) to find a smaller failing case. Multiply upper bounds and collection lengths by `property.Size` so shrinking reduces large numbers and arrays into small readable inputs:

```csharp
[Property(Cases = 500)]
public void SplitTransfer_PreservesTotal(PropertyContext property)
{
    var total = property.Random.NextInt64(1, 100L * property.Size);
    var first = property.Random.NextInt64(0, total + 1);
    var second = total - first;

    Expect.All(all =>
    {
        all.That(first).IsAtLeast(0L);
        all.That(second).IsAtLeast(0L);
        all.That(first + second).IsEqualTo(total);
    });
}
```

### Bound `[Simulation]` Loops by `sim.MaxSteps` or Use `StateMachine<TState>`

For hand-written `[Simulation]` loops, iterate up to `sim.MaxSteps` and record key events with `sim.Trace.Record(action, detail)`. On failure, `TestExecutor` binary-shrinks `MaxSteps` on the exact failing seed to find the shortest failing prefix.

For stateful systems with discrete transitions and invariants, prefer `StateMachine<TState>`. Its delta-debugging (`ddmin`) shrinker removes irrelevant middle steps (not only trailing steps) and replays candidates against fresh initial states until it isolates the minimal causal steps.

## Assertions, Tags, and Proof Integrity

- **Group related assertions with `Expect.All(...)`:** Reports every violated field together in one `AssertionException` instead of stopping at the first failure.
- **Classify with `[Tag("...")]` labels:** Tag suites by capability or cost (for example `[Tag("postgres")]`, `[Tag("concurrency")]`, `[Tag("pricing")]`) so developers and CI can filter with `--tag`, `--kind`, and `--filter`.
- **Enable `LV1003` on production verification assemblies:** Add `<LiteVerifyRequireProductionReference>true</LiteVerifyRequireProductionReference>` in the verification `.csproj` so compilation fails if a proof assembly does not reference production code.
- **Rely on `LV1001`-`LV1007` at compile time:** `LV1001` blocks wall-clock, tick, stopwatch, sleep, unseeded RNG, `RandomNumberGenerator.*`, `TimeProvider.System`, and random GUID APIs inside `[Simulation]` bodies, lambdas, and local functions; `LV1002` blocks tests without assertions or proofs; `LV1004` blocks tautologies such as `Expect.That(x).IsEqualTo(x)`; `LV1005` allows only non-`async` `void`, `Task`, or `ValueTask` return types (rejecting `async void`, `Task<T>`, and `ValueTask<T>`); `LV1006` warns on `file`-local, inaccessible, or open-generic verification methods and types; `LV1007` rejects `FixtureLease<TState>` parameters with no matching `[UseFixture<TFixture>]`.

## Common Pitfalls to Avoid

- **Do not call `Task.Delay` to wait for background loops:** Use `SimulatedClock.Advance(...)`, `IDeterministicScheduler`, or `OutboxDriver.DeliverOneHopAsync()` / `DrainToSettledAsync()`.
- **Do not share one `NpgsqlConnection` across `Verify.RaceAsync` participants:** Use `IsolationMode.ClonedDatabase` and open a dedicated connection per participant inside the race lambda.
- **Do not duplicate domain formulas inside `[Theorem]` or `[Property]` when production code can run directly:** Call production methods inside `[Test]`, `[Property]`, and `[Simulation]`, and reserve `[Theorem]` for symbolic proofs of the exact mathematical specification and boundary formulas.
