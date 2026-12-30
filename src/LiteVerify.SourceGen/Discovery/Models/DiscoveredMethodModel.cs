using System.Text;

namespace LiteVerify.SourceGen.Discovery.Models;

/// <summary>
///     Value-equatable compile-time metadata for a single discovered verification method.
/// </summary>
internal sealed class DiscoveredMethodModel : IEquatable<DiscoveredMethodModel>
{
    /// <summary>
    ///     Stores all compile-time discovery metadata required to emit a <c>TestDescriptor</c>.
    /// </summary>
    /// <param name="namespace">Host declaring namespace.</param>
    /// <param name="typeName">Host declaring type name, including enclosing types for nested declarations.</param>
    /// <param name="typeFullName">Fully qualified host declaring type name.</param>
    /// <param name="targetSimpleName">Target class simple name (host or contract).</param>
    /// <param name="targetTypeFullName">Fully qualified target class name to instantiate.</param>
    /// <param name="staticCallTypeFullName">Fully qualified type name declaring the static method.</param>
    /// <param name="targetImplementsAsyncDisposable">Whether the target type implements <c>IAsyncDisposable</c>.</param>
    /// <param name="targetImplementsDisposable">Whether the target type implements <see cref="IDisposable" />.</param>
    /// <param name="isContractComposition">Whether this descriptor originates from <c>[ContractSuite]</c>.</param>
    /// <param name="baseId">Base test identifier without case suffix.</param>
    /// <param name="methodName">Method name.</param>
    /// <param name="isStatic">Whether the method is static.</param>
    /// <param name="kind">Verification kind.</param>
    /// <param name="displayName">Optional display name.</param>
    /// <param name="skipReason">Optional skip reason.</param>
    /// <param name="runs">Run or case count.</param>
    /// <param name="maxSteps">Max simulation steps.</param>
    /// <param name="timeoutMs">Timeout in milliseconds.</param>
    /// <param name="fixtures">All composed fixture bindings.</param>
    /// <param name="returnTypeEcmaName">Return type ECMA-335 name.</param>
    /// <param name="returnKind">Return kind.</param>
    /// <param name="filePath">Source file path.</param>
    /// <param name="line">1-based line number.</param>
    /// <param name="column">1-based column number.</param>
    /// <param name="parameters">Extracted parameters.</param>
    /// <param name="cases">Extracted explicit tabular cases.</param>
    /// <param name="caseSources">Extracted dynamic case sources.</param>
    /// <param name="tags">Collected classification tags.</param>
    /// <param name="exclusiveResources">Collected exclusive resource lock names.</param>
    public DiscoveredMethodModel(
        string @namespace,
        string typeName,
        string typeFullName,
        string targetSimpleName,
        string targetTypeFullName,
        string staticCallTypeFullName,
        bool targetImplementsAsyncDisposable,
        bool targetImplementsDisposable,
        bool isContractComposition,
        string baseId,
        string methodName,
        bool isStatic,
        VerificationKind kind,
        string? displayName,
        string? skipReason,
        int runs,
        int maxSteps,
        int timeoutMs,
        EquatableArray<FixtureBindingModel> fixtures,
        string returnTypeEcmaName,
        ReturnKind returnKind,
        string filePath,
        int line,
        int column,
        EquatableArray<ParameterModel> parameters,
        EquatableArray<CaseModel> cases,
        EquatableArray<CaseSourceModel> caseSources,
        EquatableArray<string> tags,
        EquatableArray<string> exclusiveResources)
    {
        Namespace = @namespace;
        TypeName = typeName;
        TypeFullName = typeFullName;
        TargetSimpleName = targetSimpleName;
        TargetTypeFullName = targetTypeFullName;
        StaticCallTypeFullName = staticCallTypeFullName;
        TargetImplementsAsyncDisposable = targetImplementsAsyncDisposable;
        TargetImplementsDisposable = targetImplementsDisposable;
        IsContractComposition = isContractComposition;
        BaseId = baseId;
        MethodName = methodName;
        IsStatic = isStatic;
        Kind = kind;
        DisplayName = displayName;
        SkipReason = skipReason;
        Runs = runs;
        MaxSteps = maxSteps;
        TimeoutMs = timeoutMs;
        Fixtures = fixtures;
        ReturnTypeEcmaName = returnTypeEcmaName;
        ReturnKind = returnKind;
        FilePath = filePath;
        Line = line;
        Column = column;
        Parameters = parameters;
        Cases = cases;
        CaseSources = caseSources;
        Tags = tags;
        ExclusiveResources = exclusiveResources;
    }

    /// <summary>
    ///     Host declaring namespace.
    /// </summary>
    public string Namespace { get; }

    /// <summary>
    ///     Host declaring type name, including enclosing types for nested declarations.
    /// </summary>
    public string TypeName { get; }

    /// <summary>
    ///     Fully qualified host declaring type name.
    /// </summary>
    public string TypeFullName { get; }

    /// <summary>
    ///     Target class simple name (host or contract).
    /// </summary>
    public string TargetSimpleName { get; }

    /// <summary>
    ///     Fully qualified target class name to instantiate.
    /// </summary>
    public string TargetTypeFullName { get; }

    /// <summary>
    ///     Fully qualified type name declaring the static method.
    /// </summary>
    public string StaticCallTypeFullName { get; }

    /// <summary>
    ///     Whether the target type implements <c>IAsyncDisposable</c>.
    /// </summary>
    public bool TargetImplementsAsyncDisposable { get; }

    /// <summary>
    ///     Whether the target type implements <see cref="IDisposable" />.
    /// </summary>
    public bool TargetImplementsDisposable { get; }

    /// <summary>
    ///     Whether this descriptor originates from <c>[ContractSuite&lt;TContract&gt;]</c>.
    /// </summary>
    public bool IsContractComposition { get; }

    /// <summary>
    ///     Base test identifier without case suffix.
    /// </summary>
    public string BaseId { get; }

    /// <summary>
    ///     Method name.
    /// </summary>
    public string MethodName { get; }

    /// <summary>
    ///     Whether the method is static.
    /// </summary>
    public bool IsStatic { get; }

    /// <summary>
    ///     Verification kind.
    /// </summary>
    public VerificationKind Kind { get; }

    /// <summary>
    ///     Optional display name.
    /// </summary>
    public string? DisplayName { get; }

    /// <summary>
    ///     Optional skip reason.
    /// </summary>
    public string? SkipReason { get; }

    /// <summary>
    ///     Run count.
    /// </summary>
    public int Runs { get; }

    /// <summary>
    ///     Simulation step budget.
    /// </summary>
    public int MaxSteps { get; }

    /// <summary>
    ///     Timeout in milliseconds.
    /// </summary>
    public int TimeoutMs { get; }

    /// <summary>
    ///     All composed fixture bindings.
    /// </summary>
    public EquatableArray<FixtureBindingModel> Fixtures { get; }

    /// <summary>
    ///     ECMA-335 return type name.
    /// </summary>
    public string ReturnTypeEcmaName { get; }

    /// <summary>
    ///     Return kind.
    /// </summary>
    public ReturnKind ReturnKind { get; }

    /// <summary>
    ///     Source file path.
    /// </summary>
    public string FilePath { get; }

    /// <summary>
    ///     1-based line number.
    /// </summary>
    public int Line { get; }

    /// <summary>
    ///     1-based column number.
    /// </summary>
    public int Column { get; }

    /// <summary>
    ///     Extracted parameters.
    /// </summary>
    public EquatableArray<ParameterModel> Parameters { get; }

    /// <summary>
    ///     Extracted explicit tabular case rows.
    /// </summary>
    public EquatableArray<CaseModel> Cases { get; }

    /// <summary>
    ///     Extracted dynamic case sources.
    /// </summary>
    public EquatableArray<CaseSourceModel> CaseSources { get; }

    /// <summary>
    ///     Collected classification tags.
    /// </summary>
    public EquatableArray<string> Tags { get; }

    /// <summary>
    ///     Collected exclusive resource lock names.
    /// </summary>
    public EquatableArray<string> ExclusiveResources { get; }

    /// <summary>
    ///     Returns a copy of this model with an updated <see cref="BaseId" />.
    /// </summary>
    /// <param name="newBaseId">The replacement base test identifier.</param>
    /// <returns>The updated model instance.</returns>
    public DiscoveredMethodModel WithBaseId(string newBaseId)
    {
        return new DiscoveredMethodModel(
            @namespace: Namespace,
            typeName: TypeName,
            typeFullName: TypeFullName,
            targetSimpleName: TargetSimpleName,
            targetTypeFullName: TargetTypeFullName,
            staticCallTypeFullName: StaticCallTypeFullName,
            targetImplementsAsyncDisposable: TargetImplementsAsyncDisposable,
            targetImplementsDisposable: TargetImplementsDisposable,
            isContractComposition: IsContractComposition,
            baseId: newBaseId,
            methodName: MethodName,
            isStatic: IsStatic,
            kind: Kind,
            displayName: DisplayName,
            skipReason: SkipReason,
            runs: Runs,
            maxSteps: MaxSteps,
            timeoutMs: TimeoutMs,
            fixtures: Fixtures,
            returnTypeEcmaName: ReturnTypeEcmaName,
            returnKind: ReturnKind,
            filePath: FilePath,
            line: Line,
            column: Column,
            parameters: Parameters,
            cases: Cases,
            caseSources: CaseSources,
            tags: Tags,
            exclusiveResources: ExclusiveResources);
    }

    /// <summary>
    ///     Builds a canonical deduplication key stable across partial class declarations.
    /// </summary>
    /// <returns>The unique deduplication key.</returns>
    public string BuildDedupeKey()
    {
        var sb = new StringBuilder();
        sb.Append(TypeFullName);
        sb.Append('|');
        sb.Append(TargetTypeFullName);
        sb.Append('|');
        sb.Append(StaticCallTypeFullName);
        sb.Append('|');
        sb.Append(MethodName);
        sb.Append('|');
        sb.Append(IsContractComposition ? "C" : "D");
        sb.Append('|');
        for (var i = 0; i < Parameters.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(Parameters[i].EcmaName);
        }

        return sb.ToString();
    }

    /// <inheritdoc />
    public bool Equals(DiscoveredMethodModel? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null)
        {
            return false;
        }

        return TargetImplementsAsyncDisposable == other.TargetImplementsAsyncDisposable
            && TargetImplementsDisposable == other.TargetImplementsDisposable
            && IsContractComposition == other.IsContractComposition
            && IsStatic == other.IsStatic
            && Kind == other.Kind
            && Runs == other.Runs
            && MaxSteps == other.MaxSteps
            && TimeoutMs == other.TimeoutMs
            && ReturnKind == other.ReturnKind
            && Line == other.Line
            && Column == other.Column
            && string.Equals(Namespace, other.Namespace, StringComparison.Ordinal)
            && string.Equals(TypeName, other.TypeName, StringComparison.Ordinal)
            && string.Equals(TypeFullName, other.TypeFullName, StringComparison.Ordinal)
            && string.Equals(TargetSimpleName, other.TargetSimpleName, StringComparison.Ordinal)
            && string.Equals(TargetTypeFullName, other.TargetTypeFullName, StringComparison.Ordinal)
            && string.Equals(StaticCallTypeFullName, other.StaticCallTypeFullName, StringComparison.Ordinal)
            && string.Equals(BaseId, other.BaseId, StringComparison.Ordinal)
            && string.Equals(MethodName, other.MethodName, StringComparison.Ordinal)
            && string.Equals(DisplayName, other.DisplayName, StringComparison.Ordinal)
            && string.Equals(SkipReason, other.SkipReason, StringComparison.Ordinal)
            && string.Equals(ReturnTypeEcmaName, other.ReturnTypeEcmaName, StringComparison.Ordinal)
            && string.Equals(FilePath, other.FilePath, StringComparison.Ordinal)
            && Fixtures.Equals(other.Fixtures)
            && Parameters.Equals(other.Parameters)
            && Cases.Equals(other.Cases)
            && CaseSources.Equals(other.CaseSources)
            && Tags.Equals(other.Tags)
            && ExclusiveResources.Equals(other.ExclusiveResources);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as DiscoveredMethodModel);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            var hash = 17;
            hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(BaseId);
            hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(TypeFullName);
            hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(MethodName);
            hash = (hash * 31) + (int)Kind;
            hash = (hash * 31) + (int)ReturnKind;
            hash = (hash * 31) + Runs;
            hash = (hash * 31) + MaxSteps;
            hash = (hash * 31) + TimeoutMs;
            hash = (hash * 31) + Line;
            hash = (hash * 31) + Column;
            hash = (hash * 31) + Parameters.GetHashCode();
            hash = (hash * 31) + Cases.GetHashCode();
            hash = (hash * 31) + CaseSources.GetHashCode();
            hash = (hash * 31) + Fixtures.GetHashCode();
            hash = (hash * 31) + Tags.GetHashCode();
            hash = (hash * 31) + ExclusiveResources.GetHashCode();
            return hash;
        }
    }
}
