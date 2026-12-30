namespace LiteVerify.SourceGen.Discovery.Models;

/// <summary>
///     Compile-time parameter binding metadata extracted from a verification method.
/// </summary>
internal sealed class ParameterModel : IEquatable<ParameterModel>
{
    /// <summary>
    ///     Stores the type names, binding role, disposal flags, and optional/<c>params</c> metadata for one parameter.
    /// </summary>
    /// <param name="fullName">Fully qualified C# type name.</param>
    /// <param name="ecmaName">ECMA-335 metadata name.</param>
    /// <param name="kind">Parameter binding kind.</param>
    /// <param name="leaseStateFullName">Optional fixture lease <c>TState</c> fully qualified type name.</param>
    /// <param name="implementsAsyncDisposable">Whether the parameter type implements <c>IAsyncDisposable</c>.</param>
    /// <param name="implementsDisposable">Whether the parameter type implements <see cref="IDisposable" />.</param>
    /// <param name="hasDefaultValue">Whether the parameter declares an explicit default value.</param>
    /// <param name="defaultValueExpression">Formatted C# default value expression when <paramref name="hasDefaultValue" /> is <see langword="true" />.</param>
    /// <param name="isParams">Whether the parameter uses the <c>params</c> modifier.</param>
    /// <param name="paramsElementFullName">Fully qualified element type name when <paramref name="isParams" /> is <see langword="true" />.</param>
    /// <param name="isParamsArray">Whether the <c>params</c> parameter is an array rather than a span.</param>
    public ParameterModel(
        string fullName,
        string ecmaName,
        ParameterKind kind,
        string? leaseStateFullName,
        bool implementsAsyncDisposable,
        bool implementsDisposable,
        bool hasDefaultValue = false,
        string? defaultValueExpression = null,
        bool isParams = false,
        string? paramsElementFullName = null,
        bool isParamsArray = false)
    {
        FullName = fullName;
        EcmaName = ecmaName;
        Kind = kind;
        LeaseStateFullName = leaseStateFullName;
        ImplementsAsyncDisposable = implementsAsyncDisposable;
        ImplementsDisposable = implementsDisposable;
        HasDefaultValue = hasDefaultValue;
        DefaultValueExpression = defaultValueExpression;
        IsParams = isParams;
        ParamsElementFullName = paramsElementFullName;
        IsParamsArray = isParamsArray;
    }

    /// <summary>
    ///     Fully qualified C# type name.
    /// </summary>
    public string FullName { get; }

    /// <summary>
    ///     ECMA-335 metadata name.
    /// </summary>
    public string EcmaName { get; }

    /// <summary>
    ///     Binding role.
    /// </summary>
    public ParameterKind Kind { get; }

    /// <summary>
    ///     Fully qualified <c>TState</c> type name when <see cref="Kind" /> is <see cref="ParameterKind.FixtureLease" />.
    /// </summary>
    public string? LeaseStateFullName { get; }

    /// <summary>
    ///     Whether the parameter implements <c>IAsyncDisposable</c>.
    /// </summary>
    public bool ImplementsAsyncDisposable { get; }

    /// <summary>
    ///     Whether the parameter implements <see cref="IDisposable" />.
    /// </summary>
    public bool ImplementsDisposable { get; }

    /// <summary>
    ///     Whether the parameter declares an explicit default value.
    /// </summary>
    public bool HasDefaultValue { get; }

    /// <summary>
    ///     Formatted C# default value expression when <see cref="HasDefaultValue" /> is <see langword="true" />.
    /// </summary>
    public string? DefaultValueExpression { get; }

    /// <summary>
    ///     Whether the parameter uses the <c>params</c> modifier.
    /// </summary>
    public bool IsParams { get; }

    /// <summary>
    ///     Fully qualified element type name when <see cref="IsParams" /> is <see langword="true" />.
    /// </summary>
    public string? ParamsElementFullName { get; }

    /// <summary>
    ///     Whether the <c>params</c> parameter is an array rather than a span or collection.
    /// </summary>
    public bool IsParamsArray { get; }

    /// <inheritdoc />
    public bool Equals(ParameterModel? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null)
        {
            return false;
        }

        return Kind == other.Kind
            && ImplementsAsyncDisposable == other.ImplementsAsyncDisposable
            && ImplementsDisposable == other.ImplementsDisposable
            && HasDefaultValue == other.HasDefaultValue
            && IsParams == other.IsParams
            && IsParamsArray == other.IsParamsArray
            && string.Equals(FullName, other.FullName, StringComparison.Ordinal)
            && string.Equals(EcmaName, other.EcmaName, StringComparison.Ordinal)
            && string.Equals(LeaseStateFullName, other.LeaseStateFullName, StringComparison.Ordinal)
            && string.Equals(DefaultValueExpression, other.DefaultValueExpression, StringComparison.Ordinal)
            && string.Equals(ParamsElementFullName, other.ParamsElementFullName, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as ParameterModel);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            var hash = 17;
            hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(FullName);
            hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(EcmaName);
            hash = (hash * 31) + (int)Kind;
            hash = (hash * 31) + (LeaseStateFullName is null ? 0 : StringComparer.Ordinal.GetHashCode(LeaseStateFullName));
            hash = (hash * 31) + (ImplementsAsyncDisposable ? 1 : 0);
            hash = (hash * 31) + (ImplementsDisposable ? 1 : 0);
            hash = (hash * 31) + (HasDefaultValue ? 1 : 0);
            hash = (hash * 31) + (DefaultValueExpression is null ? 0 : StringComparer.Ordinal.GetHashCode(DefaultValueExpression));
            hash = (hash * 31) + (IsParams ? 1 : 0);
            hash = (hash * 31) + (ParamsElementFullName is null ? 0 : StringComparer.Ordinal.GetHashCode(ParamsElementFullName));
            hash = (hash * 31) + (IsParamsArray ? 1 : 0);
            return hash;
        }
    }
}
