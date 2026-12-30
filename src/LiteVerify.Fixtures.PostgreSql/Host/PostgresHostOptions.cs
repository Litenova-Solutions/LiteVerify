using LiteVerify.Fixtures.Containers.Host;

namespace LiteVerify.Fixtures.PostgreSql.Host;

/// <summary>
///     Configuration controlling the shared PostgreSQL 18 verification host and cloning strategy.
/// </summary>
public sealed class PostgresHostOptions
{
    /// <summary>
    ///     Provisioning mode controlling whether the session connects to an external PostgreSQL server or starts a
    ///     managed container.
    /// </summary>
    /// <value>Defaults to <see cref="ContainerHostMode.Auto" />.</value>
    public ContainerHostMode Mode { get; init; } = ContainerHostMode.Auto;

    /// <summary>
    ///     Whether container mode mounts <c>/var/lib/postgresql</c> on RAM-backed <c>tmpfs</c>.
    /// </summary>
    /// <value>Defaults to <see langword="true" />.</value>
    public bool UseTmpfs { get; init; } = true;

    /// <summary>
    ///     Whether database cloning uses PostgreSQL 18 <c>STRATEGY = FILE_COPY</c>.
    /// </summary>
    /// <value>Defaults to <see langword="true" />.</value>
    public bool UseFileCopyStrategy { get; init; } = true;

    /// <summary>
    ///     PostgreSQL <c>max_connections</c> parameter for managed containers.
    /// </summary>
    /// <value>Defaults to <c>500</c>.</value>
    public int MaxConnections { get; init; } = 500;

    /// <summary>
    ///     PostgreSQL <c>shared_buffers</c> parameter for managed containers.
    /// </summary>
    /// <value>Defaults to <c>256MB</c>.</value>
    public string SharedBuffers { get; init; } = "256MB";

    /// <summary>
    ///     Default Docker image tag when <see cref="ContainerHostMode.Auto" /> falls back to a container.
    /// </summary>
    /// <value>Defaults to <c>postgres:18-alpine</c>.</value>
    public string DefaultImage { get; init; } = "postgres:18-alpine";

    /// <summary>
    ///     Optional environment variable inspected in <see cref="ContainerHostMode.Auto" /> mode to reuse a pre-started
    ///     PostgreSQL server.
    /// </summary>
    /// <value>
    ///     Defaults to <see langword="null" />, which falls back to
    ///     <see cref="PostgresHost.DefaultExternalEndpointEnvironmentVariable" />.
    /// </value>
    public string? ExternalEndpointEnvironmentVariable { get; init; }

    /// <summary>
    ///     Maximum duration allowed for a managed PostgreSQL container to start and accept connections.
    /// </summary>
    /// <value>Defaults to 3 minutes. <see cref="TimeSpan.Zero" /> disables the host timeout.</value>
    public TimeSpan StartupTimeout { get; init; } = TimeSpan.FromMinutes(3);
}
