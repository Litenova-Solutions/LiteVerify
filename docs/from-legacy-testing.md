# Coming From xUnit, NUnit, and MSTest

This guide maps common APIs from xUnit, NUnit, MSTest, FluentAssertions, Moq, NSubstitute, Testcontainers, and Respawn onto LiteVerify, then explains five changes in how tests are written. If property-based testing, deterministic simulation, or SMT theorem proving are new to you, read [Core Concepts](concepts.md) first.

## Concept and API Mapping

Most everyday testing APIs have a direct LiteVerify equivalent, though several differ in lifecycle or compile-time checks.

| Legacy Stack (xUnit / NUnit / MSTest) | LiteVerify Equivalent | Key Difference |
| :--- | :--- | :--- |
| `[Fact]` / `[Test]` / `[TestMethod]` | `[Test]` | Discovered at compile time by Roslyn (`LiteVerify.SourceGen`), not runtime reflection |
| `[Theory]` + `[InlineData(...)]` / `[TestCase]` / `[DataRow]` | `[Test]` + `[Case(...)]` | Uses `[Test]` for both single and parameterized cases; supports `DisplayName` |
| `[MemberData]` / `[TestCaseSource]` | `[CaseSource(nameof(Cases))]` | Source-generated binding to static properties, fields, or methods |
| `[Trait("k", "v")]` / `[Category("v")]` | `[Tag("v")]` | Filtered via `--tag` and `--exclude-tag` on the CLI and MTP `TreeNodeFilter` |
| `Assert.Equal(exp, act)` / `act.Should().Be(exp)` | `Expect.That(act).IsEqualTo(exp)` | Zero-reflection assertions that capture the source expression; group checks with `Expect.All(...)` |
| `Assert.ThrowsAsync<T>(...)` | `await Expect.ThrowsAsync<T>(...)` | Supports both `Func<Task>` and `Func<ValueTask>`; pairs with `Expect.DoesNotThrowAsync` |
| Constructor + `IDisposable` / `[SetUp]` + `[TearDown]` | Stateless methods + parameter injection | Prefers stateless suites with injected leases and contexts; disposable test classes still work when needed |
| `IClassFixture<T>` / `ICollectionFixture<T>` / `[OneTimeSetUp]` | `ITestFixture<TState>` + `[UseFixture<TFixture>]` | Lazy session-shared initialization with explicit `Savepoint`, `ClonedDatabase`, or `ReadOnly` isolation |
| `[Collection("name")]` / `[NonParallelizable]` | `[Exclusive("resource")]` | Serializes only tests that claim the same named resource while other tests stay parallel |
| `[Fact(Skip = "...")]` / `Assert.Ignore(...)` | `Skip.When(...)`, `Skip.Unless(...)`, `Skip.OnPlatform(...)` | Runtime skipping enforced in CI via `--fail-on-skip` |
| `Mock<TimeProvider>` / `FakeTimeProvider` / `Task.Delay` | `SimulatedClock` + `IDeterministicScheduler` | Advances virtual hours in microseconds; `LV1001` blocks wall-clock sleeps inside `[Simulation]` |
| `Verify` (snapshot library) | `LiteVerify.Snapshots` (`ExpectSnapshot.Matches`) | NativeAOT-compatible golden snapshots with line-ending and JSON normalization and `--update-snapshots` |
| `Respawn` / per-test Testcontainers | `PostgresTemplate<T>`, `SqlServerTemplate<T>`, `MySqlTemplate<T>`, `SqliteTemplate<T>` | Migrates and seeds once per session, then leases savepoints or template clones |
| `Microsoft.CodeAnalysis.Testing` (xUnit Roslyn tests) | `LiteVerify.Fixtures.Roslyn` (`RoslynVerifier`) | Zero-xUnit compilation, analyzer, and incremental source-generator verification |

## Five Shifts in How You Write Tests

Translating attributes gets an existing suite running. Larger speed and coverage gains come from five changes in test design.

### Protocol Verification Versus Boundary Fidelity

Many projects divide tests into "Unit Tests" (which mock every interface) and "Integration Tests" (which boot `WebApplicationFactory`, Docker, and HTTP for full flows). That split misses real SQL constraints and concurrency bugs in mocked unit tests, and slow HTTP suites discourage covering edge cases.

LiteVerify draws the boundary between logic and external engines:

1. **In-process domain and protocol verification:** Run real domain classes, state machines, pipelines, retries, and message handlers in memory using `[Test]`, `[Property]`, `[Simulation]`, and `[Theorem]`. Control time with `SimulatedClock` and faults with `FaultProfile`, with no containers, HTTP hops, or sleeps.
2. **Real boundary verification:** Run SQL schemas, migrations, unique and foreign-key constraints, lock contention (`Verify.RaceAsync`), broker delivery (RabbitMQ, Kafka), and serialization formats against the real engine through pre-baked `[UseFixture<TFixture>]` templates.

### Real Domain Code Instead of Broad Mocking

Legacy suites often wrap every collaborator in `Mock<T>` and assert internal call counts (`Verify(x => x.SaveAsync(...), Times.Once)`). Those tests break when internal calls are refactored even when external behavior is unchanged, and they pass even when the real collaborator behaves differently.

Before (legacy mock-driven test coupled to internal calls and wall-clock time):

```csharp
// Legacy xUnit + Moq style
[Fact]
public async Task ExpireLease_MarksPendingOrderExpired()
{
    var clock = new Mock<IClock>();
    clock.Setup(c => c.UtcNow).Returns(new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc));

    var store = new Mock<IOrderStore>();
    store.Setup(s => s.GetAsync(orderId)).ReturnsAsync(pendingOrder);

    var service = new LeaseService(store.Object, clock.Object);
    await service.SweepExpiredAsync();

    store.Verify(s => s.SaveAsync(It.Is<Order>(o => o.Status == OrderStatus.Expired)), Times.Once);
}
```

After (LiteVerify stateless test using real state and virtual `TimeProvider`):

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Simulation;

public sealed class LeaseExpiryVerification
{
    [Test]
    public async ValueTask SweepExpired_ExpiresReservationAfterVirtualTimeout(CancellationToken cancellationToken)
    {
        var clock = new DeterministicClock(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var store = new InMemoryOrderStore();
        var orderId = await store.CreatePendingAsync(expiresAt: clock.GetUtcNow().AddMinutes(15), cancellationToken);
        var service = new LeaseService(store, clock);

        clock.Advance(TimeSpan.FromMinutes(14));
        await service.SweepExpiredAsync(cancellationToken);
        Expect.That((await store.GetAsync(orderId, cancellationToken)).Status).IsEqualTo(OrderStatus.Pending);

        clock.Advance(TimeSpan.FromMinutes(1));
        await service.SweepExpiredAsync(cancellationToken);
        Expect.That((await store.GetAsync(orderId, cancellationToken)).Status).IsEqualTo(OrderStatus.Expired);
    }
}
```

LiteVerify ships no dynamic mocking framework because `Moq` and `NSubstitute` rely on `Reflection.Emit` and break NativeAOT. Use real domain objects, in-memory fakes for protocol tests, and real database or broker fixtures for boundary tests.

### Stateless Methods Instead of Mutable Test Classes

Legacy suites frequently store shared fields on test classes and inherit from `BaseIntegrationTest` hierarchies with `[SetUp]` and `[TearDown]`. Hidden state creates order dependencies and prevents safe parallel execution.

In LiteVerify, `LiteVerify.SourceGen` creates a fresh suite instance per invocation (or invokes `static` test methods with zero allocation) and injects capabilities as method parameters:

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Fixtures;

[Tag("postgres")]
public sealed class OrderRepositoryContracts
{
    [Test]
    [UseFixture<OrdersPostgresTemplate>(Isolation = IsolationMode.Savepoint)]
    public async ValueTask InsertDuplicateOrderNumber_ViolatesUniqueConstraint(
        FixtureLease<OrdersDatabaseState> lease,
        CancellationToken cancellationToken)
    {
        await lease.State.InsertOrderAsync("ORD-100", cancellationToken);

        await Expect.ThrowsAsync<Exception>(async () =>
        {
            await lease.State.InsertOrderAsync("ORD-100", cancellationToken);
        });
    }
}
```

There is no `IClassFixture<T>` wiring, no constructor field assignment, no manual rollback in `Dispose`, and no `Respawn` table reset before each test. The generated delegate leases the fixture, passes `lease` to the method, and rolls back the savepoint when the method exits.

### Verification Depth Instead of Copy-Pasted Examples

In xUnit or NUnit, testing a financial formula often produces ten `[InlineData]` rows chosen by the author of the formula.

Before (repetitive example rows covering only values the author picked):

```csharp
// Legacy xUnit style
[Theory]
[InlineData(1000, 2100, 500)]
[InlineData(1000, 2100, 1000)]
[InlineData(101, 2100, 50)]
public void CreditNoteVat_NeverExceedsInvoiceVat(long invoiceNet, long vatRateBps, long creditNet)
{
    var invoiceVat = ((invoiceNet * vatRateBps) + 5000) / 10000;
    var creditVat = ((creditNet * vatRateBps) + 5000) / 10000;
    Assert.True(creditVat <= invoiceVat);
}
```

After (one `[Property]` sweeping 500 generated inputs with shrinking, or one `[Theorem]` proving every input in the domain):

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Determinism;

public sealed class VatProperties
{
    [Property(Cases = 500)]
    public void CreditNoteVat_NeverExceedsInvoiceVat(PropertyContext property)
    {
        var invoiceNet = property.Random.NextInt64(1, 100_000L * property.Size);
        var creditNet = property.Random.NextInt64(1, invoiceNet + 1);
        var vatRateBps = property.Random.NextInt64(0, 3001);

        var invoiceVat = ((invoiceNet * vatRateBps) + 5000) / 10000;
        var creditVat = ((creditNet * vatRateBps) + 5000) / 10000;

        Expect.That(creditVat).IsAtMost(invoiceVat);
    }
}
```

Keep `[Case]` for crisp documentation examples and known regressions. Promote general rules to `[Property]`, and promote critical mathematical laws to `[Theorem]` when you need proof rather than random sampling.

### Virtual Time Instead of Wall-Clock Sleeps

Tests for retries, debounce timers, cache expiration, and background jobs that call `await Task.Delay(300)` fail intermittently on busy CI runners.

In LiteVerify, production code accepts .NET's `TimeProvider` (registered via `services.UseLiteVerifyClock(sim.Clock)` from `LiteVerify.Extensions.Microsoft.DependencyInjection`), and `[Simulation]` drives timers synchronously through `sim.Clock.Advance(...)` or `sim.Scheduler.RunUntilIdleAsync(...)`. A 2-hour retry backoff runs in under 1 millisecond, replays identically with `--seed`, and fails compilation with `LV1001` if `Task.Delay` or `DateTime.UtcNow` appears inside the simulation.

## Progressive Adoption Path

You can adopt LiteVerify in four stages, moving to the next stage only when your codebase needs it:

1. **Stage 1 (Day One):** Install only the four core packages (`LiteVerify.Abstractions`, `LiteVerify`, `LiteVerify.SourceGen`, `LiteVerify.TestingPlatform`). Write `[Test]` and `[Case]` methods with `Expect.That(...)` to get compile-time discovery, parallel execution, `LV1002`-`LV1007` checks, and `dotnet test` / IDE integration with no Z3 or Docker setup.
2. **Stage 2 (Real Boundaries):** Install only the fixture packages your service uses (`LiteVerify.Fixtures.PostgreSql`, `SqlServer`, `MySql`, `Sqlite`, `RabbitMq`, `Kafka`, `Workspace`, `Roslyn`, or `LiteVerify.Snapshots`). Replace per-test containers and `Respawn` resets with session-shared templates and `IsolationMode.Savepoint` or `IsolationMode.ClonedDatabase`.
3. **Stage 3 (Properties and Simulations):** Replace repetitive `[Case]` tables on domain rules with `[Property]` sweeps, and replace `Task.Delay` retry or workflow tests with `[Simulation]`, `SimulatedClock`, and `StateMachine<TState>`.
4. **Stage 4 (Selective Formal Proofs):** Install `LiteVerify.Theorems.Z3` and add `[Theorem]` proofs on arithmetic, tax, fee, quota, or policy invariants where exhaustive proof justifies the native `libz3` dependency.

## Next Steps

- Create a runnable project from scratch in [Getting Started](getting-started.md).
- Read definitions of every primitive and term in [Core Concepts](concepts.md).
- Review folder layout and shrink-friendly design rules in [Writing and Organizing Tests](writing-and-organizing-tests.md).
