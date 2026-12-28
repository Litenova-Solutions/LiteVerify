# Database Isolation

LiteVerify isolates real database tests in milliseconds by building a migrated and seeded template database once per session and leasing isolated copies to each test through `[UseFixture<TFixture>]`. Always test against the same database engine your application runs in production rather than substituting SQLite for PostgreSQL.

## PostgreSQL 18 (`LiteVerify.Fixtures.PostgreSql`)

`LiteVerify.Fixtures.PostgreSql` pairs a single shared `PostgresServer` with subclassable `PostgresTemplate<TState>` fixtures.

### Server Provisioning (`PostgresServer`)

`PostgresServer` supports three provisioning modes through `PostgresHostMode`:

| Mode | Behavior |
| :--- | :--- |
| `PostgresHostMode.Auto` (default) | Connects to `LITEVERIFY_POSTGRES_URL` when set; otherwise starts one shared `postgres:18-alpine` container through Testcontainers with `fsync=off`, `synchronous_commit=off`, `full_page_writes=off`, and an optional `/var/lib/postgresql` `tmpfs` mount. |
| `PostgresHostMode.External(connectionString)` | Connects directly to a pre-started PostgreSQL 18 server and leaves it running at teardown. |
| `PostgresHostMode.Container(image)` | Starts one managed container using the specified image tag (default `postgres:18-alpine`) and disposes it when the session ends. |

### Templates and Isolation Modes (`PostgresTemplate<TState>`)

Subclass `PostgresTemplate<TState>`, override `SeedTemplateAsync` to run schema migrations and baseline inserts once, and override `CreateLeaseStateAsync` to return your typed handle. When running against an external PostgreSQL server, overriding `TemplateCacheKey` caches the seeded template database and warm savepoint pool across runs by schema hash.

| `IsolationMode` | Mechanism | Best For |
| :--- | :--- | :--- |
| `Savepoint` | Checks out a pooled clone, opens an `NpgsqlConnection` and `NpgsqlTransaction`, and rolls back on lease disposal. | Single-connection read/write and constraint checks. |
| `ClonedDatabase` | Creates an independent database from the template using PostgreSQL 18 `CREATE DATABASE ... TEMPLATE ... STRATEGY = FILE_COPY` (with lock-contention retry on SQLSTATE `55006`) and drops it on disposal. | Multi-connection concurrency, `Verify.RaceAsync`, `SKIP LOCKED`, RLS, and outbox tests. |
| `ReadOnly` | Clones an isolated database from the template (preventing read connections from blocking concurrent `FILE_COPY` clones on the template) and drops it on disposal. | Pure read and query-plan checks. |

Other `IsolationMode` values passed to `PostgresTemplate<TState>` fall back to `ClonedDatabase`.

Register the server and template in `Program.cs`:

```csharp
builder
    .AddGeneratedManifest()
    .UsePostgreSql(
        new PostgresHostOptions
        {
            Mode = PostgresHostMode.Auto,
            UseTmpfs = true,
            UseFileCopyStrategy = true,
        },
        pg => pg.RegisterTemplate<LedgerPostgresTemplate, LedgerState>(
            server => new LedgerPostgresTemplate(server)));
```

## SQLite (`LiteVerify.Fixtures.Sqlite`)

For applications whose real runtime database is SQLite, `LiteVerify.Fixtures.Sqlite` builds one template database once per session, checkpoints and truncates its WAL journal (`PRAGMA wal_checkpoint(TRUNCATE)`), switches to `DELETE` journal mode, and closes all pooled connections to produce a clean binary snapshot.

### Storage Modes (`SqliteTemplateOptions`)

- `SqliteStorageMode.AutoTmpfs` (default): Places session templates and clones under `/dev/shm/liteverify-sqlite` on Linux when `/dev/shm` exists, falling back to `Path.GetTempPath()` on other operating systems.
- `SqliteStorageMode.DiskFile`: Stores templates and clones under `RootDirectory` or `Path.GetTempPath()`.
- `EnableWalOnClones` (default `true`): Enables WAL mode on cloned test databases after copying the quiesced snapshot.

### Isolation Modes (`SqliteTemplate<TState>`)

| `IsolationMode` | Mechanism | Best For |
| :--- | :--- | :--- |
| `Savepoint` | Leases a warm pooled clone, opens a `SqliteConnection` and `SqliteTransaction`, and rolls back on disposal. | Fast single-connection SQL, trigger, and constraint checks. |
| `ClonedDatabase` | Copies the quiesced template snapshot file into an isolated per-test SQLite file (optionally enabling WAL) and deletes it on disposal. | Multi-connection WAL concurrency and `BEGIN IMMEDIATE` write-gate tests. |
| `ReadOnly` | Opens the quiesced template snapshot with `Mode=ReadOnly`. | Query and index verification without mutations. |

Register the SQLite template in `Program.cs`:

```csharp
builder
    .AddGeneratedManifest()
    .UseSqlite(
        new SqliteTemplateOptions
        {
            StorageMode = SqliteStorageMode.AutoTmpfs,
            EnableWalOnClones = true,
        },
        sqlite => sqlite.RegisterTemplate<LedgerSqliteTemplate, LedgerState>(
            options => new LedgerSqliteTemplate(options)));
```
