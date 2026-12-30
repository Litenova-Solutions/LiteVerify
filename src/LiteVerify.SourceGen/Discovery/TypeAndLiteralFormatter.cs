using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;

namespace LiteVerify.SourceGen.Discovery;

/// <summary>
///     Formats Roslyn type symbols, ECMA-335 names, attribute constants, default values, and escaped
///     C# string literals for emitted manifest source code.
/// </summary>
internal static class TypeAndLiteralFormatter
{
    /// <summary>
    ///     Formats a symbol's full metadata name including namespace and generic arity.
    /// </summary>
    /// <param name="symbol">The symbol to format.</param>
    /// <returns>The full metadata name, or an empty string when <paramref name="symbol" /> is <see langword="null" />.</returns>
    public static string GetFullMetadataName(ISymbol? symbol)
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
    ///     Builds a nested type name chain separated by <c>+</c>, returning just the simple name
    ///     for top-level types.
    /// </summary>
    /// <param name="type">The type symbol.</param>
    /// <returns>The simple name for top-level types or <c>Outer+Inner</c> for nested types.</returns>
    public static string GetNestedTypeName(INamedTypeSymbol type)
    {
        if (type.ContainingType is null)
        {
            return type.MetadataName;
        }

        var parts = new Stack<string>();
        var current = type;
        while (current is not null)
        {
            parts.Push(current.MetadataName);
            current = current.ContainingType;
        }

        return string.Join("+", parts);
    }

    /// <summary>
    ///     Formats an ECMA-335 type name including nested type separators, array ranks, pointer
    ///     indirections, and closed generic type arguments.
    /// </summary>
    /// <param name="type">The type symbol.</param>
    /// <returns>The ECMA-335 type name.</returns>
    public static string GetEcmaTypeName(ITypeSymbol type)
    {
        if (type.SpecialType == SpecialType.System_Void)
        {
            return "System.Void";
        }

        if (type is IArrayTypeSymbol arrayType)
        {
            var elementName = GetEcmaTypeName(arrayType.ElementType);
            if (arrayType.Rank == 1)
            {
                return elementName + "[]";
            }

            return elementName + "[" + new string(',', arrayType.Rank - 1) + "]";
        }

        if (type is IPointerTypeSymbol pointerType)
        {
            return GetEcmaTypeName(pointerType.PointedAtType) + "*";
        }

        if (type is INamedTypeSymbol namedType)
        {
            var nested = GetNestedTypeName(namedType);
            var prefix = namedType.ContainingNamespace is { IsGlobalNamespace: false } ns
                ? ns.ToDisplayString() + "." + nested
                : nested;

            if (namedType.IsGenericType && !namedType.IsUnboundGenericType && namedType.TypeArguments.Length > 0)
            {
                var args = new string[namedType.TypeArguments.Length];
                for (var i = 0; i < namedType.TypeArguments.Length; i++)
                {
                    args[i] = GetEcmaTypeName(namedType.TypeArguments[i]);
                }

                return prefix + "[" + string.Join(",", args) + "]";
            }

            return prefix;
        }

        return GetFullMetadataName(type);
    }

    /// <summary>
    ///     Formats a typed attribute argument constant into valid C# literal source code.
    /// </summary>
    /// <param name="constant">The typed constant.</param>
    /// <returns>C# source literal text.</returns>
    public static string FormatTypedConstant(TypedConstant constant)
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

        var formattedValue = FormatConstantValue(constant.Value);

        if (constant.Kind == TypedConstantKind.Enum && constant.Type is not null)
        {
            var enumType = constant.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            return $"({enumType})({formattedValue})";
        }

        return formattedValue;
    }

    /// <summary>
    ///     Formats a parameter's explicit default value into a C# literal expression.
    /// </summary>
    /// <param name="parameter">The optional parameter symbol.</param>
    /// <returns>The formatted C# expression.</returns>
    public static string FormatDefaultValue(IParameterSymbol parameter)
    {
        var value = parameter.ExplicitDefaultValue;
        var paramType = parameter.Type;

        if (value is null)
        {
            if (paramType.IsValueType && !IsNullableValueType(paramType))
            {
                return $"default({paramType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})";
            }

            return "null";
        }

        var formatted = FormatConstantValue(value);
        var underlying = UnwrapNullable(paramType);
        if (underlying.TypeKind == TypeKind.Enum)
        {
            var enumType = underlying.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            return $"({enumType})({formatted})";
        }

        return formatted;
    }

    /// <summary>
    ///     Unwraps <c>System.Nullable&lt;T&gt;</c> to <c>T</c>, returning <paramref name="type" /> unchanged otherwise.
    /// </summary>
    /// <param name="type">The type symbol to inspect.</param>
    /// <returns>The underlying non-nullable type symbol.</returns>
    public static ITypeSymbol UnwrapNullable(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments.Length: 1 } nullable)
        {
            return nullable.TypeArguments[0];
        }

        return type;
    }

    /// <summary>
    ///     Indicates whether <paramref name="type" /> is <c>System.Nullable&lt;T&gt;</c>.
    /// </summary>
    /// <param name="type">The type symbol to inspect.</param>
    /// <returns><see langword="true" /> when the type is a nullable value type.</returns>
    public static bool IsNullableValueType(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };

    /// <summary>
    ///     Determines whether a type and all of its containing types are accessible from the
    ///     generated manifest namespace in the same assembly (not <c>file</c>-local, <c>private</c>,
    ///     or <c>protected</c>).
    /// </summary>
    /// <param name="type">The type symbol to inspect.</param>
    /// <returns><see langword="true" /> when generated code in the same assembly can reference the type.</returns>
    public static bool IsAccessibleFromGeneratedCode(INamedTypeSymbol type)
    {
        var current = type;
        while (current is not null)
        {
            if (current.IsFileLocal)
            {
                return false;
            }

            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal))
            {
                return false;
            }

            current = current.ContainingType;
        }

        return true;
    }

    /// <summary>
    ///     Determines whether a static member is accessible from generated code in the same assembly.
    /// </summary>
    /// <param name="member">The member symbol to inspect.</param>
    /// <returns><see langword="true" /> when the member and its declaring type chain are accessible.</returns>
    public static bool IsMemberAccessibleFromGeneratedCode(ISymbol member)
    {
        if (member.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal))
        {
            return false;
        }

        return member.ContainingType is null || IsAccessibleFromGeneratedCode(member.ContainingType);
    }

    /// <summary>
    ///     Determines whether a type or any of its enclosing types is an open generic definition.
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

    /// <summary>
    ///     Escapes a string into a C# double-quoted string literal, handling control characters and
    ///     Unicode line separators.
    /// </summary>
    /// <param name="value">The raw string.</param>
    /// <returns>A valid C# string literal.</returns>
    public static string Quote(string value)
    {
        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        AppendEscaped(sb, value, escapeBraces: false);
        sb.Append('"');
        return sb.ToString();
    }

    /// <summary>
    ///     Escapes a string for embedding inside a C# interpolated string literal (<c>$"..."</c>).
    /// </summary>
    /// <param name="value">The raw string.</param>
    /// <returns>The escaped text.</returns>
    public static string EscapeInterpolated(string value)
    {
        var sb = new StringBuilder(value.Length);
        AppendEscaped(sb, value, escapeBraces: true);
        return sb.ToString();
    }

    /// <summary>
    ///     Builds a valid, assembly-unique C# manifest class name from <paramref name="assemblyName" />.
    /// </summary>
    /// <param name="assemblyName">The assembly name.</param>
    /// <returns>The manifest class identifier ending in <c>Manifest</c>.</returns>
    public static string BuildManifestClassName(string? assemblyName)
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

    private static string FormatConstantValue(object? value)
    {
        return value switch
        {
            null => "null",
            string s => Quote(s),
            bool b => b ? "true" : "false",
            char c => FormatCharLiteral(c),
            long l => l.ToString(CultureInfo.InvariantCulture) + "L",
            ulong ul => ul.ToString(CultureInfo.InvariantCulture) + "UL",
            float f => FormatFloatLiteral(f),
            double d => FormatDoubleLiteral(d),
            decimal m => m.ToString(CultureInfo.InvariantCulture) + "m",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "null",
        };
    }

    private static string FormatFloatLiteral(float value)
    {
        if (float.IsNaN(value))
        {
            return "global::System.Single.NaN";
        }

        if (float.IsPositiveInfinity(value))
        {
            return "global::System.Single.PositiveInfinity";
        }

        if (float.IsNegativeInfinity(value))
        {
            return "global::System.Single.NegativeInfinity";
        }

        return value.ToString("R", CultureInfo.InvariantCulture) + "f";
    }

    private static string FormatDoubleLiteral(double value)
    {
        if (double.IsNaN(value))
        {
            return "global::System.Double.NaN";
        }

        if (double.IsPositiveInfinity(value))
        {
            return "global::System.Double.PositiveInfinity";
        }

        if (double.IsNegativeInfinity(value))
        {
            return "global::System.Double.NegativeInfinity";
        }

        return value.ToString("R", CultureInfo.InvariantCulture) + "d";
    }

    private static string FormatCharLiteral(char c)
    {
        var sb = new StringBuilder(8);
        sb.Append('\'');
        AppendEscapedChar(sb, c, forCharLiteral: true, escapeBraces: false);
        sb.Append('\'');
        return sb.ToString();
    }

    private static void AppendEscaped(StringBuilder sb, string value, bool escapeBraces)
    {
        for (var i = 0; i < value.Length; i++)
        {
            AppendEscapedChar(sb, value[i], forCharLiteral: false, escapeBraces: escapeBraces);
        }
    }

    private static void AppendEscapedChar(StringBuilder sb, char c, bool forCharLiteral, bool escapeBraces)
    {
        switch (c)
        {
            case '\\':
                sb.Append("\\\\");
                break;
            case '"':
                sb.Append(forCharLiteral ? "\"" : "\\\"");
                break;
            case '\'':
                sb.Append(forCharLiteral ? "\\'" : "'");
                break;
            case '\0':
                sb.Append("\\0");
                break;
            case '\a':
                sb.Append("\\a");
                break;
            case '\b':
                sb.Append("\\b");
                break;
            case '\f':
                sb.Append("\\f");
                break;
            case '\n':
                sb.Append("\\n");
                break;
            case '\r':
                sb.Append("\\r");
                break;
            case '\t':
                sb.Append("\\t");
                break;
            case '\v':
                sb.Append("\\v");
                break;
            case '{' when escapeBraces:
                sb.Append("{{");
                break;
            case '}' when escapeBraces:
                sb.Append("}}");
                break;
            case '\u2028':
                sb.Append("\\u2028");
                break;
            case '\u2029':
                sb.Append("\\u2029");
                break;
            default:
                if (char.IsControl(c))
                {
                    sb.Append("\\u");
                    sb.Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                }
                else
                {
                    sb.Append(c);
                }

                break;
        }
    }
}
