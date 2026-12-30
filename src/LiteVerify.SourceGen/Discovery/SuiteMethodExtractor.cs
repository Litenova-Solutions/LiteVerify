using System.Text;
using LiteVerify.SourceGen.Discovery.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace LiteVerify.SourceGen.Discovery;

/// <summary>
///     Extracts direct, inherited, and <c>[ContractSuite&lt;TContract&gt;]</c>-composed verification
///     method models for a single concrete class declaration.
/// </summary>
internal static class SuiteMethodExtractor
{
    private const string TestAttributeName = "LiteVerify.Abstractions.Attributes.TestAttribute";
    private const string CaseAttributeName = "LiteVerify.Abstractions.Attributes.CaseAttribute";
    private const string CaseSourceAttributeName = "LiteVerify.Abstractions.Attributes.CaseSourceAttribute";
    private const string PropertyAttributeName = "LiteVerify.Abstractions.Attributes.PropertyAttribute";
    private const string SimulationAttributeName = "LiteVerify.Abstractions.Attributes.SimulationAttribute";
    private const string TheoremAttributeName = "LiteVerify.Abstractions.Attributes.TheoremAttribute";
    private const string ContractSuiteAttributeName = "LiteVerify.Abstractions.Attributes.ContractSuiteAttribute`1";
    private const string FixtureLeaseTypeName = "LiteVerify.Abstractions.Fixtures.FixtureLease`1";
    private const string SimulatedClockName = "LiteVerify.Abstractions.Determinism.SimulatedClock";
    private const string PropertyContextName = "LiteVerify.Abstractions.Determinism.PropertyContext";
    private const string SimulationContextName = "LiteVerify.Abstractions.Determinism.SimulationContext";
    private const string ExecutionContextName = "LiteVerify.Abstractions.Execution.TestExecutionContext";

    /// <summary>
    ///     Extracts all discovered verification method models for the canonical declaration of a
    ///     concrete class.
    /// </summary>
    /// <param name="context">The generator syntax context.</param>
    /// <param name="cancellationToken">Cancels extraction.</param>
    /// <returns>The extracted method models, or an empty array when the type is skipped or not canonical.</returns>
    public static EquatableArray<DiscoveredMethodModel> ExtractMethodsFromType(
        GeneratorSyntaxContext context,
        CancellationToken cancellationToken)
    {
        var typeSyntax = (TypeDeclarationSyntax)context.Node;
        if (context.SemanticModel.GetDeclaredSymbol(typeSyntax, cancellationToken) is not INamedTypeSymbol hostType)
        {
            return EquatableArray<DiscoveredMethodModel>.Empty;
        }

        if (hostType.TypeKind != TypeKind.Class)
        {
            return EquatableArray<DiscoveredMethodModel>.Empty;
        }

        // Only process the canonical partial declaration so partial classes are not walked N times.
        if (hostType.Locations.Length == 0 || !hostType.Locations[0].Equals(typeSyntax.Identifier.GetLocation()))
        {
            return EquatableArray<DiscoveredMethodModel>.Empty;
        }

        // Skip abstract (non-static), open-generic, file-local, or inaccessible classes.
        // Note: static classes report IsAbstract == true && IsStatic == true in Roslyn.
        if ((hostType.IsAbstract && !hostType.IsStatic) ||
            TypeAndLiteralFormatter.IsOpenGeneric(hostType) ||
            !TypeAndLiteralFormatter.IsAccessibleFromGeneratedCode(hostType))
        {
            return EquatableArray<DiscoveredMethodModel>.Empty;
        }

        var discovered = new List<DiscoveredMethodModel>();
        var hostHierarchy = BuildHierarchyBaseFirst(hostType);

        // 1. Collect direct and inherited verification methods on hostType.
        CollectVerificationMethodsFromHierarchy(
            hostType: hostType,
            targetType: hostType,
            targetHierarchy: hostHierarchy,
            isContractComposition: false,
            hostHierarchyForMerge: null,
            discovered: discovered);

        // 2. Collect verification methods composed via [ContractSuite<TContract>] on hostType.
        foreach (var attr in hostType.GetAttributes())
        {
            if (attr.AttributeClass is not INamedTypeSymbol { TypeArguments.Length: 1 } attrClass ||
                TypeAndLiteralFormatter.GetFullMetadataName(attrClass.OriginalDefinition) != ContractSuiteAttributeName)
            {
                continue;
            }

            if (attrClass.TypeArguments[0] is not INamedTypeSymbol contractType ||
                TypeAndLiteralFormatter.IsOpenGeneric(contractType) ||
                !TypeAndLiteralFormatter.IsAccessibleFromGeneratedCode(contractType))
            {
                continue;
            }

            var contractHierarchy = BuildHierarchyBaseFirst(contractType);
            CollectVerificationMethodsFromHierarchy(
                hostType: hostType,
                targetType: contractType,
                targetHierarchy: contractHierarchy,
                isContractComposition: true,
                hostHierarchyForMerge: hostHierarchy,
                discovered: discovered);
        }

        if (discovered.Count == 0)
        {
            return EquatableArray<DiscoveredMethodModel>.Empty;
        }

        return DisambiguateIds(discovered);
    }

    private static EquatableArray<DiscoveredMethodModel> DisambiguateIds(List<DiscoveredMethodModel> discovered)
    {
        var nameCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in discovered)
        {
            nameCounts[item.MethodName] = nameCounts.TryGetValue(item.MethodName, out var count)
                ? count + 1
                : 1;
        }

        // First pass: disambiguate contract-composed methods that collide on MethodName.
        var staged = new DiscoveredMethodModel[discovered.Count];
        var baseIdCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < discovered.Count; i++)
        {
            var item = discovered[i];
            if (item.IsContractComposition && nameCounts[item.MethodName] > 1)
            {
                var baseId = string.IsNullOrEmpty(item.Namespace)
                    ? $"{item.TypeName}.{item.TargetSimpleName}.{item.MethodName}"
                    : $"{item.Namespace}.{item.TypeName}.{item.TargetSimpleName}.{item.MethodName}";
                item = item.WithBaseId(baseId);
            }

            staged[i] = item;
            baseIdCounts[item.BaseId] = baseIdCounts.TryGetValue(item.BaseId, out var count)
                ? count + 1
                : 1;
        }

        // Second pass: append parameter signature suffix ONLY when overloads share the same BaseId.
        for (var i = 0; i < staged.Length; i++)
        {
            var item = staged[i];
            if (baseIdCounts[item.BaseId] > 1)
            {
                var suffix = BuildParameterSignatureSuffix(item.Parameters);
                staged[i] = item.WithBaseId($"{item.BaseId}({suffix})");
            }
        }

        return new EquatableArray<DiscoveredMethodModel>(staged);
    }

    private static string BuildParameterSignatureSuffix(EquatableArray<ParameterModel> parameters)
    {
        if (parameters.IsEmpty)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        for (var i = 0; i < parameters.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(parameters[i].EcmaName);
        }

        return sb.ToString();
    }

    private static void CollectVerificationMethodsFromHierarchy(
        INamedTypeSymbol hostType,
        INamedTypeSymbol targetType,
        List<INamedTypeSymbol> targetHierarchy,
        bool isContractComposition,
        List<INamedTypeSymbol>? hostHierarchyForMerge,
        List<DiscoveredMethodModel> discovered)
    {
        var overriddenMethods = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        var seenSignatures = new HashSet<string>(StringComparer.Ordinal);
        var targetIsAbstract = targetType.IsAbstract && !targetType.IsStatic;

        for (var i = targetHierarchy.Count - 1; i >= 0; i--)
        {
            var currentType = targetHierarchy[i];
            foreach (var member in currentType.GetMembers())
            {
                if (member is not IMethodSymbol method || method.MethodKind != MethodKind.Ordinary)
                {
                    continue;
                }

                var overridden = method.OverriddenMethod;
                while (overridden is not null)
                {
                    overriddenMethods.Add(overridden);
                    overridden = overridden.OverriddenMethod;
                }

                if (method.DeclaredAccessibility != Accessibility.Public)
                {
                    continue;
                }

                if (method.IsGenericMethod || method.Arity > 0 || method.IsAbstract)
                {
                    continue;
                }

                if (overriddenMethods.Contains(method))
                {
                    continue;
                }

                var signatureKey = BuildMethodSignatureKey(method);
                if (!seenSignatures.Add(signatureKey))
                {
                    continue;
                }

                if (isContractComposition && !method.IsStatic && targetIsAbstract)
                {
                    continue;
                }

                var model = TryBuildMethodModel(
                    hostType: hostType,
                    targetType: targetType,
                    targetHierarchy: targetHierarchy,
                    isContractComposition: isContractComposition,
                    hostHierarchyForMerge: hostHierarchyForMerge,
                    method: method);

                if (model is not null)
                {
                    discovered.Add(model);
                }
            }
        }
    }

    private static DiscoveredMethodModel? TryBuildMethodModel(
        INamedTypeSymbol hostType,
        INamedTypeSymbol targetType,
        List<INamedTypeSymbol> targetHierarchy,
        bool isContractComposition,
        List<INamedTypeSymbol>? hostHierarchyForMerge,
        IMethodSymbol method)
    {
        AttributeData? kindAttribute = null;
        VerificationKind kind = default;

        foreach (var attr in method.GetAttributes())
        {
            var fullName = TypeAndLiteralFormatter.GetFullMetadataName(attr.AttributeClass);
            if (fullName == TestAttributeName)
            {
                kindAttribute = attr;
                kind = VerificationKind.Test;
                break;
            }

            if (fullName == PropertyAttributeName)
            {
                kindAttribute = attr;
                kind = VerificationKind.Property;
                break;
            }

            if (fullName == SimulationAttributeName)
            {
                kindAttribute = attr;
                kind = VerificationKind.Simulation;
                break;
            }

            if (fullName == TheoremAttributeName)
            {
                kindAttribute = attr;
                kind = VerificationKind.Theorem;
                break;
            }
        }

        if (kindAttribute is null)
        {
            return null;
        }

        var displayName = AttributeMetadataCollector.GetNamedString(kindAttribute, "DisplayName");
        var skipReason = AttributeMetadataCollector.GetNamedString(kindAttribute, "Skip");
        var runs = kind switch
        {
            VerificationKind.Property => AttributeMetadataCollector.GetNamedInt(kindAttribute, "Cases", 100),
            VerificationKind.Simulation => AttributeMetadataCollector.GetNamedInt(kindAttribute, "Runs", 100),
            _ => 1,
        };
        var maxSteps = kind == VerificationKind.Simulation
            ? AttributeMetadataCollector.GetNamedInt(kindAttribute, "MaxSteps", 250)
            : 0;
        var timeoutMs = AttributeMetadataCollector.GetNamedInt(kindAttribute, "TimeoutMilliseconds", 0);

        var fixtures = AttributeMetadataCollector.CollectFixtures(targetHierarchy, hostHierarchyForMerge, method);
        var tags = AttributeMetadataCollector.CollectTags(targetHierarchy, hostHierarchyForMerge, method);
        var exclusiveResources = AttributeMetadataCollector.CollectExclusiveResources(targetHierarchy, hostHierarchyForMerge, method);

        var cases = new List<CaseModel>();
        var caseSources = new List<CaseSourceModel>();
        if (kind == VerificationKind.Test)
        {
            foreach (var attr in method.GetAttributes())
            {
                var fullName = TypeAndLiteralFormatter.GetFullMetadataName(attr.AttributeClass);
                if (fullName == CaseAttributeName &&
                    attr.ConstructorArguments.Length == 1 &&
                    attr.ConstructorArguments[0].Kind == TypedConstantKind.Array)
                {
                    var args = new string[attr.ConstructorArguments[0].Values.Length];
                    for (var i = 0; i < args.Length; i++)
                    {
                        args[i] = TypeAndLiteralFormatter.FormatTypedConstant(attr.ConstructorArguments[0].Values[i]);
                    }

                    var caseDisplayName = AttributeMetadataCollector.GetNamedString(attr, "DisplayName");
                    cases.Add(new CaseModel(new EquatableArray<string>(args), caseDisplayName));
                }
                else if (fullName == CaseSourceAttributeName)
                {
                    var sourceModel = CaseSourceResolver.TryResolve(attr, method.ContainingType, targetType, hostType);
                    if (sourceModel is not null)
                    {
                        caseSources.Add(sourceModel);
                    }
                }
            }
        }

        var parameters = new ParameterModel[method.Parameters.Length];
        for (var i = 0; i < method.Parameters.Length; i++)
        {
            var param = method.Parameters[i];
            var paramKind = ClassifyParameter(param.Type, out var leaseStateFullName);
            var hasDefault = param.HasExplicitDefaultValue;
            var defaultExpr = hasDefault ? TypeAndLiteralFormatter.FormatDefaultValue(param) : null;

            var isParams = param.IsParams;
            string? paramsElementFullName = null;
            var isParamsArray = false;
            if (isParams)
            {
                if (param.Type is IArrayTypeSymbol arrayType)
                {
                    isParamsArray = true;
                    paramsElementFullName = arrayType.ElementType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                }
                else if (param.Type is INamedTypeSymbol { TypeArguments.Length: 1 } namedSpan)
                {
                    paramsElementFullName = namedSpan.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                }
            }

            parameters[i] = new ParameterModel(
                fullName: param.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                ecmaName: TypeAndLiteralFormatter.GetEcmaTypeName(param.Type),
                kind: paramKind,
                leaseStateFullName: leaseStateFullName,
                implementsAsyncDisposable: ImplementsAsyncDisposable(param.Type),
                implementsDisposable: ImplementsDisposable(param.Type),
                hasDefaultValue: hasDefault,
                defaultValueExpression: defaultExpr,
                isParams: isParams,
                paramsElementFullName: paramsElementFullName,
                isParamsArray: isParamsArray);
        }

        var filePath = string.Empty;
        var line = 0;
        var column = 0;
        if (method.Locations.Length > 0 && method.Locations[0].IsInSource)
        {
            var lineSpan = method.Locations[0].GetLineSpan();
            filePath = lineSpan.Path ?? string.Empty;
            line = lineSpan.StartLinePosition.Line + 1;
            column = lineSpan.StartLinePosition.Character + 1;
        }

        var returnKind = ClassifyReturnType(method.ReturnType);
        var ns = hostType.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : hostType.ContainingNamespace.ToDisplayString();
        var typeName = TypeAndLiteralFormatter.GetNestedTypeName(hostType);
        var baseId = string.IsNullOrEmpty(ns)
            ? $"{typeName}.{method.Name}"
            : $"{ns}.{typeName}.{method.Name}";

        return new DiscoveredMethodModel(
            @namespace: ns,
            typeName: typeName,
            typeFullName: hostType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            targetSimpleName: targetType.Name,
            targetTypeFullName: targetType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            staticCallTypeFullName: method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            targetImplementsAsyncDisposable: ImplementsAsyncDisposable(targetType),
            targetImplementsDisposable: ImplementsDisposable(targetType),
            isContractComposition: isContractComposition,
            baseId: baseId,
            methodName: method.Name,
            isStatic: method.IsStatic,
            kind: kind,
            displayName: displayName,
            skipReason: skipReason,
            runs: runs,
            maxSteps: maxSteps,
            timeoutMs: timeoutMs,
            fixtures: fixtures,
            returnTypeEcmaName: TypeAndLiteralFormatter.GetEcmaTypeName(method.ReturnType),
            returnKind: returnKind,
            filePath: filePath,
            line: line,
            column: column,
            parameters: new EquatableArray<ParameterModel>(parameters),
            cases: EquatableArray<CaseModel>.From(cases),
            caseSources: EquatableArray<CaseSourceModel>.From(caseSources),
            tags: tags,
            exclusiveResources: exclusiveResources);
    }

    private static List<INamedTypeSymbol> BuildHierarchyBaseFirst(INamedTypeSymbol type)
    {
        var list = new List<INamedTypeSymbol>();
        var current = type;
        while (current is not null && current.SpecialType != SpecialType.System_Object)
        {
            list.Add(current);
            current = current.BaseType;
        }

        list.Reverse();
        return list;
    }

    private static string BuildMethodSignatureKey(IMethodSymbol method)
    {
        var sb = new StringBuilder(method.Name);
        sb.Append('(');
        for (var i = 0; i < method.Parameters.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(TypeAndLiteralFormatter.GetEcmaTypeName(method.Parameters[i].Type));
        }

        sb.Append(')');
        return sb.ToString();
    }

    private static ParameterKind ClassifyParameter(ITypeSymbol type, out string? leaseStateFullName)
    {
        leaseStateFullName = null;
        var fullName = TypeAndLiteralFormatter.GetFullMetadataName(type.OriginalDefinition);
        if (fullName == FixtureLeaseTypeName)
        {
            if (type is INamedTypeSymbol { TypeArguments.Length: 1 } named)
            {
                leaseStateFullName = named.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            }

            return ParameterKind.FixtureLease;
        }

        if (fullName == SimulatedClockName)
        {
            return ParameterKind.SimulatedClock;
        }

        if (fullName == PropertyContextName)
        {
            return ParameterKind.PropertyContext;
        }

        if (fullName == SimulationContextName)
        {
            return ParameterKind.SimulationContext;
        }

        if (fullName == ExecutionContextName)
        {
            return ParameterKind.ExecutionContext;
        }

        if (fullName == "System.Threading.CancellationToken")
        {
            return ParameterKind.CancellationToken;
        }

        // Unwrap System.Nullable<T> so int?, bool?, MyEnum? are classified as case parameters, not DI services.
        var unwrapped = TypeAndLiteralFormatter.UnwrapNullable(type);
        var unwrappedFullName = TypeAndLiteralFormatter.GetFullMetadataName(unwrapped.OriginalDefinition);

        if (unwrappedFullName == "System.Type" || unwrapped.TypeKind == TypeKind.Array)
        {
            return ParameterKind.CaseValue;
        }

        if (unwrappedFullName is "System.ReadOnlySpan`1" or "System.Span`1")
        {
            return ParameterKind.CaseValue;
        }

        if (unwrapped.SpecialType is SpecialType.System_Boolean or SpecialType.System_Byte or SpecialType.System_SByte
            or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32
            or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64
            or SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal
            or SpecialType.System_Char or SpecialType.System_String
            || unwrapped.TypeKind == TypeKind.Enum)
        {
            return ParameterKind.CaseValue;
        }

        return ParameterKind.Service;
    }

    private static ReturnKind ClassifyReturnType(ITypeSymbol returnType)
    {
        var fullName = TypeAndLiteralFormatter.GetFullMetadataName(returnType.OriginalDefinition);
        if (fullName == "System.Threading.Tasks.Task")
        {
            return ReturnKind.Task;
        }

        if (fullName == "System.Threading.Tasks.ValueTask")
        {
            return ReturnKind.ValueTask;
        }

        return ReturnKind.Void;
    }

    private static bool ImplementsAsyncDisposable(ITypeSymbol type)
    {
        foreach (var iface in type.AllInterfaces)
        {
            if (TypeAndLiteralFormatter.GetFullMetadataName(iface) == "System.IAsyncDisposable")
            {
                return true;
            }
        }

        return false;
    }

    private static bool ImplementsDisposable(ITypeSymbol type)
    {
        foreach (var iface in type.AllInterfaces)
        {
            if (TypeAndLiteralFormatter.GetFullMetadataName(iface) == "System.IDisposable")
            {
                return true;
            }
        }

        return false;
    }
}
