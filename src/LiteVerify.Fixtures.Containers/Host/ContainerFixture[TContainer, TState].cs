using DotNet.Testcontainers.Containers;
using LiteVerify.Abstractions.Fixtures;

namespace LiteVerify.Fixtures.Containers.Host;

/// <summary>
///     Thread-safe session-shared container fixture template managing lazy Docker startup, external endpoint overrides,
///     cached Docker availability probing, optional serialized leasing, and safe container disposal.
/// </summary>
/// <typeparam name="TContainer">The concrete Testcontainers <see cref="IContainer" /> type.</typeparam>
/// <typeparam name="TState">The typed lease state exposed inside each <see cref="FixtureLease{TState}" />.</typeparam>
public abstract class ContainerFixture<TContainer, TState> : ITestFixture<TState>, IFixtureAvailability
    where TContainer : class, IContainer
{
    /// <summary>
    ///     Serializes lazy container startup.
    /// </summary>
    private readonly SemaphoreSlim _initGate = new(1, 1);

    /// <summary>
    ///     Optional gate serializing active leases when <see cref="SerializeLeases" /> is <see langword="true" />.
    /// </summary>
    private readonly SemaphoreSlim _leaseGate = new(1, 1);

    /// <summary>
    ///     Docker availability probe used when no external endpoint is configured.
    /// </summary>
    private readonly DockerAvailabilityProbe _availabilityProbe;

    /// <summary>
    ///     Managed container started by this fixture, or <see langword="null" /> when connected to an external endpoint.
    /// </summary>
    private TContainer? _container;

    /// <summary>
    ///     Resolved service endpoint once initialized.
    /// </summary>
    private string? _endpoint;

    /// <summary>
    ///     Whether disposal has completed.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ContainerFixture{TContainer, TState}" /> class.
    /// </summary>
    /// <param name="availabilityProbe">
    ///     Optional availability probe override (defaults to <see cref="DockerAvailabilityProbe.Default" />).
    /// </param>
    protected ContainerFixture(DockerAvailabilityProbe? availabilityProbe = null)
    {
        _availabilityProbe = availabilityProbe ?? DockerAvailabilityProbe.Default;
    }

    /// <summary>
    ///     Provisioning mode controlling external endpoint reuse versus managed container startup.
    /// </summary>
    protected virtual ContainerHostMode HostMode => ContainerHostMode.Auto;

    /// <summary>
    ///     Optional environment variable name inspected in <see cref="ContainerHostMode.Auto" /> mode for an external endpoint.
    /// </summary>
    protected virtual string? ExternalEndpointEnvironmentVariable => null;

    /// <summary>
    ///     Whether active leases must execute one at a time (useful for emulators with fixed queue or topic topologies).
    /// </summary>
    protected virtual bool SerializeLeases => false;

    /// <summary>
    ///     Maximum time allowed for managed container startup.
    /// </summary>
    protected virtual TimeSpan StartupTimeout => TimeSpan.FromMinutes(3);

    /// <summary>
    ///     Managed container instance when started by this fixture, or <see langword="null" /> in external mode.
    /// </summary>
    protected TContainer? ManagedContainer => _container;

    /// <summary>
    ///     Whether this fixture is connected to an external endpoint instead of a managed container.
    /// </summary>
    public bool IsExternalEndpoint => _endpoint is not null && _container is null;

    /// <summary>
    ///     Resolved endpoint or connection string once initialized.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="InitializeAsync" /> has not completed yet.
    /// </exception>
    protected string Endpoint => _endpoint
        ?? throw new InvalidOperationException($"{GetType().Name} has not been initialized.");

    /// <inheritdoc />
    public async ValueTask<FixtureAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        var prerequisite = await CheckPrerequisitesAsync(cancellationToken).ConfigureAwait(false);
        if (!prerequisite.IsAvailable)
        {
            return prerequisite;
        }

        if (ResolveExternalEndpoint() is not null)
        {
            return FixtureAvailability.Available;
        }

        return await _availabilityProbe.CheckAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (_endpoint is not null)
        {
            return;
        }

        await _initGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (_endpoint is not null)
            {
                return;
            }

            var externalEndpoint = ResolveExternalEndpoint();
            if (externalEndpoint is not null)
            {
                await WarmupAsync(externalEndpoint, cancellationToken).ConfigureAwait(false);
                _endpoint = externalEndpoint;
                return;
            }

            var imageOverride = HostMode is ContainerHostMode.ContainerMode cm ? cm.Image : null;
            var container = BuildContainer(imageOverride)
                ?? throw new InvalidOperationException($"{GetType().Name}.BuildContainer returned null.");

            var initialized = false;
            try
            {
                await container.StartAsync(cancellationToken)
                    .WaitAsync(StartupTimeout, cancellationToken)
                    .ConfigureAwait(false);

                var resolvedEndpoint = ResolveManagedEndpoint(container);
                ArgumentException.ThrowIfNullOrWhiteSpace(resolvedEndpoint);

                await WarmupAsync(resolvedEndpoint, cancellationToken).ConfigureAwait(false);
                _container = container;
                _endpoint = resolvedEndpoint;
                initialized = true;
            }
            finally
            {
                if (!initialized)
                {
                    await container.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _initGate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask<FixtureLease<TState>> LeaseAsync(
        IsolationMode isolation,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        var endpoint = Endpoint;

        if (!SerializeLeases)
        {
            return await AcquireLeaseAsync(endpoint, isolation, cancellationToken).ConfigureAwait(false);
        }

        await _leaseGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var inner = await AcquireLeaseAsync(endpoint, isolation, cancellationToken).ConfigureAwait(false);
            return new FixtureLease<TState>(
                inner.State,
                inner.Isolation,
                async () =>
                {
                    try
                    {
                        await inner.DisposeAsync().ConfigureAwait(false);
                    }
                    finally
                    {
                        _leaseGate.Release();
                    }
                });
        }
        catch
        {
            _leaseGate.Release();
            throw;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_container is not null)
        {
            await _container.DisposeAsync().ConfigureAwait(false);
            _container = null;
        }

        _endpoint = null;
        _initGate.Dispose();
        _leaseGate.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    ///     Resolves an external endpoint override when configured via <see cref="HostMode" /> or
    ///     <see cref="ExternalEndpointEnvironmentVariable" />.
    /// </summary>
    /// <returns>The external endpoint, or <see langword="null" /> when a managed container should be started.</returns>
    protected virtual string? ResolveExternalEndpoint()
    {
        return HostMode.ResolveExternalEndpoint(ExternalEndpointEnvironmentVariable);
    }

    /// <summary>
    ///     Checks fixture-specific prerequisites (such as required local config files) before probing Docker.
    /// </summary>
    /// <param name="cancellationToken">Cancels checking.</param>
    /// <returns><see cref="FixtureAvailability.Available" /> when prerequisites are met.</returns>
    protected virtual ValueTask<FixtureAvailability> CheckPrerequisitesAsync(CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(FixtureAvailability.Available);
    }

    /// <summary>
    ///     Constructs the Testcontainers container instance before startup.
    /// </summary>
    /// <param name="imageOverride">
    ///     Explicit Docker image tag when <see cref="HostMode" /> is <see cref="ContainerHostMode.ContainerMode" />,
    ///     or <see langword="null" /> to use the fixture's default image.
    /// </param>
    /// <returns>An unstarted container instance.</returns>
    protected abstract TContainer BuildContainer(string? imageOverride);

    /// <summary>
    ///     Extracts the service connection string or endpoint URL from a started managed container.
    /// </summary>
    /// <param name="container">The started container.</param>
    /// <returns>The connection string or endpoint URL.</returns>
    protected abstract string ResolveManagedEndpoint(TContainer container);

    /// <summary>
    ///     Runs optional readiness warmup checks against <paramref name="endpoint" /> once before serving leases.
    /// </summary>
    /// <param name="endpoint">The resolved service endpoint.</param>
    /// <param name="cancellationToken">Cancels warmup.</param>
    /// <returns>A task representing warmup completion.</returns>
    protected virtual ValueTask WarmupAsync(string endpoint, CancellationToken cancellationToken)
    {
        return ValueTask.CompletedTask;
    }

    /// <summary>
    ///     Creates an isolated lease backed by <paramref name="endpoint" />.
    /// </summary>
    /// <param name="endpoint">The resolved service endpoint.</param>
    /// <param name="isolation">The requested isolation mode.</param>
    /// <param name="cancellationToken">Cancels lease acquisition.</param>
    /// <returns>A disposable <see cref="FixtureLease{TState}" />.</returns>
    protected abstract ValueTask<FixtureLease<TState>> AcquireLeaseAsync(
        string endpoint,
        IsolationMode isolation,
        CancellationToken cancellationToken);
}
