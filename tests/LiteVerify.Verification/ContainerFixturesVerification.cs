using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Containers;
using LiteVerify.Fixtures.Containers.Host;
using LiteVerify.Fixtures.Containers.Naming;
using LiteVerify.Fixtures.Kafka;
using LiteVerify.Fixtures.Kafka.Leases;
using LiteVerify.Fixtures.MySql;
using LiteVerify.Fixtures.MySql.Host;
using LiteVerify.Fixtures.PostgreSql;
using LiteVerify.Fixtures.PostgreSql.Host;
using LiteVerify.Fixtures.RabbitMq;
using LiteVerify.Fixtures.RabbitMq.Leases;
using LiteVerify.Fixtures.SqlServer;
using LiteVerify.Fixtures.SqlServer.Host;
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

    /// <summary>
    ///     Verifies <see cref="PostgresHost" /> options, external endpoint mode, default env var,
    ///     <see cref="PostgresHost.MaintenanceConnectionString" />, startup timeout validation, and memoization.
    /// </summary>
    /// <returns>Completes after verifying <see cref="PostgresHost" /> configuration and connection string caching.</returns>
    [Test]
    [Exclusive("env")]
    public async ValueTask PostgresHost_ExternalModeOptionsAndMemoization_Work()
    {
        const string endpoint = "Host=localhost;Port=5432;Username=postgres;Password=postgres;";

        Expect.That(PostgresHost.DefaultExternalEndpointEnvironmentVariable).IsEqualTo("LITEVERIFY_POSTGRES_URL");
        Expect.Throws<ArgumentNullException>(() => new PostgresHost(null!));
        Expect.Throws<ArgumentOutOfRangeException>(() => new PostgresHost(new PostgresHostOptions
        {
            StartupTimeout = TimeSpan.FromSeconds(-1),
        }));

        using (EnvScope.Set(PostgresHost.DefaultExternalEndpointEnvironmentVariable, null))
        {
            await using var autoHost = new PostgresHost(new PostgresHostOptions());
            Expect.That(autoHost.IsExternalServer).IsFalse();
        }

        await using var host = new PostgresHost(new PostgresHostOptions
        {
            Mode = ContainerHostMode.External(endpoint),
            StartupTimeout = TimeSpan.FromSeconds(15),
        });

        Expect.That(host.IsExternalServer).IsTrue();
        var availability = await host.CheckAvailabilityAsync(CancellationToken.None).ConfigureAwait(false);
        Expect.That(availability.IsAvailable).IsTrue();

        Expect.Throws<InvalidOperationException>(() => _ = host.BaseEndpoint);
        Expect.Throws<InvalidOperationException>(() => _ = host.MaintenanceConnectionString);

        var started = await host.EnsureStartedAsync(CancellationToken.None).ConfigureAwait(false);
        Expect.That(started).IsEqualTo(endpoint);

        var maintA = host.MaintenanceConnectionString;
        var maintB = host.MaintenanceConnectionString;
        Expect.That(ReferenceEquals(maintA, maintB)).IsTrue();
        Expect.That(maintA).Contains("Database=postgres");

        var dbA = host.BuildConnectionString("orders_test");
        var dbB = host.BuildConnectionString("orders_test");
        Expect.That(ReferenceEquals(dbA, dbB)).IsTrue();
        Expect.That(dbA).Contains("Database=orders_test");
        Expect.Throws<ArgumentException>(() => host.BuildConnectionString("   "));
    }

    /// <summary>
    ///     Verifies <see cref="SqlServerHost" /> options, external endpoint mode, default env var,
    ///     <see cref="SqlServerHost.MaintenanceConnectionString" />, startup timeout validation, and memoization.
    /// </summary>
    /// <returns>A task representing completion.</returns>
    [Test]
    [Exclusive("env")]
    public async ValueTask SqlServerHost_ExternalModeOptionsAndMemoization_Work()
    {
        const string endpoint = "Server=localhost,1433;User Id=sa;Password=TestPassword1!;Encrypt=False;";

        Expect.That(SqlServerHost.DefaultExternalEndpointEnvironmentVariable).IsEqualTo("LITEVERIFY_SQLSERVER_URL");
        Expect.Throws<ArgumentNullException>(() => new SqlServerHost(null!));
        Expect.Throws<ArgumentOutOfRangeException>(() => new SqlServerHost(new SqlServerHostOptions
        {
            StartupTimeout = TimeSpan.FromSeconds(-1),
        }));

        using (EnvScope.Set(SqlServerHost.DefaultExternalEndpointEnvironmentVariable, null))
        {
            await using var autoHost = new SqlServerHost(new SqlServerHostOptions());
            Expect.That(autoHost.IsExternalServer).IsFalse();
        }

        await using var host = new SqlServerHost(new SqlServerHostOptions
        {
            Mode = ContainerHostMode.External(endpoint),
            TrustServerCertificate = true,
            StartupTimeout = TimeSpan.FromSeconds(15),
        });

        Expect.That(host.IsExternalServer).IsTrue();
        var availability = await host.CheckAvailabilityAsync(CancellationToken.None).ConfigureAwait(false);
        Expect.That(availability.IsAvailable).IsTrue();

        Expect.Throws<InvalidOperationException>(() => _ = host.BaseEndpoint);
        Expect.Throws<InvalidOperationException>(() => _ = host.MaintenanceConnectionString);

        var started = await host.EnsureStartedAsync(CancellationToken.None).ConfigureAwait(false);
        Expect.That(started).IsEqualTo(endpoint);

        var maintA = host.MaintenanceConnectionString;
        var maintB = host.MaintenanceConnectionString;
        Expect.That(ReferenceEquals(maintA, maintB)).IsTrue();
        Expect.That(maintA).Contains("Initial Catalog=master");
        Expect.That(maintA).Contains("Trust Server Certificate=True");

        var dbA = host.BuildConnectionString("orders_test");
        var dbB = host.BuildConnectionString("orders_test");
        Expect.That(ReferenceEquals(dbA, dbB)).IsTrue();
        Expect.That(dbA).Contains("Initial Catalog=orders_test");
        Expect.Throws<ArgumentException>(() => host.BuildConnectionString("   "));
    }

    /// <summary>
    ///     Verifies <see cref="MySqlHost" /> options, external endpoint mode, default env var,
    ///     <see cref="MySqlHost.MaintenanceConnectionString" />, startup timeout validation, and memoization.
    /// </summary>
    /// <returns>A task representing completion.</returns>
    [Test]
    [Exclusive("env")]
    public async ValueTask MySqlHost_ExternalModeOptionsAndMemoization_Work()
    {
        const string endpoint = "Server=localhost;Port=3306;User ID=root;Password=test;";

        Expect.That(MySqlHost.DefaultExternalEndpointEnvironmentVariable).IsEqualTo("LITEVERIFY_MYSQL_URL");
        Expect.Throws<ArgumentNullException>(() => new MySqlHost(null!));
        Expect.Throws<ArgumentOutOfRangeException>(() => new MySqlHost(new MySqlHostOptions
        {
            StartupTimeout = TimeSpan.FromSeconds(-1),
        }));

        using (EnvScope.Set(MySqlHost.DefaultExternalEndpointEnvironmentVariable, null))
        {
            await using var autoHost = new MySqlHost(new MySqlHostOptions());
            Expect.That(autoHost.IsExternalServer).IsFalse();
        }

        await using var host = new MySqlHost(new MySqlHostOptions
        {
            Mode = ContainerHostMode.External(endpoint),
            StartupTimeout = TimeSpan.FromSeconds(15),
        });

        Expect.That(host.IsExternalServer).IsTrue();
        var availability = await host.CheckAvailabilityAsync(CancellationToken.None).ConfigureAwait(false);
        Expect.That(availability.IsAvailable).IsTrue();

        Expect.Throws<InvalidOperationException>(() => _ = host.BaseEndpoint);
        Expect.Throws<InvalidOperationException>(() => _ = host.MaintenanceConnectionString);

        var started = await host.EnsureStartedAsync(CancellationToken.None).ConfigureAwait(false);
        Expect.That(started).IsEqualTo(endpoint);

        var maintA = host.MaintenanceConnectionString;
        var maintB = host.MaintenanceConnectionString;
        Expect.That(ReferenceEquals(maintA, maintB)).IsTrue();

        var dbA = host.BuildConnectionString("orders_test");
        var dbB = host.BuildConnectionString("orders_test");
        Expect.That(ReferenceEquals(dbA, dbB)).IsTrue();
        Expect.That(dbA).Contains("Database=orders_test");
    }

    /// <summary>
    ///     Verifies <see cref="SavepointDatabasePool" /> reuse, max capacity enforcement, creation-failure slot rollback,
    ///     overflow callback, <see cref="SavepointDatabasePool.DrainAll" />, and <see cref="SavepointDatabasePool.DrainAllCreated" />.
    /// </summary>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask SavepointDatabasePool_ReuseCapFailureRollbackAndDrain_Work()
    {
        Expect.Throws<ArgumentOutOfRangeException>(() => new SavepointDatabasePool(maxPoolSize: 0));

        var created = 0;
        var overflowed = new List<string>();
        var pool = new SavepointDatabasePool(maxPoolSize: 2, onOverflowReturn: overflowed.Add);

        var db1 = await pool.RentAsync(_ =>
        {
            var index = Interlocked.Increment(ref created);
            return ValueTask.FromResult($"db_{index}");
        }).ConfigureAwait(false);
        Expect.That(db1).IsEqualTo("db_1");

        // Failure while renting slot 2 must decrement the slot counter so the next attempt can still create db_2.
        await Expect.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await pool.RentAsync(_ => ValueTask.FromException<string>(new InvalidOperationException("boom")))
                .ConfigureAwait(false);
        }).ConfigureAwait(false);

        var db2 = await pool.RentAsync(_ =>
        {
            var index = Interlocked.Increment(ref created);
            return ValueTask.FromResult($"db_{index}");
        }).ConfigureAwait(false);
        Expect.That(db2).IsEqualTo("db_2");
        Expect.That(created).IsEqualTo(2);

        // With both slots checked out, a third RentAsync must block until a database is returned.
        var waiter = pool.RentAsync(_ =>
        {
            Interlocked.Increment(ref created);
            return ValueTask.FromResult("must_not_create");
        }).AsTask();

        await Task.Delay(25).ConfigureAwait(false);
        Expect.That(waiter.IsCompleted).IsFalse();

        pool.Return(db1);
        var reused = await waiter.ConfigureAwait(false);
        Expect.That(reused).IsEqualTo(db1);
        Expect.That(created).IsEqualTo(2);

        pool.Return(reused);
        var drainedIdle = pool.DrainAll();
        Expect.That(drainedIdle.Count).IsEqualTo(1);
        Expect.That(drainedIdle[0]).IsEqualTo(db1);

        // Returning after DrainAll completes the channel invokes the overflow callback.
        pool.Return(db2);
        Expect.That(overflowed.Count).IsEqualTo(1);
        Expect.That(overflowed[0]).IsEqualTo(db2);

        // DrainAllCreated returns every unique database ever created, including those checked out or orphaned.
        var pool2 = new SavepointDatabasePool(maxPoolSize: 2);
        var a = await pool2.RentAsync(_ => ValueTask.FromResult("created_a")).ConfigureAwait(false);
        var b = await pool2.RentAsync(_ => ValueTask.FromResult("created_b")).ConfigureAwait(false);
        pool2.Return(a);
        var allCreated = pool2.DrainAllCreated();
        Expect.That(allCreated.Count).IsEqualTo(2);
        Expect.That(allCreated.Contains(a)).IsTrue();
        Expect.That(allCreated.Contains(b)).IsTrue();
        Expect.That(pool2.DrainAllCreated().Count).IsEqualTo(0);
    }

    /// <summary>
    ///     Verifies <see cref="BackgroundDatabaseDropper" /> drains queued items on disposal, isolates failing drops,
    ///     and executes <see cref="BackgroundDatabaseDropper.DropManyAsync" /> concurrently.
    /// </summary>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask BackgroundDatabaseDropper_EnqueueErrorContainmentAndDropMany_Work()
    {
        Expect.Throws<ArgumentNullException>(() => new BackgroundDatabaseDropper(null!));
        Expect.Throws<ArgumentOutOfRangeException>(() => new BackgroundDatabaseDropper((_, _) => ValueTask.CompletedTask, maxConcurrency: 0));

        var dropped = new System.Collections.Concurrent.ConcurrentBag<string>();
        var active = 0;
        var maxActive = 0;

        await using (var dropper = new BackgroundDatabaseDropper(async (name, _) =>
        {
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

            try
            {
                await Task.Delay(15).ConfigureAwait(false);
                if (name == "fail_db")
                {
                    throw new InvalidOperationException("drop-failed");
                }

                dropped.Add(name);
            }
            finally
            {
                Interlocked.Decrement(ref active);
            }
        }, maxConcurrency: 4))
        {
            dropper.Enqueue("db_1");
            dropper.Enqueue("fail_db");
            dropper.Enqueue("db_2");
            dropper.Enqueue("db_3");
            dropper.Enqueue("db_4");
        }

        Expect.That(dropped.Count).IsEqualTo(4);
        Expect.That(dropped.Contains("db_1")).IsTrue();
        Expect.That(dropped.Contains("db_2")).IsTrue();
        Expect.That(dropped.Contains("db_3")).IsTrue();
        Expect.That(dropped.Contains("db_4")).IsTrue();
        Expect.That(maxActive).IsAtLeast(2);

        var batchDropped = new System.Collections.Concurrent.ConcurrentBag<string>();
        await using var batchDropper = new BackgroundDatabaseDropper((name, _) =>
        {
            if (name == "batch_fail")
            {
                return ValueTask.FromException(new InvalidOperationException("batch-boom"));
            }

            batchDropped.Add(name);
            return ValueTask.CompletedTask;
        }, maxConcurrency: 3);

        await batchDropper.DropManyAsync(["batch_1", "batch_fail", "batch_2", "   ", "batch_3"]).ConfigureAwait(false);
        Expect.That(batchDropped.Count).IsEqualTo(3);
        Expect.That(batchDropped.Contains("batch_1")).IsTrue();
        Expect.That(batchDropped.Contains("batch_2")).IsTrue();
        Expect.That(batchDropped.Contains("batch_3")).IsTrue();
    }

    /// <summary>
    ///     Verifies <see cref="LeaseIdentifier.Next" /> sanitizes spaces, quotes, slashes, uppercase, and symbols.
    /// </summary>
    [Test]
    public void LeaseIdentifier_SanitizesUnsafeCharacters()
    {
        var id = LeaseIdentifier.Next("My \"Weird\" / Topic!!", separator: '-', suffixLength: 8, maxLength: 63);
        Expect.That(id).StartsWith("my-weird-topic-");

        var sqlId = LeaseIdentifier.Next("My \"Weird\" / Table!!", separator: '_', suffixLength: 8, maxLength: 63);
        Expect.That(sqlId).StartsWith("my_weird_table_");

        foreach (var ch in id)
        {
            var isValid = (ch is >= 'a' and <= 'z') || (ch is >= '0' and <= '9') || ch is '_' or '-';
            Expect.That(isValid).IsTrue();
        }

        var fallback = LeaseIdentifier.Next("!!! /// \"\"\"", separator: '-', suffixLength: 8, maxLength: 32);
        Expect.That(fallback).StartsWith("lease-");
    }

    /// <summary>
    ///     Verifies <see cref="DockerAvailabilityProbe.ResetCache" />, caching of available results, and non-mutation of
    ///     the <c>DOCKER_HOST</c> environment variable.
    /// </summary>
    /// <returns>A task representing completion.</returns>
    [Test]
    [Exclusive("env")]
    public async ValueTask DockerAvailabilityProbe_ResetCacheAndDockerHostUnchanged_Work()
    {
        var originalDockerHost = Environment.GetEnvironmentVariable("DOCKER_HOST");
        var calls = 0;

        using var probe = new DockerAvailabilityProbe(_ =>
        {
            var n = Interlocked.Increment(ref calls);
            return ValueTask.FromResult(n == 1
                ? FixtureAvailability.Available
                : FixtureAvailability.Unavailable("reprobed"));
        });

        var first = await probe.CheckAsync(CancellationToken.None).ConfigureAwait(false);
        var second = await probe.CheckAsync(CancellationToken.None).ConfigureAwait(false);
        Expect.That(first.IsAvailable).IsTrue();
        Expect.That(second.IsAvailable).IsTrue();
        Expect.That(calls).IsEqualTo(1);

        probe.ResetCache();
        var third = await probe.CheckAsync(CancellationToken.None).ConfigureAwait(false);
        Expect.That(third.IsAvailable).IsFalse();
        Expect.That(third.UnavailableReason).IsEqualTo("reprobed");
        Expect.That(calls).IsEqualTo(2);

        Expect.That(Environment.GetEnvironmentVariable("DOCKER_HOST")).IsEqualTo(originalDockerHost);
    }

    /// <summary>
    ///     Verifies <see cref="KafkaLease.CreateTopicAsync" /> validates <c>numPartitions</c> and <c>replicationFactor</c>.
    /// </summary>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask KafkaLease_CreateTopicAsync_ValidatesArguments()
    {
        var lease = new KafkaLease("localhost:9092", "lv-default-topic", "lv-default-group");

        await Expect.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
        {
            await lease.CreateTopicAsync(numPartitions: 0).ConfigureAwait(false);
        }).ConfigureAwait(false);

        await Expect.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
        {
            await lease.CreateTopicAsync(numPartitions: -1).ConfigureAwait(false);
        }).ConfigureAwait(false);

        await Expect.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
        {
            await lease.CreateTopicAsync(replicationFactor: 0).ConfigureAwait(false);
        }).ConfigureAwait(false);

        await Expect.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
        {
            await lease.CreateTopicAsync(replicationFactor: -2).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }
}
