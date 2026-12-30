using LiteVerify.Abstractions.Determinism;

namespace LiteVerify.Randomness;

/// <summary>
///     Fast, zero-allocation 64-bit PCG pseudo-random generator seeded deterministically from a <see cref="Seed" />.
/// </summary>
internal sealed class PcgRandom : IRandomGenerator
{
    /// <summary>
    ///     LCG multiplier constant for 64-bit PCG state advancement.
    /// </summary>
    private const ulong Multiplier = 6364136223846793005UL;

    /// <summary>
    ///     Odd stream increment ensuring maximal period.
    /// </summary>
    private const ulong Increment = 1442695040888963407UL;

    /// <summary>
    ///     Current internal 64-bit LCG state.
    /// </summary>
    private ulong _state;

    /// <summary>
    ///     Creates a PCG64 generator initialized from <paramref name="seed" />.
    /// </summary>
    /// <param name="seed">The deterministic seed.</param>
    public PcgRandom(Seed seed)
    {
        Seed = seed;
        _state = 0UL;
        _ = NextUInt64();
        _state += seed.Value;
        _ = NextUInt64();
    }

    /// <inheritdoc />
    public Seed Seed { get; }

    /// <inheritdoc />
    public ulong NextUInt64()
    {
        var state = _state;
        _state = (state * Multiplier) + Increment;
        var word = ((state >> (int)((state >> 59) + 5)) ^ state) * 12605985483714917081UL;
        return (word >> 43) ^ word;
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
    ///     Returns an unbiased value in [0, <paramref name="bound" />).
    /// </summary>
    /// <param name="bound">The positive exclusive upper bound.</param>
    /// <returns>An unbiased integer below <paramref name="bound" />.</returns>
    private ulong NextBounded(ulong bound)
    {
        var threshold = (0UL - bound) % bound;
        while (true)
        {
            var value = NextUInt64();
            if (value >= threshold)
            {
                return value % bound;
            }
        }
    }
}
