# LiteVerify.Fixtures.Containers

`LiteVerify.Fixtures.Containers` provides the shared Docker and Testcontainers foundation that LiteVerify fixture packages build on. It caches Docker daemon availability checks, switches between `Auto`, `External`, and `Container` host modes, starts one container lazily per test session, and supports optional lease serialization. It also supplies warm savepoint database pools, background database dropping, and collision-resistant lowercase ASCII resource naming.

This package targets `.NET 11` (`net11.0`) and runs on the JIT runtime because it uses Testcontainers for .NET. It does not support NativeAOT. Managed containers require a running Docker daemon unless you configure an external endpoint.

## Installation

```bash
dotnet add package LiteVerify.Fixtures.Containers
```

## Quick Start

Subclass `ContainerFixture<TContainer, TState>` to build a session-shared fixture for a service that does not have a dedicated LiteVerify package. Override `BuildContainer`, `ResolveManagedEndpoint`, and `AcquireLeaseAsync`, and set `ExternalEndpointEnvironmentVariable` so CI or local developers can bypass Docker with an existing instance.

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

Call `LeaseIdentifier.Next(prefix)` to generate short lowercase ASCII identifiers that work across SQL databases, AMQP queues, Kafka topics, and object storage buckets.

## Key APIs

- `SharedContainerHost<TContainer>`: Shared base class that manages lazy session container startup, `ContainerHostMode` switching, external endpoint resolution, `StartupTimeout`, and disposal for database hosts (`PostgresHost`, `SqlServerHost`, and `MySqlHost`).
- `ContainerFixture<TContainer, TState>`: Abstract thread-safe `ITestFixture<TState>` and `IFixtureAvailability` base class that manages lazy startup, external endpoint overrides, optional serialized leasing (`SerializeLeases`), and container disposal.
- `ContainerHostMode`: Selects `Auto`, `External`, or `Container` provisioning behavior.
- `DockerAvailabilityProbe`: Caches Docker daemon availability checks across fixtures within a test session.
- `SavepointDatabasePool`: Bounded pool of warm cloned databases that tests reuse across `IsolationMode.Savepoint` leases.
- `BackgroundDatabaseDropper`: Asynchronous queue that drops per-lease cloned databases without stalling subsequent tests.
- `LeaseIdentifier`: Generates bounded lowercase ASCII identifiers via `Next(prefix, separator, suffixLength, maxLength)`.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- Runtime: JIT (backed by Testcontainers for .NET).

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Architecture and Canonical Vocabulary](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/architecture.md)
- [Database Isolation](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/database-isolation.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
