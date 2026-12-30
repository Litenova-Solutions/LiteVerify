using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace LiteVerify.SourceGen.Discovery;

/// <summary>
///     Roslyn incremental source generator that discovers LiteVerify attributes at compile time and
///     emits a zero-reflection <c>IVerificationManifest</c> with exact ECMA-335 identities and file spans.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class VerificationManifestGenerator : IIncrementalGenerator
{
    /// <summary>
    ///     Full metadata name of <c>TestAttribute</c>.
    /// </summary>
    private const string TestAttributeName = "LiteVerify.Abstractions.Attributes.TestAttribute";

    /// <summary>
    ///     Full metadata name of <c>CaseAttribute</c>.
    /// </summary>
    private const string CaseAttributeName = "LiteVerify.Abstractions.Attributes.CaseAttribute";

    /// <summary>
    ///     Full metadata name of <c>CaseSourceAttribute</c>.
    /// </summary>
    private const string CaseSourceAttributeName = "LiteVerify.Abstractions.Attributes.CaseSourceAttribute";

    /// <summary>
    ///     Full metadata name of <c>PropertyAttribute</c>.
    /// </summary>
    private const string PropertyAttributeName = "LiteVerify.Abstractions.Attributes.PropertyAttribute";

    /// <summary>
    ///     Full metadata name of <c>SimulationAttribute</c>.
    /// </summary>
    private const string SimulationAttributeName = "LiteVerify.Abstractions.Attributes.SimulationAttribute";

    /// <summary>
    ///     Full metadata name of <c>TheoremAttribute</c>.
    /// </summary>
    private const string TheoremAttributeName = "LiteVerify.Abstractions.Attributes.TheoremAttribute";

    /// <summary>
    ///     Full metadata name prefix of generic <c>UseFixtureAttribute&lt;TFixture&gt;</c>.
    /// </summary>
    private const string UseFixtureAttributeName = "LiteVerify.Abstractions.Attributes.UseFixtureAttribute`1";

    /// <summary>
    ///     Full metadata name prefix of generic <c>ContractSuiteAttribute&lt;TContract&gt;</c>.
    /// </summary>
    private const string ContractSuiteAttributeName = "LiteVerify.Abstractions.Attributes.ContractSuiteAttribute`1";

    /// <summary>
    ///     Full metadata name of <c>TagAttribute</c>.
    /// </summary>
    private const string TagAttributeName = "LiteVerify.Abstractions.Attributes.TagAttribute";

    /// <summary>
    ///     Full metadata name of <c>ExclusiveAttribute</c>.
    /// </summary>
    private const string ExclusiveAttributeName = "LiteVerify.Abstractions.Attributes.ExclusiveAttribute";

    /// <summary>
    ///     Full metadata name of <c>ITestFixture&lt;TState&gt;</c>.
    /// </summary>
    private const string TestFixtureInterfaceName = "LiteVerify.Abstractions.Fixtures.ITestFixture`1";

    /// <summary>
    ///     Full metadata name of <c>FixtureLease&lt;TState&gt;</c>.
    /// </summary>
    private const string FixtureLeaseTypeName = "LiteVerify.Abstractions.Fixtures.FixtureLease`1";

    /// <summary>
    ///     Full metadata name of <c>SimulatedClock</c>.
    /// </summary>
    private const string SimulatedClockName = "LiteVerify.Abstractions.Determinism.SimulatedClock";

    /// <summary>
    ///     Full metadata name of <c>PropertyContext</c>.
    /// </summary>
    private const string PropertyContextName = "LiteVerify.Abstractions.Determinism.PropertyContext";

    /// <summary>
    ///     Full metadata name of <c>SimulationContext</c>.
    /// </summary>
    private const string SimulationContextName = "LiteVerify.Abstractions.Determinism.SimulationContext";

    /// <summary>
    ///     Full metadata name of <c>TestExecutionContext</c>.
    /// </summary>
    private const string ExecutionContextName = "LiteVerify.Abstractions.Execution.TestExecutionContext";

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var typeModels = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax or RecordDeclarationSyntax,
                static (ctx, ct) => ExtractMethodsFromType(ctx, ct))
            .Where(static models => models.Length > 0)
            .Collect();

        var assemblyAndTypes = context.CompilationProvider.Combine(typeModels);

        context.RegisterSourceOutput(
            assemblyAndTypes,
            static (spc, pair) => EmitManifest(spc, pair.Left, pair.Right));
    }

    /// <summary>
    ///     Extracts all discovered verification method models (direct, inherited, and contract-composed)
    ///     for a single concrete class declaration.
    /// </summary>
    /// <param name="context">The generator syntax context.</param>
    /// <param name="cancellationToken">Cancels extraction.</param>
    /// <returns>The extracted method models, or an empty array when the type is skipped.</returns>
    private static ImmutableArray<DiscoveredMethodModel> ExtractMethodsFromType(
        GeneratorSyntaxContext context,
        CancellationToken cancellationToken)
    {
        var typeSyntax = (TypeDeclarationSyntax)context.Node;
        if (context.SemanticModel.GetDeclaredSymbol(typeSyntax, cancellationToken) is not INamedTypeSymbol hostType)
        {
            return [];
        }

        if (hostType.TypeKind != TypeKind.Class)
        {
            return [];
        }

        // Skip abstract (non-static) classes and open-generic classes.
        // Note: static classes report IsAbstract == true && IsStatic == true in Roslyn.
        if ((hostType.IsAbstract && !hostType.IsStatic) || IsOpenGeneric(hostType))
        {
            return [];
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
                GetFullMetadataName(attrClass.OriginalDefinition) != ContractSuiteAttributeName)
            {
                continue;
            }

            if (attrClass.TypeArguments[0] is not INamedTypeSymbol contractType || IsOpenGeneric(contractType))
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
            return [];
        }

        // Disambiguate IdPrefix when multiple composed methods share the same MethodName on one host class.
        var nameCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in discovered)
        {
            nameCounts[item.MethodName] = nameCounts.TryGetValue(item.MethodName, out var count)
                ? count + 1
                : 1;
        }

        var result = ImmutableArray.CreateBuilder<DiscoveredMethodModel>(discovered.Count);
        foreach (var item in discovered)
        {
            if (item.IsContractComposition && nameCounts[item.MethodName] > 1)
            {
                var baseId = string.IsNullOrEmpty(item.Namespace)
                    ? $"{item.TypeName}.{item.TargetSimpleName}.{item.MethodName}"
                    : $"{item.Namespace}.{item.TypeName}.{item.TargetSimpleName}.{item.MethodName}";
                result.Add(item.WithBaseId(baseId));
            }
            else
            {
                result.Add(item);
            }
        }

        return result.ToImmutable();
    }

    /// <summary>
    ///     Walks the inheritance hierarchy of <paramref name="targetType" /> from derived to base and extracts
    ///     public verification methods not overridden or hidden in a more derived type.
    /// </summary>
    /// <param name="hostType">The concrete host class owning the emitted test descriptors.</param>
    /// <param name="targetType">The class whose members are walked (same as hostType, or a contract class).</param>
    /// <param name="targetHierarchy">The base-first hierarchy list for <paramref name="targetType" />.</param>
    /// <param name="isContractComposition">Whether this walk comes from <c>[ContractSuite&lt;TContract&gt;]</c>.</param>
    /// <param name="hostHierarchyForMerge">Optional base-first host hierarchy to merge for contract composition.</param>
    /// <param name="discovered">Destination list of discovered method models.</param>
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

        // Walk derived-to-base so overrides take precedence over base declarations.
        for (var i = targetHierarchy.Count - 1; i >= 0; i--)
        {
            var currentType = targetHierarchy[i];
            foreach (var member in currentType.GetMembers())
            {
                if (member is not IMethodSymbol method || method.MethodKind != MethodKind.Ordinary)
                {
                    continue;
                }

                // Track overridden base methods so they are never emitted twice.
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

                // Instance methods on an abstract contract class cannot be instantiated with new TContract().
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

    /// <summary>
    ///     Builds a <see cref="DiscoveredMethodModel" /> when <paramref name="method" /> carries a LiteVerify
    ///     verification attribute.
    /// </summary>
    /// <param name="hostType">The concrete host class owning the emitted test descriptor.</param>
    /// <param name="targetType">The type instantiated for instance calls (host or contract).</param>
    /// <param name="targetHierarchy">Base-first hierarchy of <paramref name="targetType" />.</param>
    /// <param name="isContractComposition">Whether this method is composed from a contract suite.</param>
    /// <param name="hostHierarchyForMerge">Optional base-first host hierarchy to merge for contract composition.</param>
    /// <param name="method">The candidate verification method symbol.</param>
    /// <returns>The constructed model, or <see langword="null" /> when not a verification method.</returns>
    private static DiscoveredMethodModel? TryBuildMethodModel(
        INamedTypeSymbol hostType,
        INamedTypeSymbol targetType,
        List<INamedTypeSymbol> targetHierarchy,
        bool isContractComposition,
        List<INamedTypeSymbol>? hostHierarchyForMerge,
        IMethodSymbol method)
    {
        AttributeData? kindAttribute = null;
        var kind = string.Empty;

        foreach (var attr in method.GetAttributes())
        {
            var fullName = GetFullMetadataName(attr.AttributeClass);
            if (fullName == TestAttributeName)
            {
                kindAttribute = attr;
                kind = "Test";
                break;
            }

            if (fullName == PropertyAttributeName)
            {
                kindAttribute = attr;
                kind = "Property";
                break;
            }

            if (fullName == SimulationAttributeName)
            {
                kindAttribute = attr;
                kind = "Simulation";
                break;
            }

            if (fullName == TheoremAttributeName)
            {
                kindAttribute = attr;
                kind = "Theorem";
                break;
            }
        }

        if (kindAttribute is null)
        {
            return null;
        }

        var displayName = GetNamedString(kindAttribute, "DisplayName");
        var skipReason = GetNamedString(kindAttribute, "Skip");
        var runs = kind switch
        {
            "Property" => GetNamedInt(kindAttribute, "Cases", 100),
            "Simulation" => GetNamedInt(kindAttribute, "Runs", 100),
            _ => 1,
        };
        var maxSteps = kind == "Simulation" ? GetNamedInt(kindAttribute, "MaxSteps", 250) : 0;
        var timeoutMs = GetNamedInt(kindAttribute, "TimeoutMilliseconds", 0);

        // Merge fixtures: target hierarchy (base->derived) -> host hierarchy (when contract) -> method.
        var fixtures = CollectFixtures(targetHierarchy, hostHierarchyForMerge, method);

        // Merge tags and exclusive resources from target hierarchy, host hierarchy, and method.
        var tags = CollectTags(targetHierarchy, hostHierarchyForMerge, method);
        var exclusiveResources = CollectExclusiveResources(targetHierarchy, hostHierarchyForMerge, method);

        var cases = new List<CaseModel>();
        var caseSources = new List<CaseSourceModel>();
        if (kind == "Test")
        {
            foreach (var attr in method.GetAttributes())
            {
                var fullName = GetFullMetadataName(attr.AttributeClass);
                if (fullName == CaseAttributeName &&
                    attr.ConstructorArguments.Length == 1 &&
                    attr.ConstructorArguments[0].Kind == TypedConstantKind.Array)
                {
                    var argsBuilder = ImmutableArray.CreateBuilder<string>();
                    foreach (var arg in attr.ConstructorArguments[0].Values)
                    {
                        argsBuilder.Add(FormatTypedConstant(arg));
                    }

                    var caseDisplayName = GetNamedString(attr, "DisplayName");
                    cases.Add(new CaseModel(argsBuilder.ToImmutable(), caseDisplayName));
                }
                else if (fullName == CaseSourceAttributeName)
                {
                    var sourceModel = TryResolveCaseSource(attr, method.ContainingType);
                    if (sourceModel is not null)
                    {
                        caseSources.Add(sourceModel);
                    }
                }
            }
        }

        var parameters = new List<ParameterModel>();
        foreach (var param in method.Parameters)
        {
            var paramKind = ClassifyParameter(param.Type, out var leaseStateFullName);
            parameters.Add(new ParameterModel(
                param.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                GetEcmaTypeName(param.Type),
                paramKind,
                leaseStateFullName,
                ImplementsAsyncDisposable(param.Type),
                ImplementsDisposable(param.Type)));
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
        var baseId = string.IsNullOrEmpty(ns)
            ? $"{hostType.Name}.{method.Name}"
            : $"{ns}.{hostType.Name}.{method.Name}";

        return new DiscoveredMethodModel(
            @namespace: ns,
            typeName: hostType.Name,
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
            returnTypeEcmaName: GetEcmaTypeName(method.ReturnType),
            returnKind: returnKind,
            filePath: filePath,
            line: line,
            column: column,
            parameters: [.. parameters],
            cases: [.. cases],
            caseSources: [.. caseSources],
            tags: tags,
            exclusiveResources: exclusiveResources);
    }

    /// <summary>
    ///     Emits the compiled <c>GeneratedVerificationManifest</c> and builder extension method.
    /// </summary>
    /// <param name="context">The source production context.</param>
    /// <param name="compilation">The current compilation.</param>
    /// <param name="typeBatches">Batches of discovered verification methods per syntax declaration.</param>
    private static void EmitManifest(
        SourceProductionContext context,
        Compilation compilation,
        ImmutableArray<ImmutableArray<DiscoveredMethodModel>> typeBatches)
    {
        var validMethods = new List<DiscoveredMethodModel>();
        var dedupeKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var batch in typeBatches)
        {
            foreach (var item in batch)
            {
                var key = item.BuildDedupeKey();
                if (dedupeKeys.Add(key))
                {
                    validMethods.Add(item);
                }
            }
        }

        validMethods.Sort(static (left, right) =>
        {
            var cmp = StringComparer.Ordinal.Compare(left.BaseId, right.BaseId);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = StringComparer.Ordinal.Compare(left.TypeFullName, right.TypeFullName);
            if (cmp != 0)
            {
                return cmp;
            }

            return StringComparer.Ordinal.Compare(left.BuildDedupeKey(), right.BuildDedupeKey());
        });

        var assemblyFullName = compilation.Assembly.Identity.GetDisplayName();
        var assemblyName = compilation.AssemblyName ?? string.Empty;
        var manifestClassName = BuildManifestClassName(compilation.AssemblyName);
        var sb = new StringBuilder(4096);
        sb.AppendLine("// <auto-generated />");
        sb.AppendLine("#nullable enable");
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using System.Threading;");
        sb.AppendLine("using System.Threading.Tasks;");
        sb.AppendLine("using LiteVerify;");
        sb.AppendLine("using LiteVerify.Abstractions.Discovery;");
        sb.AppendLine("using LiteVerify.Abstractions.Execution;");
        sb.AppendLine("using LiteVerify.Abstractions.Fixtures;");
        sb.AppendLine();
        sb.AppendLine("namespace LiteVerify.Generated;");
        sb.AppendLine();
        sb.AppendLine("/// <summary>");
        sb.AppendLine("///     Compile-time generated zero-reflection verification manifest for this assembly.");
        sb.AppendLine("/// </summary>");
        sb.AppendLine($"public sealed class {manifestClassName} : IVerificationManifest");
        sb.AppendLine("{");
        sb.AppendLine("    /// <summary>Gets the singleton compiled manifest instance.</summary>");
        sb.AppendLine($"    public static {manifestClassName} Instance {{ get; }} = new();");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>Backing list of compiled test descriptors.</summary>");
        sb.AppendLine("    private readonly IReadOnlyList<TestDescriptor> _tests;");
        sb.AppendLine();
        sb.AppendLine($"    /// <summary>Initializes a new instance of the <see cref=\"{manifestClassName}\" /> class.</summary>");
        sb.AppendLine($"    private {manifestClassName}()");
        sb.AppendLine("    {");
        sb.AppendLine("        var __tests = new List<TestDescriptor>");
        sb.AppendLine("        {");

        var methodsWithCaseSources = new List<DiscoveredMethodModel>();
        foreach (var method in validMethods)
        {
            if (method.Cases.Length == 0 && method.CaseSources.Length == 0)
            {
                EmitDescriptor(sb, assemblyFullName, assemblyName, method, null, -1, null, "            ");
            }
            else
            {
                for (var caseIndex = 0; caseIndex < method.Cases.Length; caseIndex++)
                {
                    EmitDescriptor(sb, assemblyFullName, assemblyName, method, method.Cases[caseIndex], caseIndex, null, "            ");
                }

                if (method.CaseSources.Length > 0)
                {
                    methodsWithCaseSources.Add(method);
                }
            }
        }

        sb.AppendLine("        };");

        foreach (var method in methodsWithCaseSources)
        {
            EmitCaseSourceLoops(sb, assemblyFullName, assemblyName, method);
        }

        sb.AppendLine("        _tests = __tests;");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    /// <inheritdoc />");
        sb.AppendLine("    public IReadOnlyList<TestDescriptor> Tests => _tests;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("/// <summary>");
        sb.AppendLine("///     Registers this assembly's compile-time generated manifest onto a <see cref=\"LiteVerifyBuilder\" />.");
        sb.AppendLine("/// </summary>");
        sb.AppendLine("internal static class GeneratedManifestExtensions");
        sb.AppendLine("{");
        sb.AppendLine("    /// <summary>Adds this assembly's compiled verification manifest to the builder.</summary>");
        sb.AppendLine("    /// <param name=\"builder\">The verification builder.</param>");
        sb.AppendLine("    /// <returns>The same builder instance.</returns>");
        sb.AppendLine("    internal static LiteVerifyBuilder AddGeneratedManifest(this LiteVerifyBuilder builder)");
        sb.AppendLine("    {");
        sb.AppendLine("        ArgumentNullException.ThrowIfNull(builder);");
        sb.AppendLine($"        return builder.AddManifest({manifestClassName}.Instance);");
        sb.AppendLine("    }");
        sb.AppendLine("}");

        context.AddSource($"{manifestClassName}.g.cs", sb.ToString());
    }

    /// <summary>
    ///     Emits zero-reflection <c>foreach</c> loops for all <c>[CaseSource]</c> attributes on a test method.
    /// </summary>
    /// <param name="sb">The output builder.</param>
    /// <param name="assemblyFullName">The ECMA-335 assembly full name.</param>
    /// <param name="assemblyName">The simple assembly name.</param>
    /// <param name="method">The method model containing one or more case sources.</param>
    private static void EmitCaseSourceLoops(
        StringBuilder sb,
        string assemblyFullName,
        string assemblyName,
        DiscoveredMethodModel method)
    {
        sb.AppendLine("        {");
        sb.AppendLine("            var __srcIdx = 0;");
        foreach (var source in method.CaseSources)
        {
            sb.AppendLine($"            foreach (var __row in {source.MemberCallExpression})");
            sb.AppendLine("            {");
            sb.AppendLine("                var __rowCopy = __row;");
            sb.AppendLine("                var __idxCopy = __srcIdx++;");
            sb.Append("                __tests.Add(");
            EmitDescriptorInline(sb, assemblyFullName, assemblyName, method, null, -1, source, "                ");
            sb.AppendLine(");");
            sb.AppendLine("            }");
        }

        sb.AppendLine("        }");
    }

    /// <summary>
    ///     Emits one <c>TestDescriptor</c> initializer entry into a list initializer.
    /// </summary>
    /// <param name="sb">The output builder.</param>
    /// <param name="assemblyFullName">The assembly full name.</param>
    /// <param name="assemblyName">The simple assembly name.</param>
    /// <param name="method">The discovered method model.</param>
    /// <param name="caseModel">Optional explicit case model.</param>
    /// <param name="caseIndex">Zero-based case index, or -1 for non-case descriptors.</param>
    /// <param name="caseSource">Optional case-source model when emitting inside a foreach loop.</param>
    /// <param name="indent">Leading indentation string.</param>
    private static void EmitDescriptor(
        StringBuilder sb,
        string assemblyFullName,
        string assemblyName,
        DiscoveredMethodModel method,
        CaseModel? caseModel,
        int caseIndex,
        CaseSourceModel? caseSource,
        string indent)
    {
        sb.Append(indent);
        EmitDescriptorInline(sb, assemblyFullName, assemblyName, method, caseModel, caseIndex, caseSource, indent);
        sb.AppendLine(",");
    }

    /// <summary>
    ///     Emits the <c>new TestDescriptor { ... }</c> expression with no trailing comma or newline.
    /// </summary>
    /// <param name="sb">The output builder.</param>
    /// <param name="assemblyFullName">The assembly full name.</param>
    /// <param name="assemblyName">The simple assembly name.</param>
    /// <param name="method">The discovered method model.</param>
    /// <param name="caseModel">Optional explicit case model.</param>
    /// <param name="caseIndex">Zero-based case index, or -1 for non-case descriptors.</param>
    /// <param name="caseSource">Optional case-source model when emitting inside a foreach loop.</param>
    /// <param name="indent">Leading indentation string.</param>
    private static void EmitDescriptorInline(
        StringBuilder sb,
        string assemblyFullName,
        string assemblyName,
        DiscoveredMethodModel method,
        CaseModel? caseModel,
        int caseIndex,
        CaseSourceModel? caseSource,
        string indent)
    {
        var inner = indent + "    ";
        sb.AppendLine("new TestDescriptor");
        sb.AppendLine($"{indent}{{");

        if (caseSource is not null)
        {
            sb.AppendLine($"{inner}Id = new TestId($\"{EscapeInterpolated(method.BaseId)}[src:{{__idxCopy}}]\"),");
            sb.AppendLine($"{inner}DisplayName = $\"{EscapeInterpolated(method.MethodName)}(case {{__idxCopy}})\",");
        }
        else
        {
            var id = caseIndex >= 0 ? $"{method.BaseId}[{caseIndex}]" : method.BaseId;
            var display = caseModel?.DisplayName
                ?? method.DisplayName
                ?? (caseIndex >= 0 && caseModel is not null
                    ? $"{method.MethodName}({string.Join(", ", caseModel.Arguments)})"
                    : method.MethodName);
            sb.AppendLine($"{inner}Id = new TestId({Quote(id)}),");
            sb.AppendLine($"{inner}DisplayName = {Quote(display)},");
        }

        sb.AppendLine($"{inner}Kind = TestKind.{method.Kind},");
        sb.AppendLine($"{inner}AssemblyFullName = {Quote(assemblyFullName)},");
        sb.AppendLine($"{inner}AssemblyName = {Quote(assemblyName)},");
        sb.AppendLine($"{inner}Namespace = {Quote(method.Namespace)},");
        sb.AppendLine($"{inner}TypeName = {Quote(method.TypeName)},");
        sb.AppendLine($"{inner}MethodName = {Quote(method.MethodName)},");
        sb.Append($"{inner}ParameterTypeFullNames = [");
        for (var i = 0; i < method.Parameters.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }

            sb.Append(Quote(method.Parameters[i].EcmaName));
        }

        sb.AppendLine("],");
        sb.AppendLine($"{inner}ReturnTypeFullName = {Quote(method.ReturnTypeEcmaName)},");
        sb.AppendLine($"{inner}Location = new SourceLocation({Quote(method.FilePath)}, {method.Line}, {method.Column}),");
        if (method.SkipReason is not null)
        {
            sb.AppendLine($"{inner}SkipReason = {Quote(method.SkipReason)},");
        }

        if (method.Fixtures.Length > 0)
        {
            var first = method.Fixtures[0];
            sb.AppendLine($"{inner}FixtureType = typeof({first.FixtureTypeFullName}),");
            sb.AppendLine($"{inner}IsolationMode = (IsolationMode){first.IsolationMode},");
            sb.Append($"{inner}Fixtures = [");
            for (var i = 0; i < method.Fixtures.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(", ");
                }

                var binding = method.Fixtures[i];
                sb.Append($"new FixtureBinding {{ FixtureType = typeof({binding.FixtureTypeFullName}), IsolationMode = (IsolationMode){binding.IsolationMode} }}");
            }

            sb.AppendLine("],");
        }

        sb.AppendLine($"{inner}Runs = {method.Runs},");
        sb.AppendLine($"{inner}MaxSteps = {method.MaxSteps},");
        sb.AppendLine($"{inner}TimeoutMilliseconds = {method.TimeoutMs},");
        if (method.Tags.Length > 0)
        {
            sb.Append($"{inner}Tags = [");
            for (var i = 0; i < method.Tags.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(", ");
                }

                sb.Append(Quote(method.Tags[i]));
            }

            sb.AppendLine("],");
        }

        if (method.ExclusiveResources.Length > 0)
        {
            sb.Append($"{inner}ExclusiveResources = [");
            for (var i = 0; i < method.ExclusiveResources.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(", ");
                }

                sb.Append(Quote(method.ExclusiveResources[i]));
            }

            sb.AppendLine("],");
        }

        var lambdaPrefix = caseSource is not null ? "async ctx =>" : "static async ctx =>";
        sb.AppendLine($"{inner}InvokeAsync = {lambdaPrefix}");
        sb.AppendLine($"{inner}{{");
        EmitInvocationBody(sb, method, caseModel?.Arguments, caseSource, inner + "    ");
        sb.AppendLine($"{inner}}},");
        sb.Append($"{indent}}}");
    }

    /// <summary>
    ///     Emits the direct, zero-reflection invocation body for a single test descriptor.
    /// </summary>
    /// <param name="sb">The output builder.</param>
    /// <param name="method">The discovered method model.</param>
    /// <param name="caseArgs">Optional case literal arguments.</param>
    /// <param name="caseSource">Optional case-source model supplying <c>__rowCopy</c>.</param>
    /// <param name="indent">Leading indentation string.</param>
    private static void EmitInvocationBody(
        StringBuilder sb,
        DiscoveredMethodModel method,
        ImmutableArray<string>? caseArgs,
        CaseSourceModel? caseSource,
        string indent)
    {
        var emittedAwait = false;
        var leasedFixtureVars = new Dictionary<int, string>();
        var serviceIndex = 0;
        var caseArgIndex = 0;
        var argExpressions = new List<string>(method.Parameters.Length);

        foreach (var param in method.Parameters)
        {
            switch (param.Kind)
            {
                case ParameterKind.FixtureLease:
                    var bindingIndex = FindFixtureBindingIndex(method.Fixtures, param.LeaseStateFullName);
                    if (bindingIndex >= 0)
                    {
                        if (!leasedFixtureVars.TryGetValue(bindingIndex, out var leaseVar))
                        {
                            leaseVar = $"__lease{bindingIndex}";
                            var binding = method.Fixtures[bindingIndex];
                            sb.AppendLine(
                                $"{indent}await using var {leaseVar} = await ctx.Fixtures.LeaseAsync<{binding.FixtureTypeFullName}, {binding.FixtureStateFullName}>((IsolationMode){binding.IsolationMode}, ctx.CancellationToken).ConfigureAwait(false);");
                            leasedFixtureVars[bindingIndex] = leaseVar;
                            emittedAwait = true;
                        }

                        argExpressions.Add(leaseVar);
                    }
                    else
                    {
                        argExpressions.Add($"default({param.FullName})!");
                    }

                    break;
                case ParameterKind.SimulatedClock:
                    argExpressions.Add("ctx.Clock ?? throw new InvalidOperationException(\"SimulatedClock was not initialized.\")");
                    break;
                case ParameterKind.PropertyContext:
                    argExpressions.Add("ctx.Property ?? throw new InvalidOperationException(\"PropertyContext was not initialized.\")");
                    break;
                case ParameterKind.SimulationContext:
                    argExpressions.Add("ctx.Simulation ?? throw new InvalidOperationException(\"SimulationContext was not initialized.\")");
                    break;
                case ParameterKind.ExecutionContext:
                    argExpressions.Add("ctx");
                    break;
                case ParameterKind.CancellationToken:
                    argExpressions.Add("ctx.CancellationToken");
                    break;
                case ParameterKind.CaseValue:
                    if (caseSource is not null)
                    {
                        argExpressions.Add(FormatCaseSourceArgument(param.FullName, caseSource.RowKind, caseArgIndex));
                        caseArgIndex++;
                    }
                    else if (caseArgs is { } supplied && caseArgIndex < supplied.Length)
                    {
                        argExpressions.Add($"({param.FullName})({supplied[caseArgIndex]})");
                        caseArgIndex++;
                    }
                    else
                    {
                        argExpressions.Add($"default({param.FullName})!");
                    }

                    break;
                case ParameterKind.Service:
                    var varName = $"__svc{serviceIndex++}";
                    if (param.ImplementsAsyncDisposable)
                    {
                        sb.AppendLine($"{indent}await using var {varName} = ctx.GetRequiredService<{param.FullName}>();");
                        emittedAwait = true;
                    }
                    else if (param.ImplementsDisposable)
                    {
                        sb.AppendLine($"{indent}using var {varName} = ctx.GetRequiredService<{param.FullName}>();");
                    }
                    else
                    {
                        sb.AppendLine($"{indent}var {varName} = ctx.GetRequiredService<{param.FullName}>();");
                    }

                    argExpressions.Add(varName);
                    break;
            }
        }

        string target;
        if (method.IsStatic)
        {
            target = method.StaticCallTypeFullName;
        }
        else
        {
            if (method.TargetImplementsAsyncDisposable)
            {
                sb.AppendLine($"{indent}await using var __target = new {method.TargetTypeFullName}();");
                emittedAwait = true;
            }
            else if (method.TargetImplementsDisposable)
            {
                sb.AppendLine($"{indent}using var __target = new {method.TargetTypeFullName}();");
            }
            else
            {
                sb.AppendLine($"{indent}var __target = new {method.TargetTypeFullName}();");
            }

            target = "__target";
        }

        var call = $"{target}.{method.MethodName}({string.Join(", ", argExpressions)})";
        if (method.ReturnKind is ReturnKind.Task or ReturnKind.ValueTask)
        {
            sb.AppendLine($"{indent}await {call}.ConfigureAwait(false);");
        }
        else
        {
            sb.AppendLine($"{indent}{call};");
            if (!emittedAwait)
            {
                sb.AppendLine($"{indent}await Task.CompletedTask.ConfigureAwait(false);");
            }
        }
    }

    /// <summary>
    ///     Formats one argument expression sourced from <c>__rowCopy</c> inside a <c>[CaseSource]</c> loop.
    /// </summary>
    /// <param name="paramTypeFullName">The target parameter fully qualified C# type name.</param>
    /// <param name="rowKind">The element shape yielded by the case source.</param>
    /// <param name="index">Zero-based case parameter index.</param>
    /// <returns>The C# argument expression.</returns>
    private static string FormatCaseSourceArgument(string paramTypeFullName, CaseSourceRowKind rowKind, int index)
    {
        return rowKind switch
        {
            CaseSourceRowKind.ObjectArray => $"(({paramTypeFullName})__rowCopy[{index}]!)",
            CaseSourceRowKind.Tuple => $"({paramTypeFullName})__rowCopy.{GetTupleItemAccess(index)}",
            _ => $"({paramTypeFullName})__rowCopy",
        };
    }

    /// <summary>
    ///     Formats a <c>ValueTuple</c> element accessor path (handling nested <c>Rest</c> tuples above 7 elements).
    /// </summary>
    /// <param name="index">Zero-based tuple element index.</param>
    /// <returns>The member access path such as <c>Item1</c> or <c>Rest.Item2</c>.</returns>
    private static string GetTupleItemAccess(int index)
    {
        var sb = new StringBuilder();
        var remaining = index;
        while (remaining >= 7)
        {
            sb.Append("Rest.");
            remaining -= 7;
        }

        sb.Append("Item");
        sb.Append((remaining + 1).ToString(CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    /// <summary>
    ///     Finds the index of the fixture binding providing <paramref name="leaseStateFullName" />.
    /// </summary>
    /// <param name="fixtures">The resolved fixture bindings for a method.</param>
    /// <param name="leaseStateFullName">The fully qualified <c>TState</c> type name required by the parameter.</param>
    /// <returns>The matching binding index, or <c>-1</c> when unmatched.</returns>
    private static int FindFixtureBindingIndex(
        ImmutableArray<FixtureBindingModel> fixtures,
        string? leaseStateFullName)
    {
        if (leaseStateFullName is null)
        {
            return -1;
        }

        for (var i = 0; i < fixtures.Length; i++)
        {
            if (string.Equals(fixtures[i].FixtureStateFullName, leaseStateFullName, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Resolves a <c>[CaseSource]</c> attribute into a zero-reflection static invocation expression and row shape.
    /// </summary>
    /// <param name="attribute">The <c>CaseSourceAttribute</c> data.</param>
    /// <param name="defaultType">The declaring type of the test method.</param>
    /// <returns>The resolved case-source model, or <see langword="null" /> when unresolved.</returns>
    private static CaseSourceModel? TryResolveCaseSource(AttributeData attribute, INamedTypeSymbol defaultType)
    {
        if (attribute.ConstructorArguments.Length < 1 ||
            attribute.ConstructorArguments[0].Value is not string rawMemberName ||
            string.IsNullOrWhiteSpace(rawMemberName))
        {
            return null;
        }

        var memberName = rawMemberName.Trim();
        var memberType = defaultType;
        if (attribute.ConstructorArguments.Length > 1 &&
            attribute.ConstructorArguments[1].Value is INamedTypeSymbol explicitType)
        {
            memberType = explicitType;
        }

        var current = memberType;
        while (current is not null && current.SpecialType != SpecialType.System_Object)
        {
            foreach (var member in current.GetMembers(memberName))
            {
                if (!member.IsStatic)
                {
                    continue;
                }

                ITypeSymbol? returnType = null;
                string? callSuffix = null;

                if (member is IMethodSymbol method && method.Parameters.Length == 0)
                {
                    returnType = method.ReturnType;
                    callSuffix = $"{memberName}()";
                }
                else if (member is IPropertySymbol prop && prop.GetMethod is not null)
                {
                    returnType = prop.Type;
                    callSuffix = memberName;
                }

                if (returnType is null || callSuffix is null)
                {
                    continue;
                }

                var elementType = TryGetEnumerableElementType(returnType);
                if (elementType is null)
                {
                    continue;
                }

                var rowKind = ClassifyCaseSourceRow(elementType);
                var typeFull = current.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                return new CaseSourceModel($"{typeFull}.{callSuffix}", rowKind);
            }

            current = current.BaseType;
        }

        return null;
    }

    /// <summary>
    ///     Extracts <c>T</c> from a type that is or implements <c>IEnumerable&lt;T&gt;</c>.
    /// </summary>
    /// <param name="type">The return type of the case-source member.</param>
    /// <returns>The element type symbol, or <see langword="null" />.</returns>
    private static ITypeSymbol? TryGetEnumerableElementType(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol named &&
            named.TypeArguments.Length == 1 &&
            GetFullMetadataName(named.OriginalDefinition) == "System.Collections.Generic.IEnumerable`1")
        {
            return named.TypeArguments[0];
        }

        foreach (var iface in type.AllInterfaces)
        {
            if (iface.TypeArguments.Length == 1 &&
                GetFullMetadataName(iface.OriginalDefinition) == "System.Collections.Generic.IEnumerable`1")
            {
                return iface.TypeArguments[0];
            }
        }

        return null;
    }

    /// <summary>
    ///     Classifies how a <c>[CaseSource]</c> element type maps onto test method parameters.
    /// </summary>
    /// <param name="elementType">The yielded element type <c>T</c>.</param>
    /// <returns>The row unpacking shape.</returns>
    private static CaseSourceRowKind ClassifyCaseSourceRow(ITypeSymbol elementType)
    {
        if (elementType is IArrayTypeSymbol arrayType &&
            arrayType.ElementType.SpecialType == SpecialType.System_Object)
        {
            return CaseSourceRowKind.ObjectArray;
        }

        if (elementType.IsTupleType)
        {
            return CaseSourceRowKind.Tuple;
        }

        var fullMeta = GetFullMetadataName(elementType.OriginalDefinition);
        if (fullMeta.StartsWith("System.ValueTuple`", StringComparison.Ordinal))
        {
            return CaseSourceRowKind.Tuple;
        }

        return CaseSourceRowKind.SingleValue;
    }

    /// <summary>
    ///     Builds the inheritance chain of <paramref name="type" /> ordered from base-most class (excluding
    ///     <see cref="object" />) to <paramref name="type" /> itself.
    /// </summary>
    /// <param name="type">The starting type symbol.</param>
    /// <returns>The base-first hierarchy list.</returns>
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

    /// <summary>
    ///     Collects and merges all <c>[UseFixture&lt;TFixture&gt;]</c> bindings in precedence order:
    ///     target hierarchy (base to derived), host hierarchy (when composing a contract), and method.
    ///     Same <c>TFixture</c> overrides; distinct <c>TFixture</c> types compose.
    /// </summary>
    /// <param name="targetHierarchy">Base-first hierarchy of the declaring/contract class.</param>
    /// <param name="hostHierarchyForMerge">Optional base-first hierarchy of the concrete host class.</param>
    /// <param name="method">The verification method symbol.</param>
    /// <returns>Ordered immutable fixture bindings.</returns>
    private static ImmutableArray<FixtureBindingModel> CollectFixtures(
        List<INamedTypeSymbol> targetHierarchy,
        List<INamedTypeSymbol>? hostHierarchyForMerge,
        IMethodSymbol method)
    {
        var order = new List<string>();
        var map = new Dictionary<string, FixtureBindingModel>(StringComparer.Ordinal);

        foreach (var type in targetHierarchy)
        {
            CollectSymbolFixtures(type, order, map);
        }

        if (hostHierarchyForMerge is not null)
        {
            foreach (var type in hostHierarchyForMerge)
            {
                CollectSymbolFixtures(type, order, map);
            }
        }

        CollectSymbolFixtures(method, order, map);

        if (order.Count == 0)
        {
            return [];
        }

        var builder = ImmutableArray.CreateBuilder<FixtureBindingModel>(order.Count);
        foreach (var key in order)
        {
            builder.Add(map[key]);
        }

        return builder.ToImmutable();
    }

    /// <summary>
    ///     Extracts all <c>[UseFixture&lt;TFixture&gt;]</c> bindings from a single symbol into <paramref name="map" />.
    /// </summary>
    /// <param name="symbol">The symbol to inspect.</param>
    /// <param name="order">Insertion order list of fixture type full names.</param>
    /// <param name="map">Map from fixture type full name to binding model.</param>
    private static void CollectSymbolFixtures(
        ISymbol symbol,
        List<string> order,
        Dictionary<string, FixtureBindingModel> map)
    {
        foreach (var attr in symbol.GetAttributes())
        {
            if (attr.AttributeClass is not INamedTypeSymbol { TypeArguments.Length: 1 } fixtureAttrClass ||
                GetFullMetadataName(fixtureAttrClass.OriginalDefinition) != UseFixtureAttributeName)
            {
                continue;
            }

            var fixtureType = fixtureAttrClass.TypeArguments[0];
            var fixtureTypeFullName = fixtureType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var isolationMode = GetNamedInt(attr, "Isolation", 0);
            string? fixtureStateFullName = null;

            foreach (var iface in fixtureType.AllInterfaces)
            {
                if (GetFullMetadataName(iface.OriginalDefinition) == TestFixtureInterfaceName &&
                    iface.TypeArguments.Length == 1)
                {
                    fixtureStateFullName = iface.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    break;
                }
            }

            if (!map.ContainsKey(fixtureTypeFullName))
            {
                order.Add(fixtureTypeFullName);
            }

            map[fixtureTypeFullName] = new FixtureBindingModel(fixtureTypeFullName, fixtureStateFullName, isolationMode);
        }
    }

    /// <summary>
    ///     Collects distinct <c>[Tag("...")]</c> values from class hierarchies and method.
    /// </summary>
    /// <param name="targetHierarchy">Base-first hierarchy of the declaring/contract class.</param>
    /// <param name="hostHierarchyForMerge">Optional base-first hierarchy of the concrete host class.</param>
    /// <param name="method">The method symbol.</param>
    /// <returns>Sorted distinct tag names.</returns>
    private static ImmutableArray<string> CollectTags(
        List<INamedTypeSymbol> targetHierarchy,
        List<INamedTypeSymbol>? hostHierarchyForMerge,
        IMethodSymbol method)
    {
        var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var type in targetHierarchy)
        {
            CollectNamedStringAttribute(type, TagAttributeName, tags);
        }

        if (hostHierarchyForMerge is not null)
        {
            foreach (var type in hostHierarchyForMerge)
            {
                CollectNamedStringAttribute(type, TagAttributeName, tags);
            }
        }

        CollectNamedStringAttribute(method, TagAttributeName, tags);
        if (tags.Count == 0)
        {
            return [];
        }

        var list = new List<string>(tags);
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return [.. list];
    }

    /// <summary>
    ///     Collects distinct <c>[Exclusive("...")]</c> resource names from class hierarchies and method.
    /// </summary>
    /// <param name="targetHierarchy">Base-first hierarchy of the declaring/contract class.</param>
    /// <param name="hostHierarchyForMerge">Optional base-first hierarchy of the concrete host class.</param>
    /// <param name="method">The method symbol.</param>
    /// <returns>Ordinal-sorted distinct resource lock names.</returns>
    private static ImmutableArray<string> CollectExclusiveResources(
        List<INamedTypeSymbol> targetHierarchy,
        List<INamedTypeSymbol>? hostHierarchyForMerge,
        IMethodSymbol method)
    {
        var resources = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in targetHierarchy)
        {
            CollectNamedStringAttribute(type, ExclusiveAttributeName, resources);
        }

        if (hostHierarchyForMerge is not null)
        {
            foreach (var type in hostHierarchyForMerge)
            {
                CollectNamedStringAttribute(type, ExclusiveAttributeName, resources);
            }
        }

        CollectNamedStringAttribute(method, ExclusiveAttributeName, resources);
        if (resources.Count == 0)
        {
            return [];
        }

        var list = new List<string>(resources);
        list.Sort(StringComparer.Ordinal);
        return [.. list];
    }

    /// <summary>
    ///     Extracts trimmed non-empty string values from single-argument attributes matching <paramref name="attributeFullName" />.
    /// </summary>
    /// <param name="symbol">The symbol to inspect.</param>
    /// <param name="attributeFullName">The attribute full metadata name.</param>
    /// <param name="destination">The destination set.</param>
    private static void CollectNamedStringAttribute(
        ISymbol symbol,
        string attributeFullName,
        HashSet<string> destination)
    {
        foreach (var attr in symbol.GetAttributes())
        {
            if (GetFullMetadataName(attr.AttributeClass) == attributeFullName &&
                attr.ConstructorArguments.Length == 1 &&
                attr.ConstructorArguments[0].Value is string value &&
                !string.IsNullOrWhiteSpace(value))
            {
                destination.Add(value.Trim());
            }
        }
    }

    /// <summary>
    ///     Builds a valid, assembly-unique C# manifest class name from <paramref name="assemblyName" />.
    /// </summary>
    /// <param name="assemblyName">The assembly name.</param>
    /// <returns>The manifest class identifier ending in <c>Manifest</c>.</returns>
    private static string BuildManifestClassName(string? assemblyName)
    {
        if (assemblyName is null || string.IsNullOrWhiteSpace(assemblyName))
        {
            return "GeneratedVerificationManifest";
        }

        var sb = new StringBuilder(assemblyName.Length + 8);
        var upperNext = true;
        foreach (var ch in assemblyName)
        {
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(upperNext ? char.ToUpperInvariant(ch) : ch);
                upperNext = false;
            }
            else
            {
                upperNext = true;
            }
        }

        if (sb.Length == 0 || !char.IsLetter(sb[0]))
        {
            sb.Insert(0, 'A');
        }

        sb.Append("Manifest");
        return sb.ToString();
    }

    /// <summary>
    ///     Builds a signature key identifying a method for override/hiding deduplication.
    /// </summary>
    /// <param name="method">The method symbol.</param>
    /// <returns>A canonical signature string.</returns>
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

            sb.Append(GetEcmaTypeName(method.Parameters[i].Type));
        }

        sb.Append(')');
        return sb.ToString();
    }

    /// <summary>
    ///     Determines whether a type or any of its enclosing types is an open generic definition.
    /// </summary>
    /// <param name="type">The type symbol to inspect.</param>
    /// <returns><see langword="true" /> when open generic.</returns>
    private static bool IsOpenGeneric(INamedTypeSymbol type)
    {
        var current = type;
        while (current is not null)
        {
            if (current.IsUnboundGenericType)
            {
                return true;
            }

            if (current.IsGenericType)
            {
                foreach (var arg in current.TypeArguments)
                {
                    if (arg.TypeKind == TypeKind.TypeParameter)
                    {
                        return true;
                    }
                }
            }

            current = current.ContainingType;
        }

        return false;
    }

    /// <summary>
    ///     Classifies a test method parameter for zero-reflection binding.
    /// </summary>
    /// <param name="type">The parameter type symbol.</param>
    /// <param name="leaseStateFullName">When returning <see cref="ParameterKind.FixtureLease" />, receives the fully qualified <c>TState</c> name.</param>
    /// <returns>The classified parameter role.</returns>
    private static ParameterKind ClassifyParameter(ITypeSymbol type, out string? leaseStateFullName)
    {
        leaseStateFullName = null;
        var fullName = GetFullMetadataName(type.OriginalDefinition);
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

        if (fullName == "System.Type" || type.TypeKind == TypeKind.Array)
        {
            return ParameterKind.CaseValue;
        }

        if (type.SpecialType is SpecialType.System_Boolean or SpecialType.System_Byte or SpecialType.System_SByte
            or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32
            or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64
            or SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal
            or SpecialType.System_Char or SpecialType.System_String
            || type.TypeKind == TypeKind.Enum)
        {
            return ParameterKind.CaseValue;
        }

        return ParameterKind.Service;
    }

    /// <summary>
    ///     Classifies a method return type for async awaiting.
    /// </summary>
    /// <param name="returnType">The return type symbol.</param>
    /// <returns>The classified return kind.</returns>
    private static ReturnKind ClassifyReturnType(ITypeSymbol returnType)
    {
        var fullName = GetFullMetadataName(returnType.OriginalDefinition);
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

    /// <summary>
    ///     Determines whether <paramref name="type" /> implements <c>IAsyncDisposable</c>.
    /// </summary>
    /// <param name="type">The type symbol.</param>
    /// <returns><see langword="true" /> when async disposable.</returns>
    private static bool ImplementsAsyncDisposable(ITypeSymbol type)
    {
        foreach (var iface in type.AllInterfaces)
        {
            if (GetFullMetadataName(iface) == "System.IAsyncDisposable")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Determines whether <paramref name="type" /> implements <see cref="IDisposable" />.
    /// </summary>
    /// <param name="type">The type symbol.</param>
    /// <returns><see langword="true" /> when disposable.</returns>
    private static bool ImplementsDisposable(ITypeSymbol type)
    {
        foreach (var iface in type.AllInterfaces)
        {
            if (GetFullMetadataName(iface) == "System.IDisposable")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Formats a typed attribute argument constant into valid C# literal source code.
    /// </summary>
    /// <param name="constant">The typed constant.</param>
    /// <returns>C# source literal text.</returns>
    private static string FormatTypedConstant(TypedConstant constant)
    {
        if (constant.IsNull)
        {
            return "null";
        }

        if (constant.Kind == TypedConstantKind.Type)
        {
            return constant.Value is ITypeSymbol typeSymbol
                ? $"typeof({typeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})"
                : "null";
        }

        if (constant.Kind == TypedConstantKind.Array)
        {
            var elementTypeName = constant.Type is IArrayTypeSymbol arrayType
                ? arrayType.ElementType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
                : "object";
            var elements = new List<string>(constant.Values.Length);
            foreach (var elem in constant.Values)
            {
                elements.Add(FormatTypedConstant(elem));
            }

            return $"new {elementTypeName}[] {{ {string.Join(", ", elements)} }}";
        }

        var formattedValue = constant.Value switch
        {
            string s => Quote(s),
            bool b => b ? "true" : "false",
            char c => "'" + c.ToString().Replace("\\", "\\\\").Replace("'", "\\'") + "'",
            long l => l.ToString(CultureInfo.InvariantCulture) + "L",
            ulong ul => ul.ToString(CultureInfo.InvariantCulture) + "UL",
            float f => f.ToString("R", CultureInfo.InvariantCulture) + "f",
            double d => d.ToString("R", CultureInfo.InvariantCulture) + "d",
            decimal m => m.ToString(CultureInfo.InvariantCulture) + "m",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => constant.Value?.ToString() ?? "null",
        };

        if (constant.Kind == TypedConstantKind.Enum && constant.Type is not null)
        {
            var enumType = constant.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            return $"({enumType})({formattedValue})";
        }

        return formattedValue;
    }

    /// <summary>
    ///     Reads a named string argument from an attribute.
    /// </summary>
    /// <param name="attribute">The attribute data.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The string value or <see langword="null" />.</returns>
    private static string? GetNamedString(AttributeData attribute, string name)
    {
        foreach (var pair in attribute.NamedArguments)
        {
            if (pair.Key == name && pair.Value.Value is string s)
            {
                return s;
            }
        }

        return null;
    }

    /// <summary>
    ///     Reads a named integer argument from an attribute.
    /// </summary>
    /// <param name="attribute">The attribute data.</param>
    /// <param name="name">The property name.</param>
    /// <param name="defaultValue">Fallback default value.</param>
    /// <returns>The integer value or <paramref name="defaultValue" />.</returns>
    private static int GetNamedInt(AttributeData attribute, string name, int defaultValue)
    {
        foreach (var pair in attribute.NamedArguments)
        {
            if (pair.Key == name && pair.Value.Value is int value)
            {
                return value;
            }
        }

        return defaultValue;
    }

    /// <summary>
    ///     Formats a type symbol's full metadata name including namespace and generic arity.
    /// </summary>
    /// <param name="symbol">The type symbol.</param>
    /// <returns>The full metadata name.</returns>
    private static string GetFullMetadataName(ISymbol? symbol)
    {
        if (symbol is null)
        {
            return string.Empty;
        }

        var parts = new Stack<string>();
        parts.Push(symbol.MetadataName);

        var current = symbol.ContainingSymbol;
        while (current is INamedTypeSymbol or INamespaceSymbol { IsGlobalNamespace: false })
        {
            parts.Push(current.MetadataName);
            current = current.ContainingSymbol;
        }

        return string.Join(".", parts);
    }

    /// <summary>
    ///     Formats an ECMA-335 type name string for MTP <c>TestMethodIdentifierProperty</c>.
    /// </summary>
    /// <param name="type">The type symbol.</param>
    /// <returns>The ECMA-335 type name.</returns>
    private static string GetEcmaTypeName(ITypeSymbol type)
    {
        if (type.SpecialType == SpecialType.System_Void)
        {
            return "System.Void";
        }

        return GetFullMetadataName(type);
    }

    /// <summary>
    ///     Escapes a string into a C# double-quoted string literal.
    /// </summary>
    /// <param name="value">The raw string.</param>
    /// <returns>A valid C# string literal.</returns>
    private static string Quote(string value)
    {
        return "\"" + value
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\r", "\\r")
            .Replace("\n", "\\n") + "\"";
    }

    /// <summary>
    ///     Escapes a string for embedding inside a C# interpolated string literal (<c>$"..."</c>).
    /// </summary>
    /// <param name="value">The raw string.</param>
    /// <returns>The escaped text.</returns>
    private static string EscapeInterpolated(string value)
    {
        return value
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("{", "{{")
            .Replace("}", "}}")
            .Replace("\r", "\\r")
            .Replace("\n", "\\n");
    }

    /// <summary>
    ///     Classifies parameter binding roles.
    /// </summary>
    private enum ParameterKind
    {
        /// <summary>
        ///     Fixture lease parameter.
        /// </summary>
        FixtureLease,

        /// <summary>
        ///     Deterministic simulated clock parameter.
        /// </summary>
        SimulatedClock,

        /// <summary>
        ///     Property context parameter.
        /// </summary>
        PropertyContext,

        /// <summary>
        ///     Simulation context parameter.
        /// </summary>
        SimulationContext,

        /// <summary>
        ///     Execution context parameter.
        /// </summary>
        ExecutionContext,

        /// <summary>
        ///     Cancellation token parameter.
        /// </summary>
        CancellationToken,

        /// <summary>
        ///     Literal tabular case value or case-source argument.
        /// </summary>
        CaseValue,

        /// <summary>
        ///     Adapter-registered service (such as SmtSolver).
        /// </summary>
        Service,
    }

    /// <summary>
    ///     Classifies supported return types.
    /// </summary>
    private enum ReturnKind
    {
        /// <summary>
        ///     Synchronous void return.
        /// </summary>
        Void,

        /// <summary>
        ///     Asynchronous Task return.
        /// </summary>
        Task,

        /// <summary>
        ///     Asynchronous ValueTask return.
        /// </summary>
        ValueTask,
    }

    /// <summary>
    ///     Classifies how a <c>[CaseSource]</c> element maps onto test method parameters.
    /// </summary>
    private enum CaseSourceRowKind
    {
        /// <summary>
        ///     Single value passed directly to one case parameter.
        /// </summary>
        SingleValue,

        /// <summary>
        ///     <c>ValueTuple</c> unpacked via <c>.Item1</c>, <c>.Item2</c>, etc.
        /// </summary>
        Tuple,

        /// <summary>
        ///     <c>object?[]</c> unpacked via indexer casts.
        /// </summary>
        ObjectArray,
    }

    /// <summary>
    ///     Compile-time fixture binding metadata.
    /// </summary>
    private sealed class FixtureBindingModel
    {
        /// <summary>
        ///     Initializes a new instance of the <see cref="FixtureBindingModel" /> class.
        /// </summary>
        /// <param name="fixtureTypeFullName">Fully qualified fixture implementation type name.</param>
        /// <param name="fixtureStateFullName">Fully qualified <c>TState</c> type name, if implemented.</param>
        /// <param name="isolationMode">Requested isolation mode integer value.</param>
        public FixtureBindingModel(
            string fixtureTypeFullName,
            string? fixtureStateFullName,
            int isolationMode)
        {
            FixtureTypeFullName = fixtureTypeFullName;
            FixtureStateFullName = fixtureStateFullName;
            IsolationMode = isolationMode;
        }

        /// <summary>
        ///     Fully qualified fixture implementation type name.
        /// </summary>
        public string FixtureTypeFullName { get; }

        /// <summary>
        ///     Fully qualified fixture state type name.
        /// </summary>
        public string? FixtureStateFullName { get; }

        /// <summary>
        ///     Isolation mode integer value.
        /// </summary>
        public int IsolationMode { get; }
    }

    /// <summary>
    ///     Compile-time explicit <c>[Case]</c> row metadata.
    /// </summary>
    private sealed class CaseModel
    {
        /// <summary>
        ///     Initializes a new instance of the <see cref="CaseModel" /> class.
        /// </summary>
        /// <param name="arguments">Formatted C# argument expressions.</param>
        /// <param name="displayName">Optional custom display name.</param>
        public CaseModel(ImmutableArray<string> arguments, string? displayName)
        {
            Arguments = arguments;
            DisplayName = displayName;
        }

        /// <summary>
        ///     Formatted C# argument expressions.
        /// </summary>
        public ImmutableArray<string> Arguments { get; }

        /// <summary>
        ///     Optional display name from <c>CaseAttribute.DisplayName</c>.
        /// </summary>
        public string? DisplayName { get; }
    }

    /// <summary>
    ///     Compile-time resolved <c>[CaseSource]</c> metadata.
    /// </summary>
    private sealed class CaseSourceModel
    {
        /// <summary>
        ///     Initializes a new instance of the <see cref="CaseSourceModel" /> class.
        /// </summary>
        /// <param name="memberCallExpression">Zero-reflection C# call or property access expression.</param>
        /// <param name="rowKind">Element unpacking shape.</param>
        public CaseSourceModel(string memberCallExpression, CaseSourceRowKind rowKind)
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
        public CaseSourceRowKind RowKind { get; }
    }

    /// <summary>
    ///     Compile-time parameter extraction record.
    /// </summary>
    private sealed class ParameterModel
    {
        /// <summary>
        ///     Initializes a new instance of the <see cref="ParameterModel" /> class.
        /// </summary>
        /// <param name="fullName">Fully qualified C# type name.</param>
        /// <param name="ecmaName">ECMA-335 metadata name.</param>
        /// <param name="kind">Parameter binding kind.</param>
        /// <param name="leaseStateFullName">Optional fixture lease <c>TState</c> fully qualified type name.</param>
        /// <param name="implementsAsyncDisposable">Whether the parameter type is async disposable.</param>
        /// <param name="implementsDisposable">Whether the parameter type is disposable.</param>
        public ParameterModel(
            string fullName,
            string ecmaName,
            ParameterKind kind,
            string? leaseStateFullName,
            bool implementsAsyncDisposable,
            bool implementsDisposable)
        {
            FullName = fullName;
            EcmaName = ecmaName;
            Kind = kind;
            LeaseStateFullName = leaseStateFullName;
            ImplementsAsyncDisposable = implementsAsyncDisposable;
            ImplementsDisposable = implementsDisposable;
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
    }

    /// <summary>
    ///     Compile-time discovered method metadata.
    /// </summary>
    private sealed class DiscoveredMethodModel
    {
        /// <summary>
        ///     Initializes a new instance of the <see cref="DiscoveredMethodModel" /> class.
        /// </summary>
        /// <param name="namespace">Host declaring namespace.</param>
        /// <param name="typeName">Host declaring type simple name.</param>
        /// <param name="typeFullName">Fully qualified host declaring type name.</param>
        /// <param name="targetSimpleName">Target class simple name (host or contract).</param>
        /// <param name="targetTypeFullName">Fully qualified target class name to instantiate.</param>
        /// <param name="staticCallTypeFullName">Fully qualified type name declaring static method.</param>
        /// <param name="targetImplementsAsyncDisposable">Whether the target type implements <c>IAsyncDisposable</c>.</param>
        /// <param name="targetImplementsDisposable">Whether the target type implements <see cref="IDisposable" />.</param>
        /// <param name="isContractComposition">Whether this descriptor originates from <c>[ContractSuite]</c>.</param>
        /// <param name="baseId">Base test identifier without case suffix.</param>
        /// <param name="methodName">Method name.</param>
        /// <param name="isStatic">Whether the method is static.</param>
        /// <param name="kind">Test kind name.</param>
        /// <param name="displayName">Optional display name.</param>
        /// <param name="skipReason">Optional skip reason.</param>
        /// <param name="runs">Run or case count.</param>
        /// <param name="maxSteps">Max simulation steps.</param>
        /// <param name="timeoutMs">Timeout in milliseconds.</param>
        /// <param name="fixtures">All composed fixture bindings.</param>
        /// <param name="returnTypeEcmaName">Return type ECMA-335 name.</param>
        /// <param name="returnKind">Return kind.</param>
        /// <param name="filePath">Source file path.</param>
        /// <param name="line">1-based line.</param>
        /// <param name="column">1-based column.</param>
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
            string kind,
            string? displayName,
            string? skipReason,
            int runs,
            int maxSteps,
            int timeoutMs,
            ImmutableArray<FixtureBindingModel> fixtures,
            string returnTypeEcmaName,
            ReturnKind returnKind,
            string filePath,
            int line,
            int column,
            ImmutableArray<ParameterModel> parameters,
            ImmutableArray<CaseModel> cases,
            ImmutableArray<CaseSourceModel> caseSources,
            ImmutableArray<string> tags,
            ImmutableArray<string> exclusiveResources)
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
        ///     Host declaring type simple name.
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
        ///     Verification kind name.
        /// </summary>
        public string Kind { get; }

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
        public ImmutableArray<FixtureBindingModel> Fixtures { get; }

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
        public ImmutableArray<ParameterModel> Parameters { get; }

        /// <summary>
        ///     Extracted explicit tabular case rows.
        /// </summary>
        public ImmutableArray<CaseModel> Cases { get; }

        /// <summary>
        ///     Extracted dynamic case sources.
        /// </summary>
        public ImmutableArray<CaseSourceModel> CaseSources { get; }

        /// <summary>
        ///     Collected classification tags.
        /// </summary>
        public ImmutableArray<string> Tags { get; }

        /// <summary>
        ///     Collected exclusive resource lock names.
        /// </summary>
        public ImmutableArray<string> ExclusiveResources { get; }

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
    }
}
