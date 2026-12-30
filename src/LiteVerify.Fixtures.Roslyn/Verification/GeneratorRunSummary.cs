using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace LiteVerify.Fixtures.Roslyn.Verification;

/// <summary>
///     Captures the output compilation, generated source texts, and diagnostics from an incremental
///     source generator verification run.
/// </summary>
public sealed class GeneratorRunSummary
{
    /// <summary>
    ///     Compilation updated with all source trees emitted by the generator.
    /// </summary>
    public required CSharpCompilation OutputCompilation { get; init; }

    /// <summary>
    ///     Generated source texts keyed by hint name.
    /// </summary>
    public required IReadOnlyDictionary<string, string> GeneratedSources { get; init; }

    /// <summary>
    ///     Diagnostics emitted directly by the generator driver run.
    /// </summary>
    public required IReadOnlyList<Diagnostic> GeneratorDiagnostics { get; init; }

    /// <summary>
    ///     Compiler diagnostics reported on <see cref="OutputCompilation" /> after generation completes.
    /// </summary>
    public required IReadOnlyList<Diagnostic> CompilationDiagnostics { get; init; }
}
