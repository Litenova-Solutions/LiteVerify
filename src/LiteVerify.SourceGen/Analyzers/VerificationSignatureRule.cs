using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LiteVerify.SourceGen.Analyzers;

/// <summary>
///     Enforces <c>LV1005</c> (strict allowlist of <see langword="void" />, <c>Task</c>, and
///     <c>ValueTask</c> return types, rejecting <c>async void</c>) and <c>LV1006</c>
///     (discoverable accessibility, non-generic signatures, and non-<c>file</c>-local types).
/// </summary>
internal static class VerificationSignatureRule
{
    /// <summary>
    ///     Validates the return type and discoverability of <paramref name="method" />.
    /// </summary>
    /// <param name="context">The syntax node analysis context.</param>
    /// <param name="methodSyntax">The method declaration syntax.</param>
    /// <param name="method">The declared method symbol.</param>
    /// <param name="symbols">Resolved known symbols for this compilation.</param>
    public static void Analyze(
        SyntaxNodeAnalysisContext context,
        MethodDeclarationSyntax methodSyntax,
        IMethodSymbol method,
        KnownVerificationSymbols symbols)
    {
        // LV1005: Strict allowlist of non-async void, Task, and ValueTask.
        var isVoid = method.ReturnType.SpecialType == SpecialType.System_Void;
        var isTask = KnownVerificationSymbols.MatchesSymbol(method.ReturnType, symbols.TaskType);
        var isValueTask = KnownVerificationSymbols.MatchesSymbol(method.ReturnType, symbols.ValueTaskType);

        if ((isVoid && method.IsAsync) || (!isVoid && !isTask && !isValueTask))
        {
            var displayReturn = isVoid && method.IsAsync
                ? "async void"
                : method.ReturnType.ToDisplayString();

            context.ReportDiagnostic(Diagnostic.Create(
                VerificationRulesAnalyzer.InvalidReturnType,
                methodSyntax.ReturnType.GetLocation(),
                method.Name,
                displayReturn));
        }

        // LV1006: Warn on non-public methods, generic methods, open-generic types, file-local types,
        // or inaccessible containing types.
        if (method.DeclaredAccessibility != Accessibility.Public)
        {
            ReportUndiscoverable(context, methodSyntax, method.Name, "verification methods must be public");
        }
        else if (method.IsGenericMethod || method.Arity > 0)
        {
            ReportUndiscoverable(context, methodSyntax, method.Name, "generic verification methods are not supported");
        }
        else if (method.ContainingType is not null && IsOpenGeneric(method.ContainingType))
        {
            ReportUndiscoverable(context, methodSyntax, method.Name, "open-generic containing types cannot be discovered directly");
        }
        else if (method.ContainingType is not null && HasFileLocalContainingType(method.ContainingType))
        {
            ReportUndiscoverable(context, methodSyntax, method.Name, "file-local containing types cannot be referenced by the generated manifest");
        }
        else if (method.ContainingType is not null && !IsAccessibleContainingType(method.ContainingType))
        {
            ReportUndiscoverable(context, methodSyntax, method.Name, "containing type must be public or internal");
        }
    }

    /// <summary>
    ///     Determines whether a type or any enclosing type is an open generic definition.
    /// </summary>
    /// <param name="type">The type symbol to inspect.</param>
    /// <returns><see langword="true" /> when open generic.</returns>
    public static bool IsOpenGeneric(INamedTypeSymbol type)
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

    private static bool HasFileLocalContainingType(INamedTypeSymbol type)
    {
        var current = type;
        while (current is not null)
        {
            if (current.IsFileLocal)
            {
                return true;
            }

            current = current.ContainingType;
        }

        return false;
    }

    private static bool IsAccessibleContainingType(INamedTypeSymbol type)
    {
        var current = type;
        while (current is not null)
        {
            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal))
            {
                return false;
            }

            current = current.ContainingType;
        }

        return true;
    }

    private static void ReportUndiscoverable(
        SyntaxNodeAnalysisContext context,
        MethodDeclarationSyntax methodSyntax,
        string methodName,
        string reason)
    {
        context.ReportDiagnostic(Diagnostic.Create(
            VerificationRulesAnalyzer.UndiscoverableVerificationMethod,
            methodSyntax.Identifier.GetLocation(),
            methodName,
            reason));
    }
}
