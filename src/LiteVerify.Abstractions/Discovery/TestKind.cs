namespace LiteVerify.Abstractions.Discovery;

/// <summary>
///     Identifies which of the four LiteVerify verification primitives a descriptor executes.
/// </summary>
public enum TestKind
{
    /// <summary>
    ///     A single deterministic test or explicit tabular case row.
    /// </summary>
    Test = 0,

    /// <summary>
    ///     A property-based invariant executed across generated inputs with shrinking.
    /// </summary>
    Property = 1,

    /// <summary>
    ///     A deterministic virtual-time simulation executed across seeded universes.
    /// </summary>
    Simulation = 2,

    /// <summary>
    ///     A formal SMT theorem proved over constrained symbolic terms.
    /// </summary>
    Theorem = 3,
}
