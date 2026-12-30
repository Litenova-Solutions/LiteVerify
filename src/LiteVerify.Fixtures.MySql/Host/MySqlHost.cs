using System.Data.Common;
using LiteVerify.Fixtures.Containers;
using LiteVerify.Fixtures.Containers.Host;
using MySqlConnector;
using Testcontainers.MySql;

namespace LiteVerify.Fixtures.MySql.Host;

/// <summary>
///     Thread-safe single shared MySQL host reused across every template and lease in a verification session.
/// </summary>
/// <remarks>
///     <para>
///         In <see cref="ContainerHostMode.Auto" /> mode, startup connects to
///         <see cref="MySqlHostOptions.ExternalEndpointEnvironmentVariable" /> when set; otherwise it launches one
///         managed <c>mysql:8.4</c> container. Disposing the host stops and removes any container it started while
///         leaving external servers untouched.
///     </para>
///     <para>
///         Managed containers raise <c>max_connections</c> to <see cref="MySqlHostOptions.MaxConnections" /> (500 by
///         default) so parallel leases do not exhaust MySQL's default 151-connection limit, and generated connection
///         strings set <c>SslMode=Disabled</c> with <c>AllowPublicKeyRetrieval=True</c> for loopback containers unless
///         <see cref="MySqlHostOptions.UseSsl" /> is enabled.
///     </para>
///     <para>
///         Managed container mode depends on Testcontainers, so this package targets JIT execution hosts rather than
///         NativeAOT.
///     </para>
/// </remarks>
public sealed class MySqlHost : SharedContainerHost<MySqlContainer>
{
    /// <summary>
    ///     Environment variable allowing runs to reuse a pre-started MySQL server with zero container startup.
    /// </summary>
    public const string DefaultExternalEndpointEnvironmentVariable = "LITEVERIFY_MYSQL_URL";

    /// <summary>
    ///     Creates a shared MySQL host configured by <paramref name="options" />.
    /// </summary>
    /// <param name="options">The host options.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="options" /> is <see langword="null" />.
    /// </exception>
    public MySqlHost(MySqlHostOptions options)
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
    public MySqlHostOptions Options { get; }

    /// <summary>
    ///     Base connection string used for maintenance DDL statements such as <c>CREATE DATABASE</c> and <c>DROP DATABASE</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="SharedContainerHost{TContainer}.EnsureStartedAsync" /> has not completed yet.
    /// </exception>
    public string MaintenanceConnectionString => BuildConnectionString(null);

    /// <summary>
    ///     Builds and caches a connection string targeting <paramref name="databaseName" /> on this host, or the
    ///     maintenance connection string when <paramref name="databaseName" /> is <see langword="null" /> or whitespace.
    /// </summary>
    /// <param name="databaseName">
    ///     The target database name, or <see langword="null" /> to keep the server's default database.
    /// </param>
    /// <returns>The memoized connection string.</returns>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="SharedContainerHost{TContainer}.EnsureStartedAsync" /> has not completed yet.
    /// </exception>
    public string BuildConnectionString(string? databaseName)
    {
        var raw = BaseEndpoint;
        var hasDatabase = !string.IsNullOrWhiteSpace(databaseName);
        var cacheKey = hasDatabase ? $"db:{databaseName}" : "maint";

        return GetOrAddConnectionString(cacheKey, _ => FormatConnectionString(raw, hasDatabase ? databaseName : null));
    }

    /// <inheritdoc />
    protected override MySqlContainer CreateContainer()
    {
        var image = Mode.ResolveImage(Options.DefaultImage);
        return new MySqlBuilder(image)
            .WithDatabase(Options.DefaultDatabase)
            .WithUsername(Options.Username)
            .WithPassword(Options.Password)
            .Build();
    }

    /// <inheritdoc />
    protected override string ResolveContainerEndpoint(MySqlContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return container.GetConnectionString();
    }

    /// <inheritdoc />
    protected override async ValueTask OnContainerStartedAsync(
        MySqlContainer container,
        string endpoint,
        CancellationToken cancellationToken)
    {
        if (!IsExternalServer && Options.MaxConnections > 0)
        {
            var adminConnectionString = FormatConnectionString(endpoint, databaseName: null);
            await ConfigureMaxConnectionsAsync(adminConnectionString, Options.MaxConnections, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private string FormatConnectionString(string raw, string? databaseName)
    {
        var builder = new DbConnectionStringBuilder
        {
            ConnectionString = raw,
        };

        if (!string.IsNullOrWhiteSpace(databaseName))
        {
            builder.Remove("Initial Catalog");
            builder["Database"] = databaseName;
        }

        if (!IsExternalServer && !Options.UseSsl)
        {
            // Keep SslMode=Disabled with AllowPublicKeyRetrieval=True so both MySqlConnector and Oracle MySql.Data 9.x
            // connect cleanly over unencrypted local container loopback sockets.
            builder.Remove("Ssl Mode");
            builder["SslMode"] = "Disabled";
            builder["AllowPublicKeyRetrieval"] = true;
        }

        return builder.ConnectionString;
    }

    private static async ValueTask ConfigureMaxConnectionsAsync(
        string connectionString,
        int maxConnections,
        CancellationToken cancellationToken)
    {
        var connection = new MySqlConnection(connectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var command = new MySqlCommand($"SET GLOBAL max_connections = {maxConnections};", connection);
            await using (command.ConfigureAwait(false))
            {
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
