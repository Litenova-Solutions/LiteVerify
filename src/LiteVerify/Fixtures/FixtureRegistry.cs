using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using LiteVerify.Abstractions.Execution;
using LiteVerify.Abstractions.Fixtures;

namespace LiteVerify.Fixtures;

/// <summary>
///     Manages lazy, lock-free cached lookup, parallel per-type initialization, cycle detection, and
///     reverse-order disposal of registered <see cref="ITestFixture{TState}" /> instances.
/// </summary>
internal sealed class FixtureRegistry : IFixtureRegistry
{
    /// <summary>
    ///     Tracks the active async initialization chain for circular dependency detection.
    /// </summary>
    private static readonly AsyncLocal<InitializationFrame?> ActiveInitializationChain = new();

    /// <summary>
    ///     Registered fixture factories keyed by concrete fixture type.
    /// </summary>
    private readonly IReadOnlyDictionary<Type, Func<IFixtureRegistry, IAsyncDisposable>> _factories;

    /// <summary>
    ///     Initialized fixture instances keyed by concrete fixture type for lock-free fast-path lookups.
    /// </summary>
    private readonly ConcurrentDictionary<Type, IAsyncDisposable> _instances = new();

    /// <summary>
    ///     Cached unavailability reasons for fixture types whose availability probe reported unavailable.
    /// </summary>
    private readonly ConcurrentDictionary<Type, string> _unavailableReasons = new();

    /// <summary>
    ///     In-flight initialization slots keyed by concrete fixture type so independent fixtures initialize in parallel.
    /// </summary>
    private readonly ConcurrentDictionary<Type, Lazy<Task<IAsyncDisposable>>> _initializing = new();

    /// <summary>
    ///     Synchronizes mutations to <see cref="_creationOrder" /> without holding locks across awaits.
    /// </summary>
    private readonly Lock _creationOrderSync = new();

    /// <summary>
    ///     Initialized fixtures in creation order so disposal runs in reverse order.
    /// </summary>
    private readonly List<IAsyncDisposable> _creationOrder = [];

    /// <summary>
    ///     Canceled during <see cref="DisposeAsync" /> so shared fixture initializations are never canceled by one
    ///     individual caller's token.
    /// </summary>
    private readonly CancellationTokenSource _shutdownCts = new();

    /// <summary>
    ///     Tracks whether disposal has started or completed.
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
    ///     Thrown when no factory is registered for <typeparamref name="TFixture" /> or when fixture initialization
    ///     contains a circular dependency.
    /// </exception>
    /// <exception cref="TestSkippedException">
    ///     Thrown when the fixture implements <see cref="IFixtureAvailability" /> and reports itself unavailable.
    /// </exception>
    public async ValueTask<FixtureLease<TState>> LeaseAsync<TFixture, TState>(
        IsolationMode isolation,
        CancellationToken cancellationToken)
        where TFixture : ITestFixture<TState>
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        var fixture = await GetOrInitializeAsync<TFixture, TState>(cancellationToken).ConfigureAwait(false);
        return await fixture.LeaseAsync(isolation, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Awaits any in-flight initializations and disposes every initialized fixture in reverse creation order.
    /// </summary>
    /// <returns>Completes once every initialized fixture created during this session has been disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _shutdownCts.CancelAsync().ConfigureAwait(false);

        // Wait for any in-flight initializations so they either register or self-dispose before draining.
        var inFlight = _initializing.Values.ToArray();
        foreach (var slot in inFlight)
        {
            if (!slot.IsValueCreated)
            {
                continue;
            }

            try
            {
                _ = await slot.Value.ConfigureAwait(false);
            }
            catch
            {
                // Initialization failures are already reported to callers and self-disposed.
            }
        }

        IAsyncDisposable[] created;
        lock (_creationOrderSync)
        {
            created = [.. _creationOrder];
            _creationOrder.Clear();
        }

        _instances.Clear();
        _unavailableReasons.Clear();
        _initializing.Clear();
        _shutdownCts.Dispose();

        List<Exception>? exceptions = null;
        for (var i = created.Length - 1; i >= 0; i--)
        {
            try
            {
                await created[i].DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                exceptions ??= [];
                exceptions.Add(ex);
            }
        }

        if (exceptions is not null)
        {
            if (exceptions.Count == 1)
            {
                ExceptionDispatchInfo.Capture(exceptions[0]).Throw();
            }

            throw new AggregateException("One or more fixtures failed during disposal.", exceptions);
        }
    }

    /// <summary>
    ///     Returns an already-initialized fixture or creates, probes availability, and initializes it once per type.
    /// </summary>
    /// <typeparam name="TFixture">The fixture implementation type.</typeparam>
    /// <typeparam name="TState">The fixture state type.</typeparam>
    /// <param name="cancellationToken">Cancels initialization.</param>
    /// <returns>The initialized fixture.</returns>
    private async ValueTask<TFixture> GetOrInitializeAsync<TFixture, TState>(CancellationToken cancellationToken)
        where TFixture : ITestFixture<TState>
    {
        var key = typeof(TFixture);

        if (_instances.TryGetValue(key, out var cached))
        {
            return (TFixture)cached;
        }

        if (_unavailableReasons.TryGetValue(key, out var cachedReason))
        {
            throw new TestSkippedException(cachedReason);
        }

        EnsureNoCycle(key);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var slot = _initializing.GetOrAdd(
            key,
            type => new Lazy<Task<IAsyncDisposable>>(
                () => InitializeFixtureAsync<TFixture, TState>(type, _shutdownCts.Token),
                LazyThreadSafetyMode.ExecutionAndPublication));

        var instance = await slot.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
        return (TFixture)instance;
    }

    /// <summary>
    ///     Creates, probes availability, and initializes a single fixture type while tracking circular dependencies.
    /// </summary>
    /// <param name="key">The concrete fixture type to initialize.</param>
    /// <param name="cancellationToken">Cancels initialization.</param>
    /// <returns>The initialized fixture instance.</returns>
    private async Task<IAsyncDisposable> InitializeFixtureAsync<TFixture, TState>(
        Type key,
        CancellationToken cancellationToken)
        where TFixture : ITestFixture<TState>
    {
        var previousFrame = ActiveInitializationChain.Value;
        ActiveInitializationChain.Value = new InitializationFrame(key, previousFrame);

        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            if (!_factories.TryGetValue(key, out var factory))
            {
                throw new InvalidOperationException(
                    $"Fixture '{key.FullName}' is not registered. Call builder.RegisterFixture<{key.Name}>(...) during startup.");
            }

            var created = (TFixture)factory(this);
            var registered = false;
            try
            {
                if (created is IFixtureAvailability probe)
                {
                    var availability = await probe.CheckAvailabilityAsync(cancellationToken).ConfigureAwait(false);
                    if (!availability.IsAvailable)
                    {
                        var reason = availability.UnavailableReason ?? $"Fixture '{key.Name}' is unavailable.";
                        _unavailableReasons.TryAdd(key, reason);
                        throw new TestSkippedException(reason);
                    }
                }

                await created.InitializeAsync(cancellationToken).ConfigureAwait(false);

                ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

                lock (_creationOrderSync)
                {
                    ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

                    _creationOrder.Add(created);
                    _instances[key] = created;
                    registered = true;
                }

                return created;
            }
            catch (Exception ex) when (!registered)
            {
                try
                {
                    await created.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception cleanupEx)
                {
                    throw new AggregateException(ex, cleanupEx);
                }

                throw;
            }
        }
        catch
        {
            _initializing.TryRemove(key, out _);
            throw;
        }
        finally
        {
            ActiveInitializationChain.Value = previousFrame;
        }
    }

    /// <summary>
    ///     Throws <see cref="InvalidOperationException" /> if <paramref name="key" /> is already on the active
    ///     initialization chain for the current async execution flow.
    /// </summary>
    /// <param name="key">The fixture type about to initialize.</param>
    private static void EnsureNoCycle(Type key)
    {
        var current = ActiveInitializationChain.Value;
        while (current is not null)
        {
            if (current.FixtureType == key)
            {
                var names = new List<string> { key.Name };
                var cursor = ActiveInitializationChain.Value;
                while (cursor is not null)
                {
                    names.Add(cursor.FixtureType.Name);
                    if (cursor.FixtureType == key)
                    {
                        break;
                    }

                    cursor = cursor.Parent;
                }

                names.Reverse();
                throw new InvalidOperationException(
                    $"Circular fixture dependency detected: {string.Join(" -> ", names)}.");
            }

            current = current.Parent;
        }
    }

    /// <summary>
    ///     Immutable linked-list node recording one fixture type currently initializing in the async call chain.
    /// </summary>
    private sealed class InitializationFrame
    {
        /// <summary>
        ///     Captures a fixture type and its parent initialization frame.
        /// </summary>
        /// <param name="fixtureType">The fixture type entering initialization.</param>
        /// <param name="parent">The enclosing initialization frame, if any.</param>
        public InitializationFrame(Type fixtureType, InitializationFrame? parent)
        {
            FixtureType = fixtureType;
            Parent = parent;
        }

        /// <summary>
        ///     Fixture type associated with this frame.
        /// </summary>
        public Type FixtureType { get; }

        /// <summary>
        ///     Enclosing fixture frame, or <see langword="null" /> at the root.
        /// </summary>
        public InitializationFrame? Parent { get; }
    }
}
