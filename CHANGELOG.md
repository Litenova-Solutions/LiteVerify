# Changelog

All notable changes to LiteVerify are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and LiteVerify adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## v0.1.0 - 2026-12-28

Initial open-source release of LiteVerify, a zero-reflection, NativeAOT verification framework, deterministic simulation runner, and SMT theorem prover for .NET 11 on `Microsoft.Testing.Platform`.

### Added

- **Core Contracts and Zero-Allocation Assertions (`LiteVerify.Abstractions`):** Added attributes (`[Test]`, `[Case]`, `[Property]`, `[Simulation]`, `[Theorem]`, `[Tag]`, `[UseFixture<TFixture>]`), `Expect.That(...)` caller-argument expectations, grouped `Expect.All(...)` reporting, `Verify.RaceAsync` synchronized concurrency barriers, `Seed`, `SimulatedClock : TimeProvider`, `IDeterministicScheduler`, `FaultProfile`, `ITestFixture<TState>`, `FixtureLease<TState>`, `IsolationMode`, `ITraceSink`, and closed `TestOutcome` results with zero NuGet dependencies.
- **Verification Runner, Simulation Engine, and Reporting (`LiteVerify`):** Added `LiteVerifyBuilder`, `VerificationRunner`, bounded parallel execution, PCG64 pseudo-random generation, `DeterministicClock`, `DeterministicScheduler`, `FaultProfileSampler`, `StateMachine<TState>` with automatic delta-debugging (`ddmin`) shrinking, lazy thread-safe fixture lifecycle management, and atomic NativeAOT JSON report emission via `VerificationReportWriter`.
- **Compile-Time Discovery and Analyzers (`LiteVerify.SourceGen`):** Added the Roslyn incremental generator emitting zero-reflection `IVerificationManifest` registries with ECMA-335 identities, tags, and source file spans, alongside compile-time analyzers `LV1001` (non-deterministic API calls in `[Simulation]`), `LV1002` (missing expectations or proof calls), `LV1003` (opt-in production assembly reference check via `LiteVerifyRequireProductionReference`), and `LV1004` (tautological expectations). Ships transitive MSBuild properties exposing `LiteVerifyRequireProductionReference`.
- **Microsoft.Testing.Platform Adapter (`LiteVerify.TestingPlatform`):** Added `LiteVerifyApplication.RunAsync`, native `ITestFramework` discovery and execution, TRX reporting, and CLI flags (`--seed`, `--filter`, `--tag`, `--kind`, `--max-concurrency`, `--fail-fast`, `--slowest`, `--report-json`). Ships transitive MSBuild properties defaulting `IsTestProject` and `TestingPlatformDotnetTestSupport` to `true`.
- **Microsoft Dependency Injection Integration (`LiteVerify.Extensions.Microsoft.DependencyInjection`):** Added `UseLiteVerifyClock` and `AddLiteVerifyClock` extensions on `IServiceCollection` to replace `TimeProvider` with `SimulatedClock` without pulling in framework-specific harnesses.
- **PostgreSQL 18 Fixture Isolation (`LiteVerify.Fixtures.PostgreSql`):** Added `PostgresServer` (reusing `LITEVERIFY_POSTGRES_URL` or launching a shared `postgres:18-alpine` `tmpfs` container) and `PostgresTemplate<TState>` supporting schema-hash cached `STRATEGY = FILE_COPY` database clones, pooled `Savepoint` transactions, and `ReadOnly` leases.
- **SQLite Fixture Isolation (`LiteVerify.Fixtures.Sqlite`):** Added `SqliteTemplate<TState>` and `SqliteTemplateOptions` supporting quiesced WAL-checkpointed template snapshots, `/dev/shm` `tmpfs` file clones, pooled `Savepoint` leases, and `ReadOnly` leases.
- **NativeAOT SMT Theorem Proving (`LiteVerify.Theorems.Z3`):** Added direct `[LibraryImport("libz3")]` P/Invoke bindings with cross-platform native library resolution (`libz3.so.4`, `libz3.so`, `libz3.dylib`, `libz3.dll`, `z3.dll`), typed `SmtSolver`, `IntTerm`, `BoolTerm`, and closed `ProofOutcome` (`Proved`, `Counterexample`, `Unknown`).
- **Deterministic LiteBus 8.3 Harness (`LiteVerify.Harnesses.LiteBus`):** Added `LiteBusVerificationHost`, synchronous `OutboxDriver` (one-hop delivery, full drain, real-envelope redelivery, retry-exhaustion and dead-letter control), virtual-clock `RecurringJobDriver`, and `FaultInjectingOutboxDispatcher` with `UseLiteVerifyOutboxFaults`.
