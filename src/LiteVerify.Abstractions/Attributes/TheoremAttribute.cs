namespace LiteVerify.Abstractions.Attributes;

/// <summary>
///     Marks a public method as a formal SMT mathematical theorem proved over all constrained inputs.
/// </summary>
/// <remarks>
///     Register an SMT solver adapter (such as <c>LiteVerify.Theorems.Z3</c>) on the verification builder so the
///     runner injects a fresh solver into each theorem method. A theorem passes when the negated invariant is
///     unsatisfiable (<c>UNSAT</c>) and fails with concrete counterexample assignments when satisfiable (<c>SAT</c>).
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class TheoremAttribute : Attribute
{
    /// <summary>
    ///     Optional display name.
    /// </summary>
    public string? DisplayName { get; init; }

    /// <summary>
    ///     Optional skip reason.
    /// </summary>
    public string? Skip { get; init; }

    /// <summary>
    ///     Optional timeout in milliseconds for solving the theorem; zero disables timeouts.
    /// </summary>
    public int TimeoutMilliseconds { get; init; }
}
