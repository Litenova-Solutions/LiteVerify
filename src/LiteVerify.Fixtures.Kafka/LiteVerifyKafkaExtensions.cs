using LiteVerify.Fixtures.Kafka.Host;
using LiteVerify.Fixtures.Kafka.Leases;

namespace LiteVerify.Fixtures.Kafka;

/// <summary>
///     Builder extensions wiring a shared <see cref="KafkaFixture" /> into <see cref="LiteVerifyBuilder" />.
/// </summary>
public static class LiteVerifyKafkaExtensions
{
    /// <summary>
    ///     Registers a session-shared <see cref="KafkaFixture" /> producing isolated <see cref="KafkaLease" />
    ///     instances for tests declaring <c>[UseFixture&lt;KafkaFixture&gt;]</c>.
    /// </summary>
    /// <param name="builder">The verification builder.</param>
    /// <param name="options">Optional Kafka host options.</param>
    /// <returns>The same builder instance.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="builder" /> is <see langword="null" />.
    /// </exception>
    public static LiteVerifyBuilder UseKafka(
        this LiteVerifyBuilder builder,
        KafkaHostOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.RegisterFixture<KafkaFixture, KafkaLease>(() => new KafkaFixture(options));
        return builder;
    }
}
