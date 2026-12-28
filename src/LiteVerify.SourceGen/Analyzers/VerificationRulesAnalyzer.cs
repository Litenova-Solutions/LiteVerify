using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LiteVerify.SourceGen.Analyzers;

/// <summary>
///     Compile-time analyzer enforcing determinism inside <c>[Simulation]</c> methods (<c>LV1001</c>),
///     non-empty assertions inside verification methods (<c>LV1002</c>), production assembly references (<c>LV1003</c>),
///     and non-tautological <c>Expect.That(...)</c> expectations (<c>LV1004</c>).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class VerificationRulesAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    ///     Base documentation URI for <c>LV1xxx</c> compile-time analyzer diagnostics.
    /// </summary>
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
        messageFormat: "Verification method '{0}' performs no Expect, StateMachine.RunAsync, OutboxDriver assertion, or Prove call and cannot falsify invalid behavior",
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

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
    [
        NonDeterministicSimulationCall,
        MissingExpectation,
        MissingProductionReference,
        TautologicalExpectation,
    ];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeMethod, SyntaxKind.MethodDeclaration);
        context.RegisterCompilationAction(AnalyzeCompilationReferences);
    }

    /// <summary>
    ///     Analyzes a candidate verification method for <c>LV1001</c>, <c>LV1002</c>, and <c>LV1004</c>.
    /// </summary>
    /// <param name="context">The syntax node analysis context.</param>
    private static void AnalyzeMethod(SyntaxNodeAnalysisContext context)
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

        var isSimulation = false;
        var isVerified = false;
        foreach (var attr in method.GetAttributes())
        {
            var name = attr.AttributeClass?.Name;
            if (name == "SimulationAttribute")
            {
                isSimulation = true;
                isVerified = true;
                break;
            }

            if (name is "TestAttribute" or "CaseAttribute" or "PropertyAttribute" or "TheoremAttribute")
            {
                isVerified = true;
                break;
            }
        }

        if (!isVerified)
        {
            return;
        }

        var hasExpectation = false;
        foreach (var descendant in methodSyntax.DescendantNodes())
        {
            if (descendant is InvocationExpressionSyntax invocation)
            {
                var symbol = context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol as IMethodSymbol;
                if (symbol is not null)
                {
                    var containing = symbol.ContainingType?.ToDisplayString() ?? string.Empty;

                    if (IsTautologicalExpectation(invocation, symbol, context.SemanticModel, context.CancellationToken))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            TautologicalExpectation,
                            invocation.GetLocation(),
                            method.Name,
                            invocation.ToString().Trim()));
                    }
                    else if (CountsAsVerificationAssertion(containing, symbol))
                    {
                        hasExpectation = true;
                    }

                    if (isSimulation && IsBannedNonDeterministicInvocation(containing, symbol.Name))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            NonDeterministicSimulationCall,
                            invocation.GetLocation(),
                            method.Name,
                            $"{containing}.{symbol.Name}"));
                    }
                }
            }
            else if (isSimulation && descendant is MemberAccessExpressionSyntax memberAccess)
            {
                var symbol = context.SemanticModel.GetSymbolInfo(memberAccess, context.CancellationToken).Symbol;
                if (symbol is IPropertySymbol prop)
                {
                    var containing = prop.ContainingType?.ToDisplayString() ?? string.Empty;
                    if (IsBannedNonDeterministicProperty(containing, prop.Name))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            NonDeterministicSimulationCall,
                            memberAccess.GetLocation(),
                            method.Name,
                            $"{containing}.{prop.Name}"));
                    }
                }
            }
        }

        if (!hasExpectation)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                MissingExpectation,
                methodSyntax.Identifier.GetLocation(),
                method.Name));
        }
    }

    /// <summary>
    ///     Determines whether a resolved invocation counts as a real verification assertion or proof primitive.
    /// </summary>
    /// <param name="containing">The containing type full display name.</param>
    /// <param name="symbol">The invoked method symbol.</param>
    /// <returns><see langword="true" /> when the invocation performs a real assertion, state-machine run, outbox assertion, or SMT proof.</returns>
    private static bool CountsAsVerificationAssertion(string containing, IMethodSymbol symbol)
    {
        if (containing.StartsWith("LiteVerify.Abstractions.Assertions.", StringComparison.Ordinal))
        {
            // Expect.That(...) alone without a terminal assertion method does not assert anything.
            return symbol.Name != "That";
        }

        if (containing.StartsWith("LiteVerify.Theorems.Z3.", StringComparison.Ordinal))
        {
            return symbol.Name is "Prove" or "Check";
        }

        if (containing.StartsWith("LiteVerify.Simulation.StateMachine<", StringComparison.Ordinal)
            && symbol.Name == "RunAsync")
        {
            return true;
        }

        if (containing == "LiteVerify.Harnesses.LiteBus.Outbox.OutboxDriver"
            && symbol.Name is "AssertNoDeadLettersAsync" or "RequeueDeadLetterAsync" or "DeliverOneHopAsync" or "DrainToSettledAsync")
        {
            return true;
        }

        return false;
    }

    /// <summary>
    ///     Determines whether an invocation on <c>Expectation&lt;T&gt;</c> is a compile-time tautology.
    /// </summary>
    /// <param name="invocation">The assertion invocation syntax.</param>
    /// <param name="symbol">The resolved invoked method symbol.</param>
    /// <param name="semanticModel">The semantic model for constant evaluation.</param>
    /// <param name="cancellationToken">Cancels analysis.</param>
    /// <returns><see langword="true" /> when the expectation is always satisfied regardless of production behavior.</returns>
    private static bool IsTautologicalExpectation(
        InvocationExpressionSyntax invocation,
        IMethodSymbol symbol,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        var containing = symbol.ContainingType?.OriginalDefinition?.ToDisplayString() ?? string.Empty;
        if (containing != "LiteVerify.Abstractions.Assertions.Expectation<TValue>")
        {
            return false;
        }

        if (invocation.Expression is not MemberAccessExpressionSyntax member
            || member.Expression is not InvocationExpressionSyntax thatCall
            || thatCall.ArgumentList.Arguments.Count == 0)
        {
            return false;
        }

        var subjectExpr = thatCall.ArgumentList.Arguments[0].Expression;

        if (symbol.Name == "IsTrue")
        {
            if (!IsPureLiteralExpression(subjectExpr))
            {
                return false;
            }

            var constant = semanticModel.GetConstantValue(subjectExpr, cancellationToken);
            return constant.HasValue && constant.Value is true;
        }

        if (symbol.Name == "IsFalse")
        {
            if (!IsPureLiteralExpression(subjectExpr))
            {
                return false;
            }

            var constant = semanticModel.GetConstantValue(subjectExpr, cancellationToken);
            return constant.HasValue && constant.Value is false;
        }

        if (symbol.Name is "IsEqualTo" or "IsAtLeast" or "IsAtMost" && invocation.ArgumentList.Arguments.Count > 0)
        {
            var expectedExpr = invocation.ArgumentList.Arguments[0].Expression;
            if (IsPureLiteralExpression(subjectExpr) && IsPureLiteralExpression(expectedExpr))
            {
                var leftConst = semanticModel.GetConstantValue(subjectExpr, cancellationToken);
                var rightConst = semanticModel.GetConstantValue(expectedExpr, cancellationToken);
                if (leftConst.HasValue && rightConst.HasValue && Equals(leftConst.Value, rightConst.Value))
                {
                    return true;
                }
            }

            if (IsSelfComparableExpression(subjectExpr)
                && IsSelfComparableExpression(expectedExpr)
                && string.Equals(NormalizeExpression(subjectExpr), NormalizeExpression(expectedExpr), StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Determines whether an expression consists solely of literals and unary/binary operators with no symbol references.
    /// </summary>
    /// <param name="expression">The expression to inspect.</param>
    /// <returns><see langword="true" /> when the expression references no fields, constants, locals, or properties.</returns>
    private static bool IsPureLiteralExpression(ExpressionSyntax expression) => UnwrapParentheses(expression) switch
    {
        LiteralExpressionSyntax => true,
        PrefixUnaryExpressionSyntax prefix => IsPureLiteralExpression(prefix.Operand),
        BinaryExpressionSyntax binary => IsPureLiteralExpression(binary.Left) && IsPureLiteralExpression(binary.Right),
        _ => false,
    };

    /// <summary>
    ///     Determines whether an expression is a literal, identifier, or deterministic member chain.
    /// </summary>
    /// <param name="expression">The expression to inspect.</param>
    /// <returns><see langword="true" /> when comparing the expression to itself is a tautology.</returns>
    private static bool IsSelfComparableExpression(ExpressionSyntax expression) => UnwrapParentheses(expression) switch
    {
        LiteralExpressionSyntax => true,
        IdentifierNameSyntax => true,
        MemberAccessExpressionSyntax member => IsSelfComparableExpression(member.Expression),
        ElementAccessExpressionSyntax element => IsSelfComparableExpression(element.Expression),
        _ => false,
    };

    /// <summary>
    ///     Removes outer parentheses from an expression.
    /// </summary>
    /// <param name="expression">The expression to unwrap.</param>
    /// <returns>The unwrapped inner expression.</returns>
    private static ExpressionSyntax UnwrapParentheses(ExpressionSyntax expression) =>
        expression is ParenthesizedExpressionSyntax parenthesized
            ? UnwrapParentheses(parenthesized.Expression)
            : expression;

    /// <summary>
    ///     Produces a whitespace-stripped canonical string for comparing identical expressions.
    /// </summary>
    /// <param name="expression">The expression to normalize.</param>
    /// <returns>The normalized expression text.</returns>
    private static string NormalizeExpression(ExpressionSyntax expression) =>
        string.Concat(UnwrapParentheses(expression).ToString().Where(c => !char.IsWhiteSpace(c)));

    /// <summary>
    ///     Checks compilation references for <c>LV1003</c> when a project opts into strict proof-reference enforcement.
    /// </summary>
    /// <param name="context">The compilation analysis context.</param>
    private static void AnalyzeCompilationReferences(CompilationAnalysisContext context)
    {
        if (!context.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(
                "build_property.LiteVerifyRequireProductionReference",
                out var value) ||
            !string.Equals(value, "true", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        foreach (var reference in context.Compilation.ReferencedAssemblyNames)
        {
            var name = reference.Name;
            if (!name.StartsWith("System", StringComparison.Ordinal) &&
                !name.StartsWith("Microsoft.", StringComparison.Ordinal) &&
                !name.StartsWith("LiteVerify", StringComparison.Ordinal) &&
                !string.Equals(name, "netstandard", StringComparison.Ordinal) &&
                !string.Equals(name, "mscorlib", StringComparison.Ordinal))
            {
                return;
            }
        }

        context.ReportDiagnostic(Diagnostic.Create(
            MissingProductionReference,
            Location.None,
            context.Compilation.AssemblyName ?? "<unknown>"));
    }

    /// <summary>
    ///     Determines whether a method invocation introduces non-determinism inside a simulation.
    /// </summary>
    /// <param name="containingType">The containing type full display name.</param>
    /// <param name="methodName">The invoked method name.</param>
    /// <returns><see langword="true" /> when banned.</returns>
    private static bool IsBannedNonDeterministicInvocation(string containingType, string methodName)
    {
        return (containingType == "System.Threading.Tasks.Task" && methodName == "Delay")
            || (containingType == "System.Threading.Thread" && methodName == "Sleep")
            || (containingType == "System.Guid" && methodName is "NewGuid" or "CreateVersion7");
    }

    /// <summary>
    ///     Determines whether a property access introduces non-determinism inside a simulation.
    /// </summary>
    /// <param name="containingType">The containing type full display name.</param>
    /// <param name="propertyName">The accessed property name.</param>
    /// <returns><see langword="true" /> when banned.</returns>
    private static bool IsBannedNonDeterministicProperty(string containingType, string propertyName)
    {
        return (containingType is "System.DateTime" or "System.DateTimeOffset" && propertyName is "Now" or "UtcNow" or "Today")
            || (containingType == "System.Random" && propertyName == "Shared");
    }
}
