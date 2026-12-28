namespace LiteVerify.Abstractions.Assertions;

/// <summary>
///     Describes one failed assertion captured during verification.
/// </summary>
public sealed class AssertionFailure
{
    /// <summary>
    ///     Captured C# expression under test.
    /// </summary>
    public required string Expression { get; init; }

    /// <summary>
    ///     Human-readable failure explanation.
    /// </summary>
    public required string Message { get; init; }

    /// <summary>
    ///     Formatted actual value, when available.
    /// </summary>
    public string? Actual { get; init; }

    /// <summary>
    ///     Formatted expected value, when available.
    /// </summary>
    public string? Expected { get; init; }

    /// <summary>
    ///     Formats this failure into a concise diagnostic line.
    /// </summary>
    /// <returns>The formatted failure line.</returns>
    public override string ToString()
    {
        if (Expected is not null && Actual is not null)
        {
            return $"{Message} [{Expression}] (expected: {Expected}, actual: {Actual})";
        }

        if (Actual is not null)
        {
            return $"{Message} [{Expression}] (actual: {Actual})";
        }

        return $"{Message} [{Expression}]";
    }
}
