using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LiteVerify.SourceGen.Analyzers;

/// <summary>
///     Compile-time analyzer enforcing determinism inside <c>[Simulation]</c> methods (<c>LV1001</c>),
///     non-empty assertions inside verification methods (<c>LV1002</c>), production assembly references (<c>LV1003</c>),
///     non-tautological <c>Expect.That(...)</c> expectations (<c>LV1004</c>), valid return types (<c>LV1005</c>),
///     discoverable method signatures (<c>LV1006</c>), and matching fixture bindings (<c>LV1007</c>).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class VerificationRulesAnalyzer : DiagnosticAnalyzer
{
    private const string HelpLinkBaseUri = "https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/analyzers.md#";

    /// <summary>
    ///     Diagnostic reported when a <c>[Simulation]</c> method uses non-deterministic time, sleeps, or unseeded randomness.
    /// </summary>
    public static readonly DiagnosticDescriptor NonDeterministicSimulationCall = new(
        id: "LV1001",
        title: "Non-deterministic API used inside [Simulation]",
        messageFormat: "Simulation method '{0}' calls non-deterministic member '{1}'; use SimulationContext.Clock, Scheduler, or Random instead",
        category: "LiteVerify.Determinism",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkBaseUri + "lv1001");

    /// <summary>
    ///     Diagnostic reported when a verification method contains no expectation, state-machine run, or theorem proof call.
    /// </summary>
    public static readonly DiagnosticDescriptor MissingExpectation = new(
        id: "LV1002",
        title: "Verification method contains no expectation",
        messageFormat: "Verification method '{0}' performs no Expect, [AssertionMethod], StateMachine.RunAsync, or Prove call and cannot falsify invalid behavior",
        category: "LiteVerify.Integrity",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkBaseUri + "lv1002");

    /// <summary>
    ///     Diagnostic reported when a proof assembly marked with <c>LiteVerifyRequireProductionReference</c>
    ///     references no production assembly outside LiteVerify and BCL.
    /// </summary>
    public static readonly DiagnosticDescriptor MissingProductionReference = new(
        id: "LV1003",
        title: "Proof assembly references no production assembly",
        messageFormat: "Verification assembly '{0}' references no production project assembly; proofs must exercise real production code",
        category: "LiteVerify.Integrity",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkBaseUri + "lv1003",
        customTags: [WellKnownDiagnosticTags.CompilationEnd]);

    /// <summary>
    ///     Diagnostic reported when a verification method performs a tautological expectation on <c>Expect.That(...)</c>.
    /// </summary>
    public static readonly DiagnosticDescriptor TautologicalExpectation = new(
        id: "LV1004",
        title: "Verification method contains a tautological expectation",
        messageFormat: "Verification method '{0}' contains tautological expectation '{1}' that can never fail",
        category: "LiteVerify.Integrity",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkBaseUri + "lv1004");

    /// <summary>
    ///     Diagnostic reported when a verification method returns an unsupported type or uses <c>async void</c>.
    /// </summary>
    public static readonly DiagnosticDescriptor InvalidReturnType = new(
        id: "LV1005",
        title: "Verification method has unsupported return type",
        messageFormat: "Verification method '{0}' returns '{1}'; verification methods must return void, Task, or ValueTask",
        category: "LiteVerify.Integrity",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkBaseUri + "lv1005");

    /// <summary>
    ///     Diagnostic reported when a verification attribute is applied to an undiscoverable method or type.
    /// </summary>
    public static readonly DiagnosticDescriptor UndiscoverableVerificationMethod = new(
        id: "LV1006",
        title: "Verification method cannot be discovered",
        messageFormat: "Verification method '{0}' cannot be discovered: {1}",
        category: "LiteVerify.Discovery",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkBaseUri + "lv1006");

    /// <summary>
    ///     Diagnostic reported when a <c>FixtureLease&lt;TState&gt;</c> parameter on a concrete verification method
    ///     has no matching <c>[UseFixture&lt;TFixture&gt;]</c> attribute providing <c>TState</c>.
    /// </summary>
    public static readonly DiagnosticDescriptor MissingFixtureBinding = new(
        id: "LV1007",
        title: "FixtureLease parameter has no matching [UseFixture]",
        messageFormat: "Verification method '{0}' requests FixtureLease<{1}> but no [UseFixture<TFixture>] on the method or class provides that state type",
        category: "LiteVerify.Discovery",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        helpLinkUri: HelpLinkBaseUri + "lv1007");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
    [
        NonDeterministicSimulationCall,
        MissingExpectation,
        MissingProductionReference,
        TautologicalExpectation,
        InvalidReturnType,
        UndiscoverableVerificationMethod,
        MissingFixtureBinding,
    ];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static compilationStart =>
        {
            var symbols = KnownVerificationSymbols.Create(compilationStart.Compilation);
            compilationStart.RegisterSyntaxNodeAction(
                nodeContext => AnalyzeMethod(nodeContext, symbols),
                SyntaxKind.MethodDeclaration);
            compilationStart.RegisterCompilationEndAction(ProductionReferenceRule.Analyze);
        });
    }

    private static void AnalyzeMethod(SyntaxNodeAnalysisContext context, KnownVerificationSymbols symbols)
    {
        var methodSyntax = (MethodDeclarationSyntax)context.Node;
        if (methodSyntax.AttributeLists.Count == 0)
        {
            return;
        }

        if (context.SemanticModel.GetDeclaredSymbol(methodSyntax, context.CancellationToken) is not IMethodSymbol method)
        {
            return;
        }

        if (!symbols.IsVerificationMethod(method, out var isSimulation))
        {
            return;
        }

        VerificationSignatureRule.Analyze(context, methodSyntax, method, symbols);

        var containingType = method.ContainingType;
        var isAbstractClass = containingType is not null && containingType.IsAbstract && !containingType.IsStatic;
        if (containingType is not null && !isAbstractClass && !VerificationSignatureRule.IsOpenGeneric(containingType))
        {
            FixtureBindingRule.Analyze(context, methodSyntax, method, containingType, symbols);
        }

        if (methodSyntax.Body is null && methodSyntax.ExpressionBody is null)
        {
            return;
        }

        if (isSimulation)
        {
            SimulationDeterminismRule.Analyze(context, methodSyntax, method, symbols);
        }

        ExpectationIntegrityRule.Analyze(context, methodSyntax, method, symbols);
    }
}
