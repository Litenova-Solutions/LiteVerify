using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LiteVerify.SourceGen.Analyzers;

/// <summary>
///     Enforces <c>LV1001</c> by flagging non-deterministic clocks, sleeps, random generators, and
///     unseeded GUID generation inside <c>[Simulation]</c> methods.
/// </summary>
internal static class SimulationDeterminismRule
{
    /// <summary>
    ///     Scans <paramref name="methodSyntax" /> (including nested lambdas and local functions) for
    ///     non-deterministic calls, member accesses, object creations, and <c>using static</c> identifiers.
    /// </summary>
    /// <param name="context">The syntax node analysis context.</param>
    /// <param name="methodSyntax">The simulation method declaration.</param>
    /// <param name="method">The declared method symbol.</param>
    /// <param name="symbols">Resolved known symbols for this compilation.</param>
    public static void Analyze(
        SyntaxNodeAnalysisContext context,
        MethodDeclarationSyntax methodSyntax,
        IMethodSymbol method,
        KnownVerificationSymbols symbols)
    {
        var semanticModel = context.SemanticModel;
        var ct = context.CancellationToken;

        foreach (var descendant in methodSyntax.DescendantNodes())
        {
            switch (descendant)
            {
                case InvocationExpressionSyntax invocation:
                    if (semanticModel.GetSymbolInfo(invocation, ct).Symbol is IMethodSymbol invoked &&
                        IsBannedInvocation(invoked, symbols))
                    {
                        Report(context, invocation.GetLocation(), method.Name, FormatMember(invoked));
                    }

                    break;

                case MemberAccessExpressionSyntax memberAccess:
                    if (semanticModel.GetSymbolInfo(memberAccess, ct).Symbol is IPropertySymbol prop &&
                        IsBannedProperty(prop, symbols))
                    {
                        Report(context, memberAccess.GetLocation(), method.Name, FormatMember(prop));
                    }
                    else if (semanticModel.GetSymbolInfo(memberAccess, ct).Symbol is IFieldSymbol field &&
                        IsBannedField(field, symbols))
                    {
                        Report(context, memberAccess.GetLocation(), method.Name, FormatMember(field));
                    }

                    break;

                case ObjectCreationExpressionSyntax objectCreation:
                    if (semanticModel.GetSymbolInfo(objectCreation, ct).Symbol is IMethodSymbol ctor &&
                        KnownVerificationSymbols.MatchesSymbol(ctor.ContainingType, symbols.RandomType))
                    {
                        Report(context, objectCreation.GetLocation(), method.Name, "System.Random..ctor");
                    }

                    break;

                case ImplicitObjectCreationExpressionSyntax implicitCreation:
                    if (semanticModel.GetSymbolInfo(implicitCreation, ct).Symbol is IMethodSymbol implicitCtor &&
                        KnownVerificationSymbols.MatchesSymbol(implicitCtor.ContainingType, symbols.RandomType))
                    {
                        Report(context, implicitCreation.GetLocation(), method.Name, "System.Random..ctor");
                    }

                    break;

                case IdentifierNameSyntax identifier:
                    // Handle `using static System.DateTime; var x = UtcNow;` without double-reporting MemberAccess/Invocation nodes.
                    if (identifier.Parent is MemberAccessExpressionSyntax ma && ma.Name == identifier)
                    {
                        break;
                    }

                    if (identifier.Parent is InvocationExpressionSyntax inv && inv.Expression == identifier)
                    {
                        break;
                    }

                    if (identifier.Parent is NameEqualsSyntax or QualifiedNameSyntax or AliasQualifiedNameSyntax)
                    {
                        break;
                    }

                    var idSymbol = semanticModel.GetSymbolInfo(identifier, ct).Symbol;
                    if (idSymbol is IPropertySymbol idProp && IsBannedProperty(idProp, symbols))
                    {
                        Report(context, identifier.GetLocation(), method.Name, FormatMember(idProp));
                    }
                    else if (idSymbol is IFieldSymbol idField && IsBannedField(idField, symbols))
                    {
                        Report(context, identifier.GetLocation(), method.Name, FormatMember(idField));
                    }

                    break;
            }
        }
    }

    private static bool IsBannedInvocation(IMethodSymbol method, KnownVerificationSymbols symbols)
    {
        var containing = method.ContainingType;
        if (containing is null)
        {
            return false;
        }

        if (KnownVerificationSymbols.MatchesSymbol(containing, symbols.TaskType) && method.Name == "Delay")
        {
            return true;
        }

        if (KnownVerificationSymbols.MatchesSymbol(containing, symbols.ThreadType) && method.Name == "Sleep")
        {
            return true;
        }

        if (KnownVerificationSymbols.MatchesSymbol(containing, symbols.GuidType) &&
            method.Name is "NewGuid" or "CreateVersion7")
        {
            return true;
        }

        if (KnownVerificationSymbols.MatchesSymbol(containing, symbols.StopwatchType) &&
            method.Name is "GetTimestamp" or "StartNew")
        {
            return true;
        }

        if (KnownVerificationSymbols.MatchesSymbol(containing, symbols.RandomNumberGeneratorType))
        {
            return true;
        }

        return false;
    }

    private static bool IsBannedProperty(IPropertySymbol prop, KnownVerificationSymbols symbols)
    {
        var containing = prop.ContainingType;
        if (containing is null)
        {
            return false;
        }

        if ((KnownVerificationSymbols.MatchesSymbol(containing, symbols.DateTimeType) ||
             KnownVerificationSymbols.MatchesSymbol(containing, symbols.DateTimeOffsetType)) &&
            prop.Name is "Now" or "UtcNow" or "Today")
        {
            return true;
        }

        if (KnownVerificationSymbols.MatchesSymbol(containing, symbols.RandomType) && prop.Name == "Shared")
        {
            return true;
        }

        if (KnownVerificationSymbols.MatchesSymbol(containing, symbols.EnvironmentType) &&
            prop.Name is "TickCount" or "TickCount64")
        {
            return true;
        }

        if (KnownVerificationSymbols.MatchesSymbol(containing, symbols.TimeProviderType) && prop.Name == "System")
        {
            return true;
        }

        return false;
    }

    private static bool IsBannedField(IFieldSymbol field, KnownVerificationSymbols symbols)
    {
        var containing = field.ContainingType;
        if (containing is null)
        {
            return false;
        }

        return KnownVerificationSymbols.MatchesSymbol(containing, symbols.TimeProviderType) && field.Name == "System";
    }

    private static string FormatMember(ISymbol symbol)
    {
        var containing = symbol.ContainingType?.ToDisplayString() ?? string.Empty;
        return $"{containing}.{symbol.Name}";
    }

    private static void Report(
        SyntaxNodeAnalysisContext context,
        Location location,
        string methodName,
        string memberDisplay)
    {
        context.ReportDiagnostic(Diagnostic.Create(
            VerificationRulesAnalyzer.NonDeterministicSimulationCall,
            location,
            methodName,
            memberDisplay));
    }
}
