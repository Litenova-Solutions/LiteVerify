namespace LiteVerify.SourceGen.Discovery.Models;

/// <summary>
///     Compile-time resolved <c>[CaseSource]</c> metadata.
/// </summary>
internal sealed class CaseSourceModel : IEquatable<CaseSourceModel>
{
    /// <summary>
    ///     Stores the static invocation expression and element unpacking shape.
    /// </summary>
    /// <param name="memberCallExpression">Zero-reflection C# call or property access expression.</param>
    /// <param name="rowKind">Element unpacking shape.</param>
    public CaseSourceModel(string memberCallExpression, CaseSourceKind rowKind)
    {
        MemberCallExpression = memberCallExpression;
        RowKind = rowKind;
    }

    /// <summary>
    ///     Fully qualified static method invocation or property access expression.
    /// </summary>
    public string MemberCallExpression { get; }

    /// <summary>
    ///     Element unpacking shape.
    /// </summary>
    public CaseSourceKind RowKind { get; }

    /// <inheritdoc />
    public bool Equals(CaseSourceModel? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null)
        {
            return false;
        }

        return RowKind == other.RowKind
            && string.Equals(MemberCallExpression, other.MemberCallExpression, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as CaseSourceModel);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            return (StringComparer.Ordinal.GetHashCode(MemberCallExpression) * 31) + (int)RowKind;
        }
    }
}
