# LiteVerify.Fixtures.PostgreSql

Pre-baked PostgreSQL 18 test fixture and database isolation for LiteVerify. Runs one shared `tmpfs` container or external endpoint (`LITEVERIFY_POSTGRES_URL`), caches schema-hashed `FILE_COPY` templates, and serves tests via warm savepoint pools, isolated database clones, or read-only leases.

## Installation

```bash
dotnet add package LiteVerify.Fixtures.PostgreSql
```

## Quick Start

Register the default empty-database fixture in `Program.cs`:

```csharp
using LiteVerify.Fixtures.PostgreSql;
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .UsePostgreSql();
});
```

Or register a custom pre-baked `PostgresTemplate<TState>` subclass:

```csharp
builder.UsePostgreSql(options: null, registration =>
{
    registration.RegisterTemplate<MySchemaTemplate, MyLeaseState>(
        host => new MySchemaTemplate(host));
});
```

Inject `FixtureLease<PostgresLeaseContext>` (or your `TState`) into tests decorated with `[UseFixture<PostgresDatabaseFixture>]`.

## Key APIs

- `LiteVerifyPostgresExtensions.UsePostgreSql`: Wires a shared `PostgresHost` and registers `PostgresDatabaseFixture` or custom templates.
- `PostgresHost`: Manages the session-shared PostgreSQL 18 host (`LITEVERIFY_POSTGRES_URL` or managed `tmpfs` container), inheriting from `SharedContainerHost<PostgreSqlContainer>`.
- `PostgresHostOptions`: Configures `ExternalEndpointEnvironmentVariable` (defaulting to `PostgresHost.DefaultExternalEndpointEnvironmentVariable`), `Mode` (`ContainerHostMode`), container image, and `StartupTimeout`.
- `PostgresTemplate<TState>`: Abstract base for schema-hash cached `FILE_COPY` templates, `SavepointDatabasePool` pools, `BackgroundDatabaseDropper` cleanup, isolated clones, and shared `ReadOnly` leases.
- `PostgresDatabaseFixture`: Ready-to-use fixture leasing empty isolated databases.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- Runtime: JIT (backed by Testcontainers and Npgsql).
- Requires Docker when `LITEVERIFY_POSTGRES_URL` is not set.

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Database Isolation](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/database-isolation.md)
- [How LiteVerify Works](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/internals.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
