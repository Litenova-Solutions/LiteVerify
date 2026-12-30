using LiteVerify.Fixtures.Containers.Host;

namespace LiteVerify.Fixtures.SqlServer.Host;

/// <summary>
///     Configuration controlling how <see cref="SqlServerServer" /> provisions or connects to SQL Server.
/// </summary>
public sealed class SqlServerHostOptions
{
    /// <summary>
    ///     Provisioning mode controlling whether the session connects to an external SQL Server instance or starts a
    ///     managed container.
    /// </summary>
    public ContainerHostMode Mode { get; init; } = ContainerHostMode.Auto;

    /// <summary>
    ///     Default Docker image tag used when starting a managed SQL Server container.
    /// </summary>
    public string DefaultImage { get; init; } = "mcr.microsoft.com/mssql/server:2022-latest";

    /// <summary>
    ///     Environment variable inspected in <see cref="ContainerHostMode.Auto" /> mode to reuse a pre-started
    ///     external SQL Server instance.
    /// </summary>
    public string ExternalEndpointEnvironmentVariable { get; init; } = SqlServerServer.DefaultExternalEndpointEnvironmentVariable;

    /// <summary>
    ///     Maximum duration allowed for a managed SQL Server container to start and accept connections.
    /// </summary>
    public TimeSpan StartupTimeout { get; init; } = TimeSpan.FromMinutes(3);

    /// <summary>
    ///     Whether connection strings built by <see cref="SqlServerServer.BuildConnectionString" /> set
    ///     <c>TrustServerCertificate=True</c> to accept self-signed development and container certificates.
    /// </summary>
    public bool TrustServerCertificate { get; init; } = true;
}
