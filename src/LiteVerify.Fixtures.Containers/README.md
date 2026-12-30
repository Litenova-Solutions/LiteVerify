# LiteVerify.Fixtures.Containers

Reusable Docker and Testcontainers fixture foundation for LiteVerify. Provides cached daemon availability probing, `Auto`/`External`/`Container` host modes, lazy session-shared container lifecycle management, optional lease serialization, and collision-resistant resource naming.

## Installation

```bash
dotnet add package LiteVerify.Fixtures.Containers
```

## Quick Start

```csharp
using DotNet.Testcontainers.Containers;
using LiteVerify.Fixtures.Containers.Host;
using LiteVerify.Fixtures.Containers.Naming;

public sealed class CustomServiceFixture : ContainerFixture<IContainer, string>
{
    protected override ContainerHostMode HostMode => ContainerHostMode.Auto;
    protected override string? ExternalEndpointEnvironmentVariable => "MY_SERVICE_URL";

    // Override BuildContainer(string? imageOverride),
    // ResolveManagedEndpoint(TContainer container), and AcquireLeaseAsync(...).
    // Call LeaseIdentifier.Next("svc") for unique resource names.
}
```

Use `LeaseIdentifier.Next(prefix)` to generate short lowercase ASCII identifiers safe for SQL databases, AMQP queues, Kafka topics, and object storage buckets.

## Key APIs

- `SharedContainerHost<TContainer>`: Shared base managing lazy session container startup, `ContainerHostMode` switching, external endpoint resolution, `StartupTimeout`, and disposal for database hosts (`PostgresHost`, `SqlServerHost`, `MySqlHost`).
- `ContainerFixture<TContainer, TState>`: Abstract thread-safe `ITestFixture<TState>` and `IFixtureAvailability` base managing lazy startup, external endpoint overrides, optional serialized leasing (`SerializeLeases`), and container disposal.
- `ContainerHostMode`: Selects `Auto`, `External`, or `Container` provisioning behavior.
- `DockerAvailabilityProbe`: Caches Docker daemon availability checks across fixtures in a session.
- `SavepointDatabasePool`: Bounded pool of warm cloned databases reused across `IsolationMode.Savepoint` leases.
- `BackgroundDatabaseDropper`: Asynchronous queue dropping per-lease cloned databases without stalling subsequent tests.
- `LeaseIdentifier`: Generates bounded lowercase ASCII identifiers (`Next(prefix, separator, suffixLength, maxLength)`).

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- Runtime: JIT (backed by Testcontainers for .NET).

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Architecture and Canonical Vocabulary](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/architecture.md)
- [Database Isolation](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/database-isolation.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
