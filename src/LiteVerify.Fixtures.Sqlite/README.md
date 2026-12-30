# LiteVerify.Fixtures.Sqlite

Pre-baked real SQLite test fixture and database isolation for LiteVerify. Builds and quiesces a WAL-checkpointed binary snapshot once per session, then serves tests via `/dev/shm` `tmpfs` file clones, pooled savepoint transactions, or shared read-only leases.

## Installation

```bash
dotnet add package LiteVerify.Fixtures.Sqlite
```

## Quick Start

Register a `SqliteTemplate<TState>` subclass in `Program.cs`:

```csharp
using LiteVerify.Fixtures.Sqlite;
using LiteVerify.Fixtures.Sqlite.Host;
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .UseSqlite(new SqliteTemplateOptions(), registration =>
        {
            registration.RegisterTemplate<MySqliteTemplate, MyLeaseState>(
                options => new MySqliteTemplate(options));
        });
});
```

Override `SeedTemplateAsync` on `SqliteTemplate<TState>` to create schema and seed data once per session, and `CreateLeaseStateAsync` to expose typed state inside `FixtureLease<TState>`.

## Key APIs

- `LiteVerifySqliteExtensions.UseSqlite`: Configures shared `SqliteTemplateOptions` and registers `SqliteTemplate<TState>` fixtures.
- `SqliteTemplate<TState>`: Abstract base managing quiesced WAL snapshots, `/dev/shm` file clones, warm savepoint pools, and cleanup on disposal.
- `SqliteTemplateOptions` and `SqliteStorageMode`: Configure clone storage mode and session directory settings.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- NativeAOT: Yes (`IsAotCompatible` and `EnableTrimAnalyzer` enabled).
- Dependencies: Real SQLite engine via `Microsoft.Data.Sqlite` (no Docker required).

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Database Isolation](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/database-isolation.md)
- [How LiteVerify Works](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/internals.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
