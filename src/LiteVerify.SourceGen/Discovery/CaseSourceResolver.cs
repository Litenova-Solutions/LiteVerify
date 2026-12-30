using LiteVerify.SourceGen.Discovery.Models;
using Microsoft.CodeAnalysis;

namespace LiteVerify.SourceGen.Discovery;

/// <summary>
///     Resolves <c>[CaseSource]</c> attributes into zero-reflection static invocation expressions
///     and row unpacking shapes.
/// </summary>
internal static class CaseSourceResolver
{
    /// <summary>
    ///     Resolves a <c>[CaseSource]</c> attribute against the explicit type argument when present,
    ///     or otherwise searches <paramref name="methodContainingType" />, <paramref name="targetType" />,
    ///     and <paramref name="hostType" /> in order.
    /// </summary>
    /// <param name="attribute">The <c>CaseSourceAttribute</c> data.</param>
    /// <param name="methodContainingType">The type directly declaring the test method.</param>
    /// <param name="targetType">The target contract or host type being walked.</param>
    /// <param name="hostType">The concrete host class owning the emitted test descriptor.</param>
    /// <returns>The resolved case-source model, or <see langword="null" /> when unresolved or inaccessible.</returns>
    public static CaseSourceModel? TryResolve(
        AttributeData attribute,
        INamedTypeSymbol methodContainingType,
        INamedTypeSymbol targetType,
        INamedTypeSymbol hostType)
    {
        if (attribute.ConstructorArguments.Length < 1 ||
            attribute.ConstructorArguments[0].Value is not string rawMemberName ||
            string.IsNullOrWhiteSpace(rawMemberName))
        {
            return null;
        }

        var memberName = rawMemberName.Trim();

        if (attribute.ConstructorArguments.Length > 1 &&
            attribute.ConstructorArguments[1].Value is INamedTypeSymbol explicitType)
        {
            return TryResolveOnTypeHierarchy(explicitType, memberName);
        }

        var candidates = new List<INamedTypeSymbol>(3) { methodContainingType };
        if (!SymbolEqualityComparer.Default.Equals(targetType, methodContainingType))
        {
            candidates.Add(targetType);
        }

        if (!SymbolEqualityComparer.Default.Equals(hostType, methodContainingType) &&
            !SymbolEqualityComparer.Default.Equals(hostType, targetType))
        {
            candidates.Add(hostType);
        }

        foreach (var candidate in candidates)
        {
            var resolved = TryResolveOnTypeHierarchy(candidate, memberName);
            if (resolved is not null)
            {
                return resolved;
            }
        }

        return null;
    }

    private static CaseSourceModel? TryResolveOnTypeHierarchy(INamedTypeSymbol startType, string memberName)
    {
        var current = startType;
        while (current is not null && current.SpecialType != SpecialType.System_Object)
        {
            if (TypeAndLiteralFormatter.IsAccessibleFromGeneratedCode(current))
            {
                foreach (var member in current.GetMembers(memberName))
                {
                    if (!member.IsStatic || !TypeAndLiteralFormatter.IsMemberAccessibleFromGeneratedCode(member))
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
                    else if (member is IPropertySymbol prop && prop.GetMethod is not null &&
                             TypeAndLiteralFormatter.IsMemberAccessibleFromGeneratedCode(prop.GetMethod))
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
            }

            current = current.BaseType;
        }

        return null;
    }

    private static ITypeSymbol? TryGetEnumerableElementType(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol named &&
            named.TypeArguments.Length == 1 &&
            TypeAndLiteralFormatter.GetFullMetadataName(named.OriginalDefinition) == "System.Collections.Generic.IEnumerable`1")
        {
            return named.TypeArguments[0];
        }

        foreach (var iface in type.AllInterfaces)
        {
            if (iface.TypeArguments.Length == 1 &&
                TypeAndLiteralFormatter.GetFullMetadataName(iface.OriginalDefinition) == "System.Collections.Generic.IEnumerable`1")
            {
                return iface.TypeArguments[0];
            }
        }

        return null;
    }

    private static CaseSourceKind ClassifyCaseSourceRow(ITypeSymbol elementType)
    {
        if (elementType is IArrayTypeSymbol arrayType &&
            arrayType.ElementType.SpecialType == SpecialType.System_Object)
        {
            return CaseSourceKind.ObjectArray;
        }

        if (elementType.IsTupleType)
        {
            return CaseSourceKind.Tuple;
        }

        var fullMeta = TypeAndLiteralFormatter.GetFullMetadataName(elementType.OriginalDefinition);
        if (fullMeta.StartsWith("System.ValueTuple`", StringComparison.Ordinal))
        {
            return CaseSourceKind.Tuple;
        }

        return CaseSourceKind.SingleValue;
    }
}
