using Confluent.Kafka;
using Confluent.Kafka.Admin;
using LiteVerify.Fixtures.Containers.Naming;

namespace LiteVerify.Fixtures.Kafka.Leases;

/// <summary>
///     Isolated Kafka or Redpanda lease exposing unique topic and consumer group names, topic creation,
///     and best-effort topic tracking for cleanup on disposal.
/// </summary>
public sealed class KafkaLease
{
    /// <summary>
    ///     Prefix used when generating additional topic and consumer group names.
    /// </summary>
    private readonly string _resourcePrefix;

    /// <summary>
    ///     Tracks topic names created or allocated through this lease for best-effort cleanup on disposal.
    /// </summary>
    private readonly HashSet<string> _trackedTopics = new(StringComparer.Ordinal);

    /// <summary>
    ///     Synchronizes access to <see cref="_trackedTopics" />.
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    ///     Creates a lease targeting <paramref name="bootstrapServers" /> with a pre-allocated topic and consumer group.
    /// </summary>
    /// <param name="bootstrapServers">The <c>host:port</c> bootstrap server list compatible with Confluent clients.</param>
    /// <param name="topicName">The unique default topic name allocated for this lease.</param>
    /// <param name="consumerGroupId">The unique default consumer group ID allocated for this lease.</param>
    /// <param name="resourcePrefix">Optional prefix used when generating additional identifiers.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when any required argument is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public KafkaLease(
        string bootstrapServers,
        string topicName,
        string consumerGroupId,
        string resourcePrefix = "lv")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bootstrapServers);
        ArgumentException.ThrowIfNullOrWhiteSpace(topicName);
        ArgumentException.ThrowIfNullOrWhiteSpace(consumerGroupId);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourcePrefix);

        BootstrapServers = bootstrapServers;
        TopicName = topicName;
        ConsumerGroupId = consumerGroupId;
        _resourcePrefix = resourcePrefix.Trim().ToLowerInvariant();
    }

    /// <summary>
    ///     Bootstrap server list in <c>host:port</c> format compatible with Confluent clients.
    /// </summary>
    public string BootstrapServers { get; }

    /// <summary>
    ///     Unique default topic name allocated for this lease.
    /// </summary>
    public string TopicName { get; }

    /// <summary>
    ///     Unique default consumer group ID allocated for this lease.
    /// </summary>
    public string ConsumerGroupId { get; }

    /// <summary>
    ///     Records <paramref name="topicName" /> for best-effort deletion when this lease is disposed.
    /// </summary>
    /// <param name="topicName">The topic name to track.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="topicName" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public void TrackTopic(string topicName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topicName);
        lock (_sync)
        {
            _trackedTopics.Add(topicName);
        }
    }

    /// <summary>
    ///     Returns a point-in-time snapshot of topic names tracked for best-effort cleanup.
    /// </summary>
    /// <returns>A read-only list of tracked topic names.</returns>
    public IReadOnlyList<string> GetTrackedTopics()
    {
        lock (_sync)
        {
            return [.. _trackedTopics];
        }
    }

    /// <summary>
    ///     Generates a unique topic name prefixed with the lease's resource prefix and tracks it for cleanup.
    /// </summary>
    /// <param name="suffix">Optional descriptive label inserted before the random identifier segment.</param>
    /// <returns>A unique lowercase topic name.</returns>
    public string NextTopicName(string? suffix = null)
    {
        var prefix = string.IsNullOrWhiteSpace(suffix)
            ? $"{_resourcePrefix}-topic"
            : $"{_resourcePrefix}-topic-{suffix.Trim()}";
        var topicName = LeaseIdentifier.Next(prefix);
        TrackTopic(topicName);
        return topicName;
    }

    /// <summary>
    ///     Generates a unique consumer group ID prefixed with the lease's resource prefix.
    /// </summary>
    /// <param name="suffix">Optional descriptive label inserted before the random identifier segment.</param>
    /// <returns>A unique lowercase consumer group ID.</returns>
    public string NextConsumerGroupId(string? suffix = null)
    {
        var prefix = string.IsNullOrWhiteSpace(suffix)
            ? $"{_resourcePrefix}-group"
            : $"{_resourcePrefix}-group-{suffix.Trim()}";
        return LeaseIdentifier.Next(prefix);
    }

    /// <summary>
    ///     Creates a topic on the shared broker using <see cref="AdminClientBuilder" />, tolerating
    ///     <see cref="ErrorCode.TopicAlreadyExists" />, and tracks it for cleanup.
    /// </summary>
    /// <param name="topicName">Optional topic name; defaults to <see cref="TopicName" />.</param>
    /// <param name="numPartitions">Number of partitions for the topic.</param>
    /// <param name="replicationFactor">Replication factor for the topic.</param>
    /// <param name="cancellationToken">Cancels waiting for topic creation.</param>
    /// <returns>The created or existing topic name.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="numPartitions" /> or <paramref name="replicationFactor" /> is less than or equal to zero.
    /// </exception>
    public async Task<string> CreateTopicAsync(
        string? topicName = null,
        int numPartitions = 1,
        short replicationFactor = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(numPartitions, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(replicationFactor, (short)0);

        var resolvedTopic = string.IsNullOrWhiteSpace(topicName) ? TopicName : topicName;
        using var admin = new AdminClientBuilder(new AdminClientConfig
        {
            BootstrapServers = BootstrapServers,
        }).Build();

        try
        {
            await admin.CreateTopicsAsync(
            [
                new TopicSpecification
                {
                    Name = resolvedTopic,
                    NumPartitions = numPartitions,
                    ReplicationFactor = replicationFactor,
                },
            ]).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (CreateTopicsException ex) when (ex.Results.All(result => result.Error.Code == ErrorCode.TopicAlreadyExists))
        {
            // Topic already exists on the broker.
        }

        TrackTopic(resolvedTopic);
        return resolvedTopic;
    }
}
