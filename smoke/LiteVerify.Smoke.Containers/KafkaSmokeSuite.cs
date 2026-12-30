using Confluent.Kafka;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Kafka.Host;
using LiteVerify.Fixtures.Kafka.Leases;

namespace LiteVerify.Smoke.Containers;

[Tag("kafka")]
public sealed class KafkaSmokeSuite
{
    [Test]
    [UseFixture<KafkaFixture>]
    public async ValueTask ProduceAndConsume_DeliversExactKeyAndValue(
        FixtureLease<KafkaLease> lease,
        CancellationToken cancellationToken)
    {
        var topic = await lease.State.CreateTopicAsync(cancellationToken: cancellationToken);
        const string expectedKey = "order-42";
        const string expectedValue = "{\"status\":\"created\"}";

        using var producer = new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = lease.State.BootstrapServers,
        }).Build();

        var delivery = await producer.ProduceAsync(
            topic,
            new Message<string, string> { Key = expectedKey, Value = expectedValue },
            cancellationToken);
        Expect.That(delivery.Status).IsEqualTo(PersistenceStatus.Persisted);

        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = lease.State.BootstrapServers,
            GroupId = lease.State.ConsumerGroupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
        }).Build();

        consumer.Subscribe(topic);
        try
        {
            var result = ConsumeWithTimeout(consumer, TimeSpan.FromSeconds(15), cancellationToken);
            Expect.That(result).IsNotNull();
            Expect.That(result!.Message.Key).IsEqualTo(expectedKey);
            Expect.That(result.Message.Value).IsEqualTo(expectedValue);
        }
        finally
        {
            consumer.Close();
        }
    }

    [Test]
    [UseFixture<KafkaFixture>]
    public async ValueTask NextTopicName_IsolatesMessagesBetweenTopics(
        FixtureLease<KafkaLease> lease,
        CancellationToken cancellationToken)
    {
        var defaultTopic = await lease.State.CreateTopicAsync(cancellationToken: cancellationToken);
        var ordersTopic = lease.State.NextTopicName("orders");
        await lease.State.CreateTopicAsync(ordersTopic, cancellationToken: cancellationToken);

        Expect.That(ordersTopic).IsNotEqualTo(defaultTopic);

        using var producer = new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = lease.State.BootstrapServers,
        }).Build();

        await producer.ProduceAsync(
            defaultTopic,
            new Message<string, string> { Key = "k-default", Value = "v-default" },
            cancellationToken);
        await producer.ProduceAsync(
            ordersTopic,
            new Message<string, string> { Key = "k-orders", Value = "v-orders" },
            cancellationToken);

        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = lease.State.BootstrapServers,
            GroupId = lease.State.NextConsumerGroupId("orders"),
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
        }).Build();

        consumer.Subscribe(ordersTopic);
        try
        {
            var result = ConsumeWithTimeout(consumer, TimeSpan.FromSeconds(15), cancellationToken);
            Expect.That(result).IsNotNull();
            Expect.That(result!.Topic).IsEqualTo(ordersTopic);
            Expect.That(result.Message.Key).IsEqualTo("k-orders");
            Expect.That(result.Message.Value).IsEqualTo("v-orders");
        }
        finally
        {
            consumer.Close();
        }
    }

    private static ConsumeResult<string, string>? ConsumeWithTimeout(
        IConsumer<string, string> consumer,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);

        while (!cts.IsCancellationRequested)
        {
            try
            {
                var result = consumer.Consume(cts.Token);
                if (result is { IsPartitionEOF: false, Message: not null })
                {
                    return result;
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                break;
            }
        }

        return null;
    }
}
