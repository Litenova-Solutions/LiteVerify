# Database Isolation

LiteVerify isolates real database tests in milliseconds by building a migrated and seeded template database once per session and leasing isolated copies to each test through `[UseFixture<TFixture>]`. Always test against the same database engine your application runs in production rather than substituting SQLite for PostgreSQL.

## PostgreSQL 18 (`LiteVerify.Fixtures.PostgreSql`)

`LiteVerify.Fixtures.PostgreSql` pairs a single shared `PostgresHost` with subclassable `PostgresTemplate<TState>` fixtures.

### Server Provisioning (`PostgresHost`)

`PostgresHost` supports three provisioning modes through `ContainerHostMode` (in `LiteVerify.Fixtures.Containers.Host`):

| Mode | Behavior |
| :--- | :--- |
| `ContainerHostMode.Auto` (default) | Connects to `LITEVERIFY_POSTGRES_URL` when set; otherwise starts one shared `postgres:18-alpine` container through Testcontainers with `fsync=off`, `synchronous_commit=off`, `full_page_writes=off`, and an optional `/var/lib/postgresql` `tmpfs` mount. |
| `ContainerHostMode.External(connectionString)` | Connects directly to a pre-started PostgreSQL 18 server and leaves it running at teardown. |
| `ContainerHostMode.Container(image)` | Starts one managed container using the specified image tag (default `postgres:18-alpine`) and disposes it when the session ends. |

### Templates and Isolation Modes (`PostgresTemplate<TState>`)

Subclass `PostgresTemplate<TState>`, override `SeedTemplateAsync` to run schema migrations and baseline inserts once, and override `CreateLeaseStateAsync` to return your typed handle. When running against an external PostgreSQL server, overriding `TemplateCacheKey` caches the seeded template database and warm savepoint pool across runs by schema hash.

| `IsolationMode` | Mechanism | Best For |
| :--- | :--- | :--- |
| `Savepoint` | Checks out a pooled clone, opens an `NpgsqlConnection` and `NpgsqlTransaction`, and rolls back on lease disposal. | Single-connection read/write and constraint checks. |
| `ClonedDatabase` | Creates an independent database from the template using PostgreSQL 18 `CREATE DATABASE ... TEMPLATE ... STRATEGY = FILE_COPY` (with lock-contention retry on SQLSTATE `55006`) and drops it on disposal. | Multi-connection concurrency, `Verify.RaceAsync`, `SKIP LOCKED`, RLS, and outbox tests. |
| `ReadOnly` | Lazily clones one shared read-only database per template for the session (preventing read connections from blocking concurrent `FILE_COPY` clones on the template) and drops it when the template is disposed. | Pure read and query-plan checks. |

Other `IsolationMode` values passed to `PostgresTemplate<TState>` fall back to `ClonedDatabase`.

Register the host and template in `Program.cs`:

```csharp
builder
    .AddGeneratedManifest()
    .UsePostgreSql(
        new PostgresHostOptions
        {
            Mode = ContainerHostMode.Auto,
            UseTmpfs = true,
            UseFileCopyStrategy = true,
        },
        pg => pg.RegisterTemplate<LedgerPostgresTemplate, LedgerState>(
            host => new LedgerPostgresTemplate(host)));
```

## SQLite (`LiteVerify.Fixtures.Sqlite`)

For applications whose real runtime database is SQLite, `LiteVerify.Fixtures.Sqlite` builds one template database once per session, checkpoints and truncates its WAL journal (`PRAGMA wal_checkpoint(TRUNCATE)`), switches to `DELETE` journal mode, and closes all pooled connections to produce a clean binary snapshot.

### Storage Modes (`SqliteTemplateOptions`)

- `SqliteStorageMode.AutoTmpfs` (default): Places session templates and clones under `/dev/shm/liteverify-sqlite` on Linux when `/dev/shm` exists, falling back to `Path.GetTempPath()` on other operating systems.
- `SqliteStorageMode.DiskFile`: Stores templates and clones under `RootDirectory` or `Path.GetTempPath()`.
- `CacheMode` (default `SqliteCacheMode.Private`): Controls the SQLite connection cache mode applied to template and lease connections.
- `MaxSavepointPoolSize` (default `Math.Clamp(Environment.ProcessorCount, 2, 8)`): Bounds the warm savepoint clone pool size for `IsolationMode.Savepoint`.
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
- **`ContainerHostMode`:** Closed hierarchy (`Auto`, `External(endpoint)`, `Container(image)`) in `LiteVerify.Fixtures.Containers.Host` shared by PostgreSQL, SQL Server, MySQL, RabbitMQ, Kafka, and custom `ContainerFixture<TContainer, TState>` subclasses so every fixture supports zero-startup external server reuse.
- **`SharedContainerHost<TContainer>`:** Thread-safe lazy session-shared container host backing `PostgresHost`, `SqlServerHost`, and `MySqlHost`.
- **`SavepointDatabasePool`:** Bounded channel pool holding pre-cloned warm databases for `IsolationMode.Savepoint` leases across relational database fixtures.
- **`BackgroundDatabaseDropper`:** Enqueues non-blocking asynchronous database drops on lease disposal and drains all pending drops in parallel during session teardown.
- **`ContainerFixture<TContainer, TState>`:** Thread-safe lazy session-shared container template handling startup timeouts, disposal on failed start/warmup, optional `SerializeLeases = true` for fixed-topology emulators, and idempotent teardown.
- **`LeaseIdentifier`:** Generates short lowercase identifiers safe for SQL, AMQP, Kafka, S3, and Azure container naming rules.

## SQL Server 2022 (`LiteVerify.Fixtures.SqlServer`) and MySQL 8.4 (`LiteVerify.Fixtures.MySql`)

Both packages follow the same host-and-template architecture as `LiteVerify.Fixtures.PostgreSql`:

- **Server provisioning:** `SqlServerHost` checks `LITEVERIFY_SQLSERVER_URL` (default container `mcr.microsoft.com/mssql/server:2022-latest`), and `MySqlHost` checks `LITEVERIFY_MYSQL_URL` (default container `mysql:8.4` with administrative `root` privileges for DDL isolation).
- **SQL Server cloning and drop retries:** On managed containers, `SqlServerTemplate<TState>` clones leases from a single seeded compressed `BACKUP DATABASE` archive using `RESTORE DATABASE ... WITH MOVE`, falling back to direct seeding on external servers or backup/restore failure. Database drops retry transient SQL Server errors `3702`, `1205`, and `5064`.
- **MySQL cloning and connection defaults:** On managed containers, `MySqlHost` configures `max_connections = 500` and `MySqlTemplate<TState>` clones leases from a single seeded template using `SHOW CREATE TABLE` plus non-generated column row copying (falling back to direct seeding when views, triggers, or routines exist). Loopback connections default to `SslMode=Disabled;AllowPublicKeyRetrieval=True` unless `UseSsl = true`.
- **Isolation modes:** Subclass `SqlServerTemplate<TState>` or `MySqlTemplate<TState>` for seeded schemas, or use the ready-to-use `SqlServerDatabaseFixture` / `MySqlDatabaseFixture` for clean empty databases per test. `Savepoint` leases a warm pooled database inside a rolled-back transaction, `ClonedDatabase` creates and forcefully drops an isolated database per lease, and `ReadOnly` shares one lazily seeded database for the session.

```csharp
builder
    .AddGeneratedManifest()
    .UseSqlServer()
    .UseMySql();
```

## RabbitMQ 4 (`LiteVerify.Fixtures.RabbitMq`) and Kafka / Redpanda (`LiteVerify.Fixtures.Kafka`)

Both broker fixtures extend `ContainerFixture<TContainer, TState>` so a single broker container serves the entire test session:

- **RabbitMQ (`UseRabbitMq`):** Reuses `LITEVERIFY_RABBITMQ_URL` or launches `rabbitmq:4-management` with a 2-minute startup timeout. Each `RabbitMqLease` allocates a unique prefix, helpers (`QueueName`, `ExchangeName`, `RoutingKey`, `CreateConnectionAsync`), and deletes tracked queues and exchanges on lease disposal.
- **Kafka (`UseKafka`):** Reuses `LITEVERIFY_KAFKA_BOOTSTRAP_SERVERS` or launches Redpanda by default (`KafkaBrokerKind.Redpanda`, image `docker.redpanda.com/redpandadata/redpanda:v24.3.7`) or Confluent Kafka (`KafkaBrokerKind.Confluent`, image `confluentinc/cp-kafka:7.5.12`), warms up broker metadata with a 30-second timeout (throwing `TimeoutException` on expiry) before serving leases, and exposes `KafkaLease` (`TopicName`, `ConsumerGroupId`, `CreateTopicAsync`, `NextTopicName`) with best-effort topic deletion on disposal.

```csharp
builder
    .AddGeneratedManifest()
    .UseRabbitMq()
    .UseKafka();
```
