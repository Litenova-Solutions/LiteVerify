using System.Text;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Concurrency;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.RabbitMq.Host;
using LiteVerify.Fixtures.RabbitMq.Leases;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace LiteVerify.Smoke.Containers;

[Tag("rabbitmq")]
public sealed class RabbitMqSmokeSuite
{
    [Test]
    [UseFixture<RabbitMqFixture>]
    public async ValueTask PublishAndConsume_TracksDeclaredExchangeAndQueue(
        FixtureLease<RabbitMqLease> lease,
        CancellationToken cancellationToken)
    {
        var exchange = lease.State.ExchangeName("events");
        var queue = lease.State.QueueName("inbox");
        var routingKey = lease.State.RoutingKey("order.created");
        const string expectedPayload = "hello-rabbitmq-smoke";

        await using var connection = await lease.State.CreateConnectionAsync(cancellationToken: cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(queue, exchange, routingKey, cancellationToken: cancellationToken);

        var body = Encoding.UTF8.GetBytes(expectedPayload);
        await channel.BasicPublishAsync(exchange, routingKey, body, cancellationToken);

        string? received = null;
        await Verify.WaitUntilAsync(
            async ct =>
            {
                var result = await channel.BasicGetAsync(queue, autoAck: true, cancellationToken: ct);
                if (result is null)
                {
                    return false;
                }

                received = Encoding.UTF8.GetString(result.Body.ToArray());
                return true;
            },
            timeout: TimeSpan.FromSeconds(10),
            pollInterval: TimeSpan.FromMilliseconds(50),
            because: "published RabbitMQ message should be consumable from the bound queue",
            cancellationToken: cancellationToken);

        Expect.That(received).IsEqualTo(expectedPayload);
        Expect.That(lease.State.GetTrackedExchanges()).ContainsItem(exchange);
        Expect.That(lease.State.GetTrackedQueues()).ContainsItem(queue);
    }

    [Test]
    [UseFixture<RabbitMqFixture>]
    public async ValueTask DistinctLeasePrefixes_IsolateMessageDelivery(
        FixtureLease<RabbitMqLease> lease,
        CancellationToken cancellationToken)
    {
        var exchange = lease.State.ExchangeName("iso");
        var queueA = lease.State.QueueName("a");
        var queueB = lease.State.QueueName("b");
        var keyA = lease.State.RoutingKey("route.a");
        var keyB = lease.State.RoutingKey("route.b");

        await using var connection = await lease.State.CreateConnectionAsync(cancellationToken: cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(queueA, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(queueB, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(queueA, exchange, keyA, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(queueB, exchange, keyB, cancellationToken: cancellationToken);

        await channel.BasicPublishAsync(exchange, keyA, Encoding.UTF8.GetBytes("payload-for-a"), cancellationToken);

        string? receivedA = null;
        await Verify.WaitUntilAsync(
            async ct =>
            {
                var result = await channel.BasicGetAsync(queueA, autoAck: true, cancellationToken: ct);
                if (result is null)
                {
                    return false;
                }

                receivedA = Encoding.UTF8.GetString(result.Body.ToArray());
                return true;
            },
            timeout: TimeSpan.FromSeconds(10),
            pollInterval: TimeSpan.FromMilliseconds(50),
            because: "message routed to keyA should arrive on queueA",
            cancellationToken: cancellationToken);

        var crossDelivered = await channel.BasicGetAsync(queueB, autoAck: true, cancellationToken: cancellationToken);
        Expect.That(receivedA).IsEqualTo("payload-for-a");
        Expect.That(crossDelivered).IsNull();
        Expect.That(lease.State.Prefix.Length > 0).IsTrue();
    }

    [Test]
    [UseFixture<RabbitMqFixture>]
    public async ValueTask CleanupAfterMissingQueue_DeletesRemainingTrackedQueue(
        FixtureLease<RabbitMqLease> lease,
        CancellationToken cancellationToken)
    {
        // Track a non-existent queue first so QueueDeleteAsync triggers AMQP NOT_FOUND (404)
        // and closes the cleanup channel before the declared queue is deleted.
        var missingQueue = lease.State.QueueName("does-not-exist");
        var existingQueue = lease.State.QueueName("exists");

        await using var connection = await lease.State.CreateConnectionAsync(cancellationToken: cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(existingQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);

        Expect.That(lease.State.GetTrackedQueues()).ContainsItem(missingQueue);
        Expect.That(lease.State.GetTrackedQueues()).ContainsItem(existingQueue);

        await lease.DisposeAsync();

        var deleted = false;
        try
        {
            await channel.QueueDeclarePassiveAsync(existingQueue, cancellationToken);
        }
        catch (OperationInterruptedException ex) when (ex.ShutdownReason?.ReplyCode == 404)
        {
            deleted = true;
        }

        Expect.That(deleted).IsTrue();
    }
}
