namespace LiteVerify.Abstractions.Execution;

/// <summary>
///     Exception thrown by <see cref="Skip" /> helpers or unavailable fixtures to terminate a verification item
///     early with a <see cref="Outcomes.TestOutcome.Skipped" /> outcome (or failure under strict skip mode).
/// </summary>
public sealed class TestSkippedException : Exception
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="TestSkippedException" /> class.
    /// </summary>
    /// <param name="reason">The human-readable skip reason.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="reason" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public TestSkippedException(string reason)
        : base(ValidateReason(reason))
    {
        Reason = reason.Trim();
    }

    /// <summary>
    ///     Human-readable explanation for why the verification item was skipped.
    /// </summary>
    public string Reason { get; }

    /// <summary>
    ///     Validates and trims <paramref name="reason" />.
    /// </summary>
    /// <param name="reason">The raw skip reason.</param>
    /// <returns>The trimmed reason.</returns>
    private static string ValidateReason(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return reason.Trim();
    }
}
