using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Containers.Host;
using LiteVerify.Fixtures.Containers.Naming;
using LiteVerify.Fixtures.RabbitMq.Leases;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;
using Testcontainers.RabbitMq;

namespace LiteVerify.Fixtures.RabbitMq.Host;

/// <summary>
///     Session-shared RabbitMQ 4 container fixture leasing unique queue, exchange, and routing-key prefixes per test.
/// </summary>
/// <remarks>
///     <para>
///         Inherits thread-safe lazy startup and disposal from <see cref="ContainerFixture{TContainer, TState}" />: one
///         broker container is shared across the verification session and stopped when the fixture is disposed.
///     </para>
///     <para>
///         In <see cref="ContainerHostMode.Auto" /> mode, setting <see cref="DefaultExternalEndpointEnvironmentVariable" />
///         (<c>LITEVERIFY_RABBITMQ_URL</c>) connects to an external broker and leaves it running at teardown.
///     </para>
///     <para>
///         Queues and exchanges created through <see cref="RabbitMqLease.QueueName" />,
///         <see cref="RabbitMqLease.ExchangeName" />, <see cref="RabbitMqLease.TrackQueue" />, or
///         <see cref="RabbitMqLease.TrackExchange" /> are deleted on a best-effort basis when each lease is disposed.
///         RabbitMQ 4 uses durable classic or quorum queues by default when clients omit durability options.
///     </para>
///     <para>
///         Managed container mode depends on Testcontainers and <c>RabbitMQ.Client</c>, so this package targets JIT
///         execution hosts rather than NativeAOT.
///     </para>
/// </remarks>
/// <example>
///     <code>
///     builder.UseRabbitMq(new RabbitMqHostOptions { ResourcePrefix = "orders" });
///
///     // Inside a test receiving FixtureLease&lt;RabbitMqLease&gt;:
///     var queue = lease.State.QueueName("created");
///     var exchange = lease.State.ExchangeName("events");
///     await using var connection = await lease.State.CreateConnectionAsync(cancellationToken: ct);
///     </code>
/// </example>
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
    ///     Serializes creation and disposal of the cached session-scoped cleanup connection.
    /// </summary>
    private readonly SemaphoreSlim _cleanupConnectionGate = new(1, 1);

    /// <summary>
    ///     Cached session-scoped AMQP connection reused across lease teardowns.
    /// </summary>
    private IConnection? _cleanupConnection;

    /// <summary>
    ///     Tracks whether <see cref="OnDisposingAsync" /> has started.
    /// </summary>
    private int _fixtureDisposed;

    /// <summary>
    ///     Creates a RabbitMQ fixture with optional host configuration and Docker availability probe overrides.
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
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="container" /> is <see langword="null" />.
    /// </exception>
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

    /// <inheritdoc />
    protected override async ValueTask OnDisposingAsync()
    {
        if (Interlocked.Exchange(ref _fixtureDisposed, 1) == 0)
        {
            await DisposeCleanupConnectionAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Performs best-effort cleanup of queues and exchanges tracked by a released lease.
    /// </summary>
    /// <param name="lease">The lease being released.</param>
    /// <returns>Completes when best-effort deletion finishes.</returns>
    private async ValueTask CleanupLeaseAsync(RabbitMqLease lease)
    {
        var queues = lease.GetTrackedQueues();
        var exchanges = lease.GetTrackedExchanges();
        if (queues.Count == 0 && exchanges.Count == 0)
        {
            return;
        }

        IChannel? channel = null;
        try
        {
            var connection = await GetOrCreateCleanupConnectionAsync(lease).ConfigureAwait(false);
            if (connection is null)
            {
                return;
            }

            foreach (var queue in queues)
            {
                channel = await DeleteResourceAsync(
                    connection,
                    channel,
                    ch => ch.QueueDeleteAsync(queue, ifUnused: false, ifEmpty: false)).ConfigureAwait(false);
            }

            foreach (var exchange in exchanges)
            {
                channel = await DeleteResourceAsync(
                    connection,
                    channel,
                    ch => ch.ExchangeDeleteAsync(exchange, ifUnused: false)).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is BrokerUnreachableException or AlreadyClosedException or IOException)
        {
            // Broker is already shutting down or unreachable during teardown.
        }
        finally
        {
            if (channel is not null)
            {
                await DisposeChannelQuietlyAsync(channel).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    ///     Returns the open session-scoped cleanup connection, opening or replacing it when closed.
    /// </summary>
    private async ValueTask<IConnection?> GetOrCreateCleanupConnectionAsync(RabbitMqLease lease)
    {
        if (Volatile.Read(ref _fixtureDisposed) != 0)
        {
            return null;
        }

        var existing = Volatile.Read(ref _cleanupConnection);
        if (existing is { IsOpen: true })
        {
            return existing;
        }

        await _cleanupConnectionGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _fixtureDisposed) != 0)
            {
                return null;
            }

            if (_cleanupConnection is { IsOpen: true })
            {
                return _cleanupConnection;
            }

            if (_cleanupConnection is not null)
            {
                await DisposeConnectionQuietlyAsync(_cleanupConnection).ConfigureAwait(false);
                _cleanupConnection = null;
            }

            var connection = await lease.CreateConnectionAsync("LiteVerify.RabbitMq.Cleanup")
                .ConfigureAwait(false);
            _cleanupConnection = connection;
            return connection;
        }
        finally
        {
            _cleanupConnectionGate.Release();
        }
    }

    /// <summary>
    ///     Disposes the cached cleanup connection if one has been created.
    /// </summary>
    private async ValueTask DisposeCleanupConnectionAsync()
    {
        IConnection? connection;
        await _cleanupConnectionGate.WaitAsync().ConfigureAwait(false);
        try
        {
            connection = _cleanupConnection;
            _cleanupConnection = null;
        }
        finally
        {
            _cleanupConnectionGate.Release();
        }

        if (connection is not null)
        {
            await DisposeConnectionQuietlyAsync(connection).ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Executes a single delete operation, discarding the channel when AMQP closes it on error.
    /// </summary>
    private static async ValueTask<IChannel?> DeleteResourceAsync(
        IConnection connection,
        IChannel? channel,
        Func<IChannel, Task> deleteAction)
    {
        if (channel is not { IsOpen: true })
        {
            if (channel is not null)
            {
                await DisposeChannelQuietlyAsync(channel).ConfigureAwait(false);
            }

            channel = await connection.CreateChannelAsync().ConfigureAwait(false);
        }

        try
        {
            await deleteAction(channel).ConfigureAwait(false);
            return channel;
        }
        catch (Exception ex) when (ex is OperationInterruptedException or AlreadyClosedException)
        {
            // AMQP 0-9-1 closes the channel on resource-delete errors such as NOT_FOUND.
            // Discard it so the next iteration opens a fresh channel for remaining resources.
            await DisposeChannelQuietlyAsync(channel).ConfigureAwait(false);
            return null;
        }
    }

    private static async ValueTask DisposeChannelQuietlyAsync(IChannel channel)
    {
        try
        {
            await channel.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is BrokerUnreachableException or AlreadyClosedException or IOException)
        {
            // Channel or broker may already be closed during teardown.
        }
    }

    private static async ValueTask DisposeConnectionQuietlyAsync(IConnection connection)
    {
        try
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is BrokerUnreachableException or AlreadyClosedException or IOException)
        {
            // Broker may already be shutting down during fixture disposal.
        }
    }
}
