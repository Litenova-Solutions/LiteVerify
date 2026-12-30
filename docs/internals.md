# How LiteVerify Works

LiteVerify shifts test discovery to compile time and executes tests through a compact, layered pipeline. That design keeps NativeAOT smoke runs under 50 ms, avoids runtime reflection, supports deterministic shrinking, and isolates real database tests in milliseconds. This page walks through the internals across all seventeen packages.

## End-to-End Pipeline

```mermaid
flowchart TB
    subgraph Build["1. Compile Time (dotnet build)"]
        Gen["VerificationManifestGenerator (static IVerificationManifest + delegates)"]
        Rules["VerificationRulesAnalyzer (LV1001 - LV1007)"]
    end

    subgraph Host["2. Host and Execution Engine"]
        App["LiteVerifyApplication + MtpTestFramework (CLI, MTP, TRX)"]
        Runner["VerificationRunner (SemaphoreSlim pool + FixtureRegistry)"]
        Exec["TestExecutor (FNV-1a / --seed PRNG + binary / ddmin shrinkers)"]
    end

    subgraph Primitives["3. Execution Modes and Adapters"]
        T["[Test] + Fixtures (PostgreSql, SqlServer, MySql, Sqlite, RabbitMq, Kafka, Workspace, Roslyn) + Snapshots"]
        P["[Property] (parallel PCG64 sweep + Size shrinking)"]
        S["[Simulation] (DeterministicClock, Scheduler, StateMachine, Harnesses.LiteBus)"]
        Th["[Theorem] (Theorems.Z3 LibraryImport libz3 UNSAT/SAT)"]
    end

    subgraph Output["4. Reporting"]
        Nodes["MtpNodeMapper (ECMA-335 TestNodes + IDE spans + TRX)"]
        Json["VerificationReportWriter (atomic Utf8JsonWriter JSON)"]
    end

    Gen --> App
    Rules -. "build gate" .-> App
    App --> Runner
    Runner --> Exec
    Exec --> T
    Exec --> P
    Exec --> S
    Exec --> Th
    Exec --> Nodes
    Exec --> Json
```

## Compile-Time Discovery and Analysis (`LiteVerify.SourceGen`)

`LiteVerify.SourceGen` targets `netstandard2.0` and pins `Microsoft.CodeAnalysis.CSharp` to `5.0.0`. That pin lets the analyzer load across .NET 10 and .NET 11 SDKs without triggering `CS9057`.

### Incremental Manifest Generation (`VerificationManifestGenerator`)

During compilation, the incremental syntax provider filters for public method declarations carrying `[Test]`, `[Property]`, `[Simulation]`, or `[Theorem]` and extracts their semantic metadata once:

- **ECMA-335 identities and spans:** The generator records the assembly display name, namespace, type name, method name, generic arity, ECMA-335 parameter and return type names, and 1-based file, line, and column coordinates from `methodSyntax.Identifier.GetLocation().GetLineSpan()`.
- **Static invocation delegates:** The generator emits one `LiteVerify.Generated.<Assembly>Manifest` class implementing `IVerificationManifest` with a deterministically sorted `TestDescriptor[]` array. Each descriptor's `InvokeAsync` lambda instantiates the suite directly (`new MySuite()` or a static call), acquires and disposes any `[UseFixture<TFixture>]` lease (`await using`), and injects `PropertyContext`, `SimulationContext`, `CancellationToken`, `[Case]` arguments, and registered adapter services (auto-wrapped in `using` or `await using` when disposable).
- **Zero runtime reflection:** All metadata and delegates compile into IL (or native machine code under `PublishAot=true`). Discovery performs no assembly scanning, no `MethodInfo.Invoke`, and no `Type.GetCustomAttributes`.

### Compile-Time Rules (`VerificationRulesAnalyzer`)

In the same compilation pass, `VerificationRulesAnalyzer` checks method syntax and semantic trees for `LV1001` (banned non-deterministic calls in `[Simulation]` bodies, lambdas, local functions, and `using static` imports), `LV1002` (missing terminal assertion or proof call), `LV1004` (constant or self-comparable tautologies on `Expectation<TValue>`), `LV1005` (non-async `void`, `Task`, or `ValueTask` return type allowlist), `LV1006` (`file`-local, inaccessible, or open-generic verification methods and types that cannot be discovered), and `LV1007` (`FixtureLease<TState>` parameters with no matching `[UseFixture<TFixture>]`). It also runs a compilation-end check for `LV1003` when `<LiteVerifyRequireProductionReference>true</LiteVerifyRequireProductionReference>` is set via `buildTransitive/LiteVerify.SourceGen.props`.

## Execution Engine, Seeding, and Shrinking (`LiteVerify`)

### Runner and Fixture Lifecycle (`VerificationRunner` and `FixtureRegistry`)

`VerificationRunner` collects descriptors from every registered `IVerificationManifest` and runs them concurrently under a `SemaphoreSlim(MaxConcurrency)` throttle (default `Environment.ProcessorCount`). When `--fail-fast` is set, the first failing, falsified, or refuted item cancels a linked token so queued items are skipped.

`FixtureRegistry` instantiates and initializes each registered `ITestFixture<TState>` lazily on its first lease request. It provides lock-free cache hits, initializes independent fixtures in parallel, supports re-entrant composite fixtures with cycle detection, and cleans up partially initialized fixtures if initialization fails. During teardown, `VerificationRunner.DisposeAsync` disposes all fixtures first and then disposes session-scoped resources (such as `PostgresHost`, `SqlServerHost`, and `MySqlHost`) so cloned databases drop before their host containers stop.

### Deterministic Seeding and Parallel Sweeps (`TestExecutor`)

When you do not pass `--seed`, `TestExecutor` computes a stable 64-bit FNV-1a hash of each descriptor's `TestId` as its root seed. It derives per-case and per-universe child seeds deterministically with `Seed.Derive(ulong)` using SplitMix64-style mixing.

- **`[Property]` execution:** For sweeps with 64 or more cases (and no single-seed replay), cases fan out across CPU cores via `Parallel.ForAsync`. Complexity `Size` ramps linearly from `1` to `100`. If multiple cases fail concurrently, the executor locks, keeps the lowest `caseIndex` for deterministic selection, cancels remaining workers, and runs up to 32 binary-search steps reducing `Size` to isolate a smaller failing input (with choice shrinking capped at `MaximumChoiceShrinkAttempts = 64`).
- **`[Simulation]` execution:** For sweeps with 8 or more universes, runs fan out via `Parallel.ForAsync`. Run index `0` always executes under `FaultProfile.None` to verify baseline behavior without faults. Every subsequent seed samples a distinct `FaultProfile` through `FaultProfileSampler`, toggling duplicates, drops, transient errors, reordering, and lease expiry independently so different seeds stress different failure regimes. On failure, `TestExecutor` binary-shrinks `MaxSteps` (up to 32 steps) unless the test already threw a shrunk `SimulationFalsifiedException` from `StateMachine<TState>`.
- **`StateMachine<TState>` delta shrinking (`ddmin`):** The state machine plans a seeded list of `(actionIndex, stepSeed)` transitions up to `MaxSteps`, replays from a fresh `createInitialState()` instance while checking every `StateInvariant<TState>` after each step, and truncates to the failing prefix. It then runs chunk-and-element delta-debugging minimization (up to 128 fresh replays) to produce a minimal causal trace.

## Deterministic Clock, PRNG, and Scheduler (`LiteVerify`)

- **`PcgRandom`:** Zero-allocation 64-bit PCG generator (`IRandomGenerator`) providing unbiased integer ranges, booleans, doubles, and uniform list selection from one 64-bit `Seed`.
- **`DeterministicClock`:** Concrete `SimulatedClock : TimeProvider` guarded by `System.Threading.Lock`. It stores virtual UTC time, a monotonic tick counter, and a list of `SimulatedTimer` handles created through `CreateTimer(...)`. Calling `Advance(TimeSpan)` or `AdvanceTo(DateTimeOffset)` advances directly to the earliest due timer, updates its schedule under lock, and invokes its callback synchronously in exact virtual timestamp order.
- **`DeterministicScheduler`:** Priority queue (`PriorityQueue<ScheduledItem, ScheduledKey>`) ordered by `(UtcTicks, TieBreak)`. When `FaultProfile.ReorderRate > 0`, scheduled items deterministically receive small virtual jitter and randomized tie-breaks from the universe's `PcgRandom`, exposing order-dependent bugs reproducibly.

## Database Isolation Internals

### PostgreSQL 18 (`LiteVerify.Fixtures.PostgreSql`)

`PostgresHost` derives from `SharedContainerHost<PostgreSqlContainer>` and lazily starts one shared instance per verification session. In `ContainerHostMode.Auto`, it connects to `LITEVERIFY_POSTGRES_URL` when set, or starts one `postgres:18-alpine` container via Testcontainers with `fsync=off`, `synchronous_commit=off`, `full_page_writes=off`, configurable `max_connections` and `shared_buffers`, `StartupTimeout`, and an optional `/var/lib/postgresql` `tmpfs` mount.

`PostgresTemplate<TState>` isolates tests through three mechanisms:

1. **Cross-process schema-hash caching:** When `TemplateCacheKey` is set against an external PostgreSQL server, `InitializeAsync` hashes `"{DatabasePrefix}:{cacheKey}"` with SHA-256 and coordinates creation under `pg_advisory_lock(hashtextextended(@key, 0))` so concurrent test processes share one seeded template database. After `SeedTemplateAsync`, it clears Npgsql connection pools (`NpgsqlConnection.ClearPool`) and runs `pg_terminate_backend` so the template can be cloned immediately.
2. **Bounded savepoint pools (`IsolationMode.Savepoint`):** `SavepointDatabasePool` maintains a `Channel<string>` pool of up to `MaxSavepointPoolSize` cloned databases (default `SavepointDatabasePool.DefaultMaxPoolSize`). On external servers with a cache key, those pool databases (`<prefix>_sp_<hash>_<slot>`) persist across runs under advisory locks. Each test acquires a pooled database, opens an `NpgsqlConnection` and `NpgsqlTransaction`, and rolls back and returns the database on lease disposal.
3. **PostgreSQL 18 `FILE_COPY` cloning (`IsolationMode.ClonedDatabase`):** Each lease runs `CREATE DATABASE ... TEMPLATE ... STRATEGY = FILE_COPY`, serialized through a `SemaphoreSlim(1, 1)` gate with backoff retries (up to 16 attempts) on SQLSTATE `55006` (source database in use). On lease disposal, `BackgroundDatabaseDropper` clears the Npgsql pool and drops the clone via `DROP DATABASE IF EXISTS ... WITH (FORCE)` asynchronously without stalling the next test. `IsolationMode.ReadOnly` shares one seeded read-only database rather than cloning per lease.

### SQLite (`LiteVerify.Fixtures.Sqlite`)

`SqliteTemplate<TState>` creates a unique session directory under `/dev/shm/liteverify-sqlite` (on Linux with `SqliteStorageMode.AutoTmpfs`) or `Path.GetTempPath()`, runs `SeedTemplateAsync` once, and quiesces the template database:

```sql
PRAGMA wal_checkpoint(TRUNCATE);
PRAGMA journal_mode = DELETE;
```

It then calls `SqliteConnection.ClearPool`. Quiescing flushes all WAL frames into the single `.db` file so OS `File.Copy` produces an exact binary snapshot in microseconds. `ClonedDatabase` copies that snapshot (optionally re-enabling `WAL`, `synchronous = NORMAL`, and `foreign_keys = ON`) and deletes `.db`, `-wal`, and `-shm` files on disposal. `Savepoint` leases pooled clones from a `Channel<string>` and wraps each test in a `BEGIN IMMEDIATE` (`deferred: false`) transaction rolled back on disposal. `ReadOnly` opens the quiesced snapshot with `Mode=ReadOnly`.

## NativeAOT SMT Interop (`LiteVerify.Theorems.Z3`)

`Z3Native` binds directly to the Z3 C API through .NET's source-generated `[LibraryImport("libz3")]` marshaler over raw `nint` handles instead of wrapping a reflection-dependent managed Z3 package. Its static constructor registers a `NativeLibrary.SetDllImportResolver` that probes `libz3.so.4`, `libz3.so`, `libz3.dylib`, `libz3.dll`, and `z3.dll` across Linux, macOS, and Windows.

`SmtSolver(TimeSpan? timeout)` disables Z3's default aborting error handler via `Z3_set_error_handler(0)` and tracks native context, solver, and model ref-counts deterministically. It isolates repeated `Check(...)` calls with `Z3_solver_push` and `Z3_solver_pop`, supports cooperative cancellation via `Interrupt()`, asserts the logical negation of the theorem, checks `Z3_solver_check` (`-1` = `UNSAT`, `1` = `SAT`), and evaluates every declared symbolic variable through `Z3_model_eval` to build concrete counterexample dictionaries.

## Microsoft.Testing.Platform and JSON Reporting

`LiteVerify.TestingPlatform` implements `ITestFramework` and `IDataProducer` (`MtpTestFramework`) directly on `Microsoft.Testing.Platform` without VSTest. `LiteVerifyApplication.RunAsync` strips LiteVerify's own CLI flags before forwarding remaining arguments to `TestApplication.CreateBuilderAsync` and registering `AddTrxReportProvider()`. `MtpNodeMapper` publishes each `TestDescriptor` and `TestReport` as a `TestNode` with `TestMethodIdentifierProperty` (ECMA-335), `TestFileLocationProperty` (gutter icons and jump-to-source), `TrxFullyQualifiedTypeNameProperty`, and `TimingProperty`.

When you pass `--report-json`, `VerificationReportWriter` sorts reports deterministically by `TestId`, serializes them with reflection-free `Utf8JsonWriter` to a sibling `.tmp` file, and replaces the target path atomically via `File.Move(..., overwrite: true)`.
