using System.Collections.Concurrent;
using System.Threading.Channels;

namespace LiteVerify.Fixtures.Containers;

/// <summary>
///     Thread-safe bounded pool of reusable savepoint database names with creation tracking for deterministic teardown.
/// </summary>
public sealed class SavepointDatabasePool
{
    private readonly Channel<string> _pool;

    private readonly Action<string>? _onOverflowReturn;

    private readonly ConcurrentDictionary<string, byte> _tracked = new(StringComparer.Ordinal);

    private int _createdCount;

    /// <summary>
    ///     Creates a bounded savepoint database pool with an optional maximum size and overflow callback.
    /// </summary>
    /// <param name="maxPoolSize">
    ///     Maximum number of databases managed by the pool, or <see langword="null" /> to use
    ///     <see cref="DefaultMaxPoolSize" />.
    /// </param>
    /// <param name="onOverflowReturn">
    ///     Optional callback invoked when a database is returned after the pool has been completed or cannot accept it.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="maxPoolSize" /> is specified and less than 1.
    /// </exception>
    public SavepointDatabasePool(int? maxPoolSize = null, Action<string>? onOverflowReturn = null)
    {
        var resolvedMaxPoolSize = maxPoolSize ?? DefaultMaxPoolSize;
        ArgumentOutOfRangeException.ThrowIfLessThan(resolvedMaxPoolSize, 1);

        MaxPoolSize = resolvedMaxPoolSize;
        _onOverflowReturn = onOverflowReturn;
        _pool = Channel.CreateBounded<string>(new BoundedChannelOptions(resolvedMaxPoolSize)
        {
            FullMode = BoundedChannelFullMode.Wait,
        });
    }

    /// <summary>
    ///     Default pool capacity clamped between 2 and 8 based on the host processor count.
    /// </summary>
    public static int DefaultMaxPoolSize => Math.Clamp(Environment.ProcessorCount, 2, 8);

    /// <summary>
    ///     Maximum number of databases this pool creates and holds concurrently.
    /// </summary>
    public int MaxPoolSize { get; }

    /// <summary>
    ///     Rents an available pooled database name, creating a new database when the pool is empty and below capacity,
    ///     or waiting until an active database is returned.
    /// </summary>
    /// <param name="createDatabaseAsync">Factory delegate invoked to provision a new database when budget permits.</param>
    /// <param name="cancellationToken">Cancels database creation or waiting for a returned database.</param>
    /// <returns>The rented database name.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="createDatabaseAsync" /> is <see langword="null" />.
    /// </exception>
    public async ValueTask<string> RentAsync(
        Func<CancellationToken, ValueTask<string>> createDatabaseAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(createDatabaseAsync);

        if (_pool.Reader.TryRead(out var pooled))
        {
            return pooled;
        }

        var slot = Interlocked.Increment(ref _createdCount);
        if (slot <= MaxPoolSize)
        {
            try
            {
                var created = await createDatabaseAsync(cancellationToken).ConfigureAwait(false);
                TrackCreated(created);
                return created;
            }
            catch
            {
                Interlocked.Decrement(ref _createdCount);
                throw;
            }
        }

        Interlocked.Decrement(ref _createdCount);
        return await _pool.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Returns a rented database name to the pool, invoking the overflow callback if the pool is closed or full.
    /// </summary>
    /// <param name="databaseName">The database name to return.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="databaseName" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public void Return(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        if (!_pool.Writer.TryWrite(databaseName))
        {
            _onOverflowReturn?.Invoke(databaseName);
        }
    }

    /// <summary>
    ///     Records a created database name so it is returned by <see cref="DrainAllCreated" /> during teardown even if
    ///     never returned to the pool.
    /// </summary>
    /// <param name="databaseName">The created database name to track.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="databaseName" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public void TrackCreated(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        _tracked.TryAdd(databaseName, 0);
    }

    /// <summary>
    ///     Completes the pool writer and drains all currently pooled database names for cleanup.
    /// </summary>
    /// <returns>The database names that were sitting idle in the pool.</returns>
    public IReadOnlyList<string> DrainAll()
    {
        _pool.Writer.TryComplete();
        List<string> drained = [];
        while (_pool.Reader.TryRead(out var name))
        {
            drained.Add(name);
        }

        return drained;
    }

    /// <summary>
    ///     Completes the pool writer, empties the pool channel, and returns every unique database name tracked since
    ///     pool creation.
    /// </summary>
    /// <returns>All tracked database names, including any that were checked out or orphaned.</returns>
    public IReadOnlyList<string> DrainAllCreated()
    {
        _pool.Writer.TryComplete();
        while (_pool.Reader.TryRead(out _))
        {
            // Discard buffered entries; all created names are collected from _tracked below.
        }

        List<string> all = [.. _tracked.Keys];
        foreach (var name in all)
        {
            _tracked.TryRemove(name, out _);
        }

        return all;
    }
}
