using LiteVerify.Fixtures.Containers.Host;

namespace LiteVerify.Fixtures.Kafka.Host;

/// <summary>
///     Configuration controlling how <see cref="KafkaFixture" /> provisions and names Kafka-compatible broker resources.
/// </summary>
public sealed class KafkaHostOptions
{
    /// <summary>
    ///     Provisioning mode controlling external bootstrap server reuse versus managed container startup.
    ///     Defaults to <see cref="ContainerHostMode.Auto" />.
    /// </summary>
    public ContainerHostMode Mode { get; init; } = ContainerHostMode.Auto;

    /// <summary>
    ///     Broker container family used when starting a managed container.
    ///     Defaults to <see cref="KafkaBrokerKind.Redpanda" />.
    /// </summary>
    public KafkaBrokerKind BrokerKind { get; init; } = KafkaBrokerKind.Redpanda;

    /// <summary>
    ///     Default Redpanda container image tag used when <see cref="BrokerKind" /> is <see cref="KafkaBrokerKind.Redpanda" />.
    /// </summary>
    public string DefaultRedpandaImage { get; init; } = "docker.redpanda.com/redpandadata/redpanda:v24.3.7";

    /// <summary>
    ///     Default Confluent Platform Kafka container image tag used when <see cref="BrokerKind" /> is
    ///     <see cref="KafkaBrokerKind.Confluent" />.
    /// </summary>
    public string DefaultConfluentImage { get; init; } = "confluentinc/cp-kafka:7.5.12";

    /// <summary>
    ///     Short prefix prepended to generated topic and consumer group names.
    ///     Defaults to <c>"lv"</c>.
    /// </summary>
    public string ResourcePrefix { get; init; } = "lv";

    /// <summary>
    ///     Environment variable inspected in <see cref="ContainerHostMode.Auto" /> mode for an external bootstrap server list.
    ///     Defaults to <see cref="KafkaFixture.DefaultExternalEndpointEnvironmentVariable" />.
    /// </summary>
    public string ExternalEndpointEnvironmentVariable { get; init; } = KafkaFixture.DefaultExternalEndpointEnvironmentVariable;

    /// <summary>
    ///     Maximum time allowed for managed container startup.
    ///     Defaults to three minutes.
    /// </summary>
    public TimeSpan StartupTimeout { get; init; } = TimeSpan.FromMinutes(3);

    /// <summary>
    ///     Maximum time spent polling broker metadata during readiness warmup.
    ///     Defaults to 30 seconds.
    /// </summary>
    public TimeSpan WarmupTimeout { get; init; } = TimeSpan.FromSeconds(30);
}
