using LiteVerify.Fixtures.Containers;
using LiteVerify.Fixtures.Containers.Host;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace LiteVerify.Fixtures.SqlServer.Host;

/// <summary>
///     Thread-safe single shared SQL Server host reused across every template and lease in a verification session.
/// </summary>
/// <remarks>
///     <para>
///         In <see cref="ContainerHostMode.Auto" /> mode, startup connects to the configured external endpoint
///         environment variable (<see cref="DefaultExternalEndpointEnvironmentVariable" /> by default) when set;
///         otherwise it launches one managed SQL Server container. Disposing the host stops and removes any container
///         it started while leaving external servers untouched.
///     </para>
///     <para>
///         Managed container mode depends on Testcontainers, so this package targets JIT execution hosts rather than
///         NativeAOT.
///     </para>
/// </remarks>
public sealed class SqlServerHost : SharedContainerHost<MsSqlContainer>
{
    /// <summary>
    ///     Default environment variable allowing runs to reuse a pre-started SQL Server instance with zero container startup.
    /// </summary>
    public const string DefaultExternalEndpointEnvironmentVariable = "LITEVERIFY_SQLSERVER_URL";

    /// <summary>
    ///     Creates a shared SQL Server host configured by <paramref name="options" />.
    /// </summary>
    /// <param name="options">The host options.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="options" /> is <see langword="null" />.
    /// </exception>
    public SqlServerHost(SqlServerHostOptions options)
        : base(
            (options ?? throw new ArgumentNullException(nameof(options))).Mode,
            options.ExternalEndpointEnvironmentVariable,
            DefaultExternalEndpointEnvironmentVariable,
            options.StartupTimeout)
    {
        Options = options;
    }

    /// <summary>
    ///     Configured host options.
    /// </summary>
    public SqlServerHostOptions Options { get; }

    /// <summary>
    ///     Connection string targeting the <c>master</c> maintenance database.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="SharedContainerHost{TContainer}.EnsureStartedAsync" /> has not completed yet.
    /// </exception>
    public string MaintenanceConnectionString => BuildConnectionString("master");

    /// <summary>
    ///     Builds and caches a connection string targeting <paramref name="databaseName" /> on this host.
    /// </summary>
    /// <param name="databaseName">The target database name.</param>
    /// <returns>The database connection string.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="databaseName" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="SharedContainerHost{TContainer}.EnsureStartedAsync" /> has not completed yet.
    /// </exception>
    public string BuildConnectionString(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return GetOrAddConnectionString(
            databaseName,
            name =>
            {
                var builder = new SqlConnectionStringBuilder(BaseEndpoint)
                {
                    InitialCatalog = name,
                };

                if (Options.TrustServerCertificate)
                {
                    builder.TrustServerCertificate = true;
                }

                return builder.ConnectionString;
            });
    }

    /// <inheritdoc />
    protected override MsSqlContainer CreateContainer()
    {
        var image = Options.Mode.ResolveImage(Options.DefaultImage);
        return new MsSqlBuilder(image).Build();
    }

    /// <inheritdoc />
    protected override string ResolveContainerEndpoint(MsSqlContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return container.GetConnectionString();
    }
}
