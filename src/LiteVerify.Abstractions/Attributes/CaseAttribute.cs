namespace LiteVerify.Abstractions.Attributes;

/// <summary>
///     Supplies one explicit tabular case row for a <see cref="TestAttribute" /> method.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class CaseAttribute : Attribute
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="CaseAttribute" /> class.
    /// </summary>
    /// <param name="arguments">The positional argument values for this case.</param>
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
