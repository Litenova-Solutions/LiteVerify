namespace LiteVerify.Streams;

/// <summary>
///     In-memory bidirectional <see cref="Stream" /> supporting deterministic chunk splitting, virtual-clock
///     latency, half-close semantics, and scripted fault injection.
/// </summary>
/// <remarks>
///     Always dispose both endpoints returned by <see cref="CreatePair" /> so waiting readers observe EOF
///     instead of hanging. Individual channels are thread-safe for concurrent reader and writer endpoints,
///     and seeking or querying <see cref="Length" /> or <see cref="Position" /> throws
///     <see cref="NotSupportedException" />.
/// </remarks>
public sealed class FaultInjectingDuplexStream : Stream
{
    /// <summary>
    ///     Inbound unidirectional channel read by this endpoint.
    /// </summary>
    private readonly DuplexChannel _inbound;

    /// <summary>
    ///     Outbound unidirectional channel written by this endpoint.
    /// </summary>
    private readonly DuplexChannel _outbound;

    /// <summary>
    ///     Fault and framing configuration governing this endpoint.
    /// </summary>
    private readonly StreamFaultOptions _options;

    /// <summary>
    ///     Synchronizes write threshold checks and byte-count updates across concurrent writers.
    /// </summary>
    private readonly Lock _writeSync = new();

    /// <summary>
    ///     Cumulative bytes read from <see cref="_inbound" />.
    /// </summary>
    private long _bytesRead;

    /// <summary>
    ///     Cumulative bytes written to <see cref="_outbound" />.
    /// </summary>
    private long _bytesWritten;

    /// <summary>
    ///     Tracks whether this endpoint has been disposed.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Creates one endpoint of a connected duplex stream pair.
    /// </summary>
    /// <param name="inbound">The channel read by this endpoint.</param>
    /// <param name="outbound">The channel written by this endpoint.</param>
    /// <param name="options">Fault injection and framing options.</param>
    private FaultInjectingDuplexStream(
        DuplexChannel inbound,
        DuplexChannel outbound,
        StreamFaultOptions options)
    {
        _inbound = inbound;
        _outbound = outbound;
        _options = options;
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => true;

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always thrown because duplex streams do not have a fixed length.</exception>
    public override long Length => throw new NotSupportedException("Duplex stream does not support Length.");

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always thrown because duplex streams do not track a seek position.</exception>
    public override long Position
    {
        get => throw new NotSupportedException("Duplex stream does not support Position.");
        set => throw new NotSupportedException("Duplex stream does not support Position.");
    }

    /// <summary>
    ///     Creates a connected pair of in-memory duplex streams sharing the supplied fault options.
    /// </summary>
    /// <param name="options">Optional fault injection and chunking configuration.</param>
    /// <returns>The connected left and right endpoints.</returns>
    public static (FaultInjectingDuplexStream Left, FaultInjectingDuplexStream Right) CreatePair(
        StreamFaultOptions? options = null)
    {
        var effectiveOptions = options ?? new StreamFaultOptions();
        var leftToRight = new DuplexChannel();
        var rightToLeft = new DuplexChannel();

        var left = new FaultInjectingDuplexStream(rightToLeft, leftToRight, effectiveOptions);
        var right = new FaultInjectingDuplexStream(leftToRight, rightToLeft, effectiveOptions);
        return (left, right);
    }

    /// <summary>
    ///     Signals end-of-stream to the peer's reader without closing this endpoint's inbound channel.
    /// </summary>
    public void CompleteWrites()
    {
        _outbound.Complete();
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        return cancellationToken.IsCancellationRequested
            ? Task.FromCanceled(cancellationToken)
            : Task.CompletedTask;
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();
    }

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this stream endpoint has been disposed.
    /// </exception>
    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();

        if (buffer.Length == 0)
        {
            return 0;
        }

        if (_options.Clock is not null && _options.ReadLatency > TimeSpan.Zero)
        {
            _options.Clock.Advance(_options.ReadLatency);
        }

        var currentRead = Volatile.Read(ref _bytesRead);
        if (_options.FailAfterBytes is { } failAt && currentRead >= failAt)
        {
            throw CreateFaultException();
        }

        if (_options.InjectEofAfterBytes is { } eofAt && currentRead >= eofAt)
        {
            return 0;
        }

        var allowed = buffer.Length;
        if (_options.MaxReadChunkBytes > 0 && _options.MaxReadChunkBytes < allowed)
        {
            allowed = _options.MaxReadChunkBytes;
        }

        if (_options.FailAfterBytes is { } readFailLimit && currentRead + allowed > readFailLimit)
        {
            var remaining = readFailLimit - currentRead;
            if (remaining <= 0)
            {
                throw CreateFaultException();
            }

            allowed = (int)remaining;
        }

        if (_options.InjectEofAfterBytes is { } readEofLimit && currentRead + allowed > readEofLimit)
        {
            var remaining = readEofLimit - currentRead;
            if (remaining <= 0)
            {
                return 0;
            }

            allowed = (int)remaining;
        }

        if (_options.Random is not null && allowed > 1)
        {
            allowed = _options.Random.NextInt(1, allowed + 1);
        }

        var read = await _inbound.ReadAsync(buffer[..allowed], cancellationToken).ConfigureAwait(false);
        if (read > 0)
        {
            Interlocked.Add(ref _bytesRead, read);
        }

        return read;
    }

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        WriteCore(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc />
    public override ValueTask WriteAsync(
        ReadOnlyMemory<byte> buffer,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled(cancellationToken);
        }

        WriteCore(buffer.Span);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always thrown because duplex streams do not support seeking.</exception>
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException("Duplex stream does not support Seek.");
    }

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always thrown because duplex streams do not support resizing.</exception>
    public override void SetLength(long value)
    {
        throw new NotSupportedException("Duplex stream does not support SetLength.");
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _outbound.Complete();
            _inbound.Complete();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    ///     Writes <paramref name="data" /> to the outbound channel after applying latency and fault checks.
    /// </summary>
    /// <param name="data">The bytes to transmit.</param>
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this stream endpoint has been disposed.
    /// </exception>
    private void WriteCore(ReadOnlySpan<byte> data)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        if (_options.Clock is not null && _options.WriteLatency > TimeSpan.Zero)
        {
            _options.Clock.Advance(_options.WriteLatency);
        }

        lock (_writeSync)
        {
            if (_options.FailAfterBytes is { } failAt && _bytesWritten + data.Length > failAt)
            {
                throw CreateFaultException();
            }

            _outbound.Write(data);
            _bytesWritten += data.Length;
        }
    }

    /// <summary>
    ///     Creates the configured fault exception instance.
    /// </summary>
    /// <returns>The exception to throw.</returns>
    private Exception CreateFaultException()
    {
        return _options.FaultExceptionFactory?.Invoke() ?? new IOException("Injected stream fault.");
    }

    /// <summary>
    ///     Thread-safe unidirectional byte queue backing one direction of a duplex stream pair.
    /// </summary>
    private sealed class DuplexChannel
    {
        /// <summary>
        ///     Synchronizes access to <see cref="_buffer" />, <see cref="_completed" />, and <see cref="_waiter" />.
        /// </summary>
        private readonly Lock _sync = new();

        /// <summary>
        ///     Queued unread bytes awaiting consumption.
        /// </summary>
        private readonly Queue<byte> _buffer = new();

        /// <summary>
        ///     Whether the writer side has signaled end-of-stream.
        /// </summary>
        private bool _completed;

        /// <summary>
        ///     Pending reader notification task, if any.
        /// </summary>
        private TaskCompletionSource<bool>? _waiter;

        /// <summary>
        ///     Appends <paramref name="data" /> to the queue and wakes any waiting reader.
        /// </summary>
        /// <param name="data">The bytes to enqueue.</param>
        public void Write(ReadOnlySpan<byte> data)
        {
            TaskCompletionSource<bool>? toRelease;
            lock (_sync)
            {
                if (_completed)
                {
                    throw new IOException("Cannot write to a closed duplex stream channel.");
                }

                for (var i = 0; i < data.Length; i++)
                {
                    _buffer.Enqueue(data[i]);
                }

                toRelease = _waiter;
                _waiter = null;
            }

            toRelease?.TrySetResult(true);
        }

        /// <summary>
        ///     Marks the channel as complete and wakes any waiting reader so it observes EOF.
        /// </summary>
        public void Complete()
        {
            TaskCompletionSource<bool>? toRelease;
            lock (_sync)
            {
                _completed = true;
                toRelease = _waiter;
                _waiter = null;
            }

            toRelease?.TrySetResult(false);
        }

        /// <summary>
        ///     Reads up to <paramref name="destination" /> length bytes, waiting asynchronously until data or EOF arrives.
        /// </summary>
        /// <param name="destination">The target buffer.</param>
        /// <param name="cancellationToken">Cancels the wait.</param>
        /// <returns>The number of bytes read, or 0 at EOF.</returns>
        public async ValueTask<int> ReadAsync(Memory<byte> destination, CancellationToken cancellationToken)
        {
            while (true)
            {
                TaskCompletionSource<bool> waiter;
                lock (_sync)
                {
                    if (_buffer.Count > 0)
                    {
                        var count = Math.Min(destination.Length, _buffer.Count);
                        var span = destination.Span;
                        for (var i = 0; i < count; i++)
                        {
                            span[i] = _buffer.Dequeue();
                        }

                        return count;
                    }

                    if (_completed)
                    {
                        return 0;
                    }

                    waiter = _waiter ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                }

                _ = await waiter.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
