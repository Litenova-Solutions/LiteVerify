# LiteVerify.Fixtures.MySql

`LiteVerify.Fixtures.MySql` provides a MySQL 8.4 test fixture and database isolation for LiteVerify. It starts one shared container per session, or connects to an external server specified by `LITEVERIFY_MYSQL_URL`, and clones databases from a single-seed DDL and row template. Tests receive isolated state through warm savepoint pools, isolated per-lease databases, or shared read-only leases, while a background queue drops cloned databases after use.

This package targets `.NET 11` (`net11.0`) and runs on the JIT runtime because it uses Testcontainers and `MySqlConnector`. It does not support NativeAOT. Docker is required when `LITEVERIFY_MYSQL_URL` is not set.

## Installation

```bash
dotnet add package LiteVerify.Fixtures.MySql
```

## Quick Start

Register the default empty-database fixture in `Program.cs`:

```csharp
using LiteVerify.Fixtures.MySql;
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .UseMySql();
});
```

You can register a custom `MySqlTemplate<TState>` subclass to build schema and seed data once per session:

```csharp
builder.UseMySql(options: null, registration =>
{
    registration.RegisterTemplate<MyMySqlTemplate, MyLeaseState>(
        host => new MyMySqlTemplate(host));
});
```

Decorate tests with `[UseFixture<MySqlDatabaseFixture>]` and inject `FixtureLease<MySqlLeaseContext>` (or your `TState` type for a custom template).

## Key APIs

- `LiteVerifyMySqlExtensions.UseMySql`: Configures a shared `MySqlHost` and registers `MySqlDatabaseFixture` or custom templates.
- `MySqlHost`: Inherits from `SharedContainerHost<MySqlContainer>` and manages the session-shared MySQL 8.4 host (`LITEVERIFY_MYSQL_URL` or a managed container).
- `MySqlHostOptions`: Configures `ExternalEndpointEnvironmentVariable` (defaulting to `MySqlHost.DefaultExternalEndpointEnvironmentVariable`), `Mode` (`ContainerHostMode`), the container image, and `StartupTimeout`.
- `MySqlTemplate<TState>`: Abstract base class for single-seed DDL and row cloning, `SavepointDatabasePool` pools, `BackgroundDatabaseDropper` cleanup, isolated per-lease databases, and read-only leases.
- `MySqlDatabaseFixture`: Ready-to-use fixture that leases empty isolated databases.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- Runtime: JIT (backed by Testcontainers and `MySqlConnector`).
- Docker: Required when `LITEVERIFY_MYSQL_URL` is not set.

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Database Isolation](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/database-isolation.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
