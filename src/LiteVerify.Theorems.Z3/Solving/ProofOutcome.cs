namespace LiteVerify.Theorems.Z3.Solving;

/// <summary>
///     Closed union describing the result of an SMT theorem check.
/// </summary>
public abstract class ProofOutcome
{
    /// <summary>
    ///     Prevents external subclassing outside the closed union members.
    /// </summary>
    private ProofOutcome()
    {
    }

    /// <summary>
    ///     The negation of the theorem is unsatisfiable (<c>UNSAT</c>), mathematically proving it for all inputs.
    /// </summary>
    public sealed class Proved : ProofOutcome
    {
    }

    /// <summary>
    ///     A concrete assignment satisfies the negation of the theorem (<c>SAT</c>), refuting it.
    /// </summary>
    public sealed class Counterexample : ProofOutcome
    {
        /// <summary>
        ///     Concrete symbol values refuting the theorem.
        /// </summary>
        public required IReadOnlyDictionary<string, string> Assignments { get; init; }
    }

    /// <summary>
    ///     The solver could not decide satisfiability within its limits.
    /// </summary>
    public sealed class Unknown : ProofOutcome
    {
        /// <summary>
        ///     Solver explanation.
        /// </summary>
        public required string Reason { get; init; }
    }
}
