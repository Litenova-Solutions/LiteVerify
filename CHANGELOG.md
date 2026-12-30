# Changelog

All notable changes to LiteVerify are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and LiteVerify adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## v0.2.0 - 2026-12-30

Expands LiteVerify to 12 packages with richer zero-reflection assertions, contract-suite composition, deterministic diagnostics, `Microsoft.Testing.Platform` extensibility, and three new analyzers (`LV1005`-`LV1007`).

### Added

- **Expanded Zero-Reflection Assertions (`LiteVerify.Abstractions`):** Added `ThrowsAsync(Func<Task>)`, `DoesNotThrow` and `DoesNotThrowAsync`, `CollectAsync` and `StreamEqualsAsync`, `IsTypeOf<T>`, `IsAssignableTo<T>`, `IsSameAs`, collection, string, byte, numeric, and JSON expectations, plus `[AssertionMethod]` for custom assertion helpers.
- **Contract Suites, Data Sources, and Fixture Composition (`LiteVerify.Abstractions`, `LiteVerify`, `LiteVerify.SourceGen`):** Added zero-reflection `[ContractSuite<TContract>]` composition, inherited verification discovery, `[CaseSource]`, `CaseAttribute.DisplayName`, `typeof` and array case arguments, disposable test classes, multi-fixture `[UseFixture<T>]` composition, `IFixtureAvailability`, and `SimulatedClock` injection across all verification kinds.
- **Concurrency, Determinism, and Observability (`LiteVerify.Abstractions`, `LiteVerify`):** Added named `[Exclusive("...")]` resource locks, runtime `Skip.When`, `Skip.Unless`, and `Skip.OnPlatform` with `--fail-on-skip`, timeout handling across all verification kinds, choice-sequence `[Property]` shrinking via `ShrinkableRandom`, `Verify.WaitUntilAsync`, `DeterministicClock.SetLocalTimeZone` and `AdvanceToNextTimer`, `FaultInjectingDuplexStream`, `ScopedActivityCapture`, `ScopedMetricCapture`, and `EnvScope`.
- **Microsoft.Testing.Platform Extensibility (`LiteVerify.TestingPlatform`):** Added the `configurePlatform` (`Action<ITestApplicationBuilder>`) extensibility hook (for extensions such as `HangDump` and `CodeCoverage`), native `ICommandLineOptionsProvider` registration, `--filter-not`, `--exclude-tag`, `--shard`, `--fail-on-skip`, `--update-snapshots`, `TreeNodeFilter` simple assembly name and tag matching, and MTP log and artifact attachments.
- **Workspace and Process Fixtures (`LiteVerify.Fixtures.Workspace`):** New package providing isolated temporary directories (`WorkspaceDirectory`), pre-baked git repository templates (`GitRepoTemplate<TState>`, `GitWorktreeLease`), and `ProcessRunner` utilities.
- **Roslyn Verification Fixtures (`LiteVerify.Fixtures.Roslyn`):** New package providing zero-xUnit Roslyn compilation, diagnostic analyzer, and incremental source generator verification (`RoslynCompilationFactory`, `RoslynVerifier`, `ExpectedDiagnostic`, `GeneratorRunSummary`).
- **Golden Snapshot Testing (`LiteVerify.Snapshots`):** New NativeAOT-compatible package providing `ExpectSnapshot`, `SnapshotOptions`, `SnapshotSettings`, and `UnifiedDiffFormatter` with line-ending normalization, JSON normalization, unified diffs, and `--update-snapshots` mode.
- **Compile-Time Analyzers (`LiteVerify.SourceGen`):** Added `LV1005` (rejects `Task<T>` and `ValueTask<T>` return types on verification methods), `LV1006` (warns on non-public or open-generic verification methods and types that cannot be discovered), and `LV1007` (rejects `FixtureLease<TState>` parameters with no matching `[UseFixture<TFixture>]`). Extended `LV1002` to recognize `[AssertionMethod]`-attributed helper methods.

### Changed

- **SQLite Default Cache Mode (`LiteVerify.Fixtures.Sqlite`):** `SqliteTemplateOptions.CacheMode` now defaults to `SqliteCacheMode.Private`.
- **PostgreSQL Availability Probe (`LiteVerify.Fixtures.PostgreSql`):** `PostgresTemplate<TState>` now performs a fast `IFixtureAvailability` probe.
- **LiteBus Harness (`LiteVerify.Harnesses.LiteBus`):** Annotated harness assertion helpers with `[AssertionMethod]` and added single-type-parameter `SendAsync` and `QueryAsync` overloads.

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
