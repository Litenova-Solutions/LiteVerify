using LiteVerify.SourceGen.Discovery.Models;
using Microsoft.CodeAnalysis;

namespace LiteVerify.SourceGen.Discovery;

/// <summary>
///     Collects merged fixture bindings, tags, exclusive resources, and named attribute values
///     from class hierarchies and verification methods.
/// </summary>
internal static class AttributeMetadataCollector
{
    public const string UseFixtureAttributeName = "LiteVerify.Abstractions.Attributes.UseFixtureAttribute`1";
    public const string TestFixtureInterfaceName = "LiteVerify.Abstractions.Fixtures.ITestFixture`1";
    public const string TagAttributeName = "LiteVerify.Abstractions.Attributes.TagAttribute";
    public const string ExclusiveAttributeName = "LiteVerify.Abstractions.Attributes.ExclusiveAttribute";

    /// <summary>
    ///     Collects and merges all valid <c>[UseFixture&lt;TFixture&gt;]</c> bindings in precedence
    ///     order: target hierarchy (base to derived), host hierarchy (when composing a contract), and method.
    ///     Same <c>TFixture</c> overrides; distinct <c>TFixture</c> types compose.
    /// </summary>
    /// <param name="targetHierarchy">Base-first hierarchy of the declaring or contract class.</param>
    /// <param name="hostHierarchyForMerge">Optional base-first hierarchy of the concrete host class.</param>
    /// <param name="method">The verification method symbol.</param>
    /// <returns>Ordered equatable array of valid fixture bindings.</returns>
    public static EquatableArray<FixtureBindingModel> CollectFixtures(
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
            return EquatableArray<FixtureBindingModel>.Empty;
        }

        var result = new FixtureBindingModel[order.Count];
        for (var i = 0; i < order.Count; i++)
        {
            result[i] = map[order[i]];
        }

        return new EquatableArray<FixtureBindingModel>(result);
    }

    /// <summary>
    ///     Collects distinct <c>[Tag("...")]</c> values from class hierarchies and method.
    /// </summary>
    /// <param name="targetHierarchy">Base-first hierarchy of the declaring or contract class.</param>
    /// <param name="hostHierarchyForMerge">Optional base-first hierarchy of the concrete host class.</param>
    /// <param name="method">The method symbol.</param>
    /// <returns>Sorted distinct tag names.</returns>
    public static EquatableArray<string> CollectTags(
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
            return EquatableArray<string>.Empty;
        }

        var list = new List<string>(tags);
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return EquatableArray<string>.From(list);
    }

    /// <summary>
    ///     Collects distinct <c>[Exclusive("...")]</c> resource names from class hierarchies and method.
    /// </summary>
    /// <param name="targetHierarchy">Base-first hierarchy of the declaring or contract class.</param>
    /// <param name="hostHierarchyForMerge">Optional base-first hierarchy of the concrete host class.</param>
    /// <param name="method">The method symbol.</param>
    /// <returns>Ordinal-sorted distinct resource lock names.</returns>
    public static EquatableArray<string> CollectExclusiveResources(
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
            return EquatableArray<string>.Empty;
        }

        var list = new List<string>(resources);
        list.Sort(StringComparer.Ordinal);
        return EquatableArray<string>.From(list);
    }

    /// <summary>
    ///     Reads a named string argument from an attribute.
    /// </summary>
    /// <param name="attribute">The attribute data.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The string value, or <see langword="null" /> when absent.</returns>
    public static string? GetNamedString(AttributeData attribute, string name)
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
    public static int GetNamedInt(AttributeData attribute, string name, int defaultValue)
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

    private static void CollectSymbolFixtures(
        ISymbol symbol,
        List<string> order,
        Dictionary<string, FixtureBindingModel> map)
    {
        foreach (var attr in symbol.GetAttributes())
        {
            if (attr.AttributeClass is not INamedTypeSymbol { TypeArguments.Length: 1 } fixtureAttrClass ||
                TypeAndLiteralFormatter.GetFullMetadataName(fixtureAttrClass.OriginalDefinition) != UseFixtureAttributeName)
            {
                continue;
            }

            var fixtureType = fixtureAttrClass.TypeArguments[0];
            if (fixtureType is INamedTypeSymbol namedFixture && !TypeAndLiteralFormatter.IsAccessibleFromGeneratedCode(namedFixture))
            {
                continue;
            }

            var fixtureTypeFullName = fixtureType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var isolationMode = GetNamedInt(attr, "Isolation", 0);
            string? fixtureStateFullName = null;

            foreach (var iface in fixtureType.AllInterfaces)
            {
                if (TypeAndLiteralFormatter.GetFullMetadataName(iface.OriginalDefinition) == TestFixtureInterfaceName &&
                    iface.TypeArguments.Length == 1)
                {
                    fixtureStateFullName = iface.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    break;
                }
            }

            // Guard against invalid [UseFixture<T>] types that do not implement ITestFixture<TState>.
            if (fixtureStateFullName is null)
            {
                continue;
            }

            if (!map.ContainsKey(fixtureTypeFullName))
            {
                order.Add(fixtureTypeFullName);
            }

            map[fixtureTypeFullName] = new FixtureBindingModel(fixtureTypeFullName, fixtureStateFullName, isolationMode);
        }
    }

    private static void CollectNamedStringAttribute(
        ISymbol symbol,
        string attributeFullName,
        HashSet<string> destination)
    {
        foreach (var attr in symbol.GetAttributes())
        {
            if (TypeAndLiteralFormatter.GetFullMetadataName(attr.AttributeClass) == attributeFullName &&
                attr.ConstructorArguments.Length == 1 &&
                attr.ConstructorArguments[0].Value is string value &&
                !string.IsNullOrWhiteSpace(value))
            {
                destination.Add(value.Trim());
            }
        }
    }
}
