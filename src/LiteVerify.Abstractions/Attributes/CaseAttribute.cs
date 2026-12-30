namespace LiteVerify.Abstractions.Attributes;

/// <summary>
///     Supplies one explicit tabular case row for a <see cref="TestAttribute" /> method.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class CaseAttribute : Attribute
{
    /// <summary>
    ///     Creates a tabular case row with positional argument values.
    /// </summary>
    /// <param name="arguments">The positional argument values for this case.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="arguments" /> is <see langword="null" />.
    /// </exception>
    public CaseAttribute(params object?[] arguments)
    {
        Arguments = arguments ?? throw new ArgumentNullException(nameof(arguments));
    }

    /// <summary>
    ///     Argument values supplied to the test method.
    /// </summary>
    public object?[] Arguments { get; }

    /// <summary>
    ///     Optional display label for this case.
    /// </summary>
    public string? DisplayName { get; init; }
}
