using LiteVerify.Abstractions.Determinism;

namespace LiteVerify.Randomness;

/// <summary>
///     Deterministic pseudo-random generator that records drawn values during property execution and supports
///     choice-sequence replay and shrinking for minimal counterexamples.
/// </summary>
internal sealed class ShrinkableRandom : IRandomGenerator
{
    /// <summary>
    ///     Optional replay tape consumed before falling back to <see cref="_fallback" />.
    /// </summary>
    private readonly IReadOnlyList<ulong>? _replayTape;

    /// <summary>
    ///     Underlying PRNG used in recording mode or once the replay tape is exhausted.
    /// </summary>
    private readonly PcgRandom _fallback;

    /// <summary>
    ///     Recorded draw sequence emitted by this generator instance.
    /// </summary>
    private readonly List<ulong> _recordedDraws = [];

    /// <summary>
    ///     Current index into <see cref="_replayTape" /> during replay.
    /// </summary>
    private int _replayIndex;

    /// <summary>
    ///     Creates a shrinkable generator in recording mode.
    /// </summary>
    /// <param name="seed">The deterministic seed.</param>
    public ShrinkableRandom(Seed seed)
    {
        Seed = seed;
        _fallback = new PcgRandom(seed);
    }

    /// <summary>
    ///     Creates a shrinkable generator in replay mode backed by <paramref name="replayTape" />.
    /// </summary>
    /// <param name="seed">The fallback seed used after <paramref name="replayTape" /> is exhausted.</param>
    /// <param name="replayTape">The recorded draw sequence to replay.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="replayTape" /> is <see langword="null" />.
    /// </exception>
    public ShrinkableRandom(Seed seed, IReadOnlyList<ulong> replayTape)
    {
        ArgumentNullException.ThrowIfNull(replayTape);
        Seed = seed;
        _replayTape = replayTape;
        _fallback = new PcgRandom(seed);
    }

    /// <inheritdoc />
    public Seed Seed { get; }

    /// <summary>
    ///     Recorded draw values produced during this execution.
    /// </summary>
    public IReadOnlyList<ulong> RecordedDraws => _recordedDraws;

    /// <inheritdoc />
    public ulong NextUInt64()
    {
        ulong value;
        if (_replayTape is not null && _replayIndex < _replayTape.Count)
        {
            value = _replayTape[_replayIndex++];
        }
        else
        {
            value = _fallback.NextUInt64();
        }

        _recordedDraws.Add(value);
        return value;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="minInclusive" /> is greater than or equal to <paramref name="maxExclusive" />.
    /// </exception>
    public int NextInt(int minInclusive, int maxExclusive)
    {
        if (minInclusive >= maxExclusive)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxExclusive),
                "maxExclusive must be strictly greater than minInclusive.");
        }

        var range = (ulong)((long)maxExclusive - minInclusive);
        return (int)(minInclusive + (long)NextBounded(range));
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="minInclusive" /> is greater than or equal to <paramref name="maxExclusive" />.
    /// </exception>
    public long NextInt64(long minInclusive, long maxExclusive)
    {
        if (minInclusive >= maxExclusive)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxExclusive),
                "maxExclusive must be strictly greater than minInclusive.");
        }

        var range = (ulong)(maxExclusive - minInclusive);
        return minInclusive + (long)NextBounded(range);
    }

    /// <inheritdoc />
    public double NextDouble()
    {
        return (NextUInt64() >> 11) * (1.0 / (1UL << 53));
    }

    /// <inheritdoc />
    public bool NextBool(double probability = 0.5)
    {
        if (probability <= 0.0)
        {
            return false;
        }

        if (probability >= 1.0)
        {
            return true;
        }

        return NextDouble() < probability;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="items" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="items" /> is empty.
    /// </exception>
    public TItem Pick<TItem>(IReadOnlyList<TItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
        {
            throw new ArgumentException("Cannot pick from an empty collection.", nameof(items));
        }

        return items[NextInt(0, items.Count)];
    }

    /// <summary>
    ///     Generates candidate shrunk choice sequences by removing contiguous chunks and shrinking individual
    ///     drawn values toward zero.
    /// </summary>
    /// <param name="tape">The failing choice sequence.</param>
    /// <returns>Candidate tapes ordered from coarsest reductions to fine value reductions.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="tape" /> is <see langword="null" />.
    /// </exception>
    public static IEnumerable<IReadOnlyList<ulong>> GenerateShrinkCandidates(IReadOnlyList<ulong> tape)
    {
        ArgumentNullException.ThrowIfNull(tape);

        if (tape.Count == 0)
        {
            yield break;
        }

        for (var chunkSize = tape.Count / 2; chunkSize >= 1; chunkSize /= 2)
        {
            for (var start = tape.Count - chunkSize; start >= 0; start -= chunkSize)
            {
                var candidate = new ulong[tape.Count - chunkSize];
                for (var i = 0; i < start; i++)
                {
                    candidate[i] = tape[i];
                }

                for (var i = start + chunkSize; i < tape.Count; i++)
                {
                    candidate[i - chunkSize] = tape[i];
                }

                yield return candidate;
            }
        }

        for (var i = 0; i < tape.Count; i++)
        {
            var current = tape[i];
            if (current == 0UL)
            {
                continue;
            }

            var zeroed = CopyTape(tape);
            zeroed[i] = 0UL;
            yield return zeroed;

            var halvedValue = current / 2UL;
            if (halvedValue > 0UL && halvedValue < current)
            {
                var halved = CopyTape(tape);
                halved[i] = halvedValue;
                yield return halved;
            }
        }
    }

    /// <summary>
    ///     Returns a value in [0, <paramref name="bound" />) and records the bounded draw for replay and shrinking.
    /// </summary>
    /// <param name="bound">The positive exclusive upper bound.</param>
    /// <returns>A value strictly less than <paramref name="bound" />.</returns>
    private ulong NextBounded(ulong bound)
    {
        ulong value;
        if (_replayTape is not null && _replayIndex < _replayTape.Count)
        {
            value = _replayTape[_replayIndex++] % bound;
            _recordedDraws.Add(value);
            return value;
        }

        var threshold = (0UL - bound) % bound;
        while (true)
        {
            var candidate = _fallback.NextUInt64();
            if (candidate >= threshold)
            {
                value = candidate % bound;
                _recordedDraws.Add(value);
                return value;
            }
        }
    }

    /// <summary>
    ///     Creates a mutable copy of <paramref name="tape" />.
    /// </summary>
    /// <param name="tape">The source tape.</param>
    /// <returns>A copied array containing the same elements.</returns>
    private static ulong[] CopyTape(IReadOnlyList<ulong> tape)
    {
        var copy = new ulong[tape.Count];
        for (var i = 0; i < tape.Count; i++)
        {
            copy[i] = tape[i];
        }

        return copy;
    }
}
