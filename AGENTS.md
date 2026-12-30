# LiteVerify Agent and Contributor Guide

LiteVerify is the zero-reflection, NativeAOT verification framework, deterministic simulation runner, and SMT theorem prover developed by [LiteNova Solutions](https://www.litenova.solutions) under the [MIT License](LICENSE). It targets `.NET 11` on `Microsoft.Testing.Platform` with strict inward dependencies and role-explicit packages.

Read this file before changing source code, project files, analyzers, documentation, or workflows in this repository.

## Repository Map

| Path | Owns | Public Entry Points |
| :--- | :--- | :--- |
| `src/LiteVerify.Abstractions/` | Zero-dependency contracts, attributes, assertions, determinism types, fixture contracts, outcomes, and traces | `Expect`, `Verify`, `[Test]`, `[Case]`, `[Property]`, `[Simulation]`, `[Theorem]`, `[Tag]`, `[UseFixture<TFixture>]`, `SimulatedClock`, `Seed`, `ITestFixture<TState>`, `FixtureLease<TState>`, `ITraceSink`, `TestOutcome` |
| `src/LiteVerify/` | Runner, bounded parallel executor, PCG64 generator, `DeterministicClock`, `DeterministicScheduler`, `StateMachine<TState>` (`ddmin` shrinker), fixture registry, and NativeAOT JSON report writer | `LiteVerifyBuilder`, `VerificationRunner`, `RunOptions`, `VerificationReportWriter`, `DeterministicClock`, `StateMachine<TState>` |
| `src/LiteVerify.SourceGen/` | Roslyn incremental manifest generator (`netstandard2.0`), `LV1001`-`LV1007` analyzers, `AnalyzerReleases` tracking, and `buildTransitive/LiteVerify.SourceGen.props` | `VerificationManifestGenerator`, `VerificationRulesAnalyzer` |
| `src/LiteVerify.TestingPlatform/` | Thin `Microsoft.Testing.Platform` `ITestFramework` adapter, CLI argument parser, `ICommandLineOptionsProvider`, TRX integration, and `buildTransitive/LiteVerify.TestingPlatform.props` | `LiteVerifyApplication` |
| `src/LiteVerify.Extensions.Microsoft.DependencyInjection/` | `IServiceCollection` extensions wiring `SimulatedClock` as `TimeProvider` | `LiteVerifyServiceCollectionExtensions` (`UseLiteVerifyClock`, `AddLiteVerifyClock`) |
| `src/LiteVerify.Fixtures.Containers/` | Reusable Docker/Testcontainers fixture foundation with cached daemon probing, host modes, lazy container lifecycle, lease serialization, savepoint pooling, background database dropping, and resource naming | `SharedContainerHost<TContainer>`, `ContainerFixture<TContainer, TState>`, `ContainerHostMode`, `DockerAvailabilityProbe`, `SavepointDatabasePool`, `BackgroundDatabaseDropper`, `LeaseIdentifier` |
| `src/LiteVerify.Fixtures.PostgreSql/` | Shared PostgreSQL 18 host (`LITEVERIFY_POSTGRES_URL` or `tmpfs` container), schema-hash cached `FILE_COPY` templates, warm savepoint pools, and isolated clones | `LiteVerifyPostgresExtensions`, `PostgresHost`, `PostgresHostOptions`, `PostgresTemplate<TState>` |
| `src/LiteVerify.Fixtures.SqlServer/` | Shared SQL Server 2022 host (`LITEVERIFY_SQLSERVER_URL` or managed container), single-seed backup/restore cloning, pooled savepoints, isolated per-lease databases, and read-only leases | `LiteVerifySqlServerExtensions`, `SqlServerHost`, `SqlServerHostOptions`, `SqlServerTemplate<TState>`, `SqlServerDatabaseFixture` |
| `src/LiteVerify.Fixtures.MySql/` | Shared MySQL 8.4 host (`LITEVERIFY_MYSQL_URL` or managed container), single-seed DDL/row cloning, pooled savepoints, isolated per-lease databases, and read-only leases | `LiteVerifyMySqlExtensions`, `MySqlHost`, `MySqlHostOptions`, `MySqlTemplate<TState>`, `MySqlDatabaseFixture` |
| `src/LiteVerify.Fixtures.Sqlite/` | Quiesced WAL SQLite template snapshots, `/dev/shm` `tmpfs` clones, pooled savepoints, and read-only leases | `LiteVerifySqliteExtensions`, `SqliteTemplateOptions`, `SqliteStorageMode`, `SqliteTemplate<TState>` |
| `src/LiteVerify.Fixtures.RabbitMq/` | Shared RabbitMQ 4 broker (`LITEVERIFY_RABBITMQ_URL` or managed container) with unique per-lease queue/exchange prefixes and disposal cleanup | `LiteVerifyRabbitMqExtensions`, `RabbitMqFixture`, `RabbitMqHostOptions`, `RabbitMqLease` |
| `src/LiteVerify.Fixtures.Kafka/` | Shared Redpanda / Confluent Kafka broker (`LITEVERIFY_KAFKA_BOOTSTRAP_SERVERS` or managed container) with metadata warmup and tracked topic cleanup | `LiteVerifyKafkaExtensions`, `KafkaFixture`, `KafkaHostOptions`, `KafkaBrokerKind`, `KafkaLease` |
| `src/LiteVerify.Fixtures.Workspace/` | Isolated temporary directories, pre-baked git repository templates, worktrees, and process execution utilities | `WorkspaceDirectory`, `GitRepoTemplate<TState>`, `GitWorktreeLease`, `ProcessRunner`, `ProcessResult` |
| `src/LiteVerify.Fixtures.Roslyn/` | Zero-xUnit Roslyn compilation, diagnostic analyzer, and incremental source generator verification fixture | `RoslynCompilationFactory`, `RoslynVerifier`, `ExpectedDiagnostic`, `GeneratorRunSummary` |
| `src/LiteVerify.Snapshots/` | NativeAOT-compatible golden snapshot verification with line-ending and JSON normalization, unified diffs, and update mode | `ExpectSnapshot`, `SnapshotOptions`, `SnapshotSettings` |
| `src/LiteVerify.Theorems.Z3/` | Direct NativeAOT `[LibraryImport("libz3")]` P/Invoke bindings and typed SMT solver DSL | `LiteVerifyZ3Extensions`, `SmtSolver`, `IntTerm`, `BoolTerm`, `ProofOutcome` |
| `src/LiteVerify.Harnesses.LiteBus/` | Deterministic in-process LiteBus 8.3 host, synchronous outbox driver, virtual-clock recurring job driver, and fault-injecting dispatcher | `LiteBusVerificationHost`, `OutboxDriver`, `RecurringJobDriver`, `FaultInjectingOutboxDispatcher`, `LiteVerifyLiteBusServiceExtensions` |
| `tests/LiteVerify.Analyzers.Verify/` | Self-hosted Roslyn compilation verification for `LV1001`-`LV1007` and JSON report/analyzer edge cases | `AnalyzerRulesVerification` |
| `tests/LiteVerify.Verification/` | Self-hosted LiteVerify verification suite covering core runtime, assertions, determinism, snapshots, and fixtures | Executable test host |
| `smoke/` | End-to-end JIT and `PublishAot=true` smoke suites (`LiteVerify.Smoke`, `LiteVerify.Smoke.Sqlite`, `LiteVerify.Smoke.LiteBus`, `LiteVerify.Smoke.PostgreSql`, `LiteVerify.Smoke.Containers`) and 150-table stress benchmark (`LiteVerify.Bench.HeavyPostgres`) | Executable test hosts |
| `docs/` | Guides and reference documentation synced to shipped code | [docs/README.md](docs/README.md) |
| `scripts/` | NuGet package verification and consumer smoke script (`verify-packages.sh`) | CI and local release checks |
| `.github/` | CI, release publishing, Dependabot, CODEOWNERS, and issue/PR templates | `ci.yml`, `release.yml` |

## Architecture Boundaries and Non-Goals

1. **Zero consumer-concern leakage:** Never introduce private application names, consumer environment variables, or domain-specific flags (`--module`, aggregate names, business workflows) into LiteVerify packages, smoke suites, or docs. Select and organize tests exclusively through universal primitives (`--filter`, `--tag`, `--kind`, manifests, and fixtures).
2. **Inward dependencies only:** `LiteVerify.Abstractions` must carry zero NuGet dependencies and zero project references. Core packages (`LiteVerify.Abstractions`, `LiteVerify`, `LiteVerify.SourceGen`, `LiteVerify.TestingPlatform`) must never depend on PostgreSQL, SQLite, `LiteBus`, `Z3`, or ASP.NET Core.
3. **Role-explicit package grammar:** Name optional packages by architectural role: `LiteVerify.Fixtures.*` for isolated test environments (`ITestFixture<TState>`), `LiteVerify.Theorems.*` for formal solvers, `LiteVerify.Harnesses.*` for framework test drivers, and `LiteVerify.Extensions.*` for container or platform extensions.
4. **No VSTest, reflection scanning, or IL rewriting:** `Microsoft.Testing.Platform` only; discovery, invocation, JSON reporting, and `libz3` interop must remain 100% reflection-free and NativeAOT-compatible.
5. **No third-party test or mocking frameworks:** Never depend on `xUnit`, `NUnit`, `MSTest`, `FluentAssertions`, `AwesomeAssertions`, `Moq`, `NSubstitute`, or `Respawn` inside LiteVerify packages.
6. **Real engine fidelity:** Never substitute SQLite for PostgreSQL when verifying PostgreSQL behavior.

## Coding, Naming, and XML Documentation Rules

1. **Compiler gates:** Every `src/` project compiles with `TreatWarningsAsErrors=true`, `Nullable=enable`, `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild=true`, `GenerateDocumentationFile=true`, `CS1591`, `SA1629`, `StyleCop.Analyzers`, `Microsoft.CodeAnalysis.PublicApiAnalyzers`, `EnablePackageValidation=true`, `NuGetAudit=true`, `NuGetAuditMode=all`, and `IsAotCompatible=true` / `EnableTrimAnalyzer=true` on NativeAOT-verified packages (JIT-only adapter packages backed by Testcontainers, Roslyn, or reflection-heavy SDKs opt out explicitly).
2. **Strong naming:** All runtime packages under `src/` sign with `LiteVerify.snk` (`SignAssembly=true`); `LiteVerify.SourceGen` stays unsigned (`SignAssembly=false`) so it loads cleanly across Roslyn hosts.
3. **Roslyn pin:** Keep `Microsoft.CodeAnalysis.CSharp` pinned to the minimum supported Roslyn 5.x host version (`5.0.0`) in `Directory.Packages.props` so `LiteVerify.SourceGen` never triggers `CS9057` on consumer SDKs.
4. **File layout:** One top-level type per file (nested closed-union cases live inside the union file), file-scoped namespaces (`IDE0161`), bracket arity for generic filenames (`ITestFixture[TState].cs`), at most 10 files per folder, and no vague bucket folders (`Core`, `Helpers`, `Utils`, `Common`, `Shared`, `Managers`, `Internals`).
5. **Explicit C# construction:** No primary constructors on `class` types (`IDE0290` disabled), no `!` null-forgiving operators in `src/`, `readonly record struct` for small value objects (`Seed`, `TestId`, `SourceLocation`), and explicit `sealed class` with `required` and `init` properties for options, descriptors, and reports. Keep implementation types `internal sealed` by default.
6. **Async and concurrency:** Validate arguments with `ArgumentNullException.ThrowIfNull`, `ArgumentException.ThrowIfNullOrWhiteSpace`, and `ArgumentOutOfRangeException`. Use `.ConfigureAwait(false)` on every `await` under `src/` (`CA2007`), collection expressions (`[]`, `[..items]`), and `System.Threading.Lock`.
7. **XML documentation (`src/`):** Document every exposed (`public`, `protected`, `protected internal`) type, member, and interface using 4-space indented multi-line `///` blocks (`documentInternalElements`, `documentPrivateElements`, and `documentPrivateFields` are disabled in `stylecop.json` to keep focus on API contracts). Write plain, direct contract sentences without `"Gets the..."`, `"Initializes a new instance..."`, or `"A task representing..."` boilerplate (`SA1623`, `SA1642`, and `SA1643` are intentionally suppressed). Document all contract exceptions with `<exception>`, include `<remarks>` for thread safety, disposal, lifecycle, and AOT caveats, and add `<example>` blocks on primary public entry points. Keep all XML comments keyboard ASCII only.

## Documentation and Writing Rules

- Use plain keyboard ASCII in all prose and comments (no em/en dashes, curly quotes, ellipsis glyphs, arrows, or emojis).
- Write one line per Markdown paragraph, use Title Case headings, and describe current shipped behavior in the present tense (no "Phase 1/2" notes or development-session narrative).
- Verify every API name, CLI flag, JSON field, analyzer ID, and command against the repository before committing.
- Brand name is `LiteNova Solutions` (`https://www.litenova.solutions`), repository URL is `https://github.com/Litenova-Solutions/LiteVerify`.

## Verification Workflow

Run all checks after edits and before committing or opening a pull request (never pass `--no-verify`):

```bash
dotnet build LiteVerify.slnx -c Release
dotnet run --project tests/LiteVerify.Analyzers.Verify/LiteVerify.Analyzers.Verify.csproj -c Release --no-build
dotnet run --project tests/LiteVerify.Verification/LiteVerify.Verification.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke/LiteVerify.Smoke.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke.Sqlite/LiteVerify.Smoke.Sqlite.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke.LiteBus/LiteVerify.Smoke.LiteBus.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke.PostgreSql/LiteVerify.Smoke.PostgreSql.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke.Containers/LiteVerify.Smoke.Containers.csproj -c Release --no-build
dotnet publish smoke/LiteVerify.Smoke/LiteVerify.Smoke.csproj -c Release -p:SmokeAot=true
dotnet publish smoke/LiteVerify.Smoke.Sqlite/LiteVerify.Smoke.Sqlite.csproj -c Release -p:SmokeAot=true
./scripts/verify-packages.sh
```

Execute both published NativeAOT binaries (`smoke/LiteVerify.Smoke/bin/Release/net11.0/*/publish/LiteVerify.Smoke` and `LiteVerify.Smoke.Sqlite`) to confirm zero runtime AOT failures.

## Packaging and Release Protocol

- Version prefix lives in `src/Directory.Build.props` (`<VersionPrefix>`). `MtpTestFramework.Version` reads the assembly version automatically.
- Update `src/LiteVerify.SourceGen/AnalyzerReleases.Unshipped.md` (and move entries to `AnalyzerReleases.Shipped.md` on release) whenever adding or changing `LV1xxx` rules, and update `docs/analyzers.md`.
- Record every user-visible change under `## v<version>` in [CHANGELOG.md](CHANGELOG.md) before tagging.
- Pushing a `v*` tag triggers `.github/workflows/release.yml`, which requires a green CI run on the exact tagged commit, verifies the changelog heading, signs and packs all 17 NuGet packages, validates every `.nupkg`/`.snupkg`, publishes to NuGet.org (OIDC) and GitHub Packages, and creates the GitHub Release.

## Authoritative References

- [Documentation Overview](docs/README.md)
- [Writing and Organizing Tests](docs/writing-and-organizing-tests.md)
- [How LiteVerify Works](docs/internals.md)
- [Architecture and Canonical Vocabulary](docs/architecture.md)
- [Contributing](CONTRIBUTING.md)
- [Security Policy](SECURITY.md)
- [Changelog](CHANGELOG.md)
