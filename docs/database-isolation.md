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

## Shared Container Foundation (`LiteVerify.Fixtures.Containers`)

All container-backed LiteVerify fixtures share `LiteVerify.Fixtures.Containers`:

- **`DockerAvailabilityProbe`:** Caches a fast `docker info` check per process and clears stale Linux `tcp://DOCKER_HOST` overrides when `/var/run/docker.sock` exists so local runs skip cleanly when Docker is stopped while CI enforces `--fail-on-skip`.
- **`ContainerHostMode`:** Closed hierarchy (`Auto`, `External(endpoint)`, `Container(image)`) shared by SQL Server, MySQL, RabbitMQ, Kafka, and custom `ContainerFixture<TContainer, TState>` subclasses so every fixture supports zero-startup external server reuse.
- **`ContainerFixture<TContainer, TState>`:** Thread-safe lazy session-shared container template handling startup timeouts, disposal on failed start/warmup, optional `SerializeLeases = true` for fixed-topology emulators, and idempotent teardown.
- **`LeaseIdentifier`:** Generates short lowercase identifiers safe for SQL, AMQP, Kafka, S3, and Azure container naming rules.

## SQL Server 2022 (`LiteVerify.Fixtures.SqlServer`) and MySQL 8.4 (`LiteVerify.Fixtures.MySql`)

Both packages follow the same server-and-template architecture as `LiteVerify.Fixtures.PostgreSql`:

- **Server provisioning:** `SqlServerServer` checks `LITEVERIFY_SQLSERVER_URL` (default container `mcr.microsoft.com/mssql/server:2022-latest`), and `MySqlServer` checks `LITEVERIFY_MYSQL_URL` (default container `mysql:8.4` with administrative `root` privileges for DDL isolation).
- **Isolation modes:** Subclass `SqlServerTemplate<TState>` or `MySqlTemplate<TState>` for seeded schemas, or use the ready-to-use `SqlServerDatabaseFixture` / `MySqlDatabaseFixture` for clean empty databases per test. `Savepoint` leases a warm pooled database inside a rolled-back transaction, `ClonedDatabase` creates and forcefully drops an isolated database per lease, and `ReadOnly` shares one lazily seeded database for the session.

```csharp
builder
    .AddGeneratedManifest()
    .UseSqlServer()
    .UseMySql();
```

## RabbitMQ 4 (`LiteVerify.Fixtures.RabbitMq`) and Kafka / Redpanda (`LiteVerify.Fixtures.Kafka`)

Both broker fixtures extend `ContainerFixture<TContainer, TState>` so a single broker container serves the entire test session:

- **RabbitMQ (`UseRabbitMq`):** Reuses `LITEVERIFY_RABBITMQ_URL` or launches `rabbitmq:4-management`. Each `RabbitMqLease` allocates a unique prefix, helpers (`QueueName`, `ExchangeName`, `RoutingKey`, `CreateConnectionAsync`), and deletes tracked queues and exchanges on lease disposal.
- **Kafka (`UseKafka`):** Reuses `LITEVERIFY_KAFKA_BOOTSTRAP_SERVERS` or launches Redpanda by default (`KafkaBrokerKind.Redpanda`) or Confluent Kafka (`KafkaBrokerKind.Confluent`), warms up broker metadata before serving leases, and exposes `KafkaLease` (`TopicName`, `ConsumerGroupId`, `CreateTopicAsync`, `NextTopicName`) with best-effort topic deletion on disposal.

```csharp
builder
    .AddGeneratedManifest()
    .UseRabbitMq()
    .UseKafka();
```
