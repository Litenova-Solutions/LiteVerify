namespace LiteVerify.Theorems.Z3.Solving;

/// <summary>
///     Symbolic mathematical integer expression bound to an <see cref="SmtSolver" /> (ideal for exact integer cents,
///     quantities, basis points, counters, and indices).
/// </summary>
public readonly struct IntTerm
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
    ///     Wraps a native Z3 integer AST handle bound to <paramref name="solver" />.
    /// </summary>
    /// <param name="solver">Owning solver.</param>
    /// <param name="handle">Native AST handle.</param>
    internal IntTerm(SmtSolver solver, nint handle)
    {
        Solver = solver;
        Handle = handle;
    }

    /// <summary>
    ///     Adds two integer terms.
    /// </summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>Sum term.</returns>
    public static IntTerm operator +(IntTerm left, IntTerm right)
    {
        left.Solver.EnsureSameSolver(right.Solver);
        return left.Solver.Add(left, right);
    }

    /// <summary>
    ///     Adds a constant integer to a term.
    /// </summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Constant integer.</param>
    /// <returns>Sum term.</returns>
    public static IntTerm operator +(IntTerm left, long right) => left.Solver.Add(left, left.Solver.Const(right));

    /// <summary>
    ///     Subtracts two integer terms.
    /// </summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>Difference term.</returns>
    public static IntTerm operator -(IntTerm left, IntTerm right)
    {
        left.Solver.EnsureSameSolver(right.Solver);
        return left.Solver.Sub(left, right);
    }

    /// <summary>
    ///     Subtracts a constant integer from a term.
    /// </summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Constant integer.</param>
    /// <returns>Difference term.</returns>
    public static IntTerm operator -(IntTerm left, long right) => left.Solver.Sub(left, left.Solver.Const(right));

    /// <summary>
    ///     Multiplies two integer terms.
    /// </summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>Product term.</returns>
    public static IntTerm operator *(IntTerm left, IntTerm right)
    {
        left.Solver.EnsureSameSolver(right.Solver);
        return left.Solver.Mul(left, right);
    }

    /// <summary>
    ///     Multiplies a term by a constant integer.
    /// </summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Constant integer.</param>
    /// <returns>Product term.</returns>
    public static IntTerm operator *(IntTerm left, long right) => left.Solver.Mul(left, left.Solver.Const(right));

    /// <summary>
    ///     Integer division between two terms.
    /// </summary>
    /// <param name="left">Numerator.</param>
    /// <param name="right">Denominator.</param>
    /// <returns>Quotient term.</returns>
    public static IntTerm operator /(IntTerm left, IntTerm right)
    {
        left.Solver.EnsureSameSolver(right.Solver);
        return left.Solver.Div(left, right);
    }

    /// <summary>
    ///     Integer division by a constant.
    /// </summary>
    /// <param name="left">Numerator.</param>
    /// <param name="right">Denominator constant.</param>
    /// <returns>Quotient term.</returns>
    public static IntTerm operator /(IntTerm left, long right) => left.Solver.Div(left, left.Solver.Const(right));

    /// <summary>
    ///     Integer modulo by a constant.
    /// </summary>
    /// <param name="left">Numerator.</param>
    /// <param name="right">Denominator constant.</param>
    /// <returns>Remainder term.</returns>
    public static IntTerm operator %(IntTerm left, long right) => left.Solver.Mod(left, left.Solver.Const(right));

    /// <summary>
    ///     Less-than comparison.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right term.</param>
    /// <returns>Boolean comparison term.</returns>
    public static BoolTerm operator <(IntTerm left, IntTerm right)
    {
        left.Solver.EnsureSameSolver(right.Solver);
        return left.Solver.Lt(left, right);
    }

    /// <summary>
    ///     Less-than constant comparison.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right constant.</param>
    /// <returns>Boolean comparison term.</returns>
    public static BoolTerm operator <(IntTerm left, long right) => left.Solver.Lt(left, left.Solver.Const(right));

    /// <summary>
    ///     Greater-than comparison.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right term.</param>
    /// <returns>Boolean comparison term.</returns>
    public static BoolTerm operator >(IntTerm left, IntTerm right)
    {
        left.Solver.EnsureSameSolver(right.Solver);
        return left.Solver.Gt(left, right);
    }

    /// <summary>
    ///     Greater-than constant comparison.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right constant.</param>
    /// <returns>Boolean comparison term.</returns>
    public static BoolTerm operator >(IntTerm left, long right) => left.Solver.Gt(left, left.Solver.Const(right));

    /// <summary>
    ///     Less-than-or-equal comparison.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right term.</param>
    /// <returns>Boolean comparison term.</returns>
    public static BoolTerm operator <=(IntTerm left, IntTerm right)
    {
        left.Solver.EnsureSameSolver(right.Solver);
        return left.Solver.Le(left, right);
    }

    /// <summary>
    ///     Less-than-or-equal constant comparison.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right constant.</param>
    /// <returns>Boolean comparison term.</returns>
    public static BoolTerm operator <=(IntTerm left, long right) => left.Solver.Le(left, left.Solver.Const(right));

    /// <summary>
    ///     Greater-than-or-equal comparison.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right term.</param>
    /// <returns>Boolean comparison term.</returns>
    public static BoolTerm operator >=(IntTerm left, IntTerm right)
    {
        left.Solver.EnsureSameSolver(right.Solver);
        return left.Solver.Ge(left, right);
    }

    /// <summary>
    ///     Greater-than-or-equal constant comparison.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right constant.</param>
    /// <returns>Boolean comparison term.</returns>
    public static BoolTerm operator >=(IntTerm left, long right) => left.Solver.Ge(left, left.Solver.Const(right));

    /// <summary>
    ///     Symbolic equality with another integer term.
    /// </summary>
    /// <param name="other">Other integer term.</param>
    /// <returns>Equality boolean term.</returns>
    public BoolTerm Eq(IntTerm other)
    {
        Solver.EnsureSameSolver(other.Solver);
        return Solver.Eq(this, other);
    }

    /// <summary>
    ///     Symbolic equality with a constant.
    /// </summary>
    /// <param name="value">Constant integer.</param>
    /// <returns>Equality boolean term.</returns>
    public BoolTerm Eq(long value) => Solver.Eq(this, Solver.Const(value));
}
