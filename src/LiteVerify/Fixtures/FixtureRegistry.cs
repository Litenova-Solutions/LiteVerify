using LiteVerify.Abstractions.Execution;
using LiteVerify.Abstractions.Fixtures;

namespace LiteVerify.Fixtures;

/// <summary>
///     Manages lazy, thread-safe initialization, availability probing, and reverse-order disposal of registered
///     <see cref="ITestFixture{TState}" /> instances.
/// </summary>
internal sealed class FixtureRegistry : IFixtureRegistry
{
    /// <summary>
    ///     Stores registered fixture factories keyed by concrete fixture type.
    /// </summary>
    private readonly IReadOnlyDictionary<Type, Func<IFixtureRegistry, IAsyncDisposable>> _factories;

    /// <summary>
    ///     Stores initialized fixture instances keyed by concrete fixture type.
    /// </summary>
    private readonly Dictionary<Type, IAsyncDisposable> _instances = [];

    /// <summary>
    ///     Tracks initialized fixtures in creation order so disposal runs in reverse order.
    /// </summary>
    private readonly List<IAsyncDisposable> _creationOrder = [];

    /// <summary>
    ///     Caches unavailability reasons for fixture types whose availability probe returned unavailable.
    /// </summary>
    private readonly Dictionary<Type, string> _unavailableReasons = [];

    /// <summary>
    ///     Serializes lazy fixture instantiation and initialization.
    /// </summary>
    private readonly SemaphoreSlim _initGate = new(1, 1);

    /// <summary>
    ///     Tracks whether disposal has already executed.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Creates a registry backed by the supplied fixture factory map.
    /// </summary>
    /// <param name="factories">Registered fixture factories.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="factories" /> is <see langword="null" />.
    /// </exception>
    public FixtureRegistry(IReadOnlyDictionary<Type, Func<IFixtureRegistry, IAsyncDisposable>> factories)
    {
        _factories = factories ?? throw new ArgumentNullException(nameof(factories));
    }

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when the registry has already been disposed.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when no factory is registered for <typeparamref name="TFixture" />.
    /// </exception>
    /// <exception cref="TestSkippedException">
    ///     Thrown when the fixture implements <see cref="IFixtureAvailability" /> and reports itself unavailable.
    /// </exception>
    public async ValueTask<FixtureLease<TState>> LeaseAsync<TFixture, TState>(
        IsolationMode isolation,
        CancellationToken cancellationToken)
        where TFixture : ITestFixture<TState>
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        var fixture = await GetOrInitializeAsync<TFixture, TState>(cancellationToken).ConfigureAwait(false);
        return await fixture.LeaseAsync(isolation, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Disposes every initialized fixture instance created during this session in reverse creation order.
    /// </summary>
    /// <returns>Completes once every initialized fixture created during this session has been disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        IAsyncDisposable[] created;
        await _initGate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            created = [.. _creationOrder];
            _creationOrder.Clear();
            _instances.Clear();
            _unavailableReasons.Clear();
        }
        finally
        {
            _initGate.Release();
        }

        for (var i = created.Length - 1; i >= 0; i--)
        {
            await created[i].DisposeAsync().ConfigureAwait(false);
        }

        _initGate.Dispose();
    }

    /// <summary>
    ///     Returns an already-initialized fixture or creates, probes availability, and initializes it once.
    /// </summary>
    /// <typeparam name="TFixture">The fixture implementation type.</typeparam>
    /// <typeparam name="TState">The fixture state type.</typeparam>
    /// <param name="cancellationToken">Cancels initialization.</param>
    /// <returns>The initialized fixture.</returns>
    private async ValueTask<TFixture> GetOrInitializeAsync<TFixture, TState>(CancellationToken cancellationToken)
        where TFixture : ITestFixture<TState>
    {
        var key = typeof(TFixture);

        await _initGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_instances.TryGetValue(key, out var existing))
            {
                return (TFixture)existing;
            }

            if (_unavailableReasons.TryGetValue(key, out var cachedReason))
            {
                throw new TestSkippedException(cachedReason);
            }

            if (!_factories.TryGetValue(key, out var factory))
            {
                throw new InvalidOperationException(
                    $"Fixture '{key.FullName}' is not registered. Call builder.RegisterFixture<{key.Name}>(...) during startup.");
            }

            var created = (TFixture)factory(this);
            var initialized = false;
            try
            {
                if (created is IFixtureAvailability probe)
                {
                    var availability = await probe.CheckAvailabilityAsync(cancellationToken).ConfigureAwait(false);
                    if (!availability.IsAvailable)
                    {
                        var reason = availability.UnavailableReason ?? $"Fixture '{key.Name}' is unavailable.";
                        _unavailableReasons[key] = reason;
                        throw new TestSkippedException(reason);
                    }
                }

                await created.InitializeAsync(cancellationToken).ConfigureAwait(false);
                initialized = true;
            }
            finally
            {
                if (!initialized)
                {
                    await created.DisposeAsync().ConfigureAwait(false);
                }
            }

            _instances[key] = created;
            _creationOrder.Add(created);
            return created;
        }
        finally
        {
            _initGate.Release();
        }
    }
}
