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
    ///     Full metadata name of <c>TagAttribute</c>.
    /// </summary>
    private const string TagAttributeName = "LiteVerify.Abstractions.Attributes.TagAttribute";

    /// <summary>
    ///     Full metadata name of <c>ITestFixture&lt;TState&gt;</c>.
    /// </summary>
    private const string TestFixtureInterfaceName = "LiteVerify.Abstractions.Fixtures.ITestFixture`1";

    /// <summary>
    ///     Full metadata name of <c>FixtureLease&lt;TState&gt;</c>.
    /// </summary>
    private const string FixtureLeaseTypeName = "LiteVerify.Abstractions.Fixtures.FixtureLease`1";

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
        var methodModels = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is MethodDeclarationSyntax method && method.AttributeLists.Count > 0,
                static (ctx, ct) => TryExtractMethod(ctx, ct))
            .Where(static model => model is not null)
            .Collect();

        var assemblyAndMethods = context.CompilationProvider.Combine(methodModels);

        context.RegisterSourceOutput(
            assemblyAndMethods,
            static (spc, pair) => EmitManifest(spc, pair.Left, pair.Right));
    }

    /// <summary>
    ///     Extracts compile-time descriptor metadata for a candidate verification method.
    /// </summary>
    /// <param name="context">The generator syntax context.</param>
    /// <param name="cancellationToken">Cancels extraction.</param>
    /// <returns>The extracted method descriptor model, or <see langword="null" />.</returns>
    private static DiscoveredMethodModel? TryExtractMethod(
        GeneratorSyntaxContext context,
        CancellationToken cancellationToken)
    {
        var methodSyntax = (MethodDeclarationSyntax)context.Node;
        if (context.SemanticModel.GetDeclaredSymbol(methodSyntax, cancellationToken) is not IMethodSymbol method)
        {
            return null;
        }

        if (method.DeclaredAccessibility != Accessibility.Public || method.ContainingType is null)
        {
            return null;
        }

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
        var timeoutMs = kind == "Test" ? GetNamedInt(kindAttribute, "TimeoutMilliseconds", 0) : 0;

        string? fixtureTypeFullName = null;
        string? fixtureStateFullName = null;
        var isolationMode = 0;

        var fixtureAttr = FindUseFixtureAttribute(method) ?? FindUseFixtureAttribute(method.ContainingType);
        if (fixtureAttr?.AttributeClass is INamedTypeSymbol { TypeArguments.Length: 1 } fixtureAttrClass)
        {
            var fixtureType = fixtureAttrClass.TypeArguments[0];
            fixtureTypeFullName = fixtureType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            isolationMode = GetNamedInt(fixtureAttr, "Isolation", 0);

            foreach (var iface in fixtureType.AllInterfaces)
            {
                if (GetFullMetadataName(iface.OriginalDefinition) == TestFixtureInterfaceName &&
                    iface.TypeArguments.Length == 1)
                {
                    fixtureStateFullName = iface.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    break;
                }
            }
        }

        var cases = new List<ImmutableArray<string>>();
        if (kind == "Test")
        {
            foreach (var attr in method.GetAttributes())
            {
                if (GetFullMetadataName(attr.AttributeClass) == CaseAttributeName &&
                    attr.ConstructorArguments.Length == 1 &&
                    attr.ConstructorArguments[0].Kind == TypedConstantKind.Array)
                {
                    var argsBuilder = ImmutableArray.CreateBuilder<string>();
                    foreach (var arg in attr.ConstructorArguments[0].Values)
                    {
                        argsBuilder.Add(FormatTypedConstant(arg));
                    }

                    cases.Add(argsBuilder.ToImmutable());
                }
            }
        }

        var parameters = new List<ParameterModel>();
        foreach (var param in method.Parameters)
        {
            var paramKind = ClassifyParameter(param.Type);
            parameters.Add(new ParameterModel(
                param.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                GetEcmaTypeName(param.Type),
                paramKind,
                ImplementsAsyncDisposable(param.Type),
                ImplementsDisposable(param.Type)));
        }

        var lineSpan = methodSyntax.Identifier.GetLocation().GetLineSpan();
        var filePath = lineSpan.Path ?? string.Empty;
        var line = lineSpan.StartLinePosition.Line + 1;
        var column = lineSpan.StartLinePosition.Character + 1;

        var tags = CollectTags(method.ContainingType, method);
        var returnKind = ClassifyReturnType(method.ReturnType);
        var ns = method.ContainingType.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : method.ContainingType.ContainingNamespace.ToDisplayString();

        return new DiscoveredMethodModel(
            @namespace: ns,
            typeName: method.ContainingType.Name,
            typeFullName: method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            methodName: method.Name,
            isStatic: method.IsStatic,
            kind: kind,
            displayName: displayName,
            skipReason: skipReason,
            runs: runs,
            maxSteps: maxSteps,
            timeoutMs: timeoutMs,
            fixtureTypeFullName: fixtureTypeFullName,
            fixtureStateFullName: fixtureStateFullName,
            isolationMode: isolationMode,
            returnTypeEcmaName: GetEcmaTypeName(method.ReturnType),
            returnKind: returnKind,
            filePath: filePath,
            line: line,
            column: column,
            parameters: [.. parameters],
            cases: [.. cases],
            tags: tags);
    }

    /// <summary>
    ///     Emits the compiled <c>GeneratedVerificationManifest</c> and builder extension method.
    /// </summary>
    /// <param name="context">The source production context.</param>
    /// <param name="compilation">The current compilation.</param>
    /// <param name="methods">The discovered verification methods.</param>
    private static void EmitManifest(
        SourceProductionContext context,
        Compilation compilation,
        ImmutableArray<DiscoveredMethodModel?> methods)
    {
        var validMethods = new List<DiscoveredMethodModel>();
        foreach (var item in methods)
        {
            if (item is not null)
            {
                validMethods.Add(item);
            }
        }

        validMethods.Sort(static (left, right) =>
            StringComparer.Ordinal.Compare(
                left.TypeFullName + "." + left.MethodName,
                right.TypeFullName + "." + right.MethodName));

        var assemblyFullName = compilation.Assembly.Identity.GetDisplayName();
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
        sb.AppendLine("        _tests =");
        sb.AppendLine("        [");

        foreach (var method in validMethods)
        {
            if (method.Cases.Length == 0)
            {
                EmitDescriptor(sb, assemblyFullName, method, null, -1);
            }
            else
            {
                for (var caseIndex = 0; caseIndex < method.Cases.Length; caseIndex++)
                {
                    EmitDescriptor(sb, assemblyFullName, method, method.Cases[caseIndex], caseIndex);
                }
            }
        }

        sb.AppendLine("        ];");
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
    ///     Emits one <c>TestDescriptor</c> initializer entry into <paramref name="sb" />.
    /// </summary>
    /// <param name="sb">The output builder.</param>
    /// <param name="assemblyFullName">The assembly full name.</param>
    /// <param name="method">The discovered method model.</param>
    /// <param name="caseArgs">Optional case literal expressions.</param>
    /// <param name="caseIndex">Zero-based case index, or -1 for non-case descriptors.</param>
    private static void EmitDescriptor(
        StringBuilder sb,
        string assemblyFullName,
        DiscoveredMethodModel method,
        ImmutableArray<string>? caseArgs,
        int caseIndex)
    {
        var baseId = string.IsNullOrEmpty(method.Namespace)
            ? $"{method.TypeName}.{method.MethodName}"
            : $"{method.Namespace}.{method.TypeName}.{method.MethodName}";
        var id = caseIndex >= 0 ? $"{baseId}[{caseIndex}]" : baseId;
        var display = method.DisplayName ?? (caseIndex >= 0 && caseArgs is { } args
            ? $"{method.MethodName}({string.Join(", ", args)})"
            : method.MethodName);

        sb.AppendLine("            new TestDescriptor");
        sb.AppendLine("            {");
        sb.AppendLine($"                Id = new TestId({Quote(id)}),");
        sb.AppendLine($"                DisplayName = {Quote(display)},");
        sb.AppendLine($"                Kind = TestKind.{method.Kind},");
        sb.AppendLine($"                AssemblyFullName = {Quote(assemblyFullName)},");
        sb.AppendLine($"                Namespace = {Quote(method.Namespace)},");
        sb.AppendLine($"                TypeName = {Quote(method.TypeName)},");
        sb.AppendLine($"                MethodName = {Quote(method.MethodName)},");
        sb.Append("                ParameterTypeFullNames = [");
        for (var i = 0; i < method.Parameters.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }

            sb.Append(Quote(method.Parameters[i].EcmaName));
        }

        sb.AppendLine("],");
        sb.AppendLine($"                ReturnTypeFullName = {Quote(method.ReturnTypeEcmaName)},");
        sb.AppendLine($"                Location = new SourceLocation({Quote(method.FilePath)}, {method.Line}, {method.Column}),");
        if (method.SkipReason is not null)
        {
            sb.AppendLine($"                SkipReason = {Quote(method.SkipReason)},");
        }

        if (method.FixtureTypeFullName is not null)
        {
            sb.AppendLine($"                FixtureType = typeof({method.FixtureTypeFullName}),");
            sb.AppendLine($"                IsolationMode = (IsolationMode){method.IsolationMode},");
        }

        sb.AppendLine($"                Runs = {method.Runs},");
        sb.AppendLine($"                MaxSteps = {method.MaxSteps},");
        sb.AppendLine($"                TimeoutMilliseconds = {method.TimeoutMs},");
        if (method.Tags.Length > 0)
        {
            sb.Append("                Tags = [");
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

        sb.AppendLine("                InvokeAsync = static async ctx =>");
        sb.AppendLine("                {");
        EmitInvocationBody(sb, method, caseArgs);
        sb.AppendLine("                },");
        sb.AppendLine("            },");
    }

    /// <summary>
    ///     Emits the direct, zero-reflection invocation body for a single test descriptor.
    /// </summary>
    /// <param name="sb">The output builder.</param>
    /// <param name="method">The discovered method model.</param>
    /// <param name="caseArgs">Optional case literal arguments.</param>
    private static void EmitInvocationBody(
        StringBuilder sb,
        DiscoveredMethodModel method,
        ImmutableArray<string>? caseArgs)
    {
        var hasLease = false;
        var serviceIndex = 0;
        var caseArgIndex = 0;
        var argExpressions = new List<string>(method.Parameters.Length);

        foreach (var param in method.Parameters)
        {
            switch (param.Kind)
            {
                case ParameterKind.FixtureLease:
                    if (!hasLease && method.FixtureTypeFullName is not null && method.FixtureStateFullName is not null)
                    {
                        sb.AppendLine(
                            $"                    await using var __lease = await ctx.Fixtures.LeaseAsync<{method.FixtureTypeFullName}, {method.FixtureStateFullName}>((IsolationMode){method.IsolationMode}, ctx.CancellationToken).ConfigureAwait(false);");
                        hasLease = true;
                    }

                    argExpressions.Add("__lease");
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
                    if (caseArgs is { } supplied && caseArgIndex < supplied.Length)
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
                        sb.AppendLine($"                    await using var {varName} = ctx.GetRequiredService<{param.FullName}>();");
                    }
                    else if (param.ImplementsDisposable)
                    {
                        sb.AppendLine($"                    using var {varName} = ctx.GetRequiredService<{param.FullName}>();");
                    }
                    else
                    {
                        sb.AppendLine($"                    var {varName} = ctx.GetRequiredService<{param.FullName}>();");
                    }

                    argExpressions.Add(varName);
                    break;
            }
        }

        string target;
        if (method.IsStatic)
        {
            target = method.TypeFullName;
        }
        else
        {
            sb.AppendLine($"                    var __target = new {method.TypeFullName}();");
            target = "__target";
        }

        var call = $"{target}.{method.MethodName}({string.Join(", ", argExpressions)})";
        if (method.ReturnKind is ReturnKind.Task or ReturnKind.ValueTask)
        {
            sb.AppendLine($"                    await {call}.ConfigureAwait(false);");
        }
        else
        {
            sb.AppendLine($"                    {call};");
            if (!hasLease)
            {
                sb.AppendLine("                    await Task.CompletedTask.ConfigureAwait(false);");
            }
        }
    }

    /// <summary>
    ///     Collects distinct <c>[Tag("...")]</c> values from a declaring type and method.
    /// </summary>
    /// <param name="containingType">The declaring type symbol.</param>
    /// <param name="method">The method symbol.</param>
    /// <returns>Sorted distinct tag names.</returns>
    private static ImmutableArray<string> CollectTags(INamedTypeSymbol containingType, IMethodSymbol method)
    {
        var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectSymbolTags(containingType, tags);
        CollectSymbolTags(method, tags);
        if (tags.Count == 0)
        {
            return [];
        }

        var list = new List<string>(tags);
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return [.. list];
    }

    /// <summary>
    ///     Extracts <c>[Tag("...")]</c> names from a single symbol.
    /// </summary>
    /// <param name="symbol">The symbol to inspect.</param>
    /// <param name="tags">The destination set.</param>
    private static void CollectSymbolTags(ISymbol symbol, HashSet<string> tags)
    {
        foreach (var attr in symbol.GetAttributes())
        {
            if (GetFullMetadataName(attr.AttributeClass) == TagAttributeName &&
                attr.ConstructorArguments.Length == 1 &&
                attr.ConstructorArguments[0].Value is string tag &&
                !string.IsNullOrWhiteSpace(tag))
            {
                tags.Add(tag.Trim());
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
    ///     Finds a <c>UseFixtureAttribute&lt;TFixture&gt;</c> applied to a symbol.
    /// </summary>
    /// <param name="symbol">The method or class symbol.</param>
    /// <returns>The matching attribute data, or <see langword="null" />.</returns>
    private static AttributeData? FindUseFixtureAttribute(ISymbol symbol)
    {
        foreach (var attr in symbol.GetAttributes())
        {
            if (attr.AttributeClass is not null &&
                GetFullMetadataName(attr.AttributeClass.OriginalDefinition) == UseFixtureAttributeName)
            {
                return attr;
            }
        }

        return null;
    }

    /// <summary>
    ///     Classifies a test method parameter for zero-reflection binding.
    /// </summary>
    /// <param name="type">The parameter type symbol.</param>
    /// <returns>The classified parameter role.</returns>
    private static ParameterKind ClassifyParameter(ITypeSymbol type)
    {
        var fullName = GetFullMetadataName(type.OriginalDefinition);
        if (fullName == FixtureLeaseTypeName)
        {
            return ParameterKind.FixtureLease;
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

        return constant.Value switch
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
    ///     Classifies parameter binding roles.
    /// </summary>
    private enum ParameterKind
    {
        /// <summary>
        ///     Fixture lease parameter.
        /// </summary>
        FixtureLease,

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
        ///     Literal tabular case value.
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
        /// <param name="implementsAsyncDisposable">Whether the parameter type is async disposable.</param>
        /// <param name="implementsDisposable">Whether the parameter type is disposable.</param>
        public ParameterModel(
            string fullName,
            string ecmaName,
            ParameterKind kind,
            bool implementsAsyncDisposable,
            bool implementsDisposable)
        {
            FullName = fullName;
            EcmaName = ecmaName;
            Kind = kind;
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
        /// <param name="namespace">Declaring namespace.</param>
        /// <param name="typeName">Declaring type simple name.</param>
        /// <param name="typeFullName">Fully qualified declaring type name.</param>
        /// <param name="methodName">Method name.</param>
        /// <param name="isStatic">Whether the method is static.</param>
        /// <param name="kind">Test kind name.</param>
        /// <param name="displayName">Optional display name.</param>
        /// <param name="skipReason">Optional skip reason.</param>
        /// <param name="runs">Run or case count.</param>
        /// <param name="maxSteps">Max simulation steps.</param>
        /// <param name="timeoutMs">Timeout in milliseconds.</param>
        /// <param name="fixtureTypeFullName">Optional fixture type name.</param>
        /// <param name="fixtureStateFullName">Optional fixture state type name.</param>
        /// <param name="isolationMode">Requested isolation mode integer value.</param>
        /// <param name="returnTypeEcmaName">Return type ECMA-335 name.</param>
        /// <param name="returnKind">Return kind.</param>
        /// <param name="filePath">Source file path.</param>
        /// <param name="line">1-based line.</param>
        /// <param name="column">1-based column.</param>
        /// <param name="parameters">Extracted parameters.</param>
        /// <param name="cases">Extracted tabular cases.</param>
        /// <param name="tags">Collected classification tags.</param>
        public DiscoveredMethodModel(
            string @namespace,
            string typeName,
            string typeFullName,
            string methodName,
            bool isStatic,
            string kind,
            string? displayName,
            string? skipReason,
            int runs,
            int maxSteps,
            int timeoutMs,
            string? fixtureTypeFullName,
            string? fixtureStateFullName,
            int isolationMode,
            string returnTypeEcmaName,
            ReturnKind returnKind,
            string filePath,
            int line,
            int column,
            ImmutableArray<ParameterModel> parameters,
            ImmutableArray<ImmutableArray<string>> cases,
            ImmutableArray<string> tags)
        {
            Namespace = @namespace;
            TypeName = typeName;
            TypeFullName = typeFullName;
            MethodName = methodName;
            IsStatic = isStatic;
            Kind = kind;
            DisplayName = displayName;
            SkipReason = skipReason;
            Runs = runs;
            MaxSteps = maxSteps;
            TimeoutMs = timeoutMs;
            FixtureTypeFullName = fixtureTypeFullName;
            FixtureStateFullName = fixtureStateFullName;
            IsolationMode = isolationMode;
            ReturnTypeEcmaName = returnTypeEcmaName;
            ReturnKind = returnKind;
            FilePath = filePath;
            Line = line;
            Column = column;
            Parameters = parameters;
            Cases = cases;
            Tags = tags;
        }

        /// <summary>
        ///     Declaring namespace.
        /// </summary>
        public string Namespace { get; }

        /// <summary>
        ///     Declaring type simple name.
        /// </summary>
        public string TypeName { get; }

        /// <summary>
        ///     Fully qualified declaring type name.
        /// </summary>
        public string TypeFullName { get; }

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
        ///     Optional fixture type name.
        /// </summary>
        public string? FixtureTypeFullName { get; }

        /// <summary>
        ///     Optional fixture state type name.
        /// </summary>
        public string? FixtureStateFullName { get; }

        /// <summary>
        ///     Isolation mode value.
        /// </summary>
        public int IsolationMode { get; }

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
        ///     Extracted tabular case rows.
        /// </summary>
        public ImmutableArray<ImmutableArray<string>> Cases { get; }

        /// <summary>
        ///     Collected classification tags.
        /// </summary>
        public ImmutableArray<string> Tags { get; }
    }
}
