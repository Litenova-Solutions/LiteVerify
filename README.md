<div align="center">
  <br>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/logo/png/lockup-on-dark-480h.png">
    <source media="(prefers-color-scheme: light)" srcset="assets/logo/png/lockup-on-light-480h.png">
    <img src="assets/logo/png/lockup-on-light-480h.png" alt="LiteVerify" height="64">
  </picture>

  <p><strong>Zero-reflection, NativeAOT verification framework, deterministic simulation runner, and SMT theorem prover for .NET 11.</strong></p>

  <p>
    <a href="https://github.com/Litenova-Solutions/LiteVerify/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/Litenova-Solutions/LiteVerify/ci.yml?branch=main&style=flat-square&label=CI&labelColor=0F1B33" alt="CI"></a>
    <a href="https://www.nuget.org/packages/LiteVerify"><img src="https://img.shields.io/nuget/v/LiteVerify?style=flat-square&label=NuGet&labelColor=0F1B33&color=EFA73A" alt="NuGet"></a>
    <a href="https://dotnet.microsoft.com/download/dotnet"><img src="https://img.shields.io/badge/.NET-11.0-2B4270?style=flat-square&labelColor=0F1B33" alt=".NET 11.0"></a>
    <a href="LICENSE"><img src="https://img.shields.io/github/license/Litenova-Solutions/LiteVerify?style=flat-square&label=License&labelColor=0F1B33&color=2B4270" alt="MIT License"></a>
  </p>

  <p>
    <a href="docs/concepts.md">Core Concepts</a> |
    <a href="docs/from-legacy-testing.md">From xUnit / NUnit</a> |
    <a href="docs/getting-started.md">Getting Started</a> |
    <a href="docs/README.md">Documentation</a> |
    <a href="#benchmarks">Benchmarks</a> |
    <a href="CHANGELOG.md">Changelog</a>
  </p>
</div>

---

LiteVerify is a test framework for .NET 11 developers who want fast feedback and stronger checks than hand-picked examples alone. Instead of scanning assemblies with reflection at startup on VSTest, `LiteVerify.SourceGen` finds your tests during `dotnet build`, generates direct compiled calls for `Microsoft.Testing.Platform`, and stops broken tests with Roslyn analyzers (`LV1001`-`LV1007`) before the test runner starts.

Start with ordinary `[Test]` methods on day one; you do not need Docker or Z3 to run a suite. As your codebase grows, you can add generated `[Property]` checks, virtual-clock `[Simulation]` runs, session-shared database and broker fixtures, and optional Z3 `[Theorem]` proofs in the same project.

## Four Ways to Test Code

Traditional .NET test frameworks give you one shape: pick an input by hand, run your code, and assert the output. LiteVerify gives you four test attributes, each built for a different kind of bug.

### Example Tests

With `[Test]` and `[Case]`, you supply exact inputs and assert exact results with `Expect.That(...)`, matching `[Fact]` and `[Theory]` + `[InlineData]` in xUnit. For example, you check that EUR 10.00 (`1000` cents) at 21% VAT (`2100` basis points) rounds half-up to `210` cents, or that PostgreSQL rejects a duplicate order number. Use `[Test]` for concrete contracts, error codes, golden snapshots, and real database or broker checks.

### Property-Based Checks

With `[Property]`, you state a rule that holds for every valid input instead of picking three example inputs by hand, and LiteVerify generates hundreds of inputs from a deterministic 64-bit random seed (`PropertyContext.Random`). For example, splitting any captured payment into two partial refunds must never exceed the captured total. When a generated case fails, LiteVerify shrinks the input size downward to find a small failing value and prints a `--seed 0x...` argument so you can replay that exact failure on any machine.

### Virtual-Clock Simulations

Bugs in retries, leases, background jobs, and message handlers unfold across time and failures, which makes `Task.Delay` tests slow and flaky. Inside a `[Simulation]` method, you run stateful code in one process while `SimulatedClock` (a `TimeProvider`) advances virtual hours in microseconds, `IDeterministicScheduler` orders delayed work, and `FaultProfile` injects duplicates, drops, reordering, and transient errors per seed. When an invariant fails, `StateMachine<TState>` uses delta-debugging (`ddmin`) to strip out unrelated steps until only the minimal failing sequence remains, and analyzer `LV1001` blocks `DateTime.UtcNow`, `Task.Delay`, `Random.Shared`, and `Guid.NewGuid` at compile time so every failure replays identically with `--seed`.

### Z3 Mathematical Proofs

Random property tests sample hundreds of inputs; an optional `[Theorem]` proof uses an SMT (Satisfiability Modulo Theories) solver to check every integer allowed by your preconditions mathematically. With `LiteVerify.Theorems.Z3` and native `libz3`, you declare symbolic integer variables (`SmtSolver`), restrict their valid ranges with `Assume`, and call `Prove` on the formula, such as proving that credit-note VAT never exceeds invoice VAT for any invoice up to 10 billion cents. If no input breaks the rule, Z3 proves it across the whole range; if any input breaks it, Z3 prints those exact counterexample values. Use `[Theorem]` for integer arithmetic, rounding, fees, discounts, and quotas, not for HTTP controllers, strings, or database queries.

Read [Core Concepts](docs/concepts.md) for worked examples of all four primitives and a glossary of terms.

## Quick Start

Create a `.NET 11` console test project with `Microsoft.Testing.Platform` enabled in `global.json` (see [Getting Started](docs/getting-started.md)), and install the four core packages. No Docker or `libz3` installation is required.

```bash
dotnet add package LiteVerify.Abstractions
dotnet add package LiteVerify
dotnet add package LiteVerify.SourceGen
dotnet add package LiteVerify.TestingPlatform
```

Register the compile-time generated test manifest in `Program.cs`:

```csharp
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder.AddGeneratedManifest();
});
```

Write stateless test methods; `LiteVerify.SourceGen` generates direct calls that pass `[Case]` values, `PropertyContext`, `SimulationContext`, `CancellationToken`, and fixture leases without reflection:

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Determinism;

namespace Ledger.Verification;

[Tag("pricing")]
public sealed class PricingVerification
{
    // Concrete example rows (the equivalent of xUnit [Theory] + [InlineData]).
    [Test]
    [Case(1000, 2100, 210)]
    [Case(101, 2100, 21)]
    public void HalfUpVatRounding_MatchesExpectedCents(long netCents, long vatRateBps, long expectedVatCents)
    {
        var vatCents = ((netCents * vatRateBps) + 5000) / 10000;
        Expect.That(vatCents).IsEqualTo(expectedVatCents);
    }

    // Property check: runs 500 generated inputs, shrinks failures, and prints a replay --seed.
    [Property(Cases = 500)]
    public void RefundSplit_NeverExceedsCapturedAmount(PropertyContext property)
    {
        var captured = property.Random.NextInt64(1, 100_000 * property.Size);
        var first = property.Random.NextInt64(0, captured + 1);
        var second = property.Random.NextInt64(0, captured - first + 1);

        Expect.That(first + second).IsAtMost(captured);
    }
}
```

Run the suite with `dotnet test`, filter or export JSON directly from the executable, or publish a NativeAOT binary:

```bash
dotnet test -c Release
dotnet run -c Release -- --tag pricing --slowest 5 --report-json report.json
dotnet publish -c Release -p:PublishAot=true
```

<details>
<summary>Optional: add a Z3 [Theorem] proof (requires LiteVerify.Theorems.Z3 and system libz3)</summary>

Install `LiteVerify.Theorems.Z3`, call `.UseZ3()` on `LiteVerifyBuilder` in `Program.cs`, and add a `[Theorem]` method accepting `SmtSolver`:

```csharp
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Theorems.Z3.Solving;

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
```

</details>

## Moving From xUnit, NUnit, and MSTest

Most everyday test attributes map directly to LiteVerify, while three habits change: you keep test classes stateless so tests run safely in parallel, you test real domain code with a virtual `TimeProvider` instead of dynamic mocking proxies, and you isolate real databases through session-shared templates instead of per-test containers or table truncation.

| Legacy Pattern | LiteVerify Equivalent | What Changes |
| :--- | :--- | :--- |
| `[Fact]`, `[Theory]` + `[InlineData]`, `[MemberData]` | `[Test]`, `[Case]`, `[CaseSource]` | `LiteVerify.SourceGen` discovers tests at build time on `Microsoft.Testing.Platform`; works under `PublishAot=true`. |
| `Assert.Equal`, `Should().Be`, `Assert.ThrowsAsync` | `Expect.That`, `Expect.All`, `Expect.ThrowsAsync` | Captures caller expressions with zero reflection; `LV1002` rejects tests with no assertions and `LV1004` rejects `Expect.That(x).IsEqualTo(x)`. |
| `[SetUp]`, `IClassFixture<T>`, `[Collection]` | Stateless methods, `[UseFixture<T>]`, `[Exclusive("...")]` | A fresh instance runs per test (or zero allocation for `static` methods); `[Exclusive]` serializes only tests sharing one named resource. |
| `Mock<T>`, `Substitute.For<T>` | Real domain types, in-memory fakes, or real boundary fixtures | LiteVerify ships no `Reflection.Emit` mocking library so tests survive refactoring and compile under NativeAOT. |
| `Task.Delay`, `FakeTimeProvider` | `[Simulation]`, `SimulatedClock`, `IDeterministicScheduler` | Virtual time advances without wall-clock sleeps; `LV1001` rejects wall-clock reads, sleeps, and unseeded RNG inside `[Simulation]`. |
| Per-test Testcontainers, `Respawn` | `PostgresTemplate<T>`, `SqlServerTemplate<T>`, `MySqlTemplate<T>`, `SqliteTemplate<T>` | Schema migrations and seed rows run once per session; tests lease rolled-back `Savepoint` transactions, isolated `ClonedDatabase` copies, or shared `ReadOnly` handles. |

See [Coming From xUnit, NUnit, and MSTest](docs/from-legacy-testing.md) for the complete translation table, before-and-after code examples, and a four-stage adoption path.

## Benchmarks

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/readme/performance-on-dark.png">
  <source media="(prefers-color-scheme: light)" srcset="assets/readme/performance-on-light.png">
  <img src="assets/readme/performance-on-light.png" alt="LiteVerify measured JIT vs NativeAOT and 150-table PostgreSQL 18 performance charts" width="100%">
</picture>

These measurements ran on Ubuntu 26.04.1 LTS x64 (AMD Ryzen Threadripper PRO 5955WX, `.NET 11.0.101` Release, Docker 29.10.2 with `postgres:18-alpine`). Fast suites report end-to-end process wall-clock medians across 5 runs after 1 warmup.

<details>
<summary>Raw benchmark tables and reproduce commands</summary>

| Workload | Suite | JIT Median | NativeAOT Median |
| :--- | :--- | ---: | ---: |
| Zero-reflection discovery (`--list-tests`, 10 items) | `smoke/LiteVerify.Smoke` | 254.0 ms | 13.7 ms |
| Core + 500-case `[Property]` + 100k-step `[Simulation]` + `ddmin` + 2 Z3 `[Theorem]` proofs | `smoke/LiteVerify.Smoke` | 322.3 ms | 42.8 ms |
| Real SQLite isolation (quiesced WAL template, `/dev/shm` clones, savepoints, read-only) | `smoke/LiteVerify.Smoke.Sqlite` | 335.4 ms | 18.8 ms |
| Deterministic LiteBus 8.3 harness (mediation, outbox, redelivery, virtual-clock recurring jobs) | `smoke/LiteVerify.Smoke.LiteBus` | 698.8 ms | N/A |

| PostgreSQL 18 Scale Mode (`smoke/LiteVerify.Bench.HeavyPostgres`, 150 tables, 300 indexes, 120 tests) | Total Wall Time | Savepoint Median (100 Tests) |
| :--- | ---: | ---: |
| Fresh managed `tmpfs` PG 18 container (boot + 150-table DDL + 120 tests + teardown) | 7.05 s | 28.1 ms |
| Pre-started PG 18 via `LITEVERIFY_POSTGRES_URL` (first run seeding template + 120 tests) | 3.37 s | 50.0 ms |
| Pre-started PG 18 via `LITEVERIFY_POSTGRES_URL` (cached template + warm savepoint pool, median of 3) | 1.87 s | 4.88 ms |

```bash
dotnet build LiteVerify.slnx -c Release
dotnet run --project smoke/LiteVerify.Smoke/LiteVerify.Smoke.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke.Sqlite/LiteVerify.Smoke.Sqlite.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke.LiteBus/LiteVerify.Smoke.LiteBus.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Bench.HeavyPostgres/LiteVerify.Bench.HeavyPostgres.csproj -c Release --no-build
dotnet publish smoke/LiteVerify.Smoke/LiteVerify.Smoke.csproj -c Release -p:SmokeAot=true
```

</details>

## Packages and Requirements

LiteVerify ships 17 NuGet packages targeting `.NET 11` (`net11.0`, with `LiteVerify.SourceGen` on `netstandard2.0`) so each test project installs only the capabilities it uses. Core packages, DI extensions, SQLite, Workspace, Snapshots, and Z3 are verified under `PublishAot=true`; Testcontainers, Roslyn, and LiteBus adapter packages run on JIT because their upstream SDKs require JIT. Container fixtures require Docker unless you point them at a running server through environment variables such as `LITEVERIFY_POSTGRES_URL`, and `LiteVerify.Theorems.Z3` requires native `libz3` on the host OS.

| Group | Packages | Runtime Support | Role |
| :--- | :--- | :--- | :--- |
| Core | `Abstractions`, `LiteVerify`, `SourceGen`, `TestingPlatform` | JIT + NativeAOT | Attributes, assertions, runner, Roslyn manifests, `LV1001`-`LV1007`, MTP host |
| Fixtures | `Containers`, `PostgreSql`, `SqlServer`, `MySql`, `Sqlite`, `RabbitMq`, `Kafka`, `Workspace`, `Roslyn` | SQLite and Workspace AOT; others JIT | Real database templates, savepoint pools, brokers, git worktrees, Roslyn checks |
| Proofs and Snapshots | `Theorems.Z3`, `Snapshots` | JIT + NativeAOT | Native `libz3` SMT theorem proving and normalized golden snapshots |
| DI and Harnesses | `Extensions.Microsoft.DependencyInjection`, `Harnesses.LiteBus` | DI AOT; LiteBus JIT | `SimulatedClock` `TimeProvider` wiring and deterministic LiteBus 8.3 host |

<details>
<summary>All 17 NuGet packages and install commands</summary>

```bash
# Core verification suite
dotnet add package LiteVerify.Abstractions
dotnet add package LiteVerify
dotnet add package LiteVerify.SourceGen
dotnet add package LiteVerify.TestingPlatform

# Database, broker, container, workspace, and Roslyn fixtures (install only what you use)
dotnet add package LiteVerify.Fixtures.Containers
dotnet add package LiteVerify.Fixtures.PostgreSql
dotnet add package LiteVerify.Fixtures.SqlServer
dotnet add package LiteVerify.Fixtures.MySql
dotnet add package LiteVerify.Fixtures.Sqlite
dotnet add package LiteVerify.Fixtures.RabbitMq
dotnet add package LiteVerify.Fixtures.Kafka
dotnet add package LiteVerify.Fixtures.Workspace
dotnet add package LiteVerify.Fixtures.Roslyn

# Formal SMT proofs and golden snapshots
dotnet add package LiteVerify.Theorems.Z3
dotnet add package LiteVerify.Snapshots

# Virtual-clock Microsoft DI and deterministic LiteBus 8.3 harness
dotnet add package LiteVerify.Extensions.Microsoft.DependencyInjection
dotnet add package LiteVerify.Harnesses.LiteBus
```

| Package | Runtime Support | Purpose |
| :--- | :--- | :--- |
| [`LiteVerify.Abstractions`](https://www.nuget.org/packages/LiteVerify.Abstractions) | JIT + NativeAOT | Zero-dependency attributes, assertions, determinism types, and fixture contracts |
| [`LiteVerify`](https://www.nuget.org/packages/LiteVerify) | JIT + NativeAOT | Runner, bounded parallel executor, `DeterministicClock`, `StateMachine<TState>`, JSON reports |
| [`LiteVerify.SourceGen`](https://www.nuget.org/packages/LiteVerify.SourceGen) | Build-time (`netstandard2.0`) | Zero-reflection manifest generator and `LV1001`-`LV1007` analyzers |
| [`LiteVerify.TestingPlatform`](https://www.nuget.org/packages/LiteVerify.TestingPlatform) | JIT + NativeAOT | `Microsoft.Testing.Platform` host adapter, IDE Test Explorer, TRX, and CLI flags |
| [`LiteVerify.Extensions.Microsoft.DependencyInjection`](https://www.nuget.org/packages/LiteVerify.Extensions.Microsoft.DependencyInjection) | JIT + NativeAOT | Registers `SimulatedClock` as `TimeProvider` in any `IServiceCollection` |
| [`LiteVerify.Fixtures.Containers`](https://www.nuget.org/packages/LiteVerify.Fixtures.Containers) | JIT (Testcontainers) | Lazy session-shared container foundation, Docker probe, `ContainerHostMode`, savepoint pools |
| [`LiteVerify.Fixtures.PostgreSql`](https://www.nuget.org/packages/LiteVerify.Fixtures.PostgreSql) | JIT (Testcontainers) | Real PostgreSQL 18 `FILE_COPY` templates, warm savepoint pools, and isolated clones |
| [`LiteVerify.Fixtures.SqlServer`](https://www.nuget.org/packages/LiteVerify.Fixtures.SqlServer) | JIT (Testcontainers) | Real SQL Server 2022 templates, pooled savepoints, per-lease databases, and read-only leases |
| [`LiteVerify.Fixtures.MySql`](https://www.nuget.org/packages/LiteVerify.Fixtures.MySql) | JIT (Testcontainers) | Real MySQL 8.4 templates, pooled savepoints, per-lease databases, and read-only leases |
| [`LiteVerify.Fixtures.Sqlite`](https://www.nuget.org/packages/LiteVerify.Fixtures.Sqlite) | JIT + NativeAOT | Real SQLite quiesced WAL snapshots, `/dev/shm` clones, savepoints, and read-only leases |
| [`LiteVerify.Fixtures.RabbitMq`](https://www.nuget.org/packages/LiteVerify.Fixtures.RabbitMq) | JIT (Testcontainers) | Real RabbitMQ 4 broker with unique per-lease queue/exchange prefixes and disposal cleanup |
| [`LiteVerify.Fixtures.Kafka`](https://www.nuget.org/packages/LiteVerify.Fixtures.Kafka) | JIT (Testcontainers) | Real Redpanda (default) or Confluent Kafka broker with tracked topic leases |
| [`LiteVerify.Fixtures.Workspace`](https://www.nuget.org/packages/LiteVerify.Fixtures.Workspace) | JIT + NativeAOT | Isolated temporary directories, pre-baked git templates, worktrees, and process execution |
| [`LiteVerify.Fixtures.Roslyn`](https://www.nuget.org/packages/LiteVerify.Fixtures.Roslyn) | JIT (Roslyn) | Zero-xUnit Roslyn compilation, diagnostic analyzer, and incremental generator verification |
| [`LiteVerify.Snapshots`](https://www.nuget.org/packages/LiteVerify.Snapshots) | JIT + NativeAOT | Normalized text and JSON golden snapshots with unified diffs and `--update-snapshots` |
| [`LiteVerify.Theorems.Z3`](https://www.nuget.org/packages/LiteVerify.Theorems.Z3) | JIT + NativeAOT | Direct NativeAOT `libz3` P/Invoke bindings and typed SMT solver DSL (requires system `libz3`) |
| [`LiteVerify.Harnesses.LiteBus`](https://www.nuget.org/packages/LiteVerify.Harnesses.LiteBus) | JIT (LiteBus 8.3) | In-process LiteBus 8.3 host, synchronous outbox driver, recurring job driver, and fault injection |

</details>

## Documentation

Browse the complete index in [docs/README.md](docs/README.md):

| Category | Guide | Covers |
| :--- | :--- | :--- |
| Start | [Core Concepts](docs/concepts.md) | Plain-English explanations of all four primitives, shrinking, virtual clocks, templates, and glossary |
| Start | [Coming From xUnit, NUnit, and MSTest](docs/from-legacy-testing.md) | Legacy API translation, five before-and-after testing shifts, and a four-stage adoption path |
| Start | [Getting Started](docs/getting-started.md) | Step-by-step setup starting with `[Test]` and `[Case]`, then `[Property]`, `[Simulation]`, and Z3 |
| Start | [Writing and Organizing Tests](docs/writing-and-organizing-tests.md) | Suite layout beyond AAA, parameter injection, and shrink-friendly tests |
| Start | [Vision and Design Philosophy](docs/vision.md) | Protocol verification vs. boundary fidelity and compile-time guards |
| Architecture | [How LiteVerify Works](docs/internals.md) | Roslyn codegen, shrinking, database template pools, `libz3` P/Invoke, and MTP |
| Architecture | [Architecture and Canonical Vocabulary](docs/architecture.md) | Package graph, dependency boundaries, canonical types, and extensibility |
| Capabilities | [Determinism and Simulation](docs/determinism.md) | `Seed`, `SimulatedClock`, `IDeterministicScheduler`, `FaultProfile`, `StateMachine<TState>`, `Verify.RaceAsync` |
| Capabilities | [Database and Container Isolation](docs/database-isolation.md) | PostgreSQL 18, SQL Server 2022, MySQL 8.4, SQLite, RabbitMQ 4, Kafka, and custom containers |
| Capabilities | [Formal Verification](docs/formal-verification.md) | Installing `libz3` per OS and proving theorems with `SmtSolver` and `ProofOutcome` |
| Capabilities | [LiteBus Verification Harness](docs/litebus.md) | `LiteBusVerificationHost`, `OutboxDriver`, `RecurringJobDriver`, and `UseLiteVerifyClock` |
| Reference | [Compile-Time Analyzers](docs/analyzers.md) | Diagnostic triggers, configuration, and fixes for `LV1001`-`LV1007` |
| Reference | [CLI and Reporting](docs/cli-and-reporting.md) | `--seed`, `--filter`, `--tag`, `--kind`, `--shard`, `--fail-on-skip`, TRX, and `--report-json` |
| Reference | [Changelog](CHANGELOG.md) | Release history and shipped changes |

## Support and License

- **Contributing:** See [CONTRIBUTING.md](CONTRIBUTING.md), [AGENTS.md](AGENTS.md), [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md), and [AI_POLICY.md](AI_POLICY.md).
- **Support:** Ask questions in [GitHub Discussions](https://github.com/Litenova-Solutions/LiteVerify/discussions) or report issues in [GitHub Issues](https://github.com/Litenova-Solutions/LiteVerify/issues) (see [SUPPORT.md](SUPPORT.md)).
- **Security:** Report vulnerabilities privately through [SECURITY.md](SECURITY.md), never in a public issue.

LiteVerify is released under the [MIT License](LICENSE). Third-party notices are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

---

<div align="center">
  <a href="https://www.litenova.solutions">
    <picture>
      <source media="(prefers-color-scheme: dark)" srcset="assets/litenova/lockup-on-dark-480h.png">
      <source media="(prefers-color-scheme: light)" srcset="assets/litenova/lockup-on-light-480h.png">
      <img src="assets/litenova/lockup-on-light-480h.png" alt="LiteNova Solutions" height="32">
    </picture>
  </a>
  <p>Maintained by <a href="https://www.litenova.solutions">LiteNova Solutions</a>.</p>
</div>
