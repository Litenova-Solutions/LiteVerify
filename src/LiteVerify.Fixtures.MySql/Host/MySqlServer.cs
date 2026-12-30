using System.Data.Common;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Containers.Host;
using MySqlConnector;
using Testcontainers.MySql;

namespace LiteVerify.Fixtures.MySql.Host;

/// <summary>
///     Thread-safe single shared MySQL server reused across every template and lease in a verification session.
/// </summary>
/// <remarks>
///     <para>
///         In <see cref="ContainerHostMode.Auto" /> mode, startup connects to
///         <see cref="MySqlHostOptions.ExternalEndpointEnvironmentVariable" /> when set; otherwise it launches one
///         managed <c>mysql:8.4</c> container. Disposing the server stops and removes any container it started while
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
public sealed class MySqlServer : IAsyncDisposable
{
    /// <summary>
    ///     Environment variable allowing runs to reuse a pre-started MySQL server with zero container startup.
    /// </summary>
    public const string DefaultExternalEndpointEnvironmentVariable = "LITEVERIFY_MYSQL_URL";

    /// <summary>
    ///     Serializes lazy startup.
    /// </summary>
    private readonly SemaphoreSlim _startGate = new(1, 1);

    /// <summary>
    ///     Serializes availability probing.
    /// </summary>
    private readonly SemaphoreSlim _availabilityGate = new(1, 1);

    /// <summary>
    ///     Memoized availability result for this server instance.
    /// </summary>
    private FixtureAvailability? _availability;

    /// <summary>
    ///     Managed container when not using an external server.
    /// </summary>
    private MySqlContainer? _container;

    /// <summary>
    ///     Base connection string once started.
    /// </summary>
    private volatile string? _baseConnectionString;

    /// <summary>
    ///     Whether startup has completed.
    /// </summary>
    private volatile bool _started;

    /// <summary>
    ///     Whether disposal has run.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Creates a shared MySQL server configured by <paramref name="options" />.
    /// </summary>
    /// <param name="options">The server options.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="options" /> is <see langword="null" />.
    /// </exception>
    public MySqlServer(MySqlHostOptions options)
    {
        Options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <summary>
    ///     Configured server options.
    /// </summary>
    public MySqlHostOptions Options { get; }

    /// <summary>
    ///     Whether this server connects to a pre-started external MySQL instance rather than a managed container.
    /// </summary>
    public bool IsExternalServer => _started && _container is null;

    /// <summary>
    ///     Base connection string used for maintenance DDL statements such as <c>CREATE DATABASE</c> and <c>DROP DATABASE</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="EnsureStartedAsync" /> has not completed yet.
    /// </exception>
    public string MaintenanceConnectionString =>
        _baseConnectionString ?? throw new InvalidOperationException("MySqlServer has not been started yet.");

    /// <summary>
    ///     Probes whether the configured MySQL environment is available before starting the server.
    /// </summary>
    /// <remarks>
    ///     The probe result is memoized once per <see cref="MySqlServer" /> instance.
    /// </remarks>
    /// <param name="cancellationToken">Cancels probing while waiting for the availability gate or Docker probe.</param>
    /// <returns>The availability result.</returns>
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when the server has already been disposed.
    /// </exception>
    public async ValueTask<FixtureAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (_availability is { } cached)
        {
            return cached;
        }

        await _availabilityGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (_availability is { } existing)
            {
                return existing;
            }

            var externalEndpoint = Options.Mode.ResolveExternalEndpoint(
                Options.ExternalEndpointEnvironmentVariable);
            var result = externalEndpoint is not null
                ? FixtureAvailability.Available
                : await DockerAvailabilityProbe.Default.CheckAsync(cancellationToken).ConfigureAwait(false);

            _availability = result;
            return result;
        }
        finally
        {
            _availabilityGate.Release();
        }
    }

    /// <summary>
    ///     Ensures the shared MySQL server is running and ready to accept connections.
    /// </summary>
    /// <param name="cancellationToken">Cancels server startup; any partially started container is disposed before rethrowing.</param>
    /// <returns>Completes when the server is ready to accept connections.</returns>
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when the server has already been disposed.
    /// </exception>
    public async ValueTask EnsureStartedAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (_started)
        {
            return;
        }

        await _startGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (_started)
            {
                return;
            }

            var externalEndpoint = Options.Mode.ResolveExternalEndpoint(
                Options.ExternalEndpointEnvironmentVariable);
            if (externalEndpoint is not null)
            {
                _baseConnectionString = externalEndpoint;
                _started = true;
                return;
            }

            var image = Options.Mode.ResolveImage(Options.DefaultImage);
            var container = new MySqlBuilder(image)
                .WithDatabase(Options.DefaultDatabase)
                .WithUsername(Options.Username)
                .WithPassword(Options.Password)
                .Build();

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(Options.StartupTimeout);

            var started = false;
            string managedConnectionString;
            try
            {
                await container.StartAsync(timeoutCts.Token).ConfigureAwait(false);
                managedConnectionString = container.GetConnectionString();
                if (Options.MaxConnections > 0)
                {
                    await ConfigureMaxConnectionsAsync(managedConnectionString, Options.MaxConnections, timeoutCts.Token)
                        .ConfigureAwait(false);
                }

                started = true;
            }
            finally
            {
                if (!started)
                {
                    await container.DisposeAsync().ConfigureAwait(false);
                }
            }

            _container = container;
            _baseConnectionString = managedConnectionString;
            _started = true;
        }
        finally
        {
            _startGate.Release();
        }
    }

    /// <summary>
    ///     Builds a connection string targeting <paramref name="databaseName" /> on this server.
    /// </summary>
    /// <param name="databaseName">The target database name.</param>
    /// <returns>The database connection string.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="databaseName" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="EnsureStartedAsync" /> has not completed yet.
    /// </exception>
    public string BuildConnectionString(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        var raw = _baseConnectionString
            ?? throw new InvalidOperationException("MySqlServer has not been started yet.");

        var builder = new DbConnectionStringBuilder
        {
            ConnectionString = raw,
        };
        builder.Remove("Initial Catalog");
        builder["Database"] = databaseName;

        if (!IsExternalServer && !Options.UseSsl)
        {
            builder.Remove("Ssl Mode");
            builder["SslMode"] = "Disabled";
            builder["AllowPublicKeyRetrieval"] = true;
        }

        return builder.ConnectionString;
    }

    /// <summary>
    ///     Stops and disposes any managed container owned by this server.
    /// </summary>
    /// <returns>Completes when any managed container has stopped and been disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_container is not null)
        {
            await _container.StopAsync(CancellationToken.None).ConfigureAwait(false);
            await _container.DisposeAsync().ConfigureAwait(false);
            _container = null;
        }

        _startGate.Dispose();
        _availabilityGate.Dispose();
    }

    /// <summary>
    ///     Raises MySQL <c>max_connections</c> on a freshly started managed container so parallel database leases do not
    ///     exhaust the default 151-connection ceiling.
    /// </summary>
    /// <param name="connectionString">The administrative connection string.</param>
    /// <param name="maxConnections">The target maximum connection count.</param>
    /// <param name="cancellationToken">Cancels configuring <c>max_connections</c>.</param>
    /// <returns>Completes when the server variable is updated.</returns>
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
