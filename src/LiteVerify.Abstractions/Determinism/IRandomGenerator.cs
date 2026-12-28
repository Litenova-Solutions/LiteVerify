namespace LiteVerify.Abstractions.Determinism;

/// <summary>
///     Seeded deterministic pseudo-random generator used by properties and simulations.
/// </summary>
public interface IRandomGenerator
{
    /// <summary>
    ///     Root seed that initialized this generator.
    /// </summary>
    Seed Seed { get; }

    /// <summary>
    ///     Returns the next unsigned 64-bit pseudo-random integer.
    /// </summary>
    /// <returns>A uniformly distributed 64-bit unsigned integer.</returns>
    ulong NextUInt64();

    /// <summary>
    ///     Returns a 32-bit integer in the half-open interval [<paramref name="minInclusive" />, <paramref name="maxExclusive" />).
    /// </summary>
    /// <param name="minInclusive">The inclusive lower bound.</param>
    /// <param name="maxExclusive">The exclusive upper bound.</param>
    /// <returns>A pseudo-random integer within the specified bounds.</returns>
    int NextInt(int minInclusive, int maxExclusive);

    /// <summary>
    ///     Returns a 64-bit integer in the half-open interval [<paramref name="minInclusive" />, <paramref name="maxExclusive" />).
    /// </summary>
    /// <param name="minInclusive">The inclusive lower bound.</param>
    /// <param name="maxExclusive">The exclusive upper bound.</param>
    /// <returns>A pseudo-random 64-bit integer within the specified bounds.</returns>
    long NextInt64(long minInclusive, long maxExclusive);

    /// <summary>
    ///     Returns a double in the half-open interval [0.0, 1.0).
    /// </summary>
    /// <returns>A uniformly distributed floating-point number.</returns>
    double NextDouble();

    /// <summary>
    ///     Returns <see langword="true" /> with the specified <paramref name="probability" /> in [0.0, 1.0].
    /// </summary>
    /// <param name="probability">The probability of returning <see langword="true" />.</param>
    /// <returns>A seeded boolean outcome.</returns>
    bool NextBool(double probability = 0.5);

    /// <summary>
    ///     Selects one element uniformly at random from <paramref name="items" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="items">The non-empty list of candidate items.</param>
    /// <returns>The chosen element.</returns>
    TItem Pick<TItem>(IReadOnlyList<TItem> items);
}
