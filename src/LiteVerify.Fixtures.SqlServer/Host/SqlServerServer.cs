using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Containers.Host;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace LiteVerify.Fixtures.SqlServer.Host;

/// <summary>
///     Thread-safe single shared SQL Server instance reused across every template and lease in a verification session.
/// </summary>
/// <remarks>
///     <para>
///         In <see cref="ContainerHostMode.Auto" /> mode, startup connects to the configured external endpoint
///         environment variable (<see cref="DefaultExternalEndpointEnvironmentVariable" /> by default) when set;
///         otherwise it launches one managed SQL Server container. Disposing the server stops and removes any container
///         it started while leaving external servers untouched.
///     </para>
///     <para>
///         Managed container mode depends on Testcontainers, so this package targets JIT execution hosts rather than
///         NativeAOT.
///     </para>
/// </remarks>
public sealed class SqlServerServer : IAsyncDisposable
{
    /// <summary>
    ///     Default environment variable allowing runs to reuse a pre-started SQL Server instance with zero container startup.
    /// </summary>
    public const string DefaultExternalEndpointEnvironmentVariable = "LITEVERIFY_SQLSERVER_URL";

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
    private MsSqlContainer? _container;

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
    ///     Creates a shared SQL Server instance configured by <paramref name="options" />.
    /// </summary>
    /// <param name="options">The server host options.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="options" /> is <see langword="null" />.
    /// </exception>
    public SqlServerServer(SqlServerHostOptions options)
    {
        Options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <summary>
    ///     Configured server host options.
    /// </summary>
    public SqlServerHostOptions Options { get; }

    /// <summary>
    ///     Whether this server connects to a pre-started external SQL Server instance rather than a managed container.
    /// </summary>
    public bool IsExternalServer => _started && _container is null;

    /// <summary>
    ///     Connection string targeting the <c>master</c> maintenance database.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="EnsureStartedAsync" /> has not completed yet.
    /// </exception>
    public string MaintenanceConnectionString => BuildConnectionString("master");

    /// <summary>
    ///     Probes whether the configured SQL Server environment is available before starting the server.
    /// </summary>
    /// <remarks>
    ///     Returns <see cref="FixtureAvailability.Available" /> when an external connection string resolves from
    ///     <see cref="SqlServerHostOptions.Mode" /> or <see cref="SqlServerHostOptions.ExternalEndpointEnvironmentVariable" />;
    ///     otherwise delegates to <see cref="DockerAvailabilityProbe.Default" />. The result is memoized per instance.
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

            var externalEndpoint = Options.Mode.ResolveExternalEndpoint(Options.ExternalEndpointEnvironmentVariable);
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
    ///     Ensures the shared SQL Server instance is running and ready to accept connections.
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

            var externalEndpoint = Options.Mode.ResolveExternalEndpoint(Options.ExternalEndpointEnvironmentVariable);
            if (externalEndpoint is not null)
            {
                _baseConnectionString = externalEndpoint;
                _started = true;
                return;
            }

            var image = Options.Mode.ResolveImage(Options.DefaultImage);
            var container = new MsSqlBuilder(image).Build();
            var started = false;
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                if (Options.StartupTimeout > TimeSpan.Zero)
                {
                    timeoutCts.CancelAfter(Options.StartupTimeout);
                }

                await container.StartAsync(timeoutCts.Token).ConfigureAwait(false);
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
            _baseConnectionString = container.GetConnectionString();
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
            ?? throw new InvalidOperationException("SqlServerServer has not been started yet.");

        var builder = new SqlConnectionStringBuilder(raw)
        {
            InitialCatalog = databaseName,
        };

        if (Options.TrustServerCertificate)
        {
            builder.TrustServerCertificate = true;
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
}
