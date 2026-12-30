using Confluent.Kafka;
using Confluent.Kafka.Admin;
using DotNet.Testcontainers.Containers;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Containers.Host;
using LiteVerify.Fixtures.Containers.Naming;
using LiteVerify.Fixtures.Kafka.Leases;
using Testcontainers.Kafka;
using Testcontainers.Redpanda;

namespace LiteVerify.Fixtures.Kafka.Host;

/// <summary>
///     Session-shared Kafka-compatible broker fixture (Redpanda by default, Confluent Platform Kafka when configured)
///     leasing unique topic and consumer group names per test with best-effort topic cleanup on disposal.
/// </summary>
/// <remarks>
///     <para>
///         Inherits thread-safe lazy startup and disposal from <see cref="ContainerFixture{TContainer, TState}" />: one
///         broker container is shared across the verification session and disposed when the session ends.
///     </para>
///     <para>
///         Redpanda is started by default (<see cref="KafkaBrokerKind.Redpanda" />) for faster startup; set
///         <see cref="KafkaHostOptions.BrokerKind" /> to <see cref="KafkaBrokerKind.Confluent" /> or pass a
///         <c>cp-kafka</c> image override to run Confluent Platform Kafka instead. Warmup polls broker metadata until
///         the cluster responds or <see cref="KafkaHostOptions.WarmupTimeout" /> elapses.
///     </para>
///     <para>
///         In <see cref="ContainerHostMode.Auto" /> mode, setting <see cref="DefaultExternalEndpointEnvironmentVariable" />
///         (<c>LITEVERIFY_KAFKA_BOOTSTRAP_SERVERS</c>) connects to an external cluster and leaves it running at teardown.
///         Topics recorded through <see cref="KafkaLease.CreateTopicAsync" />, <see cref="KafkaLease.NextTopicName" />,
///         or <see cref="KafkaLease.TrackTopic" /> are deleted on a best-effort basis when each lease is disposed.
///     </para>
///     <para>
///         Managed container mode depends on Testcontainers and <c>Confluent.Kafka</c>, so this package targets JIT
///         execution hosts rather than NativeAOT.
///     </para>
/// </remarks>
/// <example>
///     <code>
///     builder.UseKafka(new KafkaHostOptions { BrokerKind = KafkaBrokerKind.Redpanda });
///
///     // Inside a test receiving FixtureLease&lt;KafkaLease&gt;:
///     var topic = await lease.State.CreateTopicAsync(cancellationToken: ct);
///     var groupId = lease.State.ConsumerGroupId;
///     var bootstrapServers = lease.State.BootstrapServers;
///     </code>
/// </example>
public sealed class KafkaFixture : ContainerFixture<IContainer, KafkaLease>
{
    /// <summary>
    ///     Default environment variable inspected in <see cref="ContainerHostMode.Auto" /> mode for an external
    ///     bootstrap server list.
    /// </summary>
    public const string DefaultExternalEndpointEnvironmentVariable = "LITEVERIFY_KAFKA_BOOTSTRAP_SERVERS";

    /// <summary>
    ///     Host configuration controlling broker family, image tags, timeouts, and naming.
    /// </summary>
    private readonly KafkaHostOptions _options;

    /// <summary>
    ///     Creates a Kafka fixture with optional host configuration and Docker availability probe overrides.
    /// </summary>
    /// <param name="options">Optional Kafka host options; defaults to <see cref="KafkaHostOptions" />.</param>
    /// <param name="availabilityProbe">
    ///     Optional Docker availability probe override (defaults to <see cref="DockerAvailabilityProbe.Default" />).
    /// </param>
    public KafkaFixture(
        KafkaHostOptions? options = null,
        DockerAvailabilityProbe? availabilityProbe = null)
        : base(availabilityProbe)
    {
        _options = options ?? new KafkaHostOptions();
    }

    /// <inheritdoc />
    protected override ContainerHostMode HostMode => _options.Mode;

    /// <inheritdoc />
    protected override string? ExternalEndpointEnvironmentVariable =>
        _options.ExternalEndpointEnvironmentVariable;

    /// <inheritdoc />
    protected override TimeSpan StartupTimeout => _options.StartupTimeout;

    /// <inheritdoc />
    protected override IContainer BuildContainer(string? imageOverride)
    {
        var useConfluent = _options.BrokerKind == KafkaBrokerKind.Confluent ||
            (!string.IsNullOrWhiteSpace(imageOverride) &&
             imageOverride.Contains("cp-kafka", StringComparison.OrdinalIgnoreCase));

        if (useConfluent)
        {
            var confluentImage = string.IsNullOrWhiteSpace(imageOverride)
                ? _options.DefaultConfluentImage
                : imageOverride;

            return new KafkaBuilder(confluentImage)
                .WithVendor(KafkaVendor.Confluent)
                .Build();
        }

        var redpandaImage = string.IsNullOrWhiteSpace(imageOverride)
            ? _options.DefaultRedpandaImage
            : imageOverride;

        return new RedpandaBuilder(redpandaImage).Build();
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="container" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <paramref name="container" /> is neither a <see cref="KafkaContainer" /> nor a
    ///     <see cref="RedpandaContainer" />.
    /// </exception>
    protected override string ResolveManagedEndpoint(IContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);

        var port = container switch
        {
            KafkaContainer => KafkaBuilder.KafkaPort,
            RedpandaContainer => RedpandaBuilder.RedpandaPort,
            _ => throw new InvalidOperationException(
                $"Unsupported Kafka container type '{container.GetType().FullName}'."),
        };

        return $"{container.Hostname}:{container.GetMappedPublicPort(port)}";
    }

    /// <inheritdoc />
    protected override async ValueTask WarmupAsync(string endpoint, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow.Add(_options.WarmupTimeout);
        while (DateTimeOffset.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var admin = new AdminClientBuilder(new AdminClientConfig
                {
                    BootstrapServers = endpoint,
                }).Build();

                _ = admin.GetMetadata(TimeSpan.FromSeconds(5));
                return;
            }
            catch (KafkaException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <inheritdoc />
    protected override ValueTask<FixtureLease<KafkaLease>> AcquireLeaseAsync(
        string endpoint,
        IsolationMode isolation,
        CancellationToken cancellationToken)
    {
        var topicName = LeaseIdentifier.Next($"{_options.ResourcePrefix}-topic");
        var consumerGroupId = LeaseIdentifier.Next($"{_options.ResourcePrefix}-group");
        var lease = new KafkaLease(endpoint, topicName, consumerGroupId, _options.ResourcePrefix);

        return ValueTask.FromResult(new FixtureLease<KafkaLease>(
            lease,
            IsolationMode.IsolatedInstance,
            () => CleanupLeaseAsync(lease)));
    }

    /// <summary>
    ///     Performs best-effort deletion of topics tracked through a released lease.
    /// </summary>
    /// <param name="lease">The lease being released.</param>
    /// <returns>Completes when best-effort topic deletion finishes.</returns>
    private static async ValueTask CleanupLeaseAsync(KafkaLease lease)
    {
        var topics = lease.GetTrackedTopics();
        if (topics.Count == 0)
        {
            return;
        }

        try
        {
            using var admin = new AdminClientBuilder(new AdminClientConfig
            {
                BootstrapServers = lease.BootstrapServers,
            }).Build();

            await admin.DeleteTopicsAsync(topics).ConfigureAwait(false);
        }
        catch (DeleteTopicsException)
        {
            // Best-effort cleanup when topics are already deleted or broker is stopping.
        }
        catch (KafkaException)
        {
            // Best-effort cleanup when broker is unavailable during teardown.
        }
    }
}
