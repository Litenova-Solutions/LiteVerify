using LiteVerify.Abstractions.Outcomes;
using LiteVerify.Theorems.Z3.Interop;

namespace LiteVerify.Theorems.Z3.Solving;

/// <summary>
///     NativeAOT-compatible SMT theorem solver backed directly by <c>libz3</c>.
/// </summary>
/// <remarks>
///     <para>
///         Constructs native Z3 contexts through <see cref="System.Runtime.InteropServices.LibraryImportAttribute" />
///         P/Invoke bindings and resolves <c>libz3.so.4</c>, <c>libz3.so</c>, <c>libz3.dylib</c>, <c>libz3.dll</c>,
///         or <c>z3.dll</c> automatically at runtime.
///     </para>
///     <para>
///         An <see cref="SmtSolver" /> instance is single-use per theorem check and is not thread-safe. Always
///         dispose it (or let the runner inject and dispose it per <c>[Theorem]</c> method).
///     </para>
/// </remarks>
/// <example>
///     <code>
/// var amount = solver.Variable("amount_cents");
/// var vat = ((amount * 2100) + 5000) / 10000;
/// solver.Assume(amount &gt; 0 &amp; amount &lt;= 10_000_000L);
/// solver.Prove(vat &gt;= 0 &amp; vat &lt;= amount);
///     </code>
/// </example>
public sealed class SmtSolver : IDisposable
{
    /// <summary>
    ///     Z3 <c>Z3_L_FALSE</c> (UNSAT) status code.
    /// </summary>
    private const int Z3Unsat = -1;

    /// <summary>
    ///     Z3 <c>Z3_L_TRUE</c> (SAT) status code.
    /// </summary>
    private const int Z3Sat = 1;

    /// <summary>
    ///     Cached integer sort handle.
    /// </summary>
    private readonly nint _intSort;

    /// <summary>
    ///     Declared symbolic variables tracked for counterexample extraction.
    /// </summary>
    private readonly List<(string Name, nint Handle)> _variables = [];

    /// <summary>
    ///     Tracks declared variable names to prevent duplicate declarations from silently overwriting counterexample entries.
    /// </summary>
    private readonly HashSet<string> _variableNames = new(StringComparer.Ordinal);

    /// <summary>
    ///     Native Z3 context handle.
    /// </summary>
    private nint _ctx;

    /// <summary>
    ///     Native Z3 solver handle.
    /// </summary>
    private nint _solver;

    /// <summary>
    ///     Tracks whether <see cref="Interrupt" /> has been signaled on this context.
    /// </summary>
    private int _interrupted;

    /// <summary>
    ///     Tracks whether disposal has run (0 = active, 1 = disposed).
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Allocates a fresh native Z3 context, solver instance, and cached integer sort with no timeout.
    /// </summary>
    public SmtSolver()
        : this(timeout: null)
    {
    }

    /// <summary>
    ///     Allocates a fresh native Z3 context, solver instance, and cached integer sort with an optional solver timeout.
    /// </summary>
    /// <param name="timeout">
    ///     Optional maximum solving duration applied as Z3's <c>timeout</c> parameter in milliseconds.
    ///     Pass <see langword="null" /> for no timeout.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="timeout" /> is zero, negative, or exceeds <see cref="uint.MaxValue" /> milliseconds.
    /// </exception>
    public SmtSolver(TimeSpan? timeout)
    {
        uint? timeoutMs = null;
        if (timeout.HasValue)
        {
            if (timeout.Value <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(timeout), timeout.Value, "Timeout must be positive.");
            }

            var totalMs = Math.Ceiling(timeout.Value.TotalMilliseconds);
            if (totalMs > uint.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(timeout), timeout.Value, $"Timeout must not exceed {uint.MaxValue} milliseconds.");
            }

            timeoutMs = (uint)totalMs;
        }

        var config = Z3Native.MkConfig();
        try
        {
            _ctx = Z3Native.MkContext(config);
        }
        finally
        {
            Z3Native.DelConfig(config);
        }

        try
        {
            Z3Native.SetErrorHandler(_ctx, nint.Zero);
            _solver = Z3Native.MkSolver(_ctx);
            Z3Native.SolverIncRef(_ctx, _solver);

            if (timeoutMs.HasValue)
            {
                var parameters = Z3Native.MkParams(_ctx);
                Z3Native.ParamsIncRef(_ctx, parameters);
                try
                {
                    var key = Z3Native.MkStringSymbol(_ctx, "timeout");
                    Z3Native.ParamsSetUInt(_ctx, parameters, key, timeoutMs.Value);
                    Z3Native.SolverSetParams(_ctx, _solver, parameters);
                }
                finally
                {
                    Z3Native.ParamsDecRef(_ctx, parameters);
                }
            }

            _intSort = Z3Native.MkIntSort(_ctx);
        }
        catch
        {
            if (_solver != nint.Zero)
            {
                Z3Native.SolverDecRef(_ctx, _solver);
                _solver = nint.Zero;
            }

            if (_ctx != nint.Zero)
            {
                Z3Native.DelContext(_ctx);
                _ctx = nint.Zero;
            }

            throw;
        }
    }

    /// <summary>
    ///     Releases native Z3 resources if <see cref="Dispose" /> was not called explicitly.
    /// </summary>
    ~SmtSolver() => DisposeCore();

    /// <summary>
    ///     Declares a named symbolic integer variable.
    /// </summary>
    /// <param name="name">The variable name shown in counterexamples.</param>
    /// <returns>The symbolic integer term.</returns>
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when the solver has already been disposed.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="name" /> is empty, consists only of whitespace, or has already been declared on this solver.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="name" /> is <see langword="null" />.
    /// </exception>
    public IntTerm Variable(string name)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!_variableNames.Add(name))
        {
            throw new ArgumentException($"Variable '{name}' has already been declared on this solver.", nameof(name));
        }

        var symbol = Z3Native.MkStringSymbol(_ctx, name);
        var handle = Z3Native.MkConst(_ctx, symbol, _intSort);
        _variables.Add((name, handle));
        return new IntTerm(this, handle);
    }

    /// <summary>
    ///     Creates a constant integer term.
    /// </summary>
    /// <param name="value">The constant integer value.</param>
    /// <returns>The constant term.</returns>
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when the solver has already been disposed.
    /// </exception>
    public IntTerm Const(long value)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        return new IntTerm(this, Z3Native.MkInt64(_ctx, value, _intSort));
    }

    /// <summary>
    ///     Creates a conditional integer expression (<c>condition ? whenTrue : whenFalse</c>).
    /// </summary>
    /// <param name="condition">Condition term.</param>
    /// <param name="whenTrue">Value when condition holds.</param>
    /// <param name="whenFalse">Value when condition is false.</param>
    /// <returns>The conditional integer term.</returns>
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when the solver has already been disposed.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when any operand belongs to a different <see cref="SmtSolver" /> instance.
    /// </exception>
    public IntTerm IfThenElse(BoolTerm condition, IntTerm whenTrue, IntTerm whenFalse)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        EnsureSameSolver(condition.Solver);
        EnsureSameSolver(whenTrue.Solver);
        EnsureSameSolver(whenFalse.Solver);
        return new IntTerm(this, Z3Native.MkIte(_ctx, condition.Handle, whenTrue.Handle, whenFalse.Handle));
    }

    /// <summary>
    ///     Adds a domain precondition constraint that all valid inputs must satisfy.
    /// </summary>
    /// <param name="precondition">The boolean precondition term.</param>
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when the solver has already been disposed.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <paramref name="precondition" /> belongs to a different <see cref="SmtSolver" /> instance.
    /// </exception>
    public void Assume(BoolTerm precondition)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        EnsureSameSolver(precondition.Solver);
        Z3Native.SolverAssert(_ctx, _solver, precondition.Handle);
    }

    /// <summary>
    ///     Signals Z3 to interrupt any in-flight solver execution on this context.
    /// </summary>
    /// <remarks>
    ///     Safe to call from another thread while <see cref="Check" /> or <see cref="Prove" /> is running.
    ///     Does nothing if the solver has already been disposed.
    /// </remarks>
    public void Interrupt()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        Interlocked.Exchange(ref _interrupted, 1);

        var ctx = _ctx;
        if (ctx != nint.Zero)
        {
            Z3Native.Interrupt(ctx);
        }
    }

    /// <summary>
    ///     Checks whether <paramref name="theorem" /> holds for all values satisfying prior assumptions
    ///     and returns a structured <see cref="ProofOutcome" /> without throwing.
    /// </summary>
    /// <param name="theorem">The universal invariant to prove.</param>
    /// <returns>The proof outcome (<c>Proved</c>, <c>Counterexample</c>, or <c>Unknown</c>).</returns>
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when the solver has already been disposed.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <paramref name="theorem" /> belongs to a different <see cref="SmtSolver" /> instance.
    /// </exception>
    public ProofOutcome Check(BoolTerm theorem)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        EnsureSameSolver(theorem.Solver);

        if (Volatile.Read(ref _interrupted) != 0)
        {
            return new ProofOutcome.Unknown { Reason = "Solver execution was interrupted." };
        }

        Z3Native.SolverPush(_ctx, _solver);
        try
        {
            var negated = Z3Native.MkNot(_ctx, theorem.Handle);
            Z3Native.SolverAssert(_ctx, _solver, negated);

            var status = Z3Native.SolverCheck(_ctx, _solver);
            if (status == Z3Unsat)
            {
                return new ProofOutcome.Proved();
            }

            if (status == Z3Sat)
            {
                var model = Z3Native.SolverGetModel(_ctx, _solver);
                if (model == nint.Zero)
                {
                    return new ProofOutcome.Unknown { Reason = "Z3 returned SAT without a model." };
                }

                Z3Native.ModelIncRef(_ctx, model);
                try
                {
                    var assignments = new Dictionary<string, string>(_variables.Count, StringComparer.Ordinal);
                    foreach (var (name, handle) in _variables)
                    {
                        if (Z3Native.ModelEval(_ctx, model, handle, modelCompletion: true, out var evaluated))
                        {
                            assignments[name] = Z3Native.AstToString(_ctx, evaluated);
                        }
                    }

                    return new ProofOutcome.Counterexample { Assignments = assignments };
                }
                finally
                {
                    Z3Native.ModelDecRef(_ctx, model);
                }
            }

            return new ProofOutcome.Unknown { Reason = "Z3 returned UNKNOWN." };
        }
        finally
        {
            if (Volatile.Read(ref _interrupted) == 0)
            {
                Z3Native.SolverPop(_ctx, _solver, 1);
            }
        }
    }

    /// <summary>
    ///     Proves that <paramref name="theorem" /> holds for every input satisfying all prior assumptions.
    /// </summary>
    /// <remarks>
    ///     Asserts the logical negation of <paramref name="theorem" /> into Z3. An <c>UNSAT</c> result proves no
    ///     counterexample exists; a <c>SAT</c> result extracts concrete assignments for every declared variable and
    ///     throws <see cref="TheoremRefutedException" />.
    /// </remarks>
    /// <param name="theorem">The universal invariant to prove.</param>
    /// <param name="because">Optional diagnostic description included in refutation errors.</param>
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when the solver has already been disposed.
    /// </exception>
    /// <exception cref="TheoremRefutedException">
    ///     Thrown when Z3 finds a concrete counterexample violating <paramref name="theorem" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when Z3 returns <c>UNKNOWN</c> and cannot decide the formula.
    /// </exception>
    public void Prove(BoolTerm theorem, string? because = null)
    {
        var outcome = Check(theorem);
        switch (outcome)
        {
            case ProofOutcome.Proved:
                return;
            case ProofOutcome.Counterexample counterexample:
                throw new TheoremRefutedException(
                    because ?? "SMT theorem was refuted by Z3.",
                    counterexample.Assignments);
            case ProofOutcome.Unknown unknown:
                throw new InvalidOperationException($"SMT solver could not decide theorem: {unknown.Reason}");
        }
    }

    /// <summary>
    ///     Adds two integer terms.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right term.</param>
    /// <returns>Sum term.</returns>
    internal unsafe IntTerm Add(IntTerm left, IntTerm right)
    {
        var args = stackalloc nint[2];
        args[0] = left.Handle;
        args[1] = right.Handle;
        return new IntTerm(this, Z3Native.MkAdd(_ctx, 2, args));
    }

    /// <summary>
    ///     Subtracts two integer terms.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right term.</param>
    /// <returns>Difference term.</returns>
    internal unsafe IntTerm Sub(IntTerm left, IntTerm right)
    {
        var args = stackalloc nint[2];
        args[0] = left.Handle;
        args[1] = right.Handle;
        return new IntTerm(this, Z3Native.MkSub(_ctx, 2, args));
    }

    /// <summary>
    ///     Multiplies two integer terms.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right term.</param>
    /// <returns>Product term.</returns>
    internal unsafe IntTerm Mul(IntTerm left, IntTerm right)
    {
        var args = stackalloc nint[2];
        args[0] = left.Handle;
        args[1] = right.Handle;
        return new IntTerm(this, Z3Native.MkMul(_ctx, 2, args));
    }

    /// <summary>
    ///     Divides two integer terms.
    /// </summary>
    /// <param name="left">Numerator.</param>
    /// <param name="right">Denominator.</param>
    /// <returns>Quotient term.</returns>
    internal IntTerm Div(IntTerm left, IntTerm right) => new(this, Z3Native.MkDiv(_ctx, left.Handle, right.Handle));

    /// <summary>
    ///     Computes integer modulo.
    /// </summary>
    /// <param name="left">Numerator.</param>
    /// <param name="right">Denominator.</param>
    /// <returns>Remainder term.</returns>
    internal IntTerm Mod(IntTerm left, IntTerm right) => new(this, Z3Native.MkMod(_ctx, left.Handle, right.Handle));

    /// <summary>
    ///     Creates equality.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right term.</param>
    /// <returns>Equality term.</returns>
    internal BoolTerm Eq(IntTerm left, IntTerm right) => new(this, Z3Native.MkEq(_ctx, left.Handle, right.Handle));

    /// <summary>
    ///     Creates less-than comparison.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right term.</param>
    /// <returns>Comparison term.</returns>
    internal BoolTerm Lt(IntTerm left, IntTerm right) => new(this, Z3Native.MkLt(_ctx, left.Handle, right.Handle));

    /// <summary>
    ///     Creates less-than-or-equal comparison.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right term.</param>
    /// <returns>Comparison term.</returns>
    internal BoolTerm Le(IntTerm left, IntTerm right) => new(this, Z3Native.MkLe(_ctx, left.Handle, right.Handle));

    /// <summary>
    ///     Creates greater-than comparison.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right term.</param>
    /// <returns>Comparison term.</returns>
    internal BoolTerm Gt(IntTerm left, IntTerm right) => new(this, Z3Native.MkGt(_ctx, left.Handle, right.Handle));

    /// <summary>
    ///     Creates greater-than-or-equal comparison.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right term.</param>
    /// <returns>Comparison term.</returns>
    internal BoolTerm Ge(IntTerm left, IntTerm right) => new(this, Z3Native.MkGe(_ctx, left.Handle, right.Handle));

    /// <summary>
    ///     Creates boolean conjunction.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right term.</param>
    /// <returns>Conjunction term.</returns>
    internal unsafe BoolTerm And(BoolTerm left, BoolTerm right)
    {
        var args = stackalloc nint[2];
        args[0] = left.Handle;
        args[1] = right.Handle;
        return new BoolTerm(this, Z3Native.MkAnd(_ctx, 2, args));
    }

    /// <summary>
    ///     Creates boolean disjunction.
    /// </summary>
    /// <param name="left">Left term.</param>
    /// <param name="right">Right term.</param>
    /// <returns>Disjunction term.</returns>
    internal unsafe BoolTerm Or(BoolTerm left, BoolTerm right)
    {
        var args = stackalloc nint[2];
        args[0] = left.Handle;
        args[1] = right.Handle;
        return new BoolTerm(this, Z3Native.MkOr(_ctx, 2, args));
    }

    /// <summary>
    ///     Creates boolean negation.
    /// </summary>
    /// <param name="operand">Operand term.</param>
    /// <returns>Negated term.</returns>
    internal BoolTerm Not(BoolTerm operand) => new(this, Z3Native.MkNot(_ctx, operand.Handle));

    /// <summary>
    ///     Creates boolean implication.
    /// </summary>
    /// <param name="antecedent">Premise term.</param>
    /// <param name="consequent">Conclusion term.</param>
    /// <returns>Implication term.</returns>
    internal BoolTerm Implies(BoolTerm antecedent, BoolTerm consequent) =>
        new(this, Z3Native.MkImplies(_ctx, antecedent.Handle, consequent.Handle));

    /// <summary>
    ///     Verifies that <paramref name="other" /> references this solver instance before combining native AST handles.
    /// </summary>
    /// <param name="other">The solver owning another operand term.</param>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <paramref name="other" /> is a different <see cref="SmtSolver" /> instance.
    /// </exception>
    internal void EnsureSameSolver(SmtSolver other)
    {
        if (!ReferenceEquals(this, other))
        {
            throw new InvalidOperationException("Cannot combine SMT terms created by different SmtSolver instances.");
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        DisposeCore();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    ///     Releases native solver and context handles exactly once across concurrent or finalizer calls.
    /// </summary>
    private void DisposeCore()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_solver != nint.Zero)
        {
            Z3Native.SolverDecRef(_ctx, _solver);
            _solver = nint.Zero;
        }

        if (_ctx != nint.Zero)
        {
            Z3Native.DelContext(_ctx);
            _ctx = nint.Zero;
        }
    }
}
