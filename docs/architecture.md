# Architecture and Canonical Vocabulary

LiteVerify is divided into seventeen single-responsibility packages whose dependencies point strictly inward toward `LiteVerify.Abstractions`. Optional packages use role prefixes (`Fixtures.*`, `Theorems.*`, `Harnesses.*`, `Extensions.*`) or a direct role name (`LiteVerify.Snapshots`) so you can tell what a package does from its name.

## Package Graph

```mermaid
flowchart TB
    Abs["LiteVerify.Abstractions (zero NuGet deps)"]
    Core["LiteVerify (Runner, PCG64, Scheduler, StateMachine, JSON Reports)"]
    SG["LiteVerify.SourceGen (Manifest Generator + LV1001-LV1007)"]
    MTP["LiteVerify.TestingPlatform (MTP ITestFramework + CLI + TRX)"]
    DI["LiteVerify.Extensions.Microsoft.DependencyInjection"]
    CT["LiteVerify.Fixtures.Containers (Docker Probe + ContainerFixture)"]
    PG["LiteVerify.Fixtures.PostgreSql (PG 18 FILE_COPY + Savepoints)"]
    MS["LiteVerify.Fixtures.SqlServer (SQL Server 2022 Templates + Savepoints)"]
    MY["LiteVerify.Fixtures.MySql (MySQL 8.4 Templates + Savepoints)"]
    SQ["LiteVerify.Fixtures.Sqlite (WAL Snapshots + /dev/shm)"]
    RMQ["LiteVerify.Fixtures.RabbitMq (RabbitMQ 4 Leases + Cleanup)"]
    KAF["LiteVerify.Fixtures.Kafka (Redpanda / Kafka Leases + Cleanup)"]
    WS["LiteVerify.Fixtures.Workspace (Temp Dirs, Git Templates, Processes)"]
    RS["LiteVerify.Fixtures.Roslyn (Analyzer & Generator Verification)"]
    SN["LiteVerify.Snapshots (Golden Snapshots + Unified Diffs)"]
    Z3["LiteVerify.Theorems.Z3 (NativeAOT libz3 SMT Solver)"]
    LB["LiteVerify.Harnesses.LiteBus (Host, OutboxDriver, RecurringJobDriver)"]

    Core --> Abs
    SG -. "analyzes / emits" .-> Abs
    MTP --> Core
    MTP --> Abs
    DI --> Core
    DI --> Abs
    CT --> Core
    CT --> Abs
    PG --> CT
    MS --> CT
    MY --> CT
    RMQ --> CT
    KAF --> CT
    SQ --> Core
    SQ --> Abs
    WS --> Abs
    RS --> Abs
    SN --> Abs
    Z3 --> Core
    Z3 --> Abs
    LB --> DI
    LB --> Core
    LB --> Abs
```

## Package Inventory

Eight runtime packages pass NativeAOT verification, eight adapter packages target JIT hosts because their upstream SDKs require JIT, and `LiteVerify.SourceGen` targets `netstandard2.0` as a compile-time analyzer and source generator.

| Package | Execution | Role | External NuGet Dependencies |
| :--- | :--- | :--- | :--- |
| `LiteVerify.Abstractions` | NativeAOT | Contracts, attributes, assertions, determinism interfaces, fixture interfaces, and outcomes | None |
| `LiteVerify` | NativeAOT | Runner, parallel executor, PCG64 generator, `StateMachine<TState>`, scheduler, fixture pool, `ScopedMetricCapture` (instance `EnterScope`), and JSON report writer | None |
| `LiteVerify.SourceGen` | `netstandard2.0` (build-time) | Compile-time manifest generator (`IVerificationManifest`) and `LV1001`-`LV1007` analyzers | `Microsoft.CodeAnalysis.CSharp` (`PrivateAssets=all`) |
| `LiteVerify.TestingPlatform` | NativeAOT | `Microsoft.Testing.Platform` `ITestFramework` adapter, CLI argument parser, `ICommandLineOptionsProvider`, and TRX support | `Microsoft.Testing.Platform`, `Microsoft.Testing.Extensions.TrxReport` |
| `LiteVerify.Extensions.Microsoft.DependencyInjection` | NativeAOT | `IServiceCollection` extensions wiring `SimulatedClock` as `TimeProvider` | None (uses .NET 11 built-in DI abstractions) |
| `LiteVerify.Fixtures.Containers` | JIT | Shared Docker availability probe, `ContainerHostMode`, `SharedContainerHost<TContainer>`, `SavepointDatabasePool`, `BackgroundDatabaseDropper`, lazy session-shared `ContainerFixture<TContainer, TState>`, optional lease serialization, and `LeaseIdentifier` | `Testcontainers` |
| `LiteVerify.Fixtures.PostgreSql` | JIT | Shared PostgreSQL 18 host (`PostgresHost`), schema-hash cached `FILE_COPY` templates, warm savepoint pools, and isolated clones | `Npgsql`, `Testcontainers.PostgreSql` |
| `LiteVerify.Fixtures.SqlServer` | JIT | Shared SQL Server 2022 host (`SqlServerHost`), compressed backup/restore cloning, pooled savepoints, isolated per-lease databases, and read-only leases | `Microsoft.Data.SqlClient`, `Testcontainers.MsSql` |
| `LiteVerify.Fixtures.MySql` | JIT | Shared MySQL 8.4 host (`MySqlHost`), `SHOW CREATE TABLE` row cloning, pooled savepoints, isolated per-lease databases, and read-only leases | `MySqlConnector`, `Testcontainers.MySql` |
| `LiteVerify.Fixtures.Sqlite` | NativeAOT | Quiesced WAL SQLite template snapshots, `/dev/shm` `tmpfs` clones, savepoint pools, and read-only leases | `Microsoft.Data.Sqlite` |
| `LiteVerify.Fixtures.RabbitMq` | JIT | Shared RabbitMQ 4 broker leasing unique queue, exchange, and routing-key prefixes with disposal cleanup | `RabbitMQ.Client`, `Testcontainers.RabbitMq` |
| `LiteVerify.Fixtures.Kafka` | JIT | Shared Redpanda / Confluent Kafka broker with metadata warmup and tracked topic cleanup | `Confluent.Kafka`, `Testcontainers.Kafka`, `Testcontainers.Redpanda` |
| `LiteVerify.Fixtures.Workspace` | NativeAOT | Isolated temporary directories (`WorkspaceDirectory` with path containment), pre-baked git repository templates, worktrees, and process runner utilities | None |
| `LiteVerify.Fixtures.Roslyn` | JIT | Zero-xUnit Roslyn compilation, diagnostic analyzer, and incremental source generator verification (`RoslynVerifier.VerifyGeneratorIncremental`) | `Microsoft.CodeAnalysis.CSharp` |
| `LiteVerify.Snapshots` | NativeAOT | NativeAOT-compatible golden snapshot verification (`ExpectSnapshot` with deterministic CI path guard), line-ending/JSON normalization, unified diffs, and update mode | None |
| `LiteVerify.Theorems.Z3` | NativeAOT | NativeAOT `[LibraryImport("libz3")]` SMT solver and typed term DSL | None (loads native `libz3` at runtime) |
| `LiteVerify.Harnesses.LiteBus` | JIT | Deterministic in-process LiteBus 8.3 host, outbox driver, recurring job driver, and fault-injecting dispatcher | `LiteBus.*` abstractions and `LiteBus.Commands.Recurring` |

## Canonical Vocabulary

Use these canonical type and attribute names across LiteVerify tests, fixtures, and adapters.

| Concept | Canonical Name | Role |
| :--- | :--- | :--- |
| Deterministic check | `[Test]` and `[Case(...)]` | Verifies one scenario or explicit tabular row |
| Randomized invariant | `[Property]` | Verifies an invariant across generated inputs with shrinking |
| Deterministic simulation | `[Simulation]` | Runs code under a virtual clock, cooperative scheduler, and fault profile |
| Mathematical SMT proof | `[Theorem]` | Proves constraints hold for all inputs via Z3 (`UNSAT`) or returns a counterexample |
| Assertion entry point | `Expect.That(value)` | Zero-allocation `readonly ref struct` capturing the caller expression |
| Grouped assertions | `Expect.All(all => ...)` | Collects and reports every failed expectation in one group |
| Synchronized concurrency race | `Verify.RaceAsync` | Barrier-synchronized simultaneous release of `N` async participants |
| Action-space state machine | `StateMachine<TState>` | Explores actions and checks invariants with automatic `ddmin` shrinking |
| Classification and selection | `[Tag("...")]`, `--filter`, `--tag`, `--kind` | Consumer-agnostic test selection |
| Reusable baseline state | `ITestFixture<TState>` and `[UseFixture<TFixture>]` | Prepares reusable state once per session and leases isolated copies |
| Borrowed fixture handle | `FixtureLease<TState>` | `IAsyncDisposable` scoped access to an isolated fixture state |
| Fixture isolation strategy | `IsolationMode` | `Savepoint`, `ClonedDatabase`, `TableReset`, `ReadOnly`, `IsolatedInstance` |
| Virtual clock | `SimulatedClock : TimeProvider` | Deterministic virtual clock (`DeterministicClock` implementation) |
| Fault injection config | `FaultProfile` | Per-seed probabilities for duplicates, drops, transient errors, reordering, and lease expiry |
| Terminal test verdict | `TestOutcome` | Closed hierarchy: `Passed`, `Skipped`, `Failed`, `Falsified`, `Refuted` |
| SMT solver | `SmtSolver` and `ProofOutcome` | Closed hierarchy: `Proved`, `Counterexample`, `Unknown` |

## Extensibility Seams

Four interfaces and base types let you extend LiteVerify without modifying the runner or host:

1. **`ITestFixture<TState>` and `IsolationMode`:** External dependencies (databases, queues, offscreen surfaces, in-memory stores) integrate with the session fixture registry by implementing `ITestFixture<TState>`.
2. **`SimulatedClock : TimeProvider` and `IDeterministicScheduler`:** Any .NET component that accepts `TimeProvider`, including `LiteBus` and `ASP.NET Core` services wired through `LiteVerify.Extensions.Microsoft.DependencyInjection`, runs directly against the virtual clock.
3. **`ITraceSink`:** Simulations record chronological `TraceEvent` entries for failure reproducers and external trace analysis.
4. **`IVerificationManifest`:** `LiteVerify.SourceGen` emits one manifest per assembly, and `LiteVerifyBuilder.AddManifest(...)` composes manifests across multiple test assemblies.
