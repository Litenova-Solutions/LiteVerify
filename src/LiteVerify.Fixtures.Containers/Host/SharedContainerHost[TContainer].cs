using System.Collections.Concurrent;
using DotNet.Testcontainers.Containers;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Containers.Host;

namespace LiteVerify.Fixtures.Containers;

/// <summary>
///     Thread-safe base host managing a single shared container or external endpoint across a verification session.
/// </summary>
/// <remarks>
///     <para>
///         In <see cref="ContainerHostMode.Auto" /> mode, startup connects to the configured external endpoint
///         environment variable when set; otherwise it launches one managed container via <see cref="CreateContainer" />.
///         Disposing the host stops and removes any container it started while leaving external services untouched.
///     </para>
///     <para>
///         Managed container mode depends on Testcontainers, so derived packages target JIT execution hosts rather
///         than NativeAOT.
///     </para>
/// </remarks>
/// <typeparam name="TContainer">The concrete Testcontainers <see cref="IContainer" /> type.</typeparam>
public abstract class SharedContainerHost<TContainer> : IFixtureAvailability, IAsyncDisposable
    where TContainer : IContainer
{
    private readonly SemaphoreSlim _startGate = new(1, 1);

    private readonly SemaphoreSlim _availabilityGate = new(1, 1);

    private readonly DockerAvailabilityProbe _availabilityProbe;

    private readonly ConcurrentDictionary<string, string> _connectionStrings = new(StringComparer.Ordinal);

    private FixtureAvailability? _availability;

    private TContainer? _container;

    private bool _hasContainer;

    private volatile string? _baseEndpoint;

    private int _disposed;

    /// <summary>
    ///     Configures a shared container host using the given provisioning mode, endpoint environment variable,
    ///     startup timeout, and optional Docker availability probe.
    /// </summary>
    /// <param name="mode">Provisioning mode controlling external endpoint reuse versus managed container startup.</param>
    /// <param name="externalEndpointEnvironmentVariable">
    ///     Optional environment variable name inspected in <see cref="ContainerHostMode.Auto" /> mode, or
    ///     <see langword="null" /> to use <paramref name="defaultExternalEndpointEnvironmentVariable" />.
    /// </param>
    /// <param name="defaultExternalEndpointEnvironmentVariable">
    ///     Default environment variable name used when <paramref name="externalEndpointEnvironmentVariable" /> is
    ///     <see langword="null" /> or whitespace.
    /// </param>
    /// <param name="startupTimeout">
    ///     Maximum time allowed for managed container startup; <see cref="TimeSpan.Zero" /> disables the host timeout.
    /// </param>
    /// <param name="availabilityProbe">
    ///     Optional availability probe override (defaults to <see cref="DockerAvailabilityProbe.Default" />).
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="mode" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="defaultExternalEndpointEnvironmentVariable" /> is <see langword="null" />,
    ///     empty, or whitespace.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="startupTimeout" /> is negative.
    /// </exception>
    protected SharedContainerHost(
        ContainerHostMode mode,
        string? externalEndpointEnvironmentVariable,
        string defaultExternalEndpointEnvironmentVariable,
        TimeSpan startupTimeout,
        DockerAvailabilityProbe? availabilityProbe = null)
    {
        ArgumentNullException.ThrowIfNull(mode);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultExternalEndpointEnvironmentVariable);
        ArgumentOutOfRangeException.ThrowIfLessThan(startupTimeout, TimeSpan.Zero);

        Mode = mode;
        ExternalEndpointEnvironmentVariable = string.IsNullOrWhiteSpace(externalEndpointEnvironmentVariable)
            ? defaultExternalEndpointEnvironmentVariable
            : externalEndpointEnvironmentVariable;
        StartupTimeout = startupTimeout;
        _availabilityProbe = availabilityProbe ?? DockerAvailabilityProbe.Default;
    }

    /// <summary>
    ///     Provisioning mode controlling external endpoint reuse versus managed container startup.
    /// </summary>
    protected ContainerHostMode Mode { get; }

    /// <summary>
    ///     Environment variable inspected in <see cref="ContainerHostMode.Auto" /> mode for an external endpoint.
    /// </summary>
    protected string ExternalEndpointEnvironmentVariable { get; }

    /// <summary>
    ///     Maximum duration allowed for managed container startup.
    /// </summary>
    protected TimeSpan StartupTimeout { get; }

    /// <summary>
    ///     Whether the host resolves to a pre-started external endpoint instead of launching a managed container.
    /// </summary>
    public bool IsExternalServer => Mode.ResolveExternalEndpoint(ExternalEndpointEnvironmentVariable) is not null;

    /// <summary>
    ///     Resolved base endpoint or connection string once <see cref="EnsureStartedAsync" /> completes.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="EnsureStartedAsync" /> has not completed yet.
    /// </exception>
    public string BaseEndpoint => _baseEndpoint
        ?? throw new InvalidOperationException($"{GetType().Name} has not been started yet.");

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this host has already been disposed.
    /// </exception>
    public async ValueTask<FixtureAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (_availability is { } cached)
        {
            return cached;
        }

        if (IsExternalServer)
        {
            _availability = FixtureAvailability.Available;
            return FixtureAvailability.Available;
        }

        await _availabilityGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (_availability is { } existing)
            {
                return existing;
            }

            if (IsExternalServer)
            {
                _availability = FixtureAvailability.Available;
                return FixtureAvailability.Available;
            }

            var result = await _availabilityProbe.CheckAsync(cancellationToken).ConfigureAwait(false);
            if (result.IsAvailable)
            {
                _availability = result;
            }

            return result;
        }
        finally
        {
            _availabilityGate.Release();
        }
    }

    /// <summary>
    ///     Ensures the shared service or managed container is started and returns its base endpoint.
    /// </summary>
    /// <param name="cancellationToken">Cancels startup; any partially started container is disposed before rethrowing.</param>
    /// <returns>The resolved base endpoint or connection string.</returns>
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this host has already been disposed.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="CreateContainer" /> returns <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <see cref="ResolveContainerEndpoint" /> returns <see langword="null" />, empty, or whitespace.
    /// </exception>
    /// <exception cref="TimeoutException">
    ///     Thrown when managed container startup exceeds <see cref="StartupTimeout" />.
    /// </exception>
    public async ValueTask<string> EnsureStartedAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (_baseEndpoint is { } readyEndpoint)
        {
            return readyEndpoint;
        }

        await _startGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (_baseEndpoint is { } existingEndpoint)
            {
                return existingEndpoint;
            }

            var externalEndpoint = Mode.ResolveExternalEndpoint(ExternalEndpointEnvironmentVariable);
            if (externalEndpoint is not null)
            {
                _baseEndpoint = externalEndpoint;
                return externalEndpoint;
            }

            var container = CreateContainer()
                ?? throw new InvalidOperationException($"{GetType().Name}.CreateContainer returned null.");

            var started = false;
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (StartupTimeout > TimeSpan.Zero)
            {
                timeoutCts.CancelAfter(StartupTimeout);
            }

            try
            {
                try
                {
                    await container.StartAsync(timeoutCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException(
                        $"{GetType().Name} timed out starting container after {StartupTimeout}.",
                        ex);
                }

                var endpoint = ResolveContainerEndpoint(container);
                ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);

                await OnContainerStartedAsync(container, endpoint, timeoutCts.Token).ConfigureAwait(false);

                _container = container;
                _hasContainer = true;
                _baseEndpoint = endpoint;
                started = true;
                return endpoint;
            }
            finally
            {
                if (!started)
                {
                    await container.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _startGate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // Wait for any in-flight startup to finish before tearing down the container.
        // Intentionally leave managed SemaphoreSlim gates undisposed to avoid ObjectDisposedException races.
        TContainer? container = default;
        var hasContainer = false;
        await _startGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_hasContainer)
            {
                container = _container;
                hasContainer = true;
                _container = default;
                _hasContainer = false;
            }

            _baseEndpoint = null;
            _connectionStrings.Clear();
        }
        finally
        {
            _startGate.Release();
        }

        if (hasContainer && container is not null)
        {
            await container.StopAsync(CancellationToken.None).ConfigureAwait(false);
            await container.DisposeAsync().ConfigureAwait(false);
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>
    ///     Returns a cached connection string for <paramref name="key" />, invoking <paramref name="factory" /> on first
    ///     access so subclasses avoid re-parsing connection string builders repeatedly.
    /// </summary>
    /// <param name="key">The cache key (typically a database name).</param>
    /// <param name="factory">Delegate constructing the connection string for <paramref name="key" />.</param>
    /// <returns>The memoized connection string.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="key" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="factory" /> is <see langword="null" />.
    /// </exception>
    protected string GetOrAddConnectionString(string key, Func<string, string> factory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(factory);
        return _connectionStrings.GetOrAdd(key, factory);
    }

    /// <summary>
    ///     Constructs the unstarted managed container instance.
    /// </summary>
    /// <returns>An unstarted <typeparamref name="TContainer" /> instance.</returns>
    protected abstract TContainer CreateContainer();

    /// <summary>
    ///     Extracts the base endpoint or connection string from a started managed container.
    /// </summary>
    /// <param name="container">The started container instance.</param>
    /// <returns>The resolved endpoint or connection string.</returns>
    protected abstract string ResolveContainerEndpoint(TContainer container);

    /// <summary>
    ///     Runs optional post-startup configuration against a newly started managed container.
    /// </summary>
    /// <param name="container">The started container instance.</param>
    /// <param name="endpoint">The resolved endpoint or connection string.</param>
    /// <param name="cancellationToken">Cancels post-startup configuration when startup times out or is canceled.</param>
    /// <returns>Completes when post-startup configuration finishes.</returns>
    protected virtual ValueTask OnContainerStartedAsync(
        TContainer container,
        string endpoint,
        CancellationToken cancellationToken)
    {
        return ValueTask.CompletedTask;
    }
}
