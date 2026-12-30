using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LiteVerify.SourceGen.Analyzers;

/// <summary>
///     Enforces <c>LV1007</c> by verifying that every <c>FixtureLease&lt;TState&gt;</c> parameter
///     on a concrete verification method has a matching <c>[UseFixture&lt;TFixture&gt;]</c> binding.
/// </summary>
internal static class FixtureBindingRule
{
    /// <summary>
    ///     Reports <c>LV1007</c> for unmatched <c>FixtureLease&lt;TState&gt;</c> parameters on
    ///     concrete, closed-generic containing types.
    /// </summary>
    /// <param name="context">The syntax node analysis context.</param>
    /// <param name="methodSyntax">The method declaration syntax.</param>
    /// <param name="method">The declared method symbol.</param>
    /// <param name="containingType">The concrete containing type symbol.</param>
    /// <param name="symbols">Resolved known symbols for this compilation.</param>
    public static void Analyze(
        SyntaxNodeAnalysisContext context,
        MethodDeclarationSyntax methodSyntax,
        IMethodSymbol method,
        INamedTypeSymbol containingType,
        KnownVerificationSymbols symbols)
    {
        if (symbols.FixtureLeaseType is null || symbols.UseFixtureAttribute is null || symbols.TestFixtureInterface is null)
        {
            return;
        }

        List<ITypeSymbol>? providedStates = null;

        for (var i = 0; i < method.Parameters.Length; i++)
        {
            var param = method.Parameters[i];
            if (param.Type is not INamedTypeSymbol paramType ||
                paramType.TypeArguments.Length != 1 ||
                !KnownVerificationSymbols.MatchesSymbol(paramType.OriginalDefinition, symbols.FixtureLeaseType))
            {
                continue;
            }

            providedStates ??= CollectProvidedFixtureStates(method, containingType, symbols);

            var requiredState = paramType.TypeArguments[0];
            var matched = false;
            foreach (var state in providedStates)
            {
                if (SymbolEqualityComparer.Default.Equals(state, requiredState))
                {
                    matched = true;
                    break;
                }
            }

            if (!matched)
            {
                var location = i < methodSyntax.ParameterList.Parameters.Count
                    ? methodSyntax.ParameterList.Parameters[i].GetLocation()
                    : methodSyntax.Identifier.GetLocation();

                context.ReportDiagnostic(Diagnostic.Create(
                    VerificationRulesAnalyzer.MissingFixtureBinding,
                    location,
                    method.Name,
                    requiredState.ToDisplayString()));
            }
        }
    }

    private static List<ITypeSymbol> CollectProvidedFixtureStates(
        IMethodSymbol method,
        INamedTypeSymbol containingType,
        KnownVerificationSymbols symbols)
    {
        var states = new List<ITypeSymbol>();
        AddFixtureStatesFromSymbol(method, states, symbols);

        var current = containingType;
        while (current is not null && current.SpecialType != SpecialType.System_Object)
        {
            AddFixtureStatesFromSymbol(current, states, symbols);
            current = current.BaseType;
        }

        return states;
    }

    private static void AddFixtureStatesFromSymbol(
        ISymbol symbol,
        List<ITypeSymbol> states,
        KnownVerificationSymbols symbols)
    {
        foreach (var attr in symbol.GetAttributes())
        {
            if (attr.AttributeClass is not INamedTypeSymbol { TypeArguments.Length: 1 } attrClass ||
                !KnownVerificationSymbols.MatchesSymbol(attrClass.OriginalDefinition, symbols.UseFixtureAttribute))
            {
                continue;
            }

            var fixtureType = attrClass.TypeArguments[0];
            foreach (var iface in fixtureType.AllInterfaces)
            {
                if (KnownVerificationSymbols.MatchesSymbol(iface.OriginalDefinition, symbols.TestFixtureInterface) &&
                    iface.TypeArguments.Length == 1)
                {
                    states.Add(iface.TypeArguments[0]);
                }
            }
        }
    }
}
