using LiteVerify.Fixtures.Containers.Host;

namespace LiteVerify.Fixtures.MySql.Host;

/// <summary>
///     Configuration for the single shared MySQL server reused across a LiteVerify verification session.
/// </summary>
public sealed class MySqlHostOptions
{
    /// <summary>
    ///     How the shared MySQL server is provisioned. Defaults to <see cref="ContainerHostMode.Auto" />.
    /// </summary>
    public ContainerHostMode Mode { get; init; } = ContainerHostMode.Auto;

    /// <summary>
    ///     Default container image tag used when starting a managed MySQL container.
    /// </summary>
    public string DefaultImage { get; init; } = "mysql:8.4";

    /// <summary>
    ///     Default database name configured on managed MySQL containers.
    /// </summary>
    public string DefaultDatabase { get; init; } = "liteverify_tests";

    /// <summary>
    ///     Administrative username configured on managed MySQL containers so database creation and teardown succeed.
    /// </summary>
    public string Username { get; init; } = "root";

    /// <summary>
    ///     Password configured on managed MySQL containers for <see cref="Username" />.
    /// </summary>
    public string Password { get; init; } = "liteverify_root_pw";

    /// <summary>
    ///     Environment variable inspected in <see cref="ContainerHostMode.Auto" /> mode for an external MySQL connection string.
    /// </summary>
    public string ExternalEndpointEnvironmentVariable { get; init; } = MySqlServer.DefaultExternalEndpointEnvironmentVariable;

    /// <summary>
    ///     Maximum wait duration allowed for a managed MySQL container to start and become ready.
    /// </summary>
    public TimeSpan StartupTimeout { get; init; } = TimeSpan.FromMinutes(3);

    /// <summary>
    ///     MySQL <c>max_connections</c> limit applied to managed containers for high-concurrency verification runs.
    /// </summary>
    public int MaxConnections { get; init; } = 500;

    /// <summary>
    ///     Whether managed local MySQL containers require TLS on generated lease connection strings (defaults to
    ///     <see langword="false" /> for faster local loopback connections; external servers keep their configured URL).
    /// </summary>
    public bool UseSsl { get; init; }
}
