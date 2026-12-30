# LiteVerify.Fixtures.SqlServer

`LiteVerify.Fixtures.SqlServer` provides a SQL Server 2022 test fixture and database isolation for LiteVerify. It starts one shared container per session, or connects to an external server specified by `LITEVERIFY_SQLSERVER_URL`, and clones databases from a single-seed backup and restore template. Tests receive isolated state through warm savepoint pools, isolated per-lease databases, or shared read-only leases, while a background queue drops cloned databases after use.

This package targets `.NET 11` (`net11.0`) and runs on the JIT runtime because it uses Testcontainers and `Microsoft.Data.SqlClient`. It does not support NativeAOT. Docker is required when `LITEVERIFY_SQLSERVER_URL` is not set.

## Installation

```bash
dotnet add package LiteVerify.Fixtures.SqlServer
```

## Quick Start

Register the default empty-database fixture in `Program.cs`:

```csharp
using LiteVerify.Fixtures.SqlServer;
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .UseSqlServer();
});
```

You can register a custom `SqlServerTemplate<TState>` subclass to build schema and seed data once per session:

```csharp
builder.UseSqlServer(options: null, registration =>
{
    registration.RegisterTemplate<MySqlTemplate, MyLeaseState>(
        host => new MySqlTemplate(host));
});
```

Decorate tests with `[UseFixture<SqlServerDatabaseFixture>]` and inject `FixtureLease<SqlServerLeaseContext>` (or your `TState` type for a custom template).

## Key APIs

- `LiteVerifySqlServerExtensions.UseSqlServer`: Configures a shared `SqlServerHost` and registers `SqlServerDatabaseFixture` or custom templates.
- `SqlServerHost`: Inherits from `SharedContainerHost<MsSqlContainer>` and manages the session-shared SQL Server 2022 host (`LITEVERIFY_SQLSERVER_URL` or a managed container).
- `SqlServerHostOptions`: Configures `ExternalEndpointEnvironmentVariable` (defaulting to `SqlServerHost.DefaultExternalEndpointEnvironmentVariable`), `Mode` (`ContainerHostMode`), the container image, and `StartupTimeout`.
- `SqlServerTemplate<TState>`: Abstract base class for single-seed backup and restore cloning, `SavepointDatabasePool` pools, `BackgroundDatabaseDropper` cleanup, isolated per-lease databases, and read-only leases.
- `SqlServerDatabaseFixture`: Ready-to-use fixture that leases empty isolated databases.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- Runtime: JIT (backed by Testcontainers and `Microsoft.Data.SqlClient`).
- Docker: Required when `LITEVERIFY_SQLSERVER_URL` is not set.

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Database Isolation](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/database-isolation.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
