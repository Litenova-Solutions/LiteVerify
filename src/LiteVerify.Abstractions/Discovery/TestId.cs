namespace LiteVerify.Abstractions.Discovery;

/// <summary>
///     Stable identifier uniquely naming one compiled test, case row, property, simulation, or theorem.
/// </summary>
/// <param name="Value">The canonical identifier string.</param>
public readonly record struct TestId(string Value)
{
    /// <summary>
    ///     Returns the canonical identifier string.
    /// </summary>
    /// <returns>The identifier string.</returns>
    public override string ToString()
    {
        return Value;
    }
}
