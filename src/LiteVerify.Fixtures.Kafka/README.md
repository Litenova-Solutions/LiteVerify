# LiteVerify.Fixtures.Kafka

Kafka-compatible broker test fixture for LiteVerify supporting Redpanda (default) and Confluent Kafka. Shares one broker per session (`LITEVERIFY_KAFKA_BOOTSTRAP_SERVERS` or managed container), warms metadata, and isolates tests with unique topic and consumer group names plus best-effort topic cleanup.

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
- Requires Docker when `LITEVERIFY_KAFKA_BOOTSTRAP_SERVERS` is not set.

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Architecture and Canonical Vocabulary](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/architecture.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
