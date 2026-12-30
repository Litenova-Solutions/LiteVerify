namespace LiteVerify.Fixtures.Kafka.Host;

/// <summary>
///     Identifies the Kafka-compatible broker container image family started by <see cref="KafkaFixture" />.
/// </summary>
public enum KafkaBrokerKind
{
    /// <summary>
    ///     Starts a Redpanda container via <c>Testcontainers.Redpanda</c>.
    /// </summary>
    Redpanda = 0,

    /// <summary>
    ///     Starts a Confluent Platform Kafka container via <c>Testcontainers.Kafka</c>.
    /// </summary>
    Confluent = 1,
}
