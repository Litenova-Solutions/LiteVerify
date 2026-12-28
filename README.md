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
    <a href="https://dotnet.microsoft.com/download/dotnet"><img src="https://img.shields.io/badge/.NET-11.0-512BD4.svg" alt=".NET 11"></a>
    <a href="docs/vision.md"><img src="https://img.shields.io/badge/C%23-NativeAOT-512BD4.svg" alt="NativeAOT"></a>
    <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-blue.svg" alt="MIT License"></a>
  </p>
</div>

LiteVerify is a modern, modular verification framework for .NET 11 built on `Microsoft.Testing.Platform`. It replaces runtime reflection, mock-heavy example suites, wall-clock sleeps, and slow per-fixture database containers with compile-time Roslyn discovery, single-process deterministic simulation, pre-baked real-database isolation, and native `Z3` theorem proving. LiteVerify is open source under the [MIT License](LICENSE).

## Why LiteVerify

Most .NET test suites still rely on an older testing model: runtime reflection scanning, VSTest host overhead, dynamic mocking proxies, `Task.Delay` waits, and fresh containers or full schema migrations per test class. As codebases grow (especially with concurrent workflows or AI-assisted authoring), that model fails in two ways: feedback loops stretch into minutes of flaky CI retries, while example-only mocked tests miss rounding errors, concurrency races, and state-machine bugs or pass with hollow assertions.

LiteVerify is designed as a faster, higher-signal replacement from first principles:

- **Compile-time discovery and NativeAOT parity:** `LiteVerify.SourceGen` generates static `IVerificationManifest` delegates at compile time with zero runtime reflection and zero IL rewriting, so suites run on `Microsoft.Testing.Platform` under both JIT and `<PublishAot>true</PublishAot>` against the same ahead-of-time code you ship.
- **Deterministic simulation instead of flaky sleeps:** Virtual time (`SimulatedClock : TimeProvider`), cooperative discrete-event scheduling, per-seed `FaultProfile` injection, and `StateMachine<TState>` delta-debugging (`ddmin`) shrinking compress virtual days of retries, expirations, and duplicate deliveries into milliseconds, with bit-exact `--seed` replay and compile-time `LV1001` bans on wall-clock and sleep APIs.
- **Real database engines in milliseconds:** Instead of mocking away SQL or faking PostgreSQL with SQLite, `LiteVerify.Fixtures.PostgreSql` runs one shared `tmpfs` PostgreSQL 18 server with schema-hash cached `STRATEGY = FILE_COPY` templates and warm savepoint pools, and `LiteVerify.Fixtures.Sqlite` uses quiesced WAL snapshots cloned in `/dev/shm`.
- **Four verification levels in one runner:** Pair targeted `[Test]`/`[Case]` checks with `[Property]` input shrinking, `[Simulation]` fault-injected universes, and `[Theorem]` mathematical `Z3` proofs (`UNSAT` proves every constrained input; `SAT` yields concrete counterexamples).
- **Compile-time assertion integrity:** Analyzers `LV1001` through `LV1004` reject non-deterministic simulation calls, empty tests, tautological `Expect.That(...)` assertions, and proof assemblies that reference no production code during `dotnet build`.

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

Measured on Linux x64 (Ubuntu 26.04.1 LTS, AMD Ryzen Threadripper PRO 5955WX, `.NET 11.0.101`, Release, Docker 29.10.2 with `postgres:18-alpine`). Fast suites report end-to-end process wall-clock medians across 5 runs after 1 warmup.

### Discovery, Simulation, Theorems, SQLite, and LiteBus

| Workload | Suite | JIT Median | NativeAOT Median |
| :--- | :--- | ---: | ---: |
| Zero-reflection discovery (`--list-tests`, 10 items) | `smoke/LiteVerify.Smoke` | 254.0 ms | 13.7 ms |
| Full core suite (10 items: `[Test]`, 500-case `[Property]`, 250 x 400-step `[Simulation]`, 200-step `ddmin` shrinker, 8-way `Verify.RaceAsync`, 2 Z3 `[Theorem]` proofs) | `smoke/LiteVerify.Smoke` | 322.3 ms | 42.8 ms |
| Real SQLite isolation (4 items: quiesced WAL template, `/dev/shm` `tmpfs` clones, savepoints, read-only) | `smoke/LiteVerify.Smoke.Sqlite` | 335.4 ms | 18.8 ms |
| Deterministic LiteBus 8.3 harness (4 items: mediation, outbox delivery, redelivery, virtual-clock recurring jobs, fault simulation) | `smoke/LiteVerify.Smoke.LiteBus` | 698.8 ms | N/A |

Inside the NativeAOT `LiteVerify.Smoke` run (`15.4 MiB` binary; `14.7 MiB` for `LiteVerify.Smoke.Sqlite`), individual primitives execute in single-digit milliseconds: the 500-case `[Property]` runs in `0.69 ms`, the 250-universe x 400-step `[Simulation]` (100,000 simulated steps) runs in `4.47 ms`, the 200-step `StateMachine` `ddmin` shrinker completes in `0.43 ms`, and the universal VAT `Z3` `[Theorem]` proves `UNSAT` in `14.6 ms`.

### Real PostgreSQL 18 at 150-Table Scale

Measured using `smoke/LiteVerify.Bench.HeavyPostgres` against a real 150-table, 300-index PostgreSQL 18 schema (foreign keys, unique constraints, check constraints, and JSONB GIN indexes) executing 120 real database tests: 100 `Savepoint`-isolated transactional read/write checks across 100 tables plus 20 `ClonedDatabase` (`STRATEGY = FILE_COPY`) 4-way concurrent optimistic-lock races (`Verify.RaceAsync`, 80 concurrent connections).

| Execution Mode | Total Wall Time (120 Real PG 18 Tests) | Savepoint Test Median (100 Tests) |
| :--- | ---: | ---: |
| Fresh managed `tmpfs` PG 18 container (container boot + 150-table DDL + 120 tests + teardown) | 7.05 s | 28.1 ms |
| Pre-started PG 18 via `LITEVERIFY_POSTGRES_URL` (first run seeding 150-table template + 120 tests) | 3.37 s | 50.0 ms |
| Pre-started PG 18 via `LITEVERIFY_POSTGRES_URL` (cached template + warm savepoint pool, median of 3) | 1.87 s | 4.88 ms |

To reproduce these measurements locally, build in Release mode and run the executables under `smoke/` (see [Building From Source](#building-from-source)).

## Verification Primitives

LiteVerify provides four verification primitives under one runner and reporting pipeline:

1. **`[Test]` (with optional `[Case(...)]`):** Deterministic checks with zero-allocation caller-argument `Expect.That(...)` assertions, grouped `Expect.All(...)` reporting, `Verify.RaceAsync` concurrency barriers, and reusable `[UseFixture<TFixture>]` leases.
2. **`[Property]`:** Universal generated invariants backed by a zero-allocation PCG64 generator and counterexample shrinking.
3. **`[Simulation]`:** Single-process Deterministic Simulation Testing (DST) with `SimulatedClock : TimeProvider`, cooperative discrete-event scheduling, per-seed `FaultProfile` injection, `StateMachine<TState>` delta-debugging (`ddmin`) shrinking, and exact `--seed` replay.
4. **`[Theorem]`:** Formal SMT verification via direct NativeAOT `[LibraryImport("libz3")]` bindings (`UNSAT` proves all constrained inputs; `SAT` returns exact concrete counterexample assignments).

## Quick Start

Install the core packages into a .NET 11 console test project (add `LiteVerify.Theorems.Z3` if you want SMT proofs):

```bash
dotnet add package LiteVerify.Abstractions
dotnet add package LiteVerify
dotnet add package LiteVerify.SourceGen
dotnet add package LiteVerify.TestingPlatform
dotnet add package LiteVerify.Theorems.Z3
```

Configure `Program.cs`:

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

Write a verification suite:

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

Run under JIT or publish ahead of time with NativeAOT:

```bash
dotnet test -c Release
dotnet run -c Release -- --tag pricing --slowest 5 --report-json report.json
dotnet publish -c Release -p:PublishAot=true
```

See [Getting Started](docs/getting-started.md) for the full walkthrough including `global.json` setup and `[Simulation]` examples.

## Organizing Verification Suites

LiteVerify suites move away from legacy Arrange-Act-Assert classes with constructor mocks, `[SetUp]`/`[TearDown]` hooks, and "Unit vs. Integration" silos. Test classes stay stateless (constructed per invocation or `static`), capabilities are injected directly as method parameters with generated `using`/`await using` disposal, and each domain or capability slice separates in-process protocol verification from real boundary checks:

```text
Ledger.Verification/
  Program.cs                  # Composes manifests, fixtures, Z3, and options
  Fixtures/                   # Pre-baked PostgresTemplate<T> / SqliteTemplate<T> baselines
  Theorems/                   # [Theorem] Z3 proofs (no DB, < 20 ms)
  Properties/                 # [Property] PCG64 invariants scaled by property.Size
  Simulations/                # [Simulation] StateMachine<T>, virtual clock, fault profiles
  Contracts/                  # [Test] + [UseFixture] real SQL constraints and Verify.RaceAsync
```

Pick the primitive by defect class (`[Test]` for concrete contracts and SQL constraints, `[Property]` for universal input rules scaled by `property.Size`, `[Simulation]` for stateful retries and virtual-time protocols bounded by `sim.MaxSteps`, `[Theorem]` for mathematical laws) and choose the narrowest fixture isolation mode (`Savepoint` for single-connection writes, `ClonedDatabase` for multi-connection races, `ReadOnly` for pure queries). See [Writing and Organizing Tests](docs/writing-and-organizing-tests.md) for the full guide.

## Packages

LiteVerify separates core runtime packages from role-explicit fixtures, theorem solvers, framework harnesses, and DI extensions so every project references only what it uses.

| Package | Role |
| :--- | :--- |
| `LiteVerify.Abstractions` | Pure contracts, attributes, `Expect`, `Verify.RaceAsync`, `SimulatedClock`, `Seed`, `TestOutcome`, `ITestFixture<TState>`, `FixtureLease<TState>`, and `ITraceSink` (zero NuGet dependencies) |
| `LiteVerify` | Zero-reflection verification runner, parallel executor, PCG64 generator, `DeterministicClock`, `DeterministicScheduler`, `StateMachine<TState>` (`ddmin` shrinker), fixture pool, and NativeAOT JSON report writer |
| `LiteVerify.SourceGen` | Roslyn incremental manifest generator (`IVerificationManifest`) and `LV1001`-`LV1004` compile-time analyzers |
| `LiteVerify.TestingPlatform` | Thin `Microsoft.Testing.Platform` `ITestFramework` adapter with `dotnet test`, TRX, IDE Test Explorer, and CLI flag support |
| `LiteVerify.Extensions.Microsoft.DependencyInjection` | `IServiceCollection` extensions (`UseLiteVerifyClock`, `AddLiteVerifyClock`) replacing `TimeProvider` with `SimulatedClock` |
| `LiteVerify.Fixtures.PostgreSql` | Real PostgreSQL 18 isolation: single shared server (`LITEVERIFY_POSTGRES_URL` or `tmpfs` container), schema-hash cached `STRATEGY = FILE_COPY` templates, warm savepoint pools, and isolated clones |
| `LiteVerify.Fixtures.Sqlite` | Real SQLite isolation: quiesced WAL-checkpointed template snapshots, `/dev/shm` `tmpfs` clones, pooled savepoints, and read-only leases |
| `LiteVerify.Theorems.Z3` | NativeAOT `[LibraryImport("libz3")]` SMT theorem solver (`SmtSolver`, `IntTerm`, `BoolTerm`, `ProofOutcome`) |
| `LiteVerify.Harnesses.LiteBus` | Deterministic in-process LiteBus 8.3 harness (`LiteBusVerificationHost`, `OutboxDriver`, `RecurringJobDriver`, and `FaultInjectingOutboxDispatcher`) |

## How It Works

LiteVerify shifts discovery and wiring to compile time so execution stays reflection-free under both JIT and NativeAOT:

```text
  dotnet build (LiteVerify.SourceGen)
    -> Emits static IVerificationManifest + delegates; enforces LV1001-LV1004
         |
  LiteVerify.TestingPlatform (MtpTestFramework + MtpNodeMapper)
    -> Bridges compiled descriptors into Microsoft.Testing.Platform, IDEs, and TRX
         |
  LiteVerify (VerificationRunner + TestExecutor)
    -> FNV-1a / --seed PRNG, parallel sweeps, binary + ddmin shrinking, atomic JSON reports
         |
  Adapters (Fixtures.PostgreSql | Fixtures.Sqlite | Theorems.Z3 | Harnesses.LiteBus)
    -> FILE_COPY & WAL templates, [LibraryImport("libz3")] P/Invoke, synchronous LiteBus drivers
```

- **Compile-time manifest generation:** `VerificationManifestGenerator` emits sorted `TestDescriptor` arrays with ECMA-335 identities, source spans, and static delegates that wire fixture leases and disposable services with zero reflection.
- **Deterministic seeding and shrinking:** `TestExecutor` hashes each `TestId` (FNV-1a) for a stable seed, fans `[Property]` (`>= 64` cases) and `[Simulation]` (`>= 8` runs) sweeps across CPU cores, runs index `0` cleanly (`FaultProfile.None`) while varying faults across seeds, and shrinks failures via binary `Size`/`MaxSteps` search or `StateMachine<TState>`'s `ddmin` delta shrinker.
- **Virtual time and cooperative scheduling:** `DeterministicClock` inherits `TimeProvider` and fires timers synchronously in strict virtual timestamp order; `DeterministicScheduler` orders delayed work in a priority queue with deterministic jitter when reordering faults are active.
- **Pre-baked database isolation:** `PostgresTemplate<TState>` coordinates cross-process SHA-256 cached templates under `pg_advisory_lock`, serves `Savepoint` leases from a bounded `Channel<string>` pool, and clones independent databases via PostgreSQL 18 `STRATEGY = FILE_COPY`; `SqliteTemplate<TState>` quiesces WAL templates (`wal_checkpoint(TRUNCATE)`) for fast `/dev/shm` binary file copies.
- **Direct NativeAOT Z3 interop:** `Z3Native` calls `libz3` through source-generated `[LibraryImport("libz3")]` P/Invoke over `nint` handles with cross-platform native library probing.

See [How LiteVerify Works](docs/internals.md) for the complete architecture and internals walkthrough.

## Compile-Time Analyzers

`LiteVerify.SourceGen` enforces determinism and assertion integrity at compile time:

| ID | Default Severity | What It Catches |
| :--- | :--- | :--- |
| `LV1001` | Error | Non-deterministic calls (`DateTime.UtcNow`, `Task.Delay`, `Thread.Sleep`, `Random.Shared`, `Guid.NewGuid`) inside `[Simulation]` methods |
| `LV1002` | Error | Verification methods that perform no assertion, state-machine run, outbox assertion, or SMT proof |
| `LV1003` | Error (opt-in) | Verification assemblies with `LiteVerifyRequireProductionReference=true` that reference no production assembly |
| `LV1004` | Error | Tautological `Expect.That(...)` checks such as `Expect.That(true).IsTrue()` or `Expect.That(x).IsEqualTo(x)` |

See [Compile-Time Analyzers](docs/analyzers.md) for rule details and fixes.

## CLI Options

All executables hosted through `LiteVerifyApplication.RunAsync` accept the following options alongside standard `Microsoft.Testing.Platform` arguments (`--list-tests`, `--report-trx`, `--results-directory`):

| Option | Purpose |
| :--- | :--- |
| `--seed <hex\|decimal>` | Replays `[Property]` and `[Simulation]` suites under one exact 64-bit seed |
| `--filter <pattern>` | Selects descriptors by case-insensitive substring or `*` wildcard (repeatable) |
| `--tag <name>` | Selects descriptors tagged with `[Tag("...")]` (repeatable) |
| `--kind <Test\|Property\|Simulation\|Theorem>` | Restricts execution to selected verification kinds (repeatable) |
| `--max-concurrency <n>` | Caps concurrent execution (defaults to `Environment.ProcessorCount`) |
| `--fail-fast` | Stops scheduling new items after the first failure |
| `--slowest <n>` | Prints the `n` slowest executed items at session end |
| `--report-json <path>` | Writes an atomic, NativeAOT-compatible JSON report |

See [CLI and Reporting](docs/cli-and-reporting.md) for full usage and the JSON report schema.

## Documentation

- [Documentation Overview](docs/README.md)
- [Getting Started](docs/getting-started.md)
- [Writing and Organizing Tests](docs/writing-and-organizing-tests.md)
- [How LiteVerify Works](docs/internals.md)
- [Vision and Design Philosophy](docs/vision.md)
- [Architecture and Canonical Vocabulary](docs/architecture.md)
- [Determinism and Simulation](docs/determinism.md)
- [Database Isolation](docs/database-isolation.md)
- [Formal Verification](docs/formal-verification.md)
- [LiteBus Verification Harness](docs/litebus.md)
- [Compile-Time Analyzers](docs/analyzers.md)
- [CLI and Reporting](docs/cli-and-reporting.md)
- [Changelog](CHANGELOG.md)

## Building From Source

Prerequisites: `.NET 11` SDK (`11.0.101` or later), `libz3` for `LiteVerify.Theorems.Z3` (`sudo apt install libz3-dev` or `brew install z3`), `clang` and `zlib1g-dev` for Linux NativeAOT, and Docker or `LITEVERIFY_POSTGRES_URL` for PostgreSQL 18 smoke verification.

```bash
dotnet build LiteVerify.slnx -c Release
dotnet run --project tests/LiteVerify.Analyzers.Verify/LiteVerify.Analyzers.Verify.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke/LiteVerify.Smoke.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke.Sqlite/LiteVerify.Smoke.Sqlite.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke.LiteBus/LiteVerify.Smoke.LiteBus.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke.PostgreSql/LiteVerify.Smoke.PostgreSql.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Bench.HeavyPostgres/LiteVerify.Bench.HeavyPostgres.csproj -c Release --no-build
dotnet publish smoke/LiteVerify.Smoke/LiteVerify.Smoke.csproj -c Release -p:SmokeAot=true
dotnet publish smoke/LiteVerify.Smoke.Sqlite/LiteVerify.Smoke.Sqlite.csproj -c Release -p:SmokeAot=true
```

## Contributing

Contributions are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md), [AGENTS.md](AGENTS.md), and [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md) before opening a pull request, and [AI_POLICY.md](AI_POLICY.md) if you use generative AI tools.

## Support

Ask questions in [GitHub Discussions](https://github.com/Litenova-Solutions/LiteVerify/discussions) and file bugs or proposals using the forms in [GitHub Issues](https://github.com/Litenova-Solutions/LiteVerify/issues). See [SUPPORT.md](SUPPORT.md) for what details to include.

## Security

Report vulnerabilities privately as described in [SECURITY.md](SECURITY.md), never in a public issue.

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
