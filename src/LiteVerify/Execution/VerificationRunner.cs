using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using LiteVerify.Abstractions.Discovery;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Abstractions.Outcomes;

namespace LiteVerify.Execution;

/// <summary>
///     Orchestrates bounded parallel execution of discovered <see cref="TestDescriptor" /> items.
/// </summary>
/// <remarks>
///     Dispose the runner via <see cref="DisposeAsync" /> after execution so initialized fixtures and
///     session-scoped resources (such as database servers) are torn down cleanly.
/// </remarks>
public sealed class VerificationRunner : IAsyncDisposable
{
    /// <summary>
    ///     Registered verification manifests.
    /// </summary>
    private readonly IReadOnlyList<IVerificationManifest> _manifests;

    /// <summary>
    ///     Session fixture registry.
    /// </summary>
    private readonly IFixtureRegistry _fixtures;

    /// <summary>
    ///     Single-item executor.
    /// </summary>
    private readonly TestExecutor _executor;

    /// <summary>
    ///     Session-scoped resources disposed after all fixtures are torn down.
    /// </summary>
    private readonly IReadOnlyList<IAsyncDisposable> _sessionResources;

    /// <summary>
    ///     Named exclusive resource locks acquired in canonical ordinal order.
    /// </summary>
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _resourceLocks = new(StringComparer.Ordinal);

    /// <summary>
    ///     Tracks whether disposal has already started or completed.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Creates a runner over compiled manifests, fixtures, services, and session resources.
    /// </summary>
    /// <param name="manifests">The compiled verification manifests.</param>
    /// <param name="fixtures">The session fixture registry.</param>
    /// <param name="serviceFactories">Registered typed service factories.</param>
    /// <param name="sessionResources">Session-scoped resources disposed after fixtures.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="manifests" />, <paramref name="fixtures" />, or
    ///     <paramref name="sessionResources" /> is <see langword="null" />.
    /// </exception>
    internal VerificationRunner(
        IReadOnlyList<IVerificationManifest> manifests,
        IFixtureRegistry fixtures,
        IReadOnlyDictionary<Type, Func<object>> serviceFactories,
        IReadOnlyList<IAsyncDisposable> sessionResources)
    {
        _manifests = manifests ?? throw new ArgumentNullException(nameof(manifests));
        _fixtures = fixtures ?? throw new ArgumentNullException(nameof(fixtures));
        _executor = new TestExecutor(_fixtures, serviceFactories);
        _sessionResources = sessionResources ?? throw new ArgumentNullException(nameof(sessionResources));
    }

    /// <summary>
    ///     Returns every compiled <see cref="TestDescriptor" /> registered across all manifests in zero-reflection order.
    /// </summary>
    /// <returns>The discovered test descriptors.</returns>
    public IReadOnlyList<TestDescriptor> Discover()
    {
        var results = new List<TestDescriptor>();
        foreach (var manifest in _manifests)
        {
            results.AddRange(manifest.Tests);
        }

        return results;
    }

    /// <summary>
    ///     Executes <paramref name="descriptors" /> concurrently under <paramref name="options" />, invoking
    ///     optional lifecycle callbacks as each item starts and finishes.
    /// </summary>
    /// <param name="descriptors">The descriptors to execute.</param>
    /// <param name="options">Execution tuning options.</param>
    /// <param name="onStarting">Optional callback fired immediately before a descriptor begins.</param>
    /// <param name="onCompleted">Optional callback fired immediately after a descriptor finishes.</param>
    /// <param name="cancellationToken">Cancels scheduling and execution of remaining items.</param>
    /// <returns>All completed test reports in descriptor order.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="descriptors" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when the runner has already been disposed.
    /// </exception>
    public async Task<IReadOnlyList<TestReport>> RunAsync(
        IReadOnlyList<TestDescriptor> descriptors,
        RunOptions? options = null,
        Func<TestDescriptor, ValueTask>? onStarting = null,
        Func<TestReport, ValueTask>? onCompleted = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        if (descriptors.Count == 0)
        {
            return [];
        }

        var effectiveOptions = options ?? new RunOptions();
        var maxConcurrency = Math.Max(1, effectiveOptions.MaxConcurrency);
        var workerCount = Math.Min(maxConcurrency, descriptors.Count);

        var reports = new TestReport[descriptors.Count];
        var nextIndex = -1;
        var failed = 0;

        var workers = new Task[workerCount];
        for (var w = 0; w < workerCount; w++)
        {
            workers[w] = Task.Run(
                async () =>
                {
                    while (true)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var index = Interlocked.Increment(ref nextIndex);
                        if (index >= descriptors.Count)
                        {
                            break;
                        }

                        var descriptor = descriptors[index];
                        var resourceLocks = ResolveOrderedResourceLocks(descriptor.ExclusiveResources);
                        var acquiredResources = 0;

                        try
                        {
                            foreach (var resourceLock in resourceLocks)
                            {
                                await resourceLock.WaitAsync(cancellationToken).ConfigureAwait(false);
                                acquiredResources++;
                            }

                            if (effectiveOptions.FailFast && Volatile.Read(ref failed) != 0)
                            {
                                var skipped = new TestReport
                                {
                                    Descriptor = descriptor,
                                    Outcome = new TestOutcome.Skipped { Reason = "Skipped due to fail-fast." },
                                    StartedAtUtc = DateTimeOffset.UtcNow,
                                    Duration = TimeSpan.Zero,
                                };
                                reports[index] = skipped;
                                if (onCompleted is not null)
                                {
                                    await onCompleted(skipped).ConfigureAwait(false);
                                }

                                continue;
                            }

                            if (onStarting is not null)
                            {
                                await onStarting(descriptor).ConfigureAwait(false);
                            }

                            var report = await _executor
                                .ExecuteAsync(
                                    descriptor,
                                    effectiveOptions.ExplicitSeed,
                                    effectiveOptions.FailOnSkip,
                                    maxConcurrency,
                                    cancellationToken)
                                .ConfigureAwait(false);

                            reports[index] = report;

                            if (report.Outcome is TestOutcome.Failed or TestOutcome.Falsified or TestOutcome.Refuted)
                            {
                                Interlocked.Exchange(ref failed, 1);
                            }

                            if (onCompleted is not null)
                            {
                                await onCompleted(report).ConfigureAwait(false);
                            }
                        }
                        finally
                        {
                            for (var r = acquiredResources - 1; r >= 0; r--)
                            {
                                resourceLocks[r].Release();
                            }
                        }
                    }
                },
                cancellationToken);
        }

        await Task.WhenAll(workers).ConfigureAwait(false);
        return reports;
    }

    /// <summary>
    ///     Disposes the underlying fixture registry, session resources, and exclusive resource locks.
    /// </summary>
    /// <returns>Completes once fixtures, session resources, and resource locks are disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        List<Exception>? exceptions = null;

        try
        {
            await _fixtures.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            exceptions ??= [];
            exceptions.Add(ex);
        }

        for (var i = _sessionResources.Count - 1; i >= 0; i--)
        {
            try
            {
                await _sessionResources[i].DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                exceptions ??= [];
                exceptions.Add(ex);
            }
        }

        foreach (var resourceLock in _resourceLocks.Values)
        {
            try
            {
                resourceLock.Dispose();
            }
            catch (Exception ex)
            {
                exceptions ??= [];
                exceptions.Add(ex);
            }
        }

        _resourceLocks.Clear();

        if (exceptions is not null)
        {
            if (exceptions.Count == 1)
            {
                ExceptionDispatchInfo.Capture(exceptions[0]).Throw();
            }

            throw new AggregateException("One or more runner resources failed during disposal.", exceptions);
        }
    }

    /// <summary>
    ///     Resolves distinct exclusive resource names into canonically sorted semaphores.
    /// </summary>
    /// <param name="exclusiveResources">The resource names declared on the descriptor.</param>
    /// <returns>An array of semaphores ordered by ordinal resource name.</returns>
    private SemaphoreSlim[] ResolveOrderedResourceLocks(IReadOnlyList<string> exclusiveResources)
    {
        if (exclusiveResources.Count == 0)
        {
            return [];
        }

        if (exclusiveResources.Count == 1)
        {
            var single = exclusiveResources[0];
            if (string.IsNullOrWhiteSpace(single))
            {
                return [];
            }

            return [_resourceLocks.GetOrAdd(single, static _ => new SemaphoreSlim(1, 1))];
        }

        var orderedNames = exclusiveResources
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        if (orderedNames.Length == 0)
        {
            return [];
        }

        var locks = new SemaphoreSlim[orderedNames.Length];
        for (var i = 0; i < orderedNames.Length; i++)
        {
            locks[i] = _resourceLocks.GetOrAdd(orderedNames[i], static _ => new SemaphoreSlim(1, 1));
        }

        return locks;
    }
}
