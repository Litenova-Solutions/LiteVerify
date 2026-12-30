using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Containers.Host;
using LiteVerify.Fixtures.Containers.Naming;
using LiteVerify.Fixtures.Kafka;
using LiteVerify.Fixtures.Kafka.Leases;
using LiteVerify.Fixtures.MySql;
using LiteVerify.Fixtures.RabbitMq;
using LiteVerify.Fixtures.RabbitMq.Leases;
using LiteVerify.Fixtures.SqlServer;
using LiteVerify.Scoping;
using LiteVerify.Verification.Support;

namespace LiteVerify.Verification;

/// <summary>
///     Non-Docker unit and contract tests for <c>LiteVerify.Fixtures.Containers</c>, <c>SqlServer</c>,
///     <c>MySql</c>, <c>RabbitMq</c>, and <c>Kafka</c>.
/// </summary>
[Tag("containers")]
public sealed class ContainerFixturesVerification
{
    /// <summary>
    ///     Verifies <see cref="ContainerHostMode" /> resolution across <c>Auto</c>, <c>External</c>, and <c>Container</c> modes.
    /// </summary>
    [Test]
    [Exclusive("env")]
    public void ContainerHostMode_ModesImagesAndValidation_Work()
    {
        const string envVar = "LITEVERIFY_CONTAINER_MODE_TEST_ENDPOINT";

        using (EnvScope.Set(envVar, null))
        {
            Expect.That(ContainerHostMode.Auto.ResolveExternalEndpoint(envVar)).IsNull();
            Expect.That(ContainerHostMode.Auto.ResolveImage("default:1")).IsEqualTo("default:1");
        }

        using (EnvScope.Set(envVar, "  http://external.local:8080  "))
        {
            Expect.That(ContainerHostMode.Auto.ResolveExternalEndpoint(envVar)).IsEqualTo("http://external.local:8080");
        }

        var external = ContainerHostMode.External("  amqp://user:pass@localhost:5672/  ");
        Expect.That(external.ResolveExternalEndpoint(envVar)).IsEqualTo("amqp://user:pass@localhost:5672/");
        Expect.That(external.ResolveImage("default:1")).IsEqualTo("default:1");

        var container = ContainerHostMode.Container("  custom/image:2.0  ");
        Expect.That(container.ResolveExternalEndpoint(envVar)).IsNull();
        Expect.That(container.ResolveImage("default:1")).IsEqualTo("custom/image:2.0");

        Expect.Throws<ArgumentException>(() => ContainerHostMode.External("   "));
        Expect.Throws<ArgumentException>(() => ContainerHostMode.Container(""));
        Expect.Throws<ArgumentException>(() => ContainerHostMode.Auto.ResolveImage("   "));
    }

    /// <summary>
    ///     Verifies <see cref="LeaseIdentifier.Next" /> normalization, clamping, separator, uniqueness, and validation.
    /// </summary>
    [Test]
    public void LeaseIdentifier_NormalizationClampingAndValidation_Work()
    {
        var first = LeaseIdentifier.Next("  MyPrefix ", separator: '_', suffixLength: 8, maxLength: 32);
        var second = LeaseIdentifier.Next("MyPrefix", separator: '_', suffixLength: 8, maxLength: 32);

        Expect.That(first).StartsWith("myprefix_");
        Expect.That(first.Length).IsEqualTo("myprefix_".Length + 8);
        Expect.That(first).IsNotEqualTo(second);

        var clamped = LeaseIdentifier.Next("VeryLongPrefixNameThatExceedsMax", separator: '-', suffixLength: 8, maxLength: 16);
        Expect.That(clamped.Length).IsAtMost(16);
        Expect.That(clamped.Contains('-')).IsTrue();

        Expect.Throws<ArgumentException>(() => LeaseIdentifier.Next("   "));
        Expect.Throws<ArgumentOutOfRangeException>(() => LeaseIdentifier.Next("ok", suffixLength: 3));
        Expect.Throws<ArgumentOutOfRangeException>(() => LeaseIdentifier.Next("ok", suffixLength: 33));
        Expect.Throws<ArgumentOutOfRangeException>(() => LeaseIdentifier.Next("ok", suffixLength: 8, maxLength: 9));
    }

    /// <summary>
    ///     Verifies <see cref="DockerAvailabilityProbe" /> caches concurrent checks, classifies exceptions, and enforces disposal.
    /// </summary>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask DockerAvailabilityProbe_CachesConcurrentlyAndRespectsDispose()
    {
        var invocations = 0;
        using var probe = new DockerAvailabilityProbe(async _ =>
        {
            Interlocked.Increment(ref invocations);
            await Task.Delay(15).ConfigureAwait(false);
            return FixtureAvailability.Available;
        });

        var tasks = Enumerable.Range(0, 8).Select(_ => probe.CheckAsync().AsTask()).ToArray();
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);

        Expect.That(invocations).IsEqualTo(1);
        Expect.That(results.All(static r => r.IsAvailable)).IsTrue();

        var genericError = new InvalidOperationException("unrelated");
        Expect.That(DockerAvailabilityProbe.IsDockerUnavailable(genericError)).IsFalse();
        Expect.Throws<ArgumentNullException>(() => DockerAvailabilityProbe.IsDockerUnavailable(null!));

        probe.Dispose();
        await Expect.ThrowsAsync<ObjectDisposedException>(async () =>
        {
            await probe.CheckAsync().ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    /// <summary>
    ///     Verifies external mode skips container build and Docker probe, invokes warmup, and sets <c>IsExternalEndpoint</c>.
    /// </summary>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask ContainerFixture_ExternalMode_SkipsBuildAndProbe()
    {
        var probeCalls = 0;
        using var probe = new DockerAvailabilityProbe(_ =>
        {
            Interlocked.Increment(ref probeCalls);
            return ValueTask.FromResult(FixtureAvailability.Unavailable("must not be called"));
        });

        await using var fixture = new FakeContainerFixture(
            availabilityProbe: probe,
            hostMode: ContainerHostMode.External("external://host:1234"));

        var availability = await fixture.CheckAvailabilityAsync(CancellationToken.None).ConfigureAwait(false);
        Expect.That(availability.IsAvailable).IsTrue();
        Expect.That(probeCalls).IsEqualTo(0);

        await fixture.InitializeAsync(CancellationToken.None).ConfigureAwait(false);
        Expect.That(fixture.IsExternalEndpoint).IsTrue();
        Expect.That(fixture.BuildCount).IsEqualTo(0);
        Expect.That(fixture.WarmupCount).IsEqualTo(1);
        Expect.That(fixture.LastWarmupEndpoint).IsEqualTo("external://host:1234");
    }

    /// <summary>
    ///     Verifies managed mode starts one container across concurrent initialization calls and disposes idempotently.
    /// </summary>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask ContainerFixture_ManagedMode_StartsOnceAndDisposesIdempotently()
    {
        using var probe = new DockerAvailabilityProbe(_ => ValueTask.FromResult(FixtureAvailability.Available));
        var fixture = new FakeContainerFixture(
            availabilityProbe: probe,
            hostMode: ContainerHostMode.Container("custom/fake:1.2"));

        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => fixture.InitializeAsync(CancellationToken.None).AsTask()))
            .ConfigureAwait(false);

        var built = fixture.LastBuiltContainer;
        Expect.That(built).IsNotNull();
        Expect.That(fixture.IsExternalEndpoint).IsFalse();
        Expect.That(fixture.BuildCount).IsEqualTo(1);
        Expect.That(fixture.LastImageOverride).IsEqualTo("custom/fake:1.2");
        Expect.That(built!.StartCount).IsEqualTo(1);
        Expect.That(fixture.WarmupCount).IsEqualTo(1);

        await fixture.DisposeAsync().ConfigureAwait(false);
        await fixture.DisposeAsync().ConfigureAwait(false);
        Expect.That(built.DisposeCount).IsEqualTo(1);
    }

    /// <summary>
    ///     Verifies startup and warmup failures immediately dispose the created container.
    /// </summary>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask ContainerFixture_StartupAndWarmupFailures_DisposeCreatedContainer()
    {
        using var probe = new DockerAvailabilityProbe(_ => ValueTask.FromResult(FixtureAvailability.Available));

        await using (var startFailFixture = new FakeContainerFixture(
            availabilityProbe: probe,
            containerFactory: static _ => new FakeContainer { StartException = new InvalidOperationException("start-boom") }))
        {
            await Expect.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await startFailFixture.InitializeAsync(CancellationToken.None).ConfigureAwait(false);
            }).ConfigureAwait(false);

            Expect.That(startFailFixture.LastBuiltContainer).IsNotNull();
            Expect.That(startFailFixture.LastBuiltContainer!.DisposeCount).IsEqualTo(1);
        }

        await using (var warmupFailFixture = new FakeContainerFixture(
            availabilityProbe: probe,
            warmup: static (_, _) => ValueTask.FromException(new InvalidOperationException("warmup-boom"))))
        {
            await Expect.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await warmupFailFixture.InitializeAsync(CancellationToken.None).ConfigureAwait(false);
            }).ConfigureAwait(false);

            Expect.That(warmupFailFixture.LastBuiltContainer).IsNotNull();
            Expect.That(warmupFailFixture.LastBuiltContainer!.DisposeCount).IsEqualTo(1);
        }
    }

    /// <summary>
    ///     Verifies failing prerequisites return unavailable without invoking the Docker probe.
    /// </summary>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask ContainerFixture_FailingPrerequisites_SkipsDockerProbe()
    {
        var probeCalls = 0;
        using var probe = new DockerAvailabilityProbe(_ =>
        {
            Interlocked.Increment(ref probeCalls);
            return ValueTask.FromResult(FixtureAvailability.Available);
        });

        await using var fixture = new FakeContainerFixture(
            availabilityProbe: probe,
            prerequisiteCheck: static _ => ValueTask.FromResult(FixtureAvailability.Unavailable("missing-prereq")));

        var availability = await fixture.CheckAvailabilityAsync(CancellationToken.None).ConfigureAwait(false);
        Expect.That(availability.IsAvailable).IsFalse();
        Expect.That(availability.UnavailableReason).IsEqualTo("missing-prereq");
        Expect.That(probeCalls).IsEqualTo(0);
    }

    /// <summary>
    ///     Verifies <c>SerializeLeases = true</c> enforces mutual exclusion across concurrent lease callers.
    /// </summary>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask ContainerFixture_SerializeLeases_EnforcesMutualExclusion()
    {
        using var probe = new DockerAvailabilityProbe(_ => ValueTask.FromResult(FixtureAvailability.Available));
        await using var fixture = new FakeContainerFixture(
            availabilityProbe: probe,
            hostMode: ContainerHostMode.External("external://serialized"),
            serializeLeases: true);

        await fixture.InitializeAsync(CancellationToken.None).ConfigureAwait(false);

        var active = 0;
        var maxActive = 0;

        var workers = Enumerable.Range(0, 6).Select(async _ =>
        {
            await using var lease = await fixture.LeaseAsync(IsolationMode.ClonedDatabase, CancellationToken.None)
                .ConfigureAwait(false);

            var current = Interlocked.Increment(ref active);
            int observed;
            do
            {
                observed = Volatile.Read(ref maxActive);
                if (current <= observed)
                {
                    break;
                }
            }
            while (Interlocked.CompareExchange(ref maxActive, current, observed) != observed);

            await Task.Delay(15).ConfigureAwait(false);
            Interlocked.Decrement(ref active);
        }).ToArray();

        await Task.WhenAll(workers).ConfigureAwait(false);
        Expect.That(maxActive).IsEqualTo(1);
    }

    /// <summary>
    ///     Verifies <see cref="RabbitMqLease" /> naming, URI parsing, and deduplicated tracking.
    /// </summary>
    [Test]
    public void RabbitMqLease_NamingUriAndTrackingDeduplication_Work()
    {
        var lease = new RabbitMqLease("amqp://guest:guest@localhost:5672/vhost", "lv-rmq");

        Expect.That(lease.ConnectionUri.Scheme).IsEqualTo("amqp");
        Expect.That(lease.ConnectionUri.Host).IsEqualTo("localhost");
        Expect.That(lease.ConnectionUri.Port).IsEqualTo(5672);

        var queue = lease.QueueName("orders");
        var exchange = lease.ExchangeName("events");
        var routingKey = lease.RoutingKey("order.created");

        Expect.That(queue).IsEqualTo("lv-rmq-orders");
        Expect.That(exchange).IsEqualTo("lv-rmq-events");
        Expect.That(routingKey).IsEqualTo("lv-rmq.order.created");

        lease.TrackQueue(queue);
        lease.TrackQueue("extra-queue");
        lease.TrackExchange(exchange);
        lease.TrackExchange("extra-exchange");

        var queues = lease.GetTrackedQueues();
        var exchanges = lease.GetTrackedExchanges();

        Expect.That(queues.Count).IsEqualTo(2);
        Expect.That(exchanges.Count).IsEqualTo(2);
        Expect.That(queues.Contains("lv-rmq-orders")).IsTrue();
        Expect.That(queues.Contains("extra-queue")).IsTrue();
        Expect.That(exchanges.Contains("lv-rmq-events")).IsTrue();
        Expect.That(exchanges.Contains("extra-exchange")).IsTrue();
    }

    /// <summary>
    ///     Verifies <see cref="KafkaLease" /> identifier generation and deduplicated topic tracking.
    /// </summary>
    [Test]
    public void KafkaLease_NamingAndTopicTrackingDeduplication_Work()
    {
        var lease = new KafkaLease("localhost:9092", "lv-default-topic", "lv-default-group", resourcePrefix: "Orders");

        var topicA = lease.NextTopicName("Created");
        var topicB = lease.NextTopicName("Created");
        var groupId = lease.NextConsumerGroupId("Worker");

        Expect.That(topicA).StartsWith("orders-topic-created-");
        Expect.That(topicA).IsNotEqualTo(topicB);
        Expect.That(groupId).StartsWith("orders-group-worker-");

        lease.TrackTopic(topicA);
        lease.TrackTopic("lv-manual-topic");

        var tracked = lease.GetTrackedTopics();
        Expect.That(tracked.Count).IsEqualTo(3);
        Expect.That(tracked.Contains(topicA)).IsTrue();
        Expect.That(tracked.Contains(topicB)).IsTrue();
        Expect.That(tracked.Contains("lv-manual-topic")).IsTrue();
    }

    /// <summary>
    ///     Verifies container package builder extensions wire fixtures cleanly without errors.
    /// </summary>
    [Test]
    public void BuilderExtensions_UseSqlServerMySqlRabbitMqAndKafka_WireCleanly()
    {
        var builder = new LiteVerifyBuilder();
        var result = builder
            .UseSqlServer()
            .UseMySql()
            .UseRabbitMq()
            .UseKafka();

        Expect.That(ReferenceEquals(result, builder)).IsTrue();
    }
}
