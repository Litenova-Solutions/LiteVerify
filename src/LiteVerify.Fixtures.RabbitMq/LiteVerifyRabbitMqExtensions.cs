using LiteVerify.Fixtures.RabbitMq.Host;
using LiteVerify.Fixtures.RabbitMq.Leases;

namespace LiteVerify.Fixtures.RabbitMq;

/// <summary>
///     Builder extensions registering <see cref="RabbitMqFixture" /> into <see cref="LiteVerifyBuilder" />.
/// </summary>
public static class LiteVerifyRabbitMqExtensions
{
    /// <summary>
    ///     Registers a session-shared <see cref="RabbitMqFixture" /> leasing isolated <see cref="RabbitMqLease" />
    ///     instances for each test.
    /// </summary>
    /// <param name="builder">The verification builder.</param>
    /// <param name="options">Optional RabbitMQ host options.</param>
    /// <returns>The same builder instance.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="builder" /> is <see langword="null" />.
    /// </exception>
    public static LiteVerifyBuilder UseRabbitMq(
        this LiteVerifyBuilder builder,
        RabbitMqHostOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.RegisterFixture<RabbitMqFixture, RabbitMqLease>(() => new RabbitMqFixture(options));
        return builder;
    }
}
