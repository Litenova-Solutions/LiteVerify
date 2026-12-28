<div align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/Litenova-Solutions/LiteVerify/main/assets/logo/png/lockup-on-dark-480h.png">
    <source media="(prefers-color-scheme: light)" srcset="https://raw.githubusercontent.com/Litenova-Solutions/LiteVerify/main/assets/logo/png/lockup-on-light-480h.png">
    <img src="https://raw.githubusercontent.com/Litenova-Solutions/LiteVerify/main/assets/logo/png/lockup-on-light-480h.png" alt="LiteVerify" height="72">
  </picture>

  <p><strong>Zero-reflection, NativeAOT verification framework, deterministic simulation runner, and SMT theorem prover for .NET 11.</strong></p>

  <p>
    <a href="https://github.com/Litenova-Solutions/LiteVerify/actions/workflows/ci.yml"><img src="https://github.com/Litenova-Solutions/LiteVerify/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
    <a href="https://www.nuget.org/packages/LiteVerify"><img src="https://img.shields.io/nuget/v/LiteVerify.svg" alt="NuGet"></a>
    <a href="docs/README.md"><img src="https://img.shields.io/badge/Docs-docs%2F-EFA73A.svg" alt="Documentation"></a>
    <a href="https://dotnet.microsoft.com/download/dotnet"><img src="https://img.shields.io/badge/.NET-11.0-512BD4.svg" alt=".NET 11"></a>
    <a href="docs/internals.md"><img src="https://img.shields.io/badge/C%23-NativeAOT-512BD4.svg" alt="NativeAOT"></a>
    <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-blue.svg" alt="MIT License"></a>
  </p>

  <p>
    <a href="#why-liteverify">Why LiteVerify</a> &middot;
    <a href="#performance">Performance</a> &middot;
    <a href="#packages-and-installation">Packages</a> &middot;
    <a href="#quick-start">Quick Start</a> &middot;
    <a href="#architecture-and-how-it-works">Architecture</a> &middot;
    <a href="#documentation">Docs</a>
  </p>
</div>

LiteVerify is a modern, modular verification framework for .NET 11 built on `Microsoft.Testing.Platform`. It replaces runtime reflection, mock-heavy example suites, wall-clock sleeps, and slow per-fixture containers with compile-time Roslyn discovery, single-process deterministic simulation, pre-baked real-database isolation, and native `Z3` theorem proving under the [MIT License](LICENSE).

Full guides, concepts, analyzer rules, CLI flags, and internals live in **[docs/](docs/README.md)** (start with [Getting Started](docs/getting-started.md), [Writing and Organizing Tests](docs/writing-and-organizing-tests.md), and [How LiteVerify Works](docs/internals.md)).

## Why LiteVerify

Legacy .NET test stacks combine runtime reflection scanning, VSTest host overhead, dynamic mocking proxies, `Task.Delay` waits, and per-fixture containers. As codebases grow, feedback loops stretch into flaky multi-minute CI runs while example-only mocked suites miss rounding bugs, concurrency races, and state-machine transitions or pass with hollow assertions. LiteVerify replaces that model from first principles:

| Area | Legacy Testing Stack | LiteVerify |
| :--- | :--- | :--- |
| Discovery and startup | Runtime reflection scanning over VSTest | Compile-time Roslyn manifests on `Microsoft.Testing.Platform` |
| NativeAOT support | Broken by reflection runners and `Reflection.Emit` mocks | 100% reflection-free (`IsAotCompatible` and `PublishAot=true`) |
| Time and async retries | `Task.Delay`, live background loops, and flaky timeouts | `SimulatedClock : TimeProvider`, cooperative scheduler, `LV1001` guard |
| Failure reproduction | Intermittent CI flakes re-run until green | 64-bit `--seed` replay with `StateMachine<TState>` `ddmin` shrinking |
| Real database isolation | Per-fixture containers or repeated migrations | Pre-baked `FILE_COPY` PG 18 / WAL SQLite templates + savepoint pools |
| Verification depth | Hand-written example cases only | `[Test]`, `[Property]`, `[Simulation]`, and Z3 `[Theorem]` in one suite |
| Assertion integrity | Empty or tautological tests pass silently | Compile-time errors (`LV1002`, `LV1003`, `LV1004`) |

## Performance

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/Litenova-Solutions/LiteVerify/main/assets/readme/performance-on-dark.png">
  <source media="(prefers-color-scheme: light)" srcset="https://raw.githubusercontent.com/Litenova-Solutions/LiteVerify/main/assets/readme/performance-on-light.png">
  <img src="https://raw.githubusercontent.com/Litenova-Solutions/LiteVerify/main/assets/readme/performance-on-light.png" alt="LiteVerify measured JIT vs NativeAOT and 150-table PostgreSQL 18 performance charts" width="100%">
</picture>

Measured on Ubuntu 26.04.1 LTS x64 (AMD Ryzen Threadripper PRO 5955WX, `.NET 11.0.101` Release, Docker 29.10.2 with `postgres:18-alpine`). Fast suites report end-to-end process wall-clock medians across 5 runs after 1 warmup.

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

## Packages and Installation

LiteVerify ships 9 role-explicit packages so every project installs only what it uses.

### What to Install When

**1. Core verification suite (`[Test]`, `[Case]`, `[Property]`, `[Simulation]`):**

```bash
dotnet add package LiteVerify.Abstractions
dotnet add package LiteVerify
dotnet add package LiteVerify.SourceGen
dotnet add package LiteVerify.TestingPlatform
```

**2. Add real database isolation (install only the engine you run in production):**

```bash
dotnet add package LiteVerify.Fixtures.PostgreSql   # Real PostgreSQL 18 templates and savepoint pools
dotnet add package LiteVerify.Fixtures.Sqlite       # Real SQLite WAL snapshots and /dev/shm clones
```

**3. Add formal SMT mathematical proofs (requires system `libz3`):**

```bash
dotnet add package LiteVerify.Theorems.Z3
```

**4. Add virtual-clock Microsoft DI or deterministic LiteBus 8.3 testing:**

```bash
dotnet add package LiteVerify.Extensions.Microsoft.DependencyInjection  # TimeProvider -> SimulatedClock
dotnet add package LiteVerify.Harnesses.LiteBus                         # LiteBus 8.3 host, outbox, recurring jobs
```

### Package Matrix

| Package | NuGet | Install When |
| :--- | :---: | :--- |
| [`LiteVerify.Abstractions`](https://www.nuget.org/packages/LiteVerify.Abstractions) | [![NuGet](https://img.shields.io/nuget/v/LiteVerify.Abstractions.svg)](https://www.nuget.org/packages/LiteVerify.Abstractions) | Writing any verification class, attribute, assertion, or reusable fixture library (zero NuGet dependencies) |
| [`LiteVerify`](https://www.nuget.org/packages/LiteVerify) | [![NuGet](https://img.shields.io/nuget/v/LiteVerify.svg)](https://www.nuget.org/packages/LiteVerify) | Running verification suites, `StateMachine<TState>` shrinking, `DeterministicClock`, or JSON reports |
| [`LiteVerify.SourceGen`](https://www.nuget.org/packages/LiteVerify.SourceGen) | [![NuGet](https://img.shields.io/nuget/v/LiteVerify.SourceGen.svg)](https://www.nuget.org/packages/LiteVerify.SourceGen) | Every test project (generates zero-reflection discovery manifests and enforces `LV1001`-`LV1004` at build time) |
| [`LiteVerify.TestingPlatform`](https://www.nuget.org/packages/LiteVerify.TestingPlatform) | [![NuGet](https://img.shields.io/nuget/v/LiteVerify.TestingPlatform.svg)](https://www.nuget.org/packages/LiteVerify.TestingPlatform) | Every executable test host (wires `dotnet test`, IDE Test Explorers, TRX, CLI flags, and NativeAOT) |
| [`LiteVerify.Extensions.Microsoft.DependencyInjection`](https://www.nuget.org/packages/LiteVerify.Extensions.Microsoft.DependencyInjection) | [![NuGet](https://img.shields.io/nuget/v/LiteVerify.Extensions.Microsoft.DependencyInjection.svg)](https://www.nuget.org/packages/LiteVerify.Extensions.Microsoft.DependencyInjection) | Swapping `TimeProvider` for `SimulatedClock` in any `IServiceCollection` without installing LiteBus |
| [`LiteVerify.Fixtures.PostgreSql`](https://www.nuget.org/packages/LiteVerify.Fixtures.PostgreSql) | [![NuGet](https://img.shields.io/nuget/v/LiteVerify.Fixtures.PostgreSql.svg)](https://www.nuget.org/packages/LiteVerify.Fixtures.PostgreSql) | Verifying real PostgreSQL 18 schemas, constraints, locks, and races with `FILE_COPY` templates and savepoints |
| [`LiteVerify.Fixtures.Sqlite`](https://www.nuget.org/packages/LiteVerify.Fixtures.Sqlite) | [![NuGet](https://img.shields.io/nuget/v/LiteVerify.Fixtures.Sqlite.svg)](https://www.nuget.org/packages/LiteVerify.Fixtures.Sqlite) | Verifying real SQLite schemas and WAL concurrency with quiesced snapshots and `/dev/shm` clones |
| [`LiteVerify.Theorems.Z3`](https://www.nuget.org/packages/LiteVerify.Theorems.Z3) | [![NuGet](https://img.shields.io/nuget/v/LiteVerify.Theorems.Z3.svg)](https://www.nuget.org/packages/LiteVerify.Theorems.Z3) | Proving money, rounding, quota, or policy invariants mathematically with NativeAOT `libz3` bindings |
| [`LiteVerify.Harnesses.LiteBus`](https://www.nuget.org/packages/LiteVerify.Harnesses.LiteBus) | [![NuGet](https://img.shields.io/nuget/v/LiteVerify.Harnesses.LiteBus.svg)](https://www.nuget.org/packages/LiteVerify.Harnesses.LiteBus) | Driving LiteBus 8.3 mediation, synchronous outbox delivery, virtual-clock recurring jobs, and fault injection |

## Quick Start

Configure `Program.cs` in a `.NET 11` console test project:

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

Run via `dotnet test`, direct CLI, or NativeAOT:

```bash
dotnet test -c Release
dotnet run -c Release -- --tag pricing --slowest 5 --report-json report.json
dotnet publish -c Release -p:PublishAot=true
```

See [Getting Started](docs/getting-started.md) for `global.json` setup and `[Simulation]` examples, and [Writing and Organizing Tests](docs/writing-and-organizing-tests.md) for structuring suites beyond legacy AAA.

## Architecture and How It Works

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/Litenova-Solutions/LiteVerify/main/assets/readme/architecture-on-dark.png">
  <source media="(prefers-color-scheme: light)" srcset="https://raw.githubusercontent.com/Litenova-Solutions/LiteVerify/main/assets/readme/architecture-on-light.png">
  <img src="https://raw.githubusercontent.com/Litenova-Solutions/LiteVerify/main/assets/readme/architecture-on-light.png" alt="LiteVerify compile-time source generation, core runner, and opt-in package architecture diagram" width="100%">
</picture>

At compile time, `LiteVerify.SourceGen` emits sorted static `IVerificationManifest` delegates with ECMA-335 identities and enforces `LV1001`-`LV1004` before a single test executes. At runtime, `LiteVerify` drives deterministic FNV-1a / `--seed` sweeps, binary and `ddmin` shrinking, virtual clocks, and atomic JSON reporting behind `Microsoft.Testing.Platform`, while optional packages plug cleanly into `LiteVerify.Abstractions`.

Read the full walkthrough in [How LiteVerify Works](docs/internals.md) and [Architecture and Canonical Vocabulary](docs/architecture.md).

## Documentation

Browse the complete documentation index in **[docs/README.md](docs/README.md)**:

| Category | Guide | What You Will Find |
| :--- | :--- | :--- |
| Start and Concepts | [Getting Started](docs/getting-started.md) | Step-by-step project setup, `global.json`, and all four primitives |
| Start and Concepts | [Writing and Organizing Tests](docs/writing-and-organizing-tests.md) | Thinking beyond AAA, folder layout, parameter injection, and shrink-friendly suites |
| Start and Concepts | [Vision and Design Philosophy](docs/vision.md) | Why LiteVerify separates protocol verification from boundary fidelity |
| Architecture | [How LiteVerify Works](docs/internals.md) | Internals of Roslyn codegen, shrinking, DB template pools, `libz3` P/Invoke, and MTP |
| Architecture | [Architecture and Canonical Vocabulary](docs/architecture.md) | Package graph, dependency boundaries, canonical types, and extensibility seams |
| Capabilities | [Determinism and Simulation](docs/determinism.md) | `Seed`, `SimulatedClock`, `DeterministicScheduler`, `FaultProfile`, `StateMachine<TState>`, `Verify.RaceAsync` |
| Capabilities | [Database Isolation](docs/database-isolation.md) | Pre-baked PostgreSQL 18 (`FILE_COPY`, warm pools) and SQLite (quiesced WAL, `/dev/shm`) fixtures |
| Capabilities | [Formal Verification](docs/formal-verification.md) | Installing `libz3` per OS and proving theorems with `SmtSolver` and `ProofOutcome` |
| Capabilities | [LiteBus Verification Harness](docs/litebus.md) | `LiteBusVerificationHost`, `OutboxDriver`, `RecurringJobDriver`, and `UseLiteVerifyClock` |
| Reference | [Compile-Time Analyzers](docs/analyzers.md) | Rule triggers, configuration, and fixes for `LV1001`-`LV1004` |
| Reference | [CLI and Reporting](docs/cli-and-reporting.md) | `--seed`, `--filter`, `--tag`, `--kind`, `--slowest`, TRX, and `--report-json` schema |
| Reference | [Changelog](CHANGELOG.md) | Release history and shipped features |

## Community and Security

- **Contributing and local builds:** See [CONTRIBUTING.md](CONTRIBUTING.md), [AGENTS.md](AGENTS.md), [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md), and [AI_POLICY.md](AI_POLICY.md).
- **Questions and issues:** Ask in [GitHub Discussions](https://github.com/Litenova-Solutions/LiteVerify/discussions) or report bugs and proposals via [GitHub Issues](https://github.com/Litenova-Solutions/LiteVerify/issues) (see [SUPPORT.md](SUPPORT.md)).
- **Security:** Report vulnerabilities privately through [SECURITY.md](SECURITY.md), never in a public issue.

## Built by LiteNova Solutions

<p>
  <a href="https://www.litenova.solutions">
    <picture>
      <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/Litenova-Solutions/LiteVerify/main/assets/litenova/lockup-on-dark-480h.png">
      <source media="(prefers-color-scheme: light)" srcset="https://raw.githubusercontent.com/Litenova-Solutions/LiteVerify/main/assets/litenova/lockup-on-light-480h.png">
      <img src="https://raw.githubusercontent.com/Litenova-Solutions/LiteVerify/main/assets/litenova/lockup-on-light-480h.png" alt="LiteNova Solutions" height="40">
    </picture>
  </a>
</p>

LiteVerify is created and maintained by [LiteNova Solutions](https://www.litenova.solutions).

## License

LiteVerify is released under the [MIT License](LICENSE). Third-party dependency notices are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
