using System.Runtime.InteropServices;

namespace LiteVerify.Theorems.Z3.Interop;

/// <summary>
///     Zero-reflection NativeAOT <see cref="LibraryImportAttribute" /> bindings to the native Z3 C API (<c>libz3</c>).
/// </summary>
internal static partial class Z3Native
{
    /// <summary>
    ///     Logical library name resolved across Linux, macOS, and Windows.
    /// </summary>
    private const string LibraryName = "libz3";

    /// <summary>
    ///     Candidate native shared library file names probed across platforms.
    /// </summary>
    private static readonly string[] CandidateLibraryNames =
    [
        "libz3.so.4",
        "libz3.so",
        "libz3.dylib",
        "libz3.dll",
        "z3.dll",
    ];

    /// <summary>
    ///     Common macOS Homebrew library locations probed when bare library names are not on the dynamic linker path.
    /// </summary>
    private static readonly string[] MacOsHomebrewLibraryPaths =
    [
        "/opt/homebrew/lib/libz3.dylib",
        "/usr/local/lib/libz3.dylib",
    ];

    /// <summary>
    ///     Registers the cross-platform <c>libz3</c> native library resolver.
    /// </summary>
    static Z3Native()
    {
        NativeLibrary.SetDllImportResolver(
            typeof(Z3Native).Assembly,
            static (libraryName, assembly, searchPath) =>
            {
                if (!string.Equals(libraryName, LibraryName, StringComparison.Ordinal))
                {
                    return nint.Zero;
                }

                foreach (var candidate in CandidateLibraryNames)
                {
                    if (NativeLibrary.TryLoad(candidate, assembly, searchPath, out var handle))
                    {
                        return handle;
                    }
                }

                if (OperatingSystem.IsMacOS())
                {
                    foreach (var homebrewPath in MacOsHomebrewLibraryPaths)
                    {
                        if (NativeLibrary.TryLoad(homebrewPath, out var handle))
                        {
                            return handle;
                        }
                    }
                }

                return nint.Zero;
            });
    }

    /// <summary>
    ///     Creates a Z3 configuration object.
    /// </summary>
    /// <returns>Native config handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_config")]
    internal static partial nint MkConfig();

    /// <summary>
    ///     Destroys a Z3 configuration object.
    /// </summary>
    /// <param name="config">Native config handle.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_del_config")]
    internal static partial void DelConfig(nint config);

    /// <summary>
    ///     Creates a Z3 context from <paramref name="config" />.
    /// </summary>
    /// <param name="config">Native config handle.</param>
    /// <returns>Native context handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_context")]
    internal static partial nint MkContext(nint config);

    /// <summary>
    ///     Destroys a Z3 context.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_del_context")]
    internal static partial void DelContext(nint ctx);

    /// <summary>
    ///     Creates a Z3 solver bound to <paramref name="ctx" />.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <returns>Native solver handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_solver")]
    internal static partial nint MkSolver(nint ctx);

    /// <summary>
    ///     Increments a solver's reference count.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="solver">Native solver handle.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_solver_inc_ref")]
    internal static partial void SolverIncRef(nint ctx, nint solver);

    /// <summary>
    ///     Decrements a solver's reference count.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="solver">Native solver handle.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_solver_dec_ref")]
    internal static partial void SolverDecRef(nint ctx, nint solver);

    /// <summary>
    ///     Creates a Z3 parameter object.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <returns>Native parameter handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_params")]
    internal static partial nint MkParams(nint ctx);

    /// <summary>
    ///     Increments a parameter object's reference count.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="parameters">Native parameter handle.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_params_inc_ref")]
    internal static partial void ParamsIncRef(nint ctx, nint parameters);

    /// <summary>
    ///     Decrements a parameter object's reference count.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="parameters">Native parameter handle.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_params_dec_ref")]
    internal static partial void ParamsDecRef(nint ctx, nint parameters);

    /// <summary>
    ///     Assigns an unsigned integer parameter value on <paramref name="parameters" />.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="parameters">Native parameter handle.</param>
    /// <param name="key">Symbol handle for the parameter name.</param>
    /// <param name="value">Unsigned integer value.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_params_set_uint")]
    internal static partial void ParamsSetUInt(nint ctx, nint parameters, nint key, uint value);

    /// <summary>
    ///     Applies parameters to <paramref name="solver" />.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="solver">Native solver handle.</param>
    /// <param name="parameters">Native parameter handle.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_solver_set_params")]
    internal static partial void SolverSetParams(nint ctx, nint solver, nint parameters);

    /// <summary>
    ///     Pushes a backtracking scope onto <paramref name="solver" />.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="solver">Native solver handle.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_solver_push")]
    internal static partial void SolverPush(nint ctx, nint solver);

    /// <summary>
    ///     Pops <paramref name="numScopes" /> backtracking scopes from <paramref name="solver" />.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="solver">Native solver handle.</param>
    /// <param name="numScopes">Number of scopes to pop.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_solver_pop")]
    internal static partial void SolverPop(nint ctx, nint solver, uint numScopes);

    /// <summary>
    ///     Interrupts the active solver computation on <paramref name="ctx" />.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_interrupt")]
    internal static partial void Interrupt(nint ctx);

    /// <summary>
    ///     Configures the native Z3 error handler callback for <paramref name="ctx" />.
    ///     Passing <see cref="nint.Zero" /> disables Z3's default process-terminating error handler.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="handler">Native callback pointer, or <see cref="nint.Zero" /> to disable the default handler.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_set_error_handler")]
    internal static partial void SetErrorHandler(nint ctx, nint handler);

    /// <summary>
    ///     Asserts a boolean AST constraint into <paramref name="solver" />.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="solver">Native solver handle.</param>
    /// <param name="ast">Boolean AST handle.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_solver_assert")]
    internal static partial void SolverAssert(nint ctx, nint solver, nint ast);

    /// <summary>
    ///     Checks satisfiability: -1 = UNSAT, 0 = UNKNOWN, 1 = SAT.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="solver">Native solver handle.</param>
    /// <returns>Z3 lbool code.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_solver_check")]
    internal static partial int SolverCheck(nint ctx, nint solver);

    /// <summary>
    ///     Retrieves the counterexample model after a SAT result.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="solver">Native solver handle.</param>
    /// <returns>Native model handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_solver_get_model")]
    internal static partial nint SolverGetModel(nint ctx, nint solver);

    /// <summary>
    ///     Increments a model's reference count.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="model">Native model handle.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_model_inc_ref")]
    internal static partial void ModelIncRef(nint ctx, nint model);

    /// <summary>
    ///     Decrements a model's reference count.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="model">Native model handle.</param>
    [LibraryImport(LibraryName, EntryPoint = "Z3_model_dec_ref")]
    internal static partial void ModelDecRef(nint ctx, nint model);

    /// <summary>
    ///     Evaluates an AST term inside a SAT model.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="model">Native model handle.</param>
    /// <param name="term">Term AST handle.</param>
    /// <param name="modelCompletion">Whether to assign defaults to unconstrained symbols.</param>
    /// <param name="evaluated">Resulting value AST handle.</param>
    /// <returns><see langword="true" /> on success.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_model_eval")]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool ModelEval(
        nint ctx,
        nint model,
        nint term,
        [MarshalAs(UnmanagedType.I1)] bool modelCompletion,
        out nint evaluated);

    /// <summary>
    ///     Formats an AST node as a UTF-8 C string owned by the Z3 context.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="ast">AST handle.</param>
    /// <returns>Pointer to null-terminated UTF-8 text.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_ast_to_string")]
    internal static partial nint AstToStringPtr(nint ctx, nint ast);

    /// <summary>
    ///     Creates the mathematical integer sort.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <returns>Sort handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_int_sort")]
    internal static partial nint MkIntSort(nint ctx);

    /// <summary>
    ///     Creates a 64-bit integer numeral AST.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="value">Integer value.</param>
    /// <param name="sort">Integer sort handle.</param>
    /// <returns>Numeral AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_int64")]
    internal static partial nint MkInt64(nint ctx, long value, nint sort);

    /// <summary>
    ///     Creates a named symbol from UTF-8 text.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="name">Symbol name.</param>
    /// <returns>Symbol handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_string_symbol", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint MkStringSymbol(nint ctx, string name);

    /// <summary>
    ///     Creates a symbolic constant of the given sort.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="symbol">Symbol handle.</param>
    /// <param name="sort">Sort handle.</param>
    /// <returns>Constant AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_const")]
    internal static partial nint MkConst(nint ctx, nint symbol, nint sort);

    /// <summary>
    ///     Creates boolean true.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <returns>AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_true")]
    internal static partial nint MkTrue(nint ctx);

    /// <summary>
    ///     Creates boolean false.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <returns>AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_false")]
    internal static partial nint MkFalse(nint ctx);

    /// <summary>
    ///     Creates boolean negation.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="ast">Operand AST.</param>
    /// <returns>Negated AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_not")]
    internal static partial nint MkNot(nint ctx, nint ast);

    /// <summary>
    ///     Creates boolean implication.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="antecedent">Premise AST.</param>
    /// <param name="consequent">Conclusion AST.</param>
    /// <returns>Implication AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_implies")]
    internal static partial nint MkImplies(nint ctx, nint antecedent, nint consequent);

    /// <summary>
    ///     Creates an if-then-else expression.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="condition">Condition AST.</param>
    /// <param name="whenTrue">True branch AST.</param>
    /// <param name="whenFalse">False branch AST.</param>
    /// <returns>Conditional AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_ite")]
    internal static partial nint MkIte(nint ctx, nint condition, nint whenTrue, nint whenFalse);

    /// <summary>
    ///     Creates equality between two AST nodes.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="left">Left AST.</param>
    /// <param name="right">Right AST.</param>
    /// <returns>Equality AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_eq")]
    internal static partial nint MkEq(nint ctx, nint left, nint right);

    /// <summary>
    ///     Creates less-than comparison.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="left">Left AST.</param>
    /// <param name="right">Right AST.</param>
    /// <returns>Comparison AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_lt")]
    internal static partial nint MkLt(nint ctx, nint left, nint right);

    /// <summary>
    ///     Creates less-than-or-equal comparison.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="left">Left AST.</param>
    /// <param name="right">Right AST.</param>
    /// <returns>Comparison AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_le")]
    internal static partial nint MkLe(nint ctx, nint left, nint right);

    /// <summary>
    ///     Creates greater-than comparison.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="left">Left AST.</param>
    /// <param name="right">Right AST.</param>
    /// <returns>Comparison AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_gt")]
    internal static partial nint MkGt(nint ctx, nint left, nint right);

    /// <summary>
    ///     Creates greater-than-or-equal comparison.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="left">Left AST.</param>
    /// <param name="right">Right AST.</param>
    /// <returns>Comparison AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_ge")]
    internal static partial nint MkGe(nint ctx, nint left, nint right);

    /// <summary>
    ///     Creates integer Euclidean division.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="left">Numerator AST.</param>
    /// <param name="right">Denominator AST.</param>
    /// <returns>Division AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_div")]
    internal static partial nint MkDiv(nint ctx, nint left, nint right);

    /// <summary>
    ///     Creates integer modulo.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="left">Numerator AST.</param>
    /// <param name="right">Denominator AST.</param>
    /// <returns>Modulo AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_mod")]
    internal static partial nint MkMod(nint ctx, nint left, nint right);

    /// <summary>
    ///     Creates n-ary addition.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="count">Argument count.</param>
    /// <param name="args">Pointer to argument array.</param>
    /// <returns>Sum AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_add")]
    internal static unsafe partial nint MkAdd(nint ctx, uint count, nint* args);

    /// <summary>
    ///     Creates n-ary subtraction.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="count">Argument count.</param>
    /// <param name="args">Pointer to argument array.</param>
    /// <returns>Difference AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_sub")]
    internal static unsafe partial nint MkSub(nint ctx, uint count, nint* args);

    /// <summary>
    ///     Creates n-ary multiplication.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="count">Argument count.</param>
    /// <param name="args">Pointer to argument array.</param>
    /// <returns>Product AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_mul")]
    internal static unsafe partial nint MkMul(nint ctx, uint count, nint* args);

    /// <summary>
    ///     Creates n-ary boolean conjunction.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="count">Argument count.</param>
    /// <param name="args">Pointer to argument array.</param>
    /// <returns>Conjunction AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_and")]
    internal static unsafe partial nint MkAnd(nint ctx, uint count, nint* args);

    /// <summary>
    ///     Creates n-ary boolean disjunction.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="count">Argument count.</param>
    /// <param name="args">Pointer to argument array.</param>
    /// <returns>Disjunction AST handle.</returns>
    [LibraryImport(LibraryName, EntryPoint = "Z3_mk_or")]
    internal static unsafe partial nint MkOr(nint ctx, uint count, nint* args);

    /// <summary>
    ///     Reads a Z3 AST string safely as a managed UTF-8 string.
    /// </summary>
    /// <param name="ctx">Native context handle.</param>
    /// <param name="ast">AST handle.</param>
    /// <returns>Managed string representation.</returns>
    internal static string AstToString(nint ctx, nint ast)
    {
        var ptr = AstToStringPtr(ctx, ast);
        return ptr == nint.Zero ? string.Empty : Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
    }
}
