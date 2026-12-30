namespace LiteVerify.Fixtures.PostgreSql.Host;

/// <summary>
///     Configuration controlling the shared PostgreSQL 18 verification server and cloning strategy.
/// </summary>
public sealed class PostgresHostOptions
{
    /// <summary>
    ///     Server provisioning mode.
    /// </summary>
    public PostgresHostMode Mode { get; init; } = PostgresHostMode.Auto;

    /// <summary>
    ///     Whether container mode mounts <c>/var/lib/postgresql</c> on RAM-backed <c>tmpfs</c>.
    /// </summary>
    public bool UseTmpfs { get; init; } = true;

    /// <summary>
    ///     Whether database cloning uses PostgreSQL 18 <c>STRATEGY = FILE_COPY</c>.
    /// </summary>
    public bool UseFileCopyStrategy { get; init; } = true;

    /// <summary>
    ///     PostgreSQL <c>max_connections</c> parameter for managed containers.
    /// </summary>
    public int MaxConnections { get; init; } = 500;

    /// <summary>
    ///     PostgreSQL <c>shared_buffers</c> parameter for managed containers.
    /// </summary>
    public string SharedBuffers { get; init; } = "256MB";

    /// <summary>
    ///     Default Docker image tag when <see cref="PostgresHostMode.Auto" /> falls back to a container.
    /// </summary>
    public string DefaultImage { get; init; } = "postgres:18-alpine";

    /// <summary>
    ///     Environment variable inspected in <see cref="PostgresHostMode.Auto" /> mode to reuse a pre-started
    ///     PostgreSQL server.
    /// </summary>
    public string ExternalEndpointEnvironmentVariable { get; init; } = PostgresServer.ExternalUrlEnvironmentVariable;
}
