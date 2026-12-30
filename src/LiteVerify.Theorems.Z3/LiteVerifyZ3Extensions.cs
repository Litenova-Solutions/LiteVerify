using LiteVerify.Theorems.Z3.Solving;

namespace LiteVerify.Theorems.Z3;

/// <summary>
///     Builder extensions registering the NativeAOT <see cref="SmtSolver" /> service for <c>[Theorem]</c> methods.
/// </summary>
public static class LiteVerifyZ3Extensions
{
    /// <summary>
    ///     Enables Z3 SMT theorem proving by registering a fresh <see cref="SmtSolver" /> per <c>[Theorem]</c> execution.
    /// </summary>
    /// <param name="builder">The verification builder.</param>
    /// <returns>The same builder instance.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="builder" /> is <see langword="null" />.
    /// </exception>
    public static LiteVerifyBuilder UseZ3(this LiteVerifyBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.RegisterService(static () => new SmtSolver());
    }
}
