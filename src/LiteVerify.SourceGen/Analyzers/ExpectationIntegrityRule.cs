using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LiteVerify.SourceGen.Analyzers;

/// <summary>
///     Enforces <c>LV1002</c> (missing expectation) and <c>LV1004</c> (tautological expectation)
///     across directly executed statements in verification methods.
/// </summary>
internal static class ExpectationIntegrityRule
{
    /// <summary>
    ///     Analyzes the directly executed body of <paramref name="methodSyntax" />, skipping uninvoked
    ///     anonymous functions and local functions when checking whether an expectation exists.
    /// </summary>
    /// <param name="context">The syntax node analysis context.</param>
    /// <param name="methodSyntax">The verification method declaration.</param>
    /// <param name="method">The declared method symbol.</param>
    /// <param name="symbols">Resolved known symbols for this compilation.</param>
    public static void Analyze(
        SyntaxNodeAnalysisContext context,
        MethodDeclarationSyntax methodSyntax,
        IMethodSymbol method,
        KnownVerificationSymbols symbols)
    {
        SyntaxNode? root = (SyntaxNode?)methodSyntax.Body ?? methodSyntax.ExpressionBody;
        if (root is null)
        {
            return;
        }

        var hasExpectation = false;
        var semanticModel = context.SemanticModel;
        var ct = context.CancellationToken;

        foreach (var node in EnumerateExecutedNodes(root))
        {
            if (node is not InvocationExpressionSyntax invocation)
            {
                continue;
            }

            if (semanticModel.GetSymbolInfo(invocation, ct).Symbol is not IMethodSymbol invoked)
            {
                continue;
            }

            if (IsTautologicalExpectation(invocation, invoked, symbols, semanticModel, ct))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    VerificationRulesAnalyzer.TautologicalExpectation,
                    invocation.GetLocation(),
                    method.Name,
                    invocation.ToString().Trim()));
            }
            else if (CountsAsVerificationAssertion(invoked, symbols))
            {
                hasExpectation = true;
            }
        }

        if (!hasExpectation)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                VerificationRulesAnalyzer.MissingExpectation,
                methodSyntax.Identifier.GetLocation(),
                method.Name));
        }
    }

    private static IEnumerable<SyntaxNode> EnumerateExecutedNodes(SyntaxNode root)
    {
        var stack = new Stack<SyntaxNode>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            yield return current;

            foreach (var child in current.ChildNodes())
            {
                // Do not credit expectations buried inside uninvoked lambdas or local functions.
                if (child is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)
                {
                    continue;
                }

                stack.Push(child);
            }
        }
    }

    private static bool CountsAsVerificationAssertion(IMethodSymbol symbol, KnownVerificationSymbols symbols)
    {
        if (HasAssertionMethodAttribute(symbol, symbols))
        {
            return true;
        }

        var containing = symbol.ContainingType?.ToDisplayString() ?? string.Empty;
        if (containing.StartsWith("LiteVerify.Abstractions.Assertions.", StringComparison.Ordinal))
        {
            return symbol.Name is not ("That" or "Sequence" or "CollectAsync");
        }

        if (containing.StartsWith("LiteVerify.Theorems.Z3.", StringComparison.Ordinal))
        {
            return symbol.Name is "Prove" or "Check";
        }

        if (KnownVerificationSymbols.MatchesSymbol(symbol.ContainingType?.OriginalDefinition, symbols.StateMachineType) &&
            symbol.Name == "RunAsync")
        {
            return true;
        }

        return false;
    }

    private static bool HasAssertionMethodAttribute(IMethodSymbol symbol, KnownVerificationSymbols symbols)
    {
        foreach (var attr in symbol.GetAttributes())
        {
            if (KnownVerificationSymbols.MatchesSymbol(attr.AttributeClass, symbols.AssertionMethodAttribute))
            {
                return true;
            }
        }

        if (!SymbolEqualityComparer.Default.Equals(symbol, symbol.OriginalDefinition))
        {
            foreach (var attr in symbol.OriginalDefinition.GetAttributes())
            {
                if (KnownVerificationSymbols.MatchesSymbol(attr.AttributeClass, symbols.AssertionMethodAttribute))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsTautologicalExpectation(
        InvocationExpressionSyntax invocation,
        IMethodSymbol symbol,
        KnownVerificationSymbols symbols,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        if (!KnownVerificationSymbols.MatchesSymbol(symbol.ContainingType?.OriginalDefinition, symbols.ExpectationType))
        {
            return false;
        }

        if (invocation.Expression is not MemberAccessExpressionSyntax member ||
            member.Expression is not InvocationExpressionSyntax thatCall ||
            thatCall.ArgumentList.Arguments.Count == 0)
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

            if (IsSelfComparableExpression(subjectExpr) &&
                IsSelfComparableExpression(expectedExpr) &&
                AreTokenSequencesEqual(UnwrapParentheses(subjectExpr), UnwrapParentheses(expectedExpr)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsPureLiteralExpression(ExpressionSyntax expression) => UnwrapParentheses(expression) switch
    {
        LiteralExpressionSyntax => true,
        PrefixUnaryExpressionSyntax prefix => IsPureLiteralExpression(prefix.Operand),
        BinaryExpressionSyntax binary => IsPureLiteralExpression(binary.Left) && IsPureLiteralExpression(binary.Right),
        _ => false,
    };

    private static bool IsSelfComparableExpression(ExpressionSyntax expression)
    {
        var unwrapped = UnwrapParentheses(expression);
        switch (unwrapped)
        {
            case LiteralExpressionSyntax:
            case IdentifierNameSyntax:
                return true;
            case MemberAccessExpressionSyntax member:
                return IsSelfComparableExpression(member.Expression);
            case ElementAccessExpressionSyntax element:
                if (!IsSelfComparableExpression(element.Expression))
                {
                    return false;
                }

                foreach (var arg in element.ArgumentList.Arguments)
                {
                    if (ContainsSideEffect(arg.Expression))
                    {
                        return false;
                    }
                }

                return true;
            default:
                return false;
        }
    }

    private static bool ContainsSideEffect(ExpressionSyntax expression)
    {
        foreach (var node in expression.DescendantNodesAndSelf())
        {
            if (node is AssignmentExpressionSyntax)
            {
                return true;
            }

            if (node is PrefixUnaryExpressionSyntax prefix &&
                prefix.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression)
            {
                return true;
            }

            if (node is PostfixUnaryExpressionSyntax postfix &&
                postfix.Kind() is SyntaxKind.PostIncrementExpression or SyntaxKind.PostDecrementExpression)
            {
                return true;
            }
        }

        return false;
    }

    private static ExpressionSyntax UnwrapParentheses(ExpressionSyntax expression) =>
        expression is ParenthesizedExpressionSyntax parenthesized
            ? UnwrapParentheses(parenthesized.Expression)
            : expression;

    private static bool AreTokenSequencesEqual(SyntaxNode left, SyntaxNode right)
    {
        using var leftEnum = left.DescendantTokens().GetEnumerator();
        using var rightEnum = right.DescendantTokens().GetEnumerator();

        while (true)
        {
            var leftHas = leftEnum.MoveNext();
            var rightHas = rightEnum.MoveNext();
            if (leftHas != rightHas)
            {
                return false;
            }

            if (!leftHas)
            {
                return true;
            }

            var lt = leftEnum.Current;
            var rt = rightEnum.Current;
            if (lt.RawKind != rt.RawKind || !string.Equals(lt.ValueText, rt.ValueText, StringComparison.Ordinal))
            {
                return false;
            }
        }
    }
}
