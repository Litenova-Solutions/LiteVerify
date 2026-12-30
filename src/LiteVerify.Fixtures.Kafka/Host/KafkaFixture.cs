using System.Diagnostics;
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
    ///     Timeout applied to topic deletion requests during lease cleanup.
    /// </summary>
    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    ///     Host configuration controlling broker family, image tags, timeouts, and naming.
    /// </summary>
    private readonly KafkaHostOptions _options;

    /// <summary>
    ///     Synchronizes creation and disposal of the cached session-scoped <see cref="IAdminClient" />.
    /// </summary>
    private readonly Lock _adminClientSync = new();

    /// <summary>
    ///     Cached session-scoped <see cref="IAdminClient" /> reused across warmup and lease cleanup.
    /// </summary>
    private IAdminClient? _adminClient;

    /// <summary>
    ///     Bootstrap servers string associated with <see cref="_adminClient" />.
    /// </summary>
    private string? _adminClientEndpoint;

    /// <summary>
    ///     Tracks whether <see cref="OnDisposingAsync" /> has run.
    /// </summary>
    private int _fixtureDisposed;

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
    /// <exception cref="TimeoutException">
    ///     Thrown when broker metadata cannot be retrieved before <see cref="KafkaHostOptions.WarmupTimeout" /> elapses.
    /// </exception>
    protected override async ValueTask WarmupAsync(string endpoint, CancellationToken cancellationToken)
    {
        var admin = GetOrCreateAdminClient(endpoint);
        if (admin is null)
        {
            return;
        }

        var startedAt = Stopwatch.GetTimestamp();
        var delay = TimeSpan.FromMilliseconds(50);
        var maxDelay = TimeSpan.FromMilliseconds(500);
        KafkaException? lastError = null;

        while (Stopwatch.GetElapsedTime(startedAt) < _options.WarmupTimeout)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                _ = admin.GetMetadata(TimeSpan.FromSeconds(5));
                return;
            }
            catch (KafkaException ex)
            {
                lastError = ex;
                var remaining = _options.WarmupTimeout - Stopwatch.GetElapsedTime(startedAt);
                if (remaining <= TimeSpan.Zero)
                {
                    break;
                }

                var wait = delay < remaining ? delay : remaining;
                await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
                var nextDelay = delay * 2;
                delay = nextDelay < maxDelay ? nextDelay : maxDelay;
            }
        }

        var message = $"Kafka broker at '{endpoint}' did not respond to metadata requests within {_options.WarmupTimeout}.";
        throw lastError is null ? new TimeoutException(message) : new TimeoutException(message, lastError);
    }

    /// <inheritdoc />
    protected override ValueTask OnDisposingAsync()
    {
        IAdminClient? adminClient = null;
        lock (_adminClientSync)
        {
            if (_fixtureDisposed == 0)
            {
                _fixtureDisposed = 1;
                adminClient = _adminClient;
                _adminClient = null;
                _adminClientEndpoint = null;
            }
        }

        adminClient?.Dispose();
        return ValueTask.CompletedTask;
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
    ///     Returns the cached <see cref="IAdminClient" /> for <paramref name="endpoint" />, creating it once per endpoint.
    /// </summary>
    private IAdminClient? GetOrCreateAdminClient(string endpoint)
    {
        lock (_adminClientSync)
        {
            if (_fixtureDisposed != 0)
            {
                return null;
            }

            if (_adminClient is not null &&
                string.Equals(_adminClientEndpoint, endpoint, StringComparison.Ordinal))
            {
                return _adminClient;
            }

            _adminClient?.Dispose();
            _adminClient = new AdminClientBuilder(new AdminClientConfig
            {
                BootstrapServers = endpoint,
            }).Build();
            _adminClientEndpoint = endpoint;
            return _adminClient;
        }
    }

    /// <summary>
    ///     Performs best-effort deletion of topics tracked through a released lease.
    /// </summary>
    /// <param name="lease">The lease being released.</param>
    /// <returns>Completes when best-effort topic deletion finishes.</returns>
    private async ValueTask CleanupLeaseAsync(KafkaLease lease)
    {
        var topics = lease.GetTrackedTopics();
        if (topics.Count == 0)
        {
            return;
        }

        var admin = GetOrCreateAdminClient(lease.BootstrapServers);
        if (admin is null)
        {
            return;
        }

        try
        {
            await admin.DeleteTopicsAsync(
                topics,
                new DeleteTopicsOptions
                {
                    RequestTimeout = CleanupTimeout,
                    OperationTimeout = CleanupTimeout,
                }).ConfigureAwait(false);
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
