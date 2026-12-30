# LiteVerify.Fixtures.RabbitMq

`LiteVerify.Fixtures.RabbitMq` provides a session-shared RabbitMQ 4 test fixture for LiteVerify. It supports `Auto`, `External` (`LITEVERIFY_RABBITMQ_URL`), and managed `Container` host modes so one broker serves the whole test session. Each lease allocates unique queue, exchange, and routing-key prefixes and runs best-effort topology cleanup on disposal.

This package targets `.NET 11` (`net11.0`) and runs on the JIT runtime because it uses Testcontainers and `RabbitMQ.Client`. It does not support NativeAOT. Docker is required when `LITEVERIFY_RABBITMQ_URL` is not set.

## Installation

```bash
dotnet add package LiteVerify.Fixtures.RabbitMq
```

## Quick Start

Register the fixture in `Program.cs`:

```csharp
using LiteVerify.Fixtures.RabbitMq;
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .UseRabbitMq();
});
```

Bind a test to `RabbitMqFixture` and receive an isolated `RabbitMqLease`:

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.RabbitMq.Host;
using LiteVerify.Fixtures.RabbitMq.Leases;

public sealed class MessagingVerification
{
    [Test]
    [UseFixture<RabbitMqFixture>]
    public async Task Broker_RoutesMessages(FixtureLease<RabbitMqLease> lease)
    {
        // Use lease.State.ConnectionString, lease.State.ConnectionUri, and lease.State.Prefix.
        await Task.CompletedTask;
        Expect.That(lease.State.Prefix).IsNotNullOrWhiteSpace();
    }
}
```

## Key APIs

- `LiteVerifyRabbitMqExtensions.UseRabbitMq`: Registers the session-shared `RabbitMqFixture` on `LiteVerifyBuilder`.
- `RabbitMqFixture`: Lazy shared RabbitMQ 4 broker built on `ContainerFixture<TContainer, TState>`.
- `RabbitMqHostOptions`: Configures the external endpoint (`LITEVERIFY_RABBITMQ_URL`), container image, and host mode.
- `RabbitMqLease`: Exposes `ConnectionString`, `ConnectionUri`, unique `Prefix`, and tracked queue and exchange cleanup.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- Runtime: JIT (backed by Testcontainers and `RabbitMQ.Client`).
- Docker: Required when `LITEVERIFY_RABBITMQ_URL` is not set.

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Architecture and Canonical Vocabulary](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/architecture.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
