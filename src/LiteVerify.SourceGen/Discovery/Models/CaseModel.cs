namespace LiteVerify.SourceGen.Discovery.Models;

/// <summary>
///     Compile-time explicit <c>[Case]</c> row metadata.
/// </summary>
internal sealed class CaseModel : IEquatable<CaseModel>
{
    /// <summary>
    ///     Stores formatted argument expressions and an optional display name for one case row.
    /// </summary>
    /// <param name="arguments">Formatted C# argument expressions.</param>
    /// <param name="displayName">Optional custom display name.</param>
    public CaseModel(EquatableArray<string> arguments, string? displayName)
    {
        Arguments = arguments;
        DisplayName = displayName;
    }

    /// <summary>
    ///     Formatted C# argument expressions.
    /// </summary>
    public EquatableArray<string> Arguments { get; }

    /// <summary>
    ///     Optional display name from <c>CaseAttribute.DisplayName</c>.
    /// </summary>
    public string? DisplayName { get; }

    /// <inheritdoc />
    public bool Equals(CaseModel? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null)
        {
            return false;
        }

        return Arguments.Equals(other.Arguments)
            && string.Equals(DisplayName, other.DisplayName, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as CaseModel);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            return (Arguments.GetHashCode() * 31)
                + (DisplayName is null ? 0 : StringComparer.Ordinal.GetHashCode(DisplayName));
        }
    }
}
