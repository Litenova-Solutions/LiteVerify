namespace LiteVerify.SourceGen.Discovery.Models;

/// <summary>
///     Kind of verification attribute applied to a discovered method.
/// </summary>
internal enum VerificationKind
{
    /// <summary>
    ///     Standard example-based or tabular <c>[Test]</c> method.
    /// </summary>
    Test,

    /// <summary>
    ///     Property-based <c>[Property]</c> method.
    /// </summary>
    Property,

    /// <summary>
    ///     Deterministic <c>[Simulation]</c> method.
    /// </summary>
    Simulation,

    /// <summary>
    ///     Formal <c>[Theorem]</c> proof method.
    /// </summary>
    Theorem,
}
