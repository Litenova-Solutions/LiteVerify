# How LiteVerify Works

LiteVerify achieves sub-50 ms NativeAOT test runs, zero-reflection discovery, deterministic shrinking, and millisecond real-database isolation by shifting discovery to compile time and structuring execution as a compact, strictly layered pipeline. This page explains the internal architecture across all nine packages.

## End-to-End Pipeline

```text
  [Compile Time: dotnet build]
    LiteVerify.SourceGen
      |-- VerificationManifestGenerator (IIncrementalGenerator)
      |     -> emits LiteVerify.Generated.<Assembly>Manifest (sorted TestDescriptors + static delegates)
      `-- VerificationRulesAnalyzer (LV1001, LV1002, LV1003, LV1004)

  [Startup & Host Bridge]
    LiteVerifyApplication.RunAsync (LiteVerify.TestingPlatform)
      |-- Parses LiteVerify CLI flags (--seed, --filter, --tag, --kind, --slowest, --report-json)
      |-- Registers TRX provider + MtpTestFramework (ITestFramework / IDataProducer)
      `-- Builds VerificationRunner via LiteVerifyBuilder

  [Execution Engine: LiteVerify]
    VerificationRunner (SemaphoreSlim bounded concurrency + lazy FixtureRegistry + session resources)
      `-- TestExecutor (FNV-1a default seed / --seed override)
            |-- [Test]       -> direct delegate invocation
            |-- [Property]   -> parallel PCG64 sweep (>= 64 cases) + binary Size shrinking
            |-- [Simulation] -> parallel universes (>= 8 runs) + FaultProfileSampler + binary / ddmin shrinking
            `-- [Theorem]    -> fresh SmtSolver per test -> UNSAT (Passed) / SAT (Refuted + counterexample)

  [Adapters & Reporting]
    |-- Fixtures.PostgreSql (shared PG 18 + pg_advisory_lock cache + FILE_COPY + Channel savepoint pool)
    |-- Fixtures.Sqlite     (quiesced WAL snapshot + /dev/shm File.Copy + Channel BEGIN IMMEDIATE pool)
    |-- Theorems.Z3         (direct [LibraryImport("libz3")] P/Invoke over nint handles)
    |-- Harnesses.LiteBus   (per-call AsyncServiceScope + synchronous OutboxDriver + RecurringJobDriver)
    `-- MtpNodeMapper + VerificationReportWriter (ECMA-335 TestNodes, TRX, atomic Utf8JsonWriter JSON)
```

## Compile-Time Discovery and Analysis (`LiteVerify.SourceGen`)

`LiteVerify.SourceGen` targets `netstandard2.0` and pins `Microsoft.CodeAnalysis.CSharp` to `5.0.0` so the analyzer assembly loads cleanly across every .NET 10 and .NET 11 SDK without triggering `CS9057`.

### Incremental Manifest Generation (`VerificationManifestGenerator`)

During compilation, the incremental syntax provider filters for public method declarations carrying `[Test]`, `[Property]`, `[Simulation]`, or `[Theorem]` and extracts their semantic metadata once:

- **ECMA-335 identities and spans:** Captures assembly display name, namespace, type name, method name, generic arity, ECMA-335 parameter/return type names, and exact 1-based file/line/column coordinates from `methodSyntax.Identifier.GetLocation().GetLineSpan()`.
- **Static invocation delegates:** Emits one `LiteVerify.Generated.<Assembly>Manifest` class implementing `IVerificationManifest` with a deterministically sorted `TestDescriptor[]` array. Each descriptor's `InvokeAsync` lambda instantiates the suite directly (`new MySuite()` or static call), acquires and disposes any `[UseFixture<TFixture>]` lease (`await using`), injects `PropertyContext`, `SimulationContext`, `CancellationToken`, `[Case]` arguments, and registered adapter services (auto-wrapped in `using` or `await using` when disposable).
- **Zero runtime reflection:** Because all metadata and delegates are compiled into IL (or native machine code under `PublishAot=true`), discovery does zero assembly scanning, zero `MethodInfo.Invoke`, and zero `Type.GetCustomAttributes`.

### Compile-Time Rules (`VerificationRulesAnalyzer`)

In the same compilation pass, `VerificationRulesAnalyzer` checks method syntax/semantic trees for `LV1001` (banned non-deterministic calls in `[Simulation]`), `LV1002` (missing terminal assertion or proof call), `LV1004` (constant or self-comparable tautologies on `Expectation<TValue>`), and a compilation-end check for `LV1003` when `<LiteVerifyRequireProductionReference>true</LiteVerifyRequireProductionReference>` is enabled via `buildTransitive/LiteVerify.SourceGen.props`.

## Execution Engine, Seeding, and Shrinking (`LiteVerify`)

### Runner and Fixture Lifecycle (`VerificationRunner` and `FixtureRegistry`)

`VerificationRunner` collects descriptors from all registered `IVerificationManifest` instances and runs them concurrently under a `SemaphoreSlim(MaxConcurrency)` throttle (default `Environment.ProcessorCount`). When `--fail-fast` is active, the first failing, falsified, or refuted item cancels a linked token so queued items are skipped cleanly.

`FixtureRegistry` instantiates and initializes each registered `ITestFixture<TState>` lazily on first lease request behind a `SemaphoreSlim(1, 1)` gate, cleaning up partially initialized fixtures on error. At session teardown, `VerificationRunner.DisposeAsync` disposes all fixtures first and then disposes session-scoped resources (such as `PostgresServer`) so cloned databases drop before their host container stops.

### Deterministic Seeding and Parallel Sweeps (`TestExecutor`)

When no `--seed` flag is supplied, `TestExecutor` computes a stable 64-bit FNV-1a hash of each descriptor's `TestId` as its root seed, and derives per-case or per-universe child seeds deterministically with `Seed.Derive(ulong)` (SplitMix64-style mixing).

- **`[Property]` execution:** For sweeps with 64 or more cases (and no single-seed replay), cases fan out across CPU cores via `Parallel.ForAsync`. Complexity `Size` ramps linearly from `1` to `100`. If multiple cases fail concurrently, the executor locks and keeps the lowest `caseIndex` for deterministic selection, cancels remaining workers, and runs up to 32 binary-search steps reducing `Size` to isolate a smaller failing input.
- **`[Simulation]` execution:** For sweeps with 8 or more universes, runs fan out via `Parallel.ForAsync`. Run index `0` always executes under `FaultProfile.None` (verifying baseline correctness without faults), while every subsequent seed samples a distinct `FaultProfile` through `FaultProfileSampler` (toggling duplicates, drops, transient errors, reordering, and lease expiry independently so different seeds stress different failure regimes). On failure, `TestExecutor` binary-shrinks `MaxSteps` (up to 32 steps) unless the test already threw a shrunk `SimulationFalsifiedException` from `StateMachine<TState>`.
- **`StateMachine<TState>` delta shrinking (`ddmin`):** Plans a seeded list of `(actionIndex, stepSeed)` transitions up to `MaxSteps`, replays from a fresh `createInitialState()` instance while checking every `StateInvariant<TState>` after each step, truncates to the failing prefix, and runs chunk-and-element delta-debugging minimization (up to 128 fresh replays) to produce a minimal causal trace.

## Deterministic Clock, PRNG, and Scheduler (`LiteVerify`)

- **`PcgRandom`:** Zero-allocation 64-bit PCG generator (`IRandomGenerator`) providing unbiased integer ranges, booleans, doubles, and uniform list selection from one 64-bit `Seed`.
- **`DeterministicClock`:** Concrete `SimulatedClock : TimeProvider` guarded by `System.Threading.Lock`. It stores virtual UTC time, a monotonic tick counter, and a list of `SimulatedTimer` handles created through `CreateTimer(...)`. Calling `Advance(TimeSpan)` or `AdvanceTo(DateTimeOffset)` advances directly to the earliest due timer, updates its schedule under lock, and invokes its callback synchronously in exact virtual timestamp order.
- **`DeterministicScheduler`:** Priority queue (`PriorityQueue<ScheduledItem, ScheduledKey>`) ordered by `(UtcTicks, TieBreak)`. When `FaultProfile.ReorderRate > 0`, scheduled items deterministically receive small virtual jitter and randomized tie-breaks from the universe's `PcgRandom`, exposing order-dependent bugs reproducibly.

## Database Isolation Internals

### PostgreSQL 18 (`LiteVerify.Fixtures.PostgreSql`)

`PostgresServer` lazily starts one shared instance per verification session: connecting to `LITEVERIFY_POSTGRES_URL` when present in `Auto` mode, or launching one `postgres:18-alpine` container via Testcontainers with `fsync=off`, `synchronous_commit=off`, `full_page_writes=off`, configurable `max_connections` and `shared_buffers`, and an optional `/var/lib/postgresql` `tmpfs` mount.

`PostgresTemplate<TState>` isolates tests through three cooperating mechanisms:

1. **Cross-process schema-hash caching:** When `TemplateCacheKey` is set against an external PostgreSQL server, `InitializeAsync` hashes `"{DatabasePrefix}:{cacheKey}"` with SHA-256 and coordinates creation under `pg_advisory_lock(hashtext(@key))` so concurrent test processes safely share one seeded template database. After `SeedTemplateAsync`, it evicts Npgsql connection pools (`NpgsqlConnection.ClearPool`) and runs `pg_terminate_backend` so the template is immediately cloneable.
2. **Bounded savepoint pools (`IsolationMode.Savepoint`):** Maintains a `Channel<string>` pool of up to `MaxSavepointPoolSize` cloned databases (default `Math.Clamp(Environment.ProcessorCount, 2, 8)`). On external servers with a cache key, those savepoint pool databases (`<prefix>_sp_<hash>_<slot>`) persist across runs under advisory locks. Each test acquires a pooled database, opens an `NpgsqlConnection` and `NpgsqlTransaction`, and rolls back and returns the database on lease disposal.
3. **PostgreSQL 18 `FILE_COPY` cloning (`IsolationMode.ClonedDatabase`):** Runs `CREATE DATABASE ... TEMPLATE ... STRATEGY = FILE_COPY` serialized through a `SemaphoreSlim(1, 1)` gate with backoff retries (up to 16 attempts) on SQLSTATE `55006` (source database in use). On lease disposal, it clears the Npgsql pool and drops the clone via `DROP DATABASE IF EXISTS ... WITH (FORCE)`. `IsolationMode.ReadOnly` also clones an isolated database so read connections never hold locks against the template database during concurrent `FILE_COPY` clones.

### SQLite (`LiteVerify.Fixtures.Sqlite`)

`SqliteTemplate<TState>` creates a unique session directory under `/dev/shm/liteverify-sqlite` (on Linux with `SqliteStorageMode.AutoTmpfs`) or `Path.GetTempPath()`, runs `SeedTemplateAsync` once, and quiesces the template database via:

```sql
PRAGMA wal_checkpoint(TRUNCATE);
PRAGMA journal_mode = DELETE;
```

followed by `SqliteConnection.ClearPool`. Quiescing guarantees all WAL frames are flushed into the single `.db` file so OS `File.Copy` produces an exact, crash-safe binary snapshot in microseconds. `ClonedDatabase` copies that snapshot (optionally re-enabling `WAL`, `synchronous = NORMAL`, and `foreign_keys = ON`) and deletes `.db`, `-wal`, and `-shm` files on disposal; `Savepoint` leases pooled clones from a `Channel<string>` and wraps each test in a `BEGIN IMMEDIATE` (`deferred: false`) transaction rolled back on disposal; `ReadOnly` opens the quiesced snapshot with `Mode=ReadOnly`.

## NativeAOT SMT Interop (`LiteVerify.Theorems.Z3`)

Instead of wrapping a reflection-dependent managed Z3 package, `Z3Native` binds directly to the Z3 C API using .NET's source-generated `[LibraryImport("libz3")]` marshaler over raw `nint` handles. Its static constructor registers a `NativeLibrary.SetDllImportResolver` probing `libz3.so.4`, `libz3.so`, `libz3.dylib`, `libz3.dll`, and `z3.dll` across Linux, macOS, and Windows. `SmtSolver` tracks native context, solver, and model ref-counts deterministically, asserts the logical negation of the theorem, checks `Z3_solver_check` (`-1` = `UNSAT`, `1` = `SAT`), and evaluates every declared symbolic variable through `Z3_model_eval` to build concrete counterexample dictionaries.

## Microsoft.Testing.Platform and JSON Reporting

`LiteVerify.TestingPlatform` implements `ITestFramework` and `IDataProducer` (`MtpTestFramework`) directly on `Microsoft.Testing.Platform` without VSTest. `LiteVerifyApplication.RunAsync` strips LiteVerify's own CLI flags before forwarding remaining arguments to `TestApplication.CreateBuilderAsync` and registering `AddTrxReportProvider()`. `MtpNodeMapper` publishes each `TestDescriptor` and `TestReport` as a `TestNode` with `TestMethodIdentifierProperty` (ECMA-335), `TestFileLocationProperty` (gutter icons and jump-to-source), `TrxFullyQualifiedTypeNameProperty`, and `TimingProperty`.

When `--report-json` is passed, `VerificationReportWriter` sorts reports deterministically by `TestId`, serializes them with reflection-free `Utf8JsonWriter` to a sibling `.tmp` file, and replaces the target path atomically via `File.Move(..., overwrite: true)`.
