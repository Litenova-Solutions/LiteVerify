using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace LiteVerify.Fixtures.Roslyn.Compilation;

/// <summary>
///     Configuration controlling how <see cref="RoslynCompilationFactory" /> constructs in-memory compilations
///     and analyzer options for diagnostic and source-generator verification.
/// </summary>
public sealed class RoslynVerificationOptions
{
    /// <summary>
    ///     Name of the compiled verification assembly. Defaults to <c>LiteVerify.Roslyn.Subject</c>.
    /// </summary>
    public string AssemblyName { get; init; } = "LiteVerify.Roslyn.Subject";

    /// <summary>
    ///     C# language version used when parsing source trees. Defaults to <see cref="LanguageVersion.Preview" />.
    /// </summary>
    public LanguageVersion LanguageVersion { get; init; } = LanguageVersion.Preview;

    /// <summary>
    ///     Nullable annotation context enabled on the compilation. Defaults to <see cref="NullableContextOptions.Enable" />.
    /// </summary>
    public NullableContextOptions NullableContext { get; init; } = NullableContextOptions.Enable;

    /// <summary>
    ///     Output kind for the compilation. Defaults to <see cref="OutputKind.DynamicallyLinkedLibrary" />.
    /// </summary>
    public OutputKind OutputKind { get; init; } = OutputKind.DynamicallyLinkedLibrary;

    /// <summary>
    ///     Additional metadata references appended after the cached platform baseline references.
    /// </summary>
    public IReadOnlyList<MetadataReference> AdditionalReferences { get; init; } = [];

    /// <summary>
    ///     Global <c>.editorconfig</c> and MSBuild property entries exposed through
    ///     <c>AnalyzerConfigOptionsProvider.GlobalOptions</c>, such as <c>build_property.*</c>
    ///     and <c>dotnet_diagnostic.*</c>.
    /// </summary>
    public IReadOnlyDictionary<string, string> GlobalAnalyzerOptions { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    ///     Per-file <c>.editorconfig</c> options keyed by syntax-tree or additional-text path.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> FileAnalyzerOptions { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);

    /// <summary>
    ///     Additional non-C# files passed to analyzers and incremental source generators.
    /// </summary>
    public IReadOnlyList<AdditionalText> AdditionalTexts { get; init; } = [];
}
