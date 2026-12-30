using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LiteVerify.Fixtures.Roslyn.Compilation;

/// <summary>
///     Builds in-memory <see cref="CSharpCompilation" /> instances and <see cref="AnalyzerOptions" />
///     backed by a lazily cached set of <c>TRUSTED_PLATFORM_ASSEMBLIES</c> metadata references.
/// </summary>
public static class RoslynCompilationFactory
{
    /// <summary>
    ///     Logical file path used by single-source overloads when no explicit path is provided.
    /// </summary>
    internal const string DefaultSourcePath = "Subject.cs";

    /// <summary>
    ///     Process-wide cache of baseline runtime <see cref="MetadataReference" /> entries loaded from
    ///     <c>TRUSTED_PLATFORM_ASSEMBLIES</c>.
    /// </summary>
    private static readonly Lazy<ImmutableArray<MetadataReference>> BaselineReferences =
        new(LoadBaselineReferences);

    /// <summary>
    ///     Creates an in-memory <see cref="CSharpCompilation" /> from a single C# source string.
    /// </summary>
    /// <param name="source">The C# source text to compile.</param>
    /// <param name="options">Optional compilation settings and additional references.</param>
    /// <returns>The constructed <see cref="CSharpCompilation" />.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source" /> is <see langword="null" />.</exception>
    public static CSharpCompilation Create(string source, RoslynVerificationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        return Create([new RoslynSourceFile { Path = DefaultSourcePath, Content = source }], options);
    }

    /// <summary>
    ///     Creates an in-memory <see cref="CSharpCompilation" /> from one or more C# source files.
    /// </summary>
    /// <param name="sources">The C# source files to parse and include in the compilation.</param>
    /// <param name="options">Optional compilation settings and additional references.</param>
    /// <returns>The constructed <see cref="CSharpCompilation" />.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="sources" /> or any entry within it is <see langword="null" />.
    /// </exception>
    public static CSharpCompilation Create(
        IReadOnlyList<RoslynSourceFile> sources,
        RoslynVerificationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(sources);

        var effectiveOptions = options ?? new RoslynVerificationOptions();
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(effectiveOptions.LanguageVersion);
        var syntaxTrees = new List<SyntaxTree>(sources.Count);

        foreach (var source in sources)
        {
            ArgumentNullException.ThrowIfNull(source);
            syntaxTrees.Add(CSharpSyntaxTree.ParseText(source.Content, parseOptions, path: source.Path));
        }

        var baseline = BaselineReferences.Value;
        var references = new List<MetadataReference>(baseline.Length + effectiveOptions.AdditionalReferences.Count);
        references.AddRange(baseline);
        references.AddRange(effectiveOptions.AdditionalReferences);

        var compilationOptions = new CSharpCompilationOptions(
            effectiveOptions.OutputKind,
            nullableContextOptions: effectiveOptions.NullableContext);

        return CSharpCompilation.Create(
            effectiveOptions.AssemblyName,
            syntaxTrees,
            references,
            compilationOptions);
    }

    /// <summary>
    ///     Creates <see cref="AnalyzerOptions" /> wired with an in-memory configuration options provider
    ///     supporting both global MSBuild properties and per-file <c>.editorconfig</c> entries.
    /// </summary>
    /// <param name="options">Optional verification settings providing analyzer options and additional texts.</param>
    /// <returns>The configured <see cref="AnalyzerOptions" /> instance.</returns>
    public static AnalyzerOptions CreateAnalyzerOptions(RoslynVerificationOptions? options = null)
    {
        var effectiveOptions = options ?? new RoslynVerificationOptions();
        ImmutableArray<AdditionalText> additionalFiles = effectiveOptions.AdditionalTexts.Count == 0
            ? []
            : [.. effectiveOptions.AdditionalTexts];
        var configProvider = new InMemoryAnalyzerConfigOptionsProvider(
            effectiveOptions.GlobalAnalyzerOptions,
            effectiveOptions.FileAnalyzerOptions);

        return new AnalyzerOptions(additionalFiles, configProvider);
    }

    /// <summary>
    ///     Loads and deduplicates metadata references from the runtime <c>TRUSTED_PLATFORM_ASSEMBLIES</c> list.
    /// </summary>
    /// <returns>The immutable baseline list of metadata references.</returns>
    private static ImmutableArray<MetadataReference> LoadBaselineReferences()
    {
        var tpa = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
        if (string.IsNullOrWhiteSpace(tpa))
        {
            return [];
        }

        var builder = ImmutableArray.CreateBuilder<MetadataReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in tpa.Split(
            Path.PathSeparator,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!seen.Add(path) || !File.Exists(path))
            {
                continue;
            }

            builder.Add(MetadataReference.CreateFromFile(path));
        }

        return builder.ToImmutable();
    }
}
