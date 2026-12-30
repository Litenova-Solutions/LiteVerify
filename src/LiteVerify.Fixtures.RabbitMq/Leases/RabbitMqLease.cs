using RabbitMQ.Client;

namespace LiteVerify.Fixtures.RabbitMq.Leases;

/// <summary>
///     Isolated RabbitMQ lease exposing unique queue, exchange, and routing-key names with thread-safe cleanup tracking.
/// </summary>
public sealed class RabbitMqLease
{
    /// <summary>
    ///     Parsed AMQP connection URI for the shared broker.
    /// </summary>
    private readonly Uri _connectionUri;

    /// <summary>
    ///     Synchronizes access to the tracked topology sets.
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    ///     Unique queue names tracked for best-effort deletion on lease disposal.
    /// </summary>
    private readonly HashSet<string> _trackedQueues = new(StringComparer.Ordinal);

    /// <summary>
    ///     Unique exchange names tracked for best-effort deletion on lease disposal.
    /// </summary>
    private readonly HashSet<string> _trackedExchanges = new(StringComparer.Ordinal);

    /// <summary>
    ///     Creates a lease backed by <paramref name="connectionString" /> and isolated under <paramref name="prefix" />.
    /// </summary>
    /// <param name="connectionString">The AMQP connection string for the shared RabbitMQ broker.</param>
    /// <param name="prefix">The unique topology prefix allocated for this lease.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="connectionString" /> or <paramref name="prefix" /> is <see langword="null" />,
    ///     empty, or whitespace.
    /// </exception>
    /// <exception cref="UriFormatException">
    ///     Thrown when <paramref name="connectionString" /> is not a valid absolute URI.
    /// </exception>
    public RabbitMqLease(string connectionString, string prefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);

        ConnectionString = connectionString;
        _connectionUri = new Uri(connectionString);
        Prefix = prefix;
    }

    /// <summary>
    ///     AMQP connection string for the shared RabbitMQ broker.
    /// </summary>
    public string ConnectionString { get; }

    /// <summary>
    ///     Parsed AMQP connection URI for the shared RabbitMQ broker.
    /// </summary>
    public Uri ConnectionUri => _connectionUri;

    /// <summary>
    ///     Unique prefix isolating this lease's queues, exchanges, and routing keys.
    /// </summary>
    public string Prefix { get; }

    /// <summary>
    ///     Builds a lease-scoped queue name and tracks it for best-effort deletion on lease disposal.
    /// </summary>
    /// <param name="suffix">Short queue suffix appended after <see cref="Prefix" /> (defaults to <c>queue</c>).</param>
    /// <returns>The tracked queue name in the form <c>{Prefix}-{suffix}</c>.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="suffix" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public string QueueName(string suffix = "queue")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(suffix);
        var name = $"{Prefix}-{suffix.Trim()}";
        TrackQueue(name);
        return name;
    }

    /// <summary>
    ///     Builds a lease-scoped exchange name and tracks it for best-effort deletion on lease disposal.
    /// </summary>
    /// <param name="suffix">Short exchange suffix appended after <see cref="Prefix" /> (defaults to <c>exchange</c>).</param>
    /// <returns>The tracked exchange name in the form <c>{Prefix}-{suffix}</c>.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="suffix" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public string ExchangeName(string suffix = "exchange")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(suffix);
        var name = $"{Prefix}-{suffix.Trim()}";
        TrackExchange(name);
        return name;
    }

    /// <summary>
    ///     Builds a lease-scoped routing key in the form <c>{Prefix}.{suffix}</c>.
    /// </summary>
    /// <param name="suffix">Short routing-key suffix appended after <see cref="Prefix" /> (defaults to <c>key</c>).</param>
    /// <returns>The scoped routing key.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="suffix" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public string RoutingKey(string suffix = "key")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(suffix);
        return $"{Prefix}.{suffix.Trim()}";
    }

    /// <summary>
    ///     Tracks a queue name for best-effort deletion when the lease is disposed.
    /// </summary>
    /// <param name="queueName">The queue name to track.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="queueName" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public void TrackQueue(string queueName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queueName);
        lock (_sync)
        {
            _trackedQueues.Add(queueName);
        }
    }

    /// <summary>
    ///     Tracks an exchange name for best-effort deletion when the lease is disposed.
    /// </summary>
    /// <param name="exchangeName">The exchange name to track.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="exchangeName" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public void TrackExchange(string exchangeName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exchangeName);
        lock (_sync)
        {
            _trackedExchanges.Add(exchangeName);
        }
    }

    /// <summary>
    ///     Opens a new AMQP connection against the shared RabbitMQ broker.
    /// </summary>
    /// <param name="clientProvidedName">Optional client name for broker diagnostics.</param>
    /// <param name="cancellationToken">Cancels connection creation.</param>
    /// <returns>An open <see cref="IConnection" />.</returns>
    public async Task<IConnection> CreateConnectionAsync(
        string? clientProvidedName = null,
        CancellationToken cancellationToken = default)
    {
        var factory = new ConnectionFactory
        {
            Uri = _connectionUri,
            ClientProvidedName = clientProvidedName ?? $"LiteVerify.RabbitMq.{Prefix}",
        };

        return await factory.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Returns a snapshot of all unique queues tracked by this lease.
    /// </summary>
    /// <returns>A read-only list of tracked queue names.</returns>
    public IReadOnlyList<string> GetTrackedQueues()
    {
        lock (_sync)
        {
            return [.. _trackedQueues];
        }
    }

    /// <summary>
    ///     Returns a snapshot of all unique exchanges tracked by this lease.
    /// </summary>
    /// <returns>A read-only list of tracked exchange names.</returns>
    public IReadOnlyList<string> GetTrackedExchanges()
    {
        lock (_sync)
        {
            return [.. _trackedExchanges];
        }
    }
}
