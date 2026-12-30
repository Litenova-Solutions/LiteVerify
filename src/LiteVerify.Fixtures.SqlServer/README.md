# LiteVerify.Fixtures.SqlServer

SQL Server 2022 test fixture and database isolation for LiteVerify. Runs one shared container or external endpoint (`LITEVERIFY_SQLSERVER_URL`) and serves tests with warm savepoint pools, isolated per-lease databases, and shared read-only leases.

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

Or register a custom `SqlServerTemplate<TState>` subclass:

```csharp
builder.UseSqlServer(options: null, registration =>
{
    registration.RegisterTemplate<MySqlServerTemplate, MyLeaseState>(
        server => new MySqlServerTemplate(server));
});
```

Inject `FixtureLease<SqlServerLeaseContext>` (or your `TState`) into tests decorated with `[UseFixture<SqlServerDatabaseFixture>]`.

## Key APIs

- `LiteVerifySqlServerExtensions.UseSqlServer`: Wires a shared `SqlServerServer` and registers `SqlServerDatabaseFixture` or custom templates.
- `SqlServerServer`: Manages the session-shared SQL Server 2022 host (`LITEVERIFY_SQLSERVER_URL` or managed container).
- `SqlServerHostOptions`: Configures external connection strings, container image, and provisioning mode.
- `SqlServerTemplate<TState>`: Abstract base for pooled savepoints, isolated per-lease databases, and read-only leases.
- `SqlServerDatabaseFixture`: Ready-to-use fixture leasing empty isolated databases.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- Runtime: JIT (backed by Testcontainers and `Microsoft.Data.SqlClient`).
- Requires Docker when `LITEVERIFY_SQLSERVER_URL` is not set.

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Database Isolation](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/database-isolation.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
