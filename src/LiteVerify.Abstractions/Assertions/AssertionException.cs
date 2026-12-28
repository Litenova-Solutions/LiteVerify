namespace LiteVerify.Abstractions.Assertions;

/// <summary>
///     Exception raised when one or more expectations fail inside a verification test, property, or simulation.
/// </summary>
public sealed class AssertionException : Exception
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="AssertionException" /> class with a single failure.
    /// </summary>
    /// <param name="failure">The recorded failure.</param>
    public AssertionException(AssertionFailure failure)
        : base(FormatMessage([failure ?? throw new ArgumentNullException(nameof(failure))]))
    {
        Failures = [failure];
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="AssertionException" /> class with one or more failures.
    /// </summary>
    /// <param name="failures">The recorded failures.</param>
    public AssertionException(IReadOnlyList<AssertionFailure> failures)
        : base(FormatMessage(failures ?? throw new ArgumentNullException(nameof(failures))))
    {
        if (failures.Count == 0)
        {
            throw new ArgumentException("At least one assertion failure is required.", nameof(failures));
        }

        Failures = failures;
    }

    /// <summary>
    ///     Every failure recorded in this assertion exception.
    /// </summary>
    public IReadOnlyList<AssertionFailure> Failures { get; }

    /// <summary>
    ///     Formats one or more failures into an exception message.
    /// </summary>
    /// <param name="failures">The failures to format.</param>
    /// <returns>The formatted message.</returns>
    private static string FormatMessage(IReadOnlyList<AssertionFailure> failures)
    {
        if (failures.Count == 1)
        {
            return failures[0].ToString();
        }

        return $"{failures.Count} expectations failed:{Environment.NewLine}" +
               string.Join(Environment.NewLine, failures.Select((failure, index) => $"  {index + 1}. {failure}"));
    }
}
