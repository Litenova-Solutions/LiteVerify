using System.ComponentModel;
using System.Diagnostics;
using LiteVerify.Abstractions.Fixtures;
using Npgsql;
using Testcontainers.PostgreSql;

namespace LiteVerify.Fixtures.PostgreSql.Host;

/// <summary>
///     Thread-safe single shared PostgreSQL 18 server reused across every template and lease in a verification session.
/// </summary>
/// <remarks>
///     In <see cref="PostgresHostMode.Auto" /> mode, startup connects to <see cref="ExternalUrlEnvironmentVariable" />
///     when set; otherwise it launches one shared <c>postgres:18-alpine</c> container tuned for test workloads
///     (<c>fsync=off</c>, <c>synchronous_commit=off</c>, <c>full_page_writes=off</c>, optional <c>tmpfs</c> data
///     mount). Disposing the server stops and removes any container it started while leaving external servers untouched.
/// </remarks>
public sealed class PostgresServer : IAsyncDisposable
{
    /// <summary>
    ///     Environment variable allowing runs to reuse a pre-started local PostgreSQL 18 server with zero container startup.
    /// </summary>
    public const string ExternalUrlEnvironmentVariable = "LITEVERIFY_POSTGRES_URL";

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
    private PostgreSqlContainer? _container;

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
    ///     Initializes a new instance of the <see cref="PostgresServer" /> class.
    /// </summary>
    /// <param name="options">The server options.</param>
    public PostgresServer(PostgresHostOptions options)
    {
        Options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <summary>
    ///     Configured server options.
    /// </summary>
    public PostgresHostOptions Options { get; }

    /// <summary>
    ///     Whether this server connects to a pre-started external PostgreSQL instance
    ///     capable of persisting schema-hash cached template databases across runs.
    /// </summary>
    public bool IsExternalServer => _started && _container is null;

    /// <summary>
    ///     Connection string targeting the <c>postgres</c> maintenance database.
    /// </summary>
    public string MaintenanceConnectionString => BuildConnectionString("postgres");

    /// <summary>
    ///     Probes whether the configured PostgreSQL environment is available before starting the server.
    /// </summary>
    /// <remarks>
    ///     The probe result is memoized once per <see cref="PostgresServer" /> instance.
    /// </remarks>
    /// <param name="cancellationToken">Cancels probing.</param>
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

            FixtureAvailability result;
            if (Options.Mode is PostgresHostMode.ExternalMode external)
            {
                result = string.IsNullOrWhiteSpace(external.ConnectionString)
                    ? FixtureAvailability.Unavailable("LITEVERIFY_POSTGRES_URL is not configured for PostgresHostMode.External.")
                    : FixtureAvailability.Available;
            }
            else if (ResolveExternalConnectionString(Options.Mode) is not null)
            {
                result = FixtureAvailability.Available;
            }
            else
            {
                result = await ProbeDockerAsync(cancellationToken).ConfigureAwait(false);
            }

            _availability = result;
            return result;
        }
        finally
        {
            _availabilityGate.Release();
        }
    }

    /// <summary>
    ///     Ensures the shared PostgreSQL 18 server is running and ready to accept connections.
    /// </summary>
    /// <param name="cancellationToken">Cancels server startup.</param>
    /// <returns>A task completing when the server is ready.</returns>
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

            var externalUrl = ResolveExternalConnectionString(Options.Mode);
            if (externalUrl is not null)
            {
                _baseConnectionString = externalUrl;
                _started = true;
                return;
            }

            var image = Options.Mode is PostgresHostMode.ContainerMode cm ? cm.Image : Options.DefaultImage;
            var builder = new PostgreSqlBuilder(image)
                .WithDatabase("postgres")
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

            var container = builder.Build();
            var started = false;
            try
            {
                await container.StartAsync(cancellationToken).ConfigureAwait(false);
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
            ?? throw new InvalidOperationException("PostgresServer has not been started yet.");
        return new NpgsqlConnectionStringBuilder(raw) { Database = databaseName }.ConnectionString;
    }

    /// <summary>
    ///     Stops and disposes any managed container owned by this server.
    /// </summary>
    /// <returns>A task representing cleanup completion.</returns>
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
    ///     Runs a fast non-blocking <c>docker info</c> check with a 5-second timeout to verify daemon availability.
    /// </summary>
    /// <param name="cancellationToken">Cancels probing.</param>
    /// <returns>The availability result.</returns>
    private static async ValueTask<FixtureAvailability> ProbeDockerAsync(CancellationToken cancellationToken)
    {
        const string unavailableReason = "Docker daemon is unavailable for PostgreSQL container fixture.";
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

        var startInfo = new ProcessStartInfo("docker")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("info");

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return FixtureAvailability.Unavailable(unavailableReason);
            }

            try
            {
                await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                }
                catch (InvalidOperationException)
                {
                    // Process already exited.
                }
                catch (Win32Exception)
                {
                    // Ignore process termination errors.
                }

                return FixtureAvailability.Unavailable(unavailableReason);
            }

            return process.ExitCode == 0
                ? FixtureAvailability.Available
                : FixtureAvailability.Unavailable(unavailableReason);
        }
        catch (Win32Exception)
        {
            return FixtureAvailability.Unavailable(unavailableReason);
        }
        catch (IOException)
        {
            return FixtureAvailability.Unavailable(unavailableReason);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return FixtureAvailability.Unavailable(unavailableReason);
        }
    }

    /// <summary>
    ///     Resolves an external PostgreSQL connection string when configured via mode or environment variable.
    /// </summary>
    /// <param name="mode">The configured host mode.</param>
    /// <returns>The external connection string, or <see langword="null" />.</returns>
    private static string? ResolveExternalConnectionString(PostgresHostMode mode)
    {
        if (mode is PostgresHostMode.ExternalMode external)
        {
            return external.ConnectionString;
        }

        if (mode is PostgresHostMode.AutoMode)
        {
            var env = Environment.GetEnvironmentVariable(ExternalUrlEnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(env))
            {
                return env.Trim();
            }
        }

        return null;
    }
}
