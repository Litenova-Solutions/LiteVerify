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
    ///     Initializes a new instance of the <see cref="KafkaFixture" /> class.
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
    /// <returns>A task representing cleanup completion.</returns>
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
