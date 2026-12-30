# LiteVerify.Fixtures.Kafka

`LiteVerify.Fixtures.Kafka` provides a Kafka-compatible broker test fixture for LiteVerify that supports Redpanda (default) and Confluent Kafka. It shares one broker per session using `LITEVERIFY_KAFKA_BOOTSTRAP_SERVERS` or a managed container, warms metadata on startup, and isolates each test with unique topic and consumer group names. On lease disposal, it runs best-effort topic cleanup.

This package targets `.NET 11` (`net11.0`) and runs on the JIT runtime because it uses Testcontainers and `Confluent.Kafka`. It does not support NativeAOT. Docker is required when `LITEVERIFY_KAFKA_BOOTSTRAP_SERVERS` is not set.

## Installation

```bash
dotnet add package LiteVerify.Fixtures.Kafka
```

## Quick Start

Register the fixture in `Program.cs`:

```csharp
using LiteVerify.Fixtures.Kafka;
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .UseKafka();
});
```

Bind a test to `KafkaFixture` and receive an isolated `KafkaLease`:

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Kafka.Host;
using LiteVerify.Fixtures.Kafka.Leases;

public sealed class StreamVerification
{
    [Test]
    [UseFixture<KafkaFixture>]
    public async Task Broker_DeliversRecord(FixtureLease<KafkaLease> lease)
    {
        // Use lease.State.BootstrapServers, lease.State.TopicName, and lease.State.ConsumerGroupId.
        await Task.CompletedTask;
        Expect.That(lease.State.TopicName).IsNotNullOrWhiteSpace();
    }
}
```

## Key APIs

- `LiteVerifyKafkaExtensions.UseKafka`: Registers the session-shared `KafkaFixture` on `LiteVerifyBuilder`.
- `KafkaFixture`: Lazy shared broker fixture built on `ContainerFixture<TContainer, TState>`.
- `KafkaHostOptions` and `KafkaBrokerKind`: Configure `Redpanda` or Confluent Kafka images, external bootstrap servers, and host mode.
- `KafkaLease`: Exposes `BootstrapServers`, `TopicName`, `ConsumerGroupId`, and tracked topic cleanup.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- Runtime: JIT (backed by Testcontainers and `Confluent.Kafka`).
- Docker: Required when `LITEVERIFY_KAFKA_BOOTSTRAP_SERVERS` is not set.

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Architecture and Canonical Vocabulary](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/architecture.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
