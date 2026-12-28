using LiteVerify.Abstractions.Determinism;

namespace LiteVerify.Simulation;

/// <summary>
///     Samples diverse per-seed <see cref="FaultProfile" /> configurations so each simulation universe
///     stresses a distinct subset of failure modes rather than one uniform average.
/// </summary>
internal static class FaultProfileSampler
{
    /// <summary>
    ///     Generates a deterministic <see cref="FaultProfile" /> from <paramref name="random" />.
    /// </summary>
    /// <param name="random">The seeded PRNG for the current simulation universe.</param>
    /// <param name="runIndex">The zero-based run index (run 0 always starts clean with zero injected faults).</param>
    /// <returns>A deterministic fault profile.</returns>
    public static FaultProfile Sample(IRandomGenerator random, int runIndex)
    {
        ArgumentNullException.ThrowIfNull(random);

        if (runIndex == 0)
        {
            return FaultProfile.None;
        }

        return new FaultProfile
        {
            DuplicateDeliveryRate = random.NextBool(0.5) ? random.NextDouble() * 0.25 : 0.0,
            MessageDropRate = random.NextBool(0.4) ? random.NextDouble() * 0.15 : 0.0,
            TransientFailureRate = random.NextBool(0.5) ? random.NextDouble() * 0.20 : 0.0,
            ReorderRate = random.NextBool(0.5) ? random.NextDouble() * 0.30 : 0.0,
            LeaseExpiryRate = random.NextBool(0.35) ? random.NextDouble() * 0.15 : 0.0,
        };
    }
}
