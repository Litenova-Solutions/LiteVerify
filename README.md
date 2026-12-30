<div align="center">
  <br>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/logo/png/lockup-on-dark-480h.png">
    <source media="(prefers-color-scheme: light)" srcset="assets/logo/png/lockup-on-light-480h.png">
    <img src="assets/logo/png/lockup-on-light-480h.png" alt="LiteVerify" height="64">
  </picture>

  <p>Zero-reflection, NativeAOT verification framework, deterministic simulation runner, and SMT theorem prover for .NET 11.</p>

  <p>
    <a href="https://github.com/Litenova-Solutions/LiteVerify/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/Litenova-Solutions/LiteVerify/ci.yml?branch=main&style=flat-square&label=CI&labelColor=0F1B33" alt="CI"></a>
    <a href="https://www.nuget.org/packages/LiteVerify"><img src="https://img.shields.io/nuget/v/LiteVerify?style=flat-square&label=NuGet&labelColor=0F1B33&color=EFA73A" alt="NuGet"></a>
    <a href="https://dotnet.microsoft.com/download/dotnet"><img src="https://img.shields.io/badge/.NET-11.0-2B4270?style=flat-square&labelColor=0F1B33" alt=".NET 11.0"></a>
    <a href="LICENSE"><img src="https://img.shields.io/github/license/Litenova-Solutions/LiteVerify?style=flat-square&label=License&labelColor=0F1B33&color=2B4270" alt="MIT License"></a>
  </p>

  <p>
    <a href="docs/getting-started.md">Getting Started</a> |
    <a href="docs/README.md">Documentation</a> |
    <a href="#performance">Benchmarks</a> |
    <a href="CHANGELOG.md">Changelog</a> |
    <a href="https://github.com/Litenova-Solutions/LiteVerify/discussions">Discussions</a>
  </p>
</div>

---

LiteVerify runs on `Microsoft.Testing.Platform` and replaces runtime reflection, dynamic mocking proxies, wall-clock sleeps, and per-fixture containers with compile-time Roslyn discovery, single-process deterministic simulation, pre-baked real-database isolation, and native `Z3` theorem proving.

## Quick Start

Install the four core packages in a `.NET 11` console test project (add `LiteVerify.Theorems.Z3` for `[Theorem]` proofs):

```bash
dotnet add package LiteVerify.Abstractions
dotnet add package LiteVerify
dotnet add package LiteVerify.SourceGen
dotnet add package LiteVerify.TestingPlatform
dotnet add package LiteVerify.Theorems.Z3
```

Wire the generated manifest in `Program.cs`:

```csharp
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;
using LiteVerify.Theorems.Z3;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .UseZ3();
});
```

Write stateless verification methods with compiled parameter injection:

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Theorems.Z3.Solving;

namespace Ledger.Verification;

[Tag("pricing")]
public sealed class PricingVerification
{
    [Test]
    [Case(1000, 2100, 210)]
    [Case(101, 2100, 21)]
    public void HalfUpVatRounding_MatchesExpectedCents(long netCents, long vatRateBps, long expectedVatCents)
    {
        var vatCents = ((netCents * vatRateBps) + 5000) / 10000;
        Expect.That(vatCents).IsEqualTo(expectedVatCents);
    }

    [Property(Cases = 500)]
    public void RefundSplit_NeverExceedsCapturedAmount(PropertyContext property)
    {
        var captured = property.Random.NextInt64(1, 100_000 * property.Size);
        var first = property.Random.NextInt64(0, captured + 1);
        var second = property.Random.NextInt64(0, captured - first + 1);

        Expect.That(first + second).IsAtMost(captured);
    }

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

Run through `dotnet test`, direct CLI flags, or NativeAOT:

```bash
dotnet test -c Release
dotnet run -c Release -- --tag pricing --slowest 5 --report-json report.json
dotnet publish -c Release -p:PublishAot=true
```

See [Getting Started](docs/getting-started.md) for `global.json` setup and `[Simulation]` examples, and [Writing and Organizing Tests](docs/writing-and-organizing-tests.md) for suite organization and fixture isolation.

## Why LiteVerify

Legacy .NET test stacks combine reflection scanning, VSTest host overhead, dynamic mocks, wall-clock delays, and repeated container startups, stretching CI feedback into minutes while missing rounding bugs, races, and hollow assertions.

| Area | Legacy Testing Stack | LiteVerify |
| :--- | :--- | :--- |
| Discovery and startup | Reflection scanning on VSTest | Compile-time Roslyn manifests on `Microsoft.Testing.Platform` |
| NativeAOT | Broken by reflection and `Reflection.Emit` | 100% reflection-free (`IsAotCompatible`, `PublishAot=true`) |
| Time and retries | `Task.Delay` and flaky timeouts | `SimulatedClock : TimeProvider`, cooperative scheduler, `LV1001` |
| Failure replay | Re-run CI until green | 64-bit `--seed` replay with `StateMachine<TState>` `ddmin` shrinking |
| Real database isolation | Per-fixture containers or migrations | Pre-baked `FILE_COPY` PG 18 / WAL SQLite templates + savepoint pools |
| Verification depth | Hand-written example tests only | `[Test]`, `[Property]`, `[Simulation]`, and Z3 `[Theorem]` in one suite |
| Assertion integrity | Hollow tests pass silently | Compile-time errors (`LV1002`-`LV1005`, `LV1007`) and warning (`LV1006`) |

## Performance

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/readme/performance-on-dark.png">
  <source media="(prefers-color-scheme: light)" srcset="assets/readme/performance-on-light.png">
  <img src="assets/readme/performance-on-light.png" alt="LiteVerify measured JIT vs NativeAOT and 150-table PostgreSQL 18 performance charts" width="100%">
</picture>

Measured on Ubuntu 26.04.1 LTS x64 (AMD Ryzen Threadripper PRO 5955WX, `.NET 11.0.101` Release, Docker 29.10.2 with `postgres:18-alpine`). Fast suites report process wall-clock medians across 5 runs after 1 warmup.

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

## Packages

LiteVerify ships 17 role-explicit packages targeting `.NET 11` (`net11.0`, with `LiteVerify.SourceGen` on `netstandard2.0`) so every project installs only what it uses. Core packages, DI extensions, SQLite, Workspace, Snapshots, and Z3 are verified under `PublishAot=true`; Testcontainers, Roslyn, and LiteBus adapters run on JIT due to upstream SDK dependencies.

| Group | Packages | Execution | Role |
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

| Package | Execution | Purpose |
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

## Architecture

At compile time, `LiteVerify.SourceGen` emits sorted static `IVerificationManifest` delegates with ECMA-335 identities and enforces `LV1001`-`LV1007` before any test executes. At runtime, `LiteVerify` drives deterministic FNV-1a / `--seed` sweeps, binary and `ddmin` shrinking, virtual clocks, and atomic JSON reporting behind `Microsoft.Testing.Platform`, while every optional package depends strictly inward on `LiteVerify.Abstractions`.

Read [How LiteVerify Works](docs/internals.md) and [Architecture and Canonical Vocabulary](docs/architecture.md) for the package graph, execution pipeline, template internals, and NativeAOT `libz3` bindings.

## Documentation

Browse the complete index in [docs/README.md](docs/README.md):

| Category | Guide | Covers |
| :--- | :--- | :--- |
| Start | [Getting Started](docs/getting-started.md) | Project setup, `global.json`, and all four verification primitives |
| Start | [Writing and Organizing Tests](docs/writing-and-organizing-tests.md) | Suite structure beyond AAA, parameter injection, and shrink-friendly tests |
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

## Community and License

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
