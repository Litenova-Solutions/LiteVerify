# LiteVerify.Fixtures.MySql

MySQL 8.4 test fixture and database isolation for LiteVerify. Runs one shared container or external endpoint (`LITEVERIFY_MYSQL_URL`) and serves tests with warm savepoint pools, isolated per-lease databases, and shared read-only leases.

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

Or register a custom `MySqlTemplate<TState>` subclass:

```csharp
builder.UseMySql(options: null, registration =>
{
    registration.RegisterTemplate<MyMySqlTemplate, MyLeaseState>(
        host => new MyMySqlTemplate(host));
});
```

Inject `FixtureLease<MySqlLeaseContext>` (or your `TState`) into tests decorated with `[UseFixture<MySqlDatabaseFixture>]`.

## Key APIs

- `LiteVerifyMySqlExtensions.UseMySql`: Wires a shared `MySqlHost` and registers `MySqlDatabaseFixture` or custom templates.
- `MySqlHost`: Manages the session-shared MySQL 8.4 host (`LITEVERIFY_MYSQL_URL` or managed container), inheriting from `SharedContainerHost<MySqlContainer>`.
- `MySqlHostOptions`: Configures `ExternalEndpointEnvironmentVariable` (defaulting to `MySqlHost.DefaultExternalEndpointEnvironmentVariable`), `Mode` (`ContainerHostMode`), container image, and `StartupTimeout`.
- `MySqlTemplate<TState>`: Abstract base for single-seed DDL/row cloning, `SavepointDatabasePool` pools, `BackgroundDatabaseDropper` cleanup, isolated per-lease databases, and read-only leases.
- `MySqlDatabaseFixture`: Ready-to-use fixture leasing empty isolated databases.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- Runtime: JIT (backed by Testcontainers and `MySqlConnector`).
- Requires Docker when `LITEVERIFY_MYSQL_URL` is not set.

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Database Isolation](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/database-isolation.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
