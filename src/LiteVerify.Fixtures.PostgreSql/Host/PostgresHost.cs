using LiteVerify.Fixtures.Containers;
using LiteVerify.Fixtures.Containers.Host;
using Npgsql;
using Testcontainers.PostgreSql;

namespace LiteVerify.Fixtures.PostgreSql.Host;

/// <summary>
///     Thread-safe single shared PostgreSQL 18 host reused across every template and lease in a verification session.
/// </summary>
/// <remarks>
///     <para>
///         In <see cref="ContainerHostMode.Auto" /> mode, startup connects to the configured external endpoint
///         environment variable (<see cref="DefaultExternalEndpointEnvironmentVariable" /> by default) when set;
///         otherwise it launches one shared <c>postgres:18-alpine</c> container tuned for test workloads
///         (<c>fsync=off</c>, <c>synchronous_commit=off</c>, <c>full_page_writes=off</c>, optional <c>tmpfs</c> data
///         mount). Disposing the host stops and removes any container it started while leaving external servers untouched.
///     </para>
///     <para>
///         Managed container mode depends on Testcontainers, so this package targets JIT execution hosts rather than
///         NativeAOT.
///     </para>
/// </remarks>
public sealed class PostgresHost : SharedContainerHost<PostgreSqlContainer>
{
    /// <summary>
    ///     Default environment variable allowing runs to reuse a pre-started local PostgreSQL 18 server with zero container startup.
    /// </summary>
    public const string DefaultExternalEndpointEnvironmentVariable = "LITEVERIFY_POSTGRES_URL";

    private const string MaintenanceDatabaseName = "postgres";

    /// <summary>
    ///     Creates a shared PostgreSQL 18 host configured by <paramref name="options" />.
    /// </summary>
    /// <param name="options">The host options.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="options" /> is <see langword="null" />.
    /// </exception>
    public PostgresHost(PostgresHostOptions options)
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
    public PostgresHostOptions Options { get; }

    /// <summary>
    ///     Connection string targeting the <c>postgres</c> maintenance database.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="SharedContainerHost{TContainer}.EnsureStartedAsync" /> has not completed yet.
    /// </exception>
    public string MaintenanceConnectionString => BuildConnectionString(MaintenanceDatabaseName);

    /// <summary>
    ///     Builds and caches a connection string targeting <paramref name="databaseName" /> on this host.
    /// </summary>
    /// <param name="databaseName">The target database name.</param>
    /// <returns>The memoized database connection string.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="databaseName" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="SharedContainerHost{TContainer}.EnsureStartedAsync" /> has not completed yet.
    /// </exception>
    public string BuildConnectionString(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        var baseEndpoint = BaseEndpoint;
        return GetOrAddConnectionString(
            databaseName,
            db => new NpgsqlConnectionStringBuilder(baseEndpoint) { Database = db }.ConnectionString);
    }

    /// <inheritdoc />
    protected override PostgreSqlContainer CreateContainer()
    {
        var image = Options.Mode.ResolveImage(Options.DefaultImage);
        var builder = new PostgreSqlBuilder(image)
            .WithDatabase(MaintenanceDatabaseName)
            .WithUsername("postgres")
            .WithPassword("postgres")
            .WithCommand(
            [
                "-c", "fsync=off",
                "-c", "synchronous_commit=off",
                "-c", "full_page_writes=off",
                "-c", $"max_connections={Options.MaxConnections}",
                "-c", $"shared_buffers={Options.SharedBuffers}",
            ]);

        if (Options.UseTmpfs)
        {
            builder = builder.WithTmpfsMount("/var/lib/postgresql");
        }

        return builder.Build();
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="container" /> is <see langword="null" />.
    /// </exception>
    protected override string ResolveContainerEndpoint(PostgreSqlContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return container.GetConnectionString();
    }
}
