namespace LiteVerify.Theorems.Z3.Solving;

/// <summary>
///     Symbolic boolean expression bound to an <see cref="SmtSolver" />.
/// </summary>
public readonly struct BoolTerm
{
    /// <summary>
    ///     Owning solver context.
    /// </summary>
    internal readonly SmtSolver Solver;

    /// <summary>
    ///     Native Z3 AST handle.
    /// </summary>
    internal readonly nint Handle;

    /// <summary>
    ///     Wraps a native Z3 boolean AST handle bound to <paramref name="solver" />.
    /// </summary>
    /// <param name="solver">Owning solver.</param>
    /// <param name="handle">Native AST handle.</param>
    internal BoolTerm(SmtSolver solver, nint handle)
    {
        Solver = solver;
        Handle = handle;
    }

    /// <summary>
    ///     Logical conjunction (<c>AND</c>).
    /// </summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>Conjunction term.</returns>
    public static BoolTerm operator &(BoolTerm left, BoolTerm right)
    {
        left.Solver.EnsureSameSolver(right.Solver);
        return left.Solver.And(left, right);
    }

    /// <summary>
    ///     Logical disjunction (<c>OR</c>).
    /// </summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>Disjunction term.</returns>
    public static BoolTerm operator |(BoolTerm left, BoolTerm right)
    {
        left.Solver.EnsureSameSolver(right.Solver);
        return left.Solver.Or(left, right);
    }

    /// <summary>
    ///     Logical negation (<c>NOT</c>).
    /// </summary>
    /// <param name="operand">Boolean operand.</param>
    /// <returns>Negated term.</returns>
    public static BoolTerm operator !(BoolTerm operand) => operand.Solver.Not(operand);

    /// <summary>
    ///     Logical implication (<c>this =&gt; consequent</c>).
    /// </summary>
    /// <param name="consequent">Consequent boolean term.</param>
    /// <returns>Implication term.</returns>
    public BoolTerm Implies(BoolTerm consequent)
    {
        Solver.EnsureSameSolver(consequent.Solver);
        return Solver.Implies(this, consequent);
    }
}
