using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Containers.Host;

namespace LiteVerify.Verification.Support;

/// <summary>
///     Configurable <see cref="ContainerFixture{TContainer, TState}" /> subclass backed by <see cref="FakeContainer" />.
/// </summary>
public sealed class FakeContainerFixture : ContainerFixture<FakeContainer, string>
{
    private readonly ContainerHostMode _hostMode;
    private readonly string? _envVar;
    private readonly bool _serializeLeases;
    private readonly Func<CancellationToken, ValueTask<FixtureAvailability>>? _prerequisiteCheck;
    private readonly Func<string?, FakeContainer>? _containerFactory;
    private readonly Func<string, CancellationToken, ValueTask>? _warmup;
    private readonly Action? _onLeaseReleased;
    private int _buildCount;
    private int _warmupCount;
    private int _leaseCounter;

    /// <summary>
    ///     Initializes a new instance of the <see cref="FakeContainerFixture" /> class.
    /// </summary>
    /// <param name="availabilityProbe">Optional Docker availability probe.</param>
    /// <param name="hostMode">Optional host mode override.</param>
    /// <param name="externalEndpointEnvironmentVariable">Optional external endpoint environment variable name.</param>
    /// <param name="serializeLeases">Whether leases are serialized by the base fixture.</param>
    /// <param name="prerequisiteCheck">Optional prerequisite check delegate.</param>
    /// <param name="containerFactory">Optional factory creating <see cref="FakeContainer" /> instances.</param>
    /// <param name="warmup">Optional warmup delegate invoked after startup or external resolution.</param>
    /// <param name="onLeaseReleased">Optional callback executed when a lease is disposed.</param>
    public FakeContainerFixture(
        DockerAvailabilityProbe? availabilityProbe = null,
        ContainerHostMode? hostMode = null,
        string? externalEndpointEnvironmentVariable = null,
        bool serializeLeases = false,
        Func<CancellationToken, ValueTask<FixtureAvailability>>? prerequisiteCheck = null,
        Func<string?, FakeContainer>? containerFactory = null,
        Func<string, CancellationToken, ValueTask>? warmup = null,
        Action? onLeaseReleased = null)
        : base(availabilityProbe)
    {
        _hostMode = hostMode ?? ContainerHostMode.Auto;
        _envVar = externalEndpointEnvironmentVariable;
        _serializeLeases = serializeLeases;
        _prerequisiteCheck = prerequisiteCheck;
        _containerFactory = containerFactory;
        _warmup = warmup;
        _onLeaseReleased = onLeaseReleased;
    }

    /// <summary>
    ///     Number of times <see cref="BuildContainer" /> was called.
    /// </summary>
    public int BuildCount => Volatile.Read(ref _buildCount);

    /// <summary>
    ///     Number of times <see cref="WarmupAsync" /> was called.
    /// </summary>
    public int WarmupCount => Volatile.Read(ref _warmupCount);

    /// <summary>
    ///     Last endpoint passed to <see cref="WarmupAsync" />.
    /// </summary>
    public string? LastWarmupEndpoint { get; private set; }

    /// <summary>
    ///     Last image override passed to <see cref="BuildContainer" />.
    /// </summary>
    public string? LastImageOverride { get; private set; }

    /// <summary>
    ///     Last <see cref="FakeContainer" /> instance created by <see cref="BuildContainer" />.
    /// </summary>
    public FakeContainer? LastBuiltContainer { get; private set; }

    /// <inheritdoc />
    protected override ContainerHostMode HostMode => _hostMode;

    /// <inheritdoc />
    protected override string? ExternalEndpointEnvironmentVariable => _envVar;

    /// <inheritdoc />
    protected override bool SerializeLeases => _serializeLeases;

    /// <inheritdoc />
    protected override ValueTask<FixtureAvailability> CheckPrerequisitesAsync(CancellationToken cancellationToken)
    {
        return _prerequisiteCheck is not null
            ? _prerequisiteCheck(cancellationToken)
            : ValueTask.FromResult(FixtureAvailability.Available);
    }

    /// <inheritdoc />
    protected override FakeContainer BuildContainer(string? imageOverride)
    {
        Interlocked.Increment(ref _buildCount);
        LastImageOverride = imageOverride;
        var container = _containerFactory is not null
            ? _containerFactory(imageOverride)
            : new FakeContainer { ImageOverride = imageOverride };
        LastBuiltContainer = container;
        return container;
    }

    /// <inheritdoc />
    protected override string ResolveManagedEndpoint(FakeContainer container)
    {
        return $"fake://{container.Hostname}:{container.Id[..8]}";
    }

    /// <inheritdoc />
    protected override async ValueTask WarmupAsync(string endpoint, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _warmupCount);
        LastWarmupEndpoint = endpoint;
        if (_warmup is not null)
        {
            await _warmup(endpoint, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    protected override ValueTask<FixtureLease<string>> AcquireLeaseAsync(
        string endpoint,
        IsolationMode isolation,
        CancellationToken cancellationToken)
    {
        var leaseId = Interlocked.Increment(ref _leaseCounter);
        var state = $"{endpoint}/lease-{leaseId}";
        var lease = new FixtureLease<string>(
            state,
            isolation,
            () =>
            {
                _onLeaseReleased?.Invoke();
                return ValueTask.CompletedTask;
            });
        return ValueTask.FromResult(lease);
    }
}
