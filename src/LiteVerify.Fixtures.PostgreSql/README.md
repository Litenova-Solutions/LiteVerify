# LiteVerify.Fixtures.PostgreSql

`LiteVerify.Fixtures.PostgreSql` provides a pre-baked PostgreSQL 18 test fixture and database isolation for LiteVerify. It starts one shared `tmpfs` container per session, or connects to an external server specified by `LITEVERIFY_POSTGRES_URL`, and caches schema-hashed `FILE_COPY` templates so each test avoids repeated migrations. Tests receive isolated state through warm savepoint pools, isolated database clones, or shared `ReadOnly` leases.

This package targets `.NET 11` (`net11.0`) and runs on the JIT runtime because it uses Testcontainers and Npgsql. It does not support NativeAOT. Docker is required when `LITEVERIFY_POSTGRES_URL` is not set.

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

You can register a custom pre-baked `PostgresTemplate<TState>` subclass to migrate schema and seed data once per schema hash:

```csharp
builder.UsePostgreSql(options: null, registration =>
{
    registration.RegisterTemplate<MySchemaTemplate, MyLeaseState>(
        host => new MySchemaTemplate(host));
});
```

Decorate tests with `[UseFixture<PostgresDatabaseFixture>]` and inject `FixtureLease<PostgresLeaseContext>` (or your `TState` type for a custom template).

## Key APIs

- `LiteVerifyPostgresExtensions.UsePostgreSql`: Configures a shared `PostgresHost` and registers `PostgresDatabaseFixture` or custom templates.
- `PostgresHost`: Inherits from `SharedContainerHost<PostgreSqlContainer>` and manages the session-shared PostgreSQL 18 host (`LITEVERIFY_POSTGRES_URL` or a managed `tmpfs` container).
- `PostgresHostOptions`: Configures `ExternalEndpointEnvironmentVariable` (defaulting to `PostgresHost.DefaultExternalEndpointEnvironmentVariable`), `Mode` (`ContainerHostMode`), the container image, and `StartupTimeout`.
- `PostgresTemplate<TState>`: Abstract base class for schema-hash cached `FILE_COPY` templates, `SavepointDatabasePool` pools, `BackgroundDatabaseDropper` cleanup, isolated clones, and shared `ReadOnly` leases.
- `PostgresDatabaseFixture`: Ready-to-use fixture that leases empty isolated databases.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- Runtime: JIT (backed by Testcontainers and Npgsql).
- Docker: Required when `LITEVERIFY_POSTGRES_URL` is not set.

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Database Isolation](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/database-isolation.md)
- [How LiteVerify Works](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/internals.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
