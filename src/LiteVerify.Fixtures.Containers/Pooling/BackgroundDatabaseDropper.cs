using System.Threading.Channels;

namespace LiteVerify.Fixtures.Containers;

/// <summary>
///     Asynchronous background queue that drops disposable databases concurrently without blocking lease teardown.
/// </summary>
/// <remarks>
///     Worker tasks are started lazily on the first <see cref="Enqueue" /> call. Drop failures are contained per item
///     so one failing database drop cannot stall the rest of the queue.
/// </remarks>
public sealed class BackgroundDatabaseDropper : IAsyncDisposable
{
    private readonly Func<string, CancellationToken, ValueTask> _dropDatabaseAsync;

    private readonly int _maxConcurrency;

    private readonly Channel<string> _queue;

    private readonly Lock _workerLock = new();

    private Task[]? _workers;

    private int _disposed;

    /// <summary>
    ///     Creates a background database dropper invoking <paramref name="dropDatabaseAsync" /> with bounded concurrency.
    /// </summary>
    /// <param name="dropDatabaseAsync">Delegate that drops a single database by name.</param>
    /// <param name="maxConcurrency">Maximum number of concurrent drop operations (must be at least 1).</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="dropDatabaseAsync" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="maxConcurrency" /> is less than 1.
    /// </exception>
    public BackgroundDatabaseDropper(
        Func<string, CancellationToken, ValueTask> dropDatabaseAsync,
        int maxConcurrency = 4)
    {
        _dropDatabaseAsync = dropDatabaseAsync ?? throw new ArgumentNullException(nameof(dropDatabaseAsync));
        ArgumentOutOfRangeException.ThrowIfLessThan(maxConcurrency, 1);

        _maxConcurrency = maxConcurrency;
        _queue = Channel.CreateUnbounded<string>(new UnboundedChannelOptions
        {
            SingleReader = maxConcurrency == 1,
        });
    }

    /// <summary>
    ///     Enqueues <paramref name="databaseName" /> for non-blocking background removal.
    /// </summary>
    /// <param name="databaseName">The database name to drop.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="databaseName" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public void Enqueue(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        if (_disposed != 0)
        {
            return;
        }

        EnsureWorkersStarted();
        _queue.Writer.TryWrite(databaseName);
    }

    /// <summary>
    ///     Drops all databases in <paramref name="databaseNames" /> concurrently up to the configured concurrency limit
    ///     and waits for the batch to finish.
    /// </summary>
    /// <param name="databaseNames">The database names to drop.</param>
    /// <param name="cancellationToken">Cancels waiting for the batch drop to finish.</param>
    /// <returns>Completes when every database drop attempt in the batch has finished.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="databaseNames" /> is <see langword="null" />.
    /// </exception>
    public async ValueTask DropManyAsync(
        IEnumerable<string> databaseNames,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(databaseNames);

        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = _maxConcurrency,
            CancellationToken = cancellationToken,
        };

        await Parallel.ForEachAsync(
            databaseNames,
            options,
            async (databaseName, ct) =>
            {
                if (string.IsNullOrWhiteSpace(databaseName))
                {
                    return;
                }

                try
                {
                    await _dropDatabaseAsync(databaseName, ct).ConfigureAwait(false);
                }
                catch (Exception) when (!ct.IsCancellationRequested)
                {
                    // Best-effort drop: a single failure must not abort the remaining batch.
                }
            }).ConfigureAwait(false);
    }

    /// <summary>
    ///     Completes the queue and waits for all background worker tasks to finish draining queued drops.
    /// </summary>
    /// <returns>Completes when all background workers have exited.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _queue.Writer.TryComplete();

        Task[]? workers;
        lock (_workerLock)
        {
            workers = _workers;
            _workers = null;
        }

        if (workers is not null)
        {
            await Task.WhenAll(workers).ConfigureAwait(false);
        }
    }

    private void EnsureWorkersStarted()
    {
        if (_workers is not null)
        {
            return;
        }

        lock (_workerLock)
        {
            if (_workers is not null || _disposed != 0)
            {
                return;
            }

            var workers = new Task[_maxConcurrency];
            for (var i = 0; i < _maxConcurrency; i++)
            {
                workers[i] = Task.Run(RunWorkerAsync);
            }

            _workers = workers;
        }
    }

    private async Task RunWorkerAsync()
    {
        var reader = _queue.Reader;
        while (await reader.WaitToReadAsync(CancellationToken.None).ConfigureAwait(false))
        {
            while (reader.TryRead(out var databaseName))
            {
                try
                {
                    await _dropDatabaseAsync(databaseName, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Best-effort drop: a single failure must not stall the remaining queue.
                }
            }
        }
    }
}
