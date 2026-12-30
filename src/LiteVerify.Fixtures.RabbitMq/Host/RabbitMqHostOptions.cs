using LiteVerify.Fixtures.Containers.Host;

namespace LiteVerify.Fixtures.RabbitMq.Host;

/// <summary>
///     Configuration controlling how <see cref="RabbitMqFixture" /> provisions and names RabbitMQ resources.
/// </summary>
public sealed class RabbitMqHostOptions
{
    /// <summary>
    ///     Provisioning mode controlling external URL reuse versus managed container startup.
    /// </summary>
    public ContainerHostMode Mode { get; init; } = ContainerHostMode.Auto;

    /// <summary>
    ///     Default RabbitMQ Docker image tag used when starting a managed container.
    /// </summary>
    public string DefaultImage { get; init; } = "rabbitmq:4-management";

    /// <summary>
    ///     Username configured on the managed RabbitMQ container.
    /// </summary>
    public string Username { get; init; } = "guest";

    /// <summary>
    ///     Password configured on the managed RabbitMQ container.
    /// </summary>
    public string Password { get; init; } = "guest";

    /// <summary>
    ///     Short prefix prepended to generated per-lease queue, exchange, and routing-key identifiers.
    /// </summary>
    public string ResourcePrefix { get; init; } = "lv";

    /// <summary>
    ///     Environment variable inspected in <see cref="ContainerHostMode.Auto" /> mode for an external AMQP URL.
    /// </summary>
    public string ExternalEndpointEnvironmentVariable { get; init; } = RabbitMqFixture.DefaultExternalEndpointEnvironmentVariable;

    /// <summary>
    ///     Maximum time allowed for managed RabbitMQ container startup.
    /// </summary>
    public TimeSpan StartupTimeout { get; init; } = TimeSpan.FromMinutes(2);
}
