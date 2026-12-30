using LiteVerify.Abstractions.Determinism;

namespace LiteVerify.Streams;

/// <summary>
///     Configures chunk splitting, virtual clock latency, and deterministic fault injection for
///     <see cref="FaultInjectingDuplexStream" /> pairs.
/// </summary>
public sealed class StreamFaultOptions
{
    /// <summary>
    ///     Maximum bytes returned per read operation when greater than zero.
    /// </summary>
    public int MaxReadChunkBytes { get; init; }

    /// <summary>
    ///     Optional seeded generator used to vary read chunk sizes between 1 and <see cref="MaxReadChunkBytes" />.
    /// </summary>
    public IRandomGenerator? Random { get; init; }

    /// <summary>
    ///     Optional virtual clock advanced on read and write operations when latency is configured.
    /// </summary>
    public SimulatedClock? Clock { get; init; }

    /// <summary>
    ///     Virtual delay applied before returning from read operations when <see cref="Clock" /> is set.
    /// </summary>
    public TimeSpan ReadLatency { get; init; }

    /// <summary>
    ///     Virtual delay applied before completing write operations when <see cref="Clock" /> is set.
    /// </summary>
    public TimeSpan WriteLatency { get; init; }

    /// <summary>
    ///     Optional byte threshold after which read or write operations throw the configured fault exception.
    /// </summary>
    public long? FailAfterBytes { get; init; }

    /// <summary>
    ///     Optional byte threshold after which read operations report premature end-of-stream (0 bytes).
    /// </summary>
    public long? InjectEofAfterBytes { get; init; }

    /// <summary>
    ///     Optional factory producing the exception thrown when <see cref="FailAfterBytes" /> triggers.
    /// </summary>
    public Func<Exception>? FaultExceptionFactory { get; init; }
}
