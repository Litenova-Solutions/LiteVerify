namespace LiteVerify.Abstractions.Determinism;

/// <summary>
///     Execution context passed into every <c>[Property]</c> method.
/// </summary>
public sealed class PropertyContext
{
    /// <summary>
    ///     Deterministic seed governing this generated case.
    /// </summary>
    public required Seed Seed { get; init; }

    /// <summary>
    ///     Deterministic PRNG initialized for this case.
    /// </summary>
    public required IRandomGenerator Random { get; init; }

    /// <summary>
    ///     Zero-based case index within the property sweep.
    /// </summary>
    public required int CaseIndex { get; init; }

    /// <summary>
    ///     Target complexity scale for generated inputs (smaller during shrinking).
    /// </summary>
    public required int Size { get; init; }
}
