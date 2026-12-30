using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Containers.Host;
using LiteVerify.Fixtures.Containers.Naming;
using LiteVerify.Fixtures.RabbitMq.Leases;
using RabbitMQ.Client.Exceptions;
using Testcontainers.RabbitMq;

namespace LiteVerify.Fixtures.RabbitMq.Host;

/// <summary>
///     Session-shared RabbitMQ container fixture leasing unique queue, exchange, and routing-key prefixes per test.
/// </summary>
public sealed class RabbitMqFixture : ContainerFixture<RabbitMqContainer, RabbitMqLease>
{
    /// <summary>
    ///     Default environment variable name inspected in <see cref="ContainerHostMode.Auto" /> mode for an external AMQP URL.
    /// </summary>
    public const string DefaultExternalEndpointEnvironmentVariable = "LITEVERIFY_RABBITMQ_URL";

    /// <summary>
    ///     Host options controlling image, credentials, prefix, timeout, and external URL resolution.
    /// </summary>
    private readonly RabbitMqHostOptions _options;

    /// <summary>
    ///     Initializes a new instance of the <see cref="RabbitMqFixture" /> class.
    /// </summary>
    /// <param name="options">Optional RabbitMQ host options.</param>
    /// <param name="availabilityProbe">
    ///     Optional Docker availability probe override (defaults to <see cref="DockerAvailabilityProbe.Default" />).
    /// </param>
    public RabbitMqFixture(
        RabbitMqHostOptions? options = null,
        DockerAvailabilityProbe? availabilityProbe = null)
        : base(availabilityProbe)
    {
        _options = options ?? new RabbitMqHostOptions();
    }

    /// <inheritdoc />
    protected override ContainerHostMode HostMode => _options.Mode;

    /// <inheritdoc />
    protected override string? ExternalEndpointEnvironmentVariable => _options.ExternalEndpointEnvironmentVariable;

    /// <inheritdoc />
    protected override TimeSpan StartupTimeout => _options.StartupTimeout;

    /// <inheritdoc />
    protected override RabbitMqContainer BuildContainer(string? imageOverride)
    {
        var image = imageOverride ?? _options.DefaultImage;
        return new RabbitMqBuilder(image)
            .WithUsername(_options.Username)
            .WithPassword(_options.Password)
            .Build();
    }

    /// <inheritdoc />
    protected override string ResolveManagedEndpoint(RabbitMqContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return container.GetConnectionString();
    }

    /// <inheritdoc />
    protected override ValueTask<FixtureLease<RabbitMqLease>> AcquireLeaseAsync(
        string endpoint,
        IsolationMode isolation,
        CancellationToken cancellationToken)
    {
        var prefix = LeaseIdentifier.Next(_options.ResourcePrefix, separator: '-', suffixLength: 12, maxLength: 24);
        var lease = new RabbitMqLease(endpoint, prefix);

        return ValueTask.FromResult(new FixtureLease<RabbitMqLease>(
            lease,
            IsolationMode.IsolatedInstance,
            () => CleanupLeaseAsync(lease)));
    }

    /// <summary>
    ///     Performs best-effort cleanup of queues and exchanges tracked by a released lease.
    /// </summary>
    /// <param name="lease">The lease being released.</param>
    /// <returns>A task representing cleanup completion.</returns>
    private static async ValueTask CleanupLeaseAsync(RabbitMqLease lease)
    {
        var queues = lease.GetTrackedQueues();
        var exchanges = lease.GetTrackedExchanges();
        if (queues.Count == 0 && exchanges.Count == 0)
        {
            return;
        }

        try
        {
            var connection = await lease.CreateConnectionAsync("LiteVerify.RabbitMq.Cleanup")
                .ConfigureAwait(false);
            await using (connection.ConfigureAwait(false))
            {
                var channel = await connection.CreateChannelAsync().ConfigureAwait(false);
                await using (channel.ConfigureAwait(false))
                {
                    foreach (var queue in queues)
                    {
                        try
                        {
                            await channel.QueueDeleteAsync(queue, ifUnused: false, ifEmpty: false)
                                .ConfigureAwait(false);
                        }
                        catch (OperationInterruptedException)
                        {
                            // Queue may never have been declared or may already have been deleted.
                        }
                    }

                    foreach (var exchange in exchanges)
                    {
                        try
                        {
                            await channel.ExchangeDeleteAsync(exchange, ifUnused: false)
                                .ConfigureAwait(false);
                        }
                        catch (OperationInterruptedException)
                        {
                            // Exchange may never have been declared or may already have been deleted.
                        }
                    }
                }
            }
        }
        catch (BrokerUnreachableException)
        {
            // Broker is already shutting down or unreachable during teardown.
        }
    }
}
