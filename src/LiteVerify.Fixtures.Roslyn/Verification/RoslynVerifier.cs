using System.Collections.Immutable;
using System.Globalization;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Fixtures.Roslyn.Compilation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LiteVerify.Fixtures.Roslyn.Verification;

/// <summary>
///     Runs Roslyn diagnostic analyzers and incremental source generators against in-memory compilations
///     and raises <see cref="AssertionException" /> with detailed diagnostics when expectations fail.
/// </summary>
/// <remarks>
///     <para>
///         In-memory compilations are created through <see cref="RoslynCompilationFactory" />, which lazily caches
///         baseline <see cref="MetadataReference" /> entries from <c>TRUSTED_PLATFORM_ASSEMBLIES</c> once per process
///         so repeated analyzer and generator tests avoid reloading runtime metadata.
///     </para>
///     <para>
///         Analyzer diagnostics are sorted deterministically by file path, source span start, and identifier before
///         comparison. Incremental source generators run via <see cref="CSharpGeneratorDriver" /> and fail immediately
///         on generator errors and, by default, on compilation errors in the updated output compilation.
///     </para>
///     <para>
///         Roslyn compilation, analyzer loading, and source-generator execution require JIT compilation rather than
///         NativeAOT trimming.
///     </para>
/// </remarks>
/// <example>
///     <code>
/// await RoslynVerifier.VerifyAnalyzerAsync(
///     "public class Sample { int unused; }",
///     new MyDiagnosticAnalyzer(),
///     [
///         new ExpectedDiagnostic
///         {
///             Id = "MY0001",
///             Severity = DiagnosticSeverity.Warning,
///             Line = 1,
///         },
///     ]);
///
/// var summary = RoslynVerifier.VerifyGenerator(
///     "public partial class Model { }",
///     new MyIncrementalGenerator());
///     </code>
/// </example>
public static class RoslynVerifier
{
    /// <summary>
    ///     Executes the supplied analyzers against <paramref name="compilation" /> and returns the emitted
    ///     diagnostics sorted deterministically by file path, start position, and identifier.
    /// </summary>
    /// <param name="compilation">The compilation to analyze.</param>
    /// <param name="analyzers">The diagnostic analyzers to execute.</param>
    /// <param name="options">Optional verification settings providing analyzer options and additional texts.</param>
    /// <param name="cancellationToken">Token observed while Roslyn executes analyzer passes.</param>
    /// <returns>The sorted analyzer diagnostics.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="compilation" /> or <paramref name="analyzers" /> is <c>null</c>.
    /// </exception>
    public static async ValueTask<IReadOnlyList<Diagnostic>> GetAnalyzerDiagnosticsAsync(
        CSharpCompilation compilation,
        IReadOnlyList<DiagnosticAnalyzer> analyzers,
        RoslynVerificationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(analyzers);

        if (analyzers.Count == 0)
        {
            return [];
        }

        ImmutableArray<DiagnosticAnalyzer> analyzerArray = [.. analyzers];
        var analyzerOptions = RoslynCompilationFactory.CreateAnalyzerOptions(options);
        var diagnostics = await compilation
            .WithAnalyzers(analyzerArray, analyzerOptions)
            .GetAnalyzerDiagnosticsAsync(cancellationToken)
            .ConfigureAwait(false);

        return diagnostics
            .OrderBy(static diagnostic => diagnostic.Location.SourceTree?.FilePath ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(static diagnostic => diagnostic.Location.SourceSpan.Start)
            .ThenBy(static diagnostic => diagnostic.Id, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    ///     Compiles a single source file, runs <paramref name="analyzer" />, and asserts that the emitted
    ///     diagnostics match <paramref name="expected" /> exactly in count and specified fields.
    /// </summary>
    /// <param name="source">The C# source text to analyze.</param>
    /// <param name="analyzer">The diagnostic analyzer under test.</param>
    /// <param name="expected">The expected diagnostics to match.</param>
    /// <param name="options">Optional compilation and analyzer configuration.</param>
    /// <param name="cancellationToken">Token observed while Roslyn executes analyzer passes.</param>
    /// <returns>Completes when actual diagnostics match <paramref name="expected" />.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="source" />, <paramref name="analyzer" />, or <paramref name="expected" />
    ///     is <c>null</c>.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when the actual diagnostics do not match <paramref name="expected" />.
    /// </exception>
    [AssertionMethod]
    public static ValueTask VerifyAnalyzerAsync(
        string source,
        DiagnosticAnalyzer analyzer,
        IReadOnlyList<ExpectedDiagnostic> expected,
        RoslynVerificationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        return VerifyAnalyzerAsync(
            [new RoslynSourceFile { Path = RoslynCompilationFactory.DefaultSourcePath, Content = source }],
            analyzer,
            expected,
            options,
            cancellationToken);
    }

    /// <summary>
    ///     Compiles multiple source files, runs <paramref name="analyzer" />, and asserts that the emitted
    ///     diagnostics match <paramref name="expected" /> exactly in count and specified fields.
    /// </summary>
    /// <param name="sources">The C# source files to analyze.</param>
    /// <param name="analyzer">The diagnostic analyzer under test.</param>
    /// <param name="expected">The expected diagnostics to match.</param>
    /// <param name="options">Optional compilation and analyzer configuration.</param>
    /// <param name="cancellationToken">Token observed while Roslyn executes analyzer passes.</param>
    /// <returns>Completes when actual diagnostics match <paramref name="expected" />.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="sources" />, <paramref name="analyzer" />, or <paramref name="expected" />
    ///     is <c>null</c>.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when the actual diagnostics do not match <paramref name="expected" />.
    /// </exception>
    [AssertionMethod]
    public static async ValueTask VerifyAnalyzerAsync(
        IReadOnlyList<RoslynSourceFile> sources,
        DiagnosticAnalyzer analyzer,
        IReadOnlyList<ExpectedDiagnostic> expected,
        RoslynVerificationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(analyzer);
        ArgumentNullException.ThrowIfNull(expected);

        var compilation = RoslynCompilationFactory.Create(sources, options);
        var actual = await GetAnalyzerDiagnosticsAsync(compilation, [analyzer], options, cancellationToken)
            .ConfigureAwait(false);

        if (actual.Count == expected.Count && MatchesAll(actual, expected))
        {
            return;
        }

        throw new AssertionException(
            new AssertionFailure
            {
                Expression = analyzer.GetType().Name,
                Message = $"Analyzer diagnostics did not match expectations (expected {expected.Count}, actual {actual.Count}).",
                Expected = FormatExpectedDiagnostics(expected),
                Actual = FormatActualDiagnostics(actual),
            });
    }

    /// <summary>
    ///     Compiles a single source file, runs <paramref name="analyzer" />, and asserts that no diagnostics
    ///     are reported.
    /// </summary>
    /// <param name="source">The C# source text to analyze.</param>
    /// <param name="analyzer">The diagnostic analyzer under test.</param>
    /// <param name="options">Optional compilation and analyzer configuration.</param>
    /// <param name="cancellationToken">Token observed while Roslyn executes analyzer passes.</param>
    /// <returns>Completes when the analyzer reports zero diagnostics.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="source" /> or <paramref name="analyzer" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when the analyzer reports one or more diagnostics.
    /// </exception>
    [AssertionMethod]
    public static ValueTask VerifyNoDiagnosticsAsync(
        string source,
        DiagnosticAnalyzer analyzer,
        RoslynVerificationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        return VerifyAnalyzerAsync(source, analyzer, [], options, cancellationToken);
    }

    /// <summary>
    ///     Compiles multiple source files, runs <paramref name="analyzer" />, and asserts that no diagnostics
    ///     are reported.
    /// </summary>
    /// <param name="sources">The C# source files to analyze.</param>
    /// <param name="analyzer">The diagnostic analyzer under test.</param>
    /// <param name="options">Optional compilation and analyzer configuration.</param>
    /// <param name="cancellationToken">Token observed while Roslyn executes analyzer passes.</param>
    /// <returns>Completes when the analyzer reports zero diagnostics.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="sources" /> or <paramref name="analyzer" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when the analyzer reports one or more diagnostics.
    /// </exception>
    [AssertionMethod]
    public static ValueTask VerifyNoDiagnosticsAsync(
        IReadOnlyList<RoslynSourceFile> sources,
        DiagnosticAnalyzer analyzer,
        RoslynVerificationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        return VerifyAnalyzerAsync(sources, analyzer, [], options, cancellationToken);
    }

    /// <summary>
    ///     Runs <paramref name="generator" /> against a single source file, asserts zero generator errors and
    ///     optionally zero compiler errors on the updated compilation, and returns a <see cref="GeneratorRunSummary" />.
    /// </summary>
    /// <param name="source">The C# source text fed to the generator.</param>
    /// <param name="generator">The incremental source generator under test.</param>
    /// <param name="options">Optional compilation and analyzer configuration.</param>
    /// <param name="requireZeroCompilationErrors">
    ///     When <c>true</c>, fails if the updated compilation reports any error-severity diagnostics.
    /// </param>
    /// <returns>The summary of the generator run and updated compilation.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="source" /> or <paramref name="generator" /> is <c>null</c>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the generator driver does not return a <see cref="CSharpCompilation" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when generator errors occur or when <paramref name="requireZeroCompilationErrors" /> is
    ///     <c>true</c> and compilation errors occur.
    /// </exception>
    [AssertionMethod]
    public static GeneratorRunSummary VerifyGenerator(
        string source,
        IIncrementalGenerator generator,
        RoslynVerificationOptions? options = null,
        bool requireZeroCompilationErrors = true)
    {
        ArgumentNullException.ThrowIfNull(source);

        return VerifyGenerator(
            [new RoslynSourceFile { Path = RoslynCompilationFactory.DefaultSourcePath, Content = source }],
            generator,
            options,
            requireZeroCompilationErrors);
    }

    /// <summary>
    ///     Runs <paramref name="generator" /> against multiple source files, asserts zero generator errors and
    ///     optionally zero compiler errors on the updated compilation, and returns a <see cref="GeneratorRunSummary" />.
    /// </summary>
    /// <param name="sources">The C# source files fed to the generator.</param>
    /// <param name="generator">The incremental source generator under test.</param>
    /// <param name="options">Optional compilation and analyzer configuration.</param>
    /// <param name="requireZeroCompilationErrors">
    ///     When <c>true</c>, fails if the updated compilation reports any error-severity diagnostics.
    /// </param>
    /// <returns>The summary of the generator run and updated compilation.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="sources" /> or <paramref name="generator" /> is <c>null</c>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the generator driver does not return a <see cref="CSharpCompilation" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when generator errors occur or when <paramref name="requireZeroCompilationErrors" /> is
    ///     <c>true</c> and compilation errors occur.
    /// </exception>
    [AssertionMethod]
    public static GeneratorRunSummary VerifyGenerator(
        IReadOnlyList<RoslynSourceFile> sources,
        IIncrementalGenerator generator,
        RoslynVerificationOptions? options = null,
        bool requireZeroCompilationErrors = true)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(generator);

        var effectiveOptions = options ?? new RoslynVerificationOptions();
        var compilation = RoslynCompilationFactory.Create(sources, effectiveOptions);
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(effectiveOptions.LanguageVersion);
        var configProvider = new InMemoryAnalyzerConfigOptionsProvider(
            effectiveOptions.GlobalAnalyzerOptions,
            effectiveOptions.FileAnalyzerOptions);

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [generator.AsSourceGenerator()],
            additionalTexts: effectiveOptions.AdditionalTexts,
            parseOptions: parseOptions,
            optionsProvider: configProvider);

        driver = driver.RunGeneratorsAndUpdateCompilation(
            compilation,
            out var outputCompilation,
            out var generatorDiagnostics);

        if (outputCompilation is not CSharpCompilation csharpOutput)
        {
            throw new InvalidOperationException("Generator driver did not return a CSharpCompilation.");
        }

        var generatedSources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var result in driver.GetRunResult().Results)
        {
            foreach (var generated in result.GeneratedSources)
            {
                generatedSources[generated.HintName] = generated.SourceText.ToString();
            }
        }

        var compilationDiagnostics = csharpOutput.GetDiagnostics();
        var generatorErrors = generatorDiagnostics
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToArray();

        if (generatorErrors.Length > 0)
        {
            throw new AssertionException(
                new AssertionFailure
                {
                    Expression = generator.GetType().Name,
                    Message = $"Source generator emitted {generatorErrors.Length} error diagnostic(s).",
                    Expected = "0 generator errors",
                    Actual = FormatActualDiagnostics(generatorErrors),
                });
        }

        if (requireZeroCompilationErrors)
        {
            var compilationErrors = compilationDiagnostics
                .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                .ToArray();

            if (compilationErrors.Length > 0)
            {
                throw new AssertionException(
                    new AssertionFailure
                    {
                        Expression = generator.GetType().Name,
                        Message = $"Generated compilation emitted {compilationErrors.Length} error diagnostic(s).",
                        Expected = "0 compilation errors",
                        Actual = FormatActualDiagnostics(compilationErrors),
                    });
            }
        }

        return new GeneratorRunSummary
        {
            OutputCompilation = csharpOutput,
            GeneratedSources = generatedSources,
            GeneratorDiagnostics = generatorDiagnostics,
            CompilationDiagnostics = compilationDiagnostics,
        };
    }

    /// <summary>
    ///     Determines whether every expected diagnostic matches a distinct actual diagnostic.
    /// </summary>
    /// <param name="actual">The actual diagnostics reported by Roslyn.</param>
    /// <param name="expected">The expected diagnostics to match.</param>
    /// <returns><c>true</c> if a one-to-one match exists; otherwise, <c>false</c>.</returns>
    private static bool MatchesAll(
        IReadOnlyList<Diagnostic> actual,
        IReadOnlyList<ExpectedDiagnostic> expected)
    {
        var matched = new bool[actual.Count];

        foreach (var expectation in expected)
        {
            ArgumentNullException.ThrowIfNull(expectation);

            var found = false;
            for (var index = 0; index < actual.Count; index++)
            {
                if (matched[index])
                {
                    continue;
                }

                if (Matches(actual[index], expectation))
                {
                    matched[index] = true;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Checks whether a single actual diagnostic satisfies all specified criteria on <paramref name="expected" />.
    /// </summary>
    /// <param name="actual">The actual Roslyn diagnostic.</param>
    /// <param name="expected">The expected diagnostic descriptor.</param>
    /// <returns><c>true</c> when all specified fields match; otherwise, <c>false</c>.</returns>
    private static bool Matches(Diagnostic actual, ExpectedDiagnostic expected)
    {
        if (!string.Equals(actual.Id, expected.Id, StringComparison.Ordinal))
        {
            return false;
        }

        if (expected.Severity is not null && actual.Severity != expected.Severity.Value)
        {
            return false;
        }

        if (expected.Line is not null && GetOneBasedLine(actual) != expected.Line.Value)
        {
            return false;
        }

        if (expected.MessageContains is not null &&
            !actual.GetMessage(CultureInfo.InvariantCulture).Contains(expected.MessageContains, StringComparison.Ordinal))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    ///     Returns the 1-based starting line number for a source diagnostic, or <c>null</c> for non-source locations.
    /// </summary>
    /// <param name="diagnostic">The diagnostic whose line number is requested.</param>
    /// <returns>The 1-based starting line number, or <c>null</c> if not in source.</returns>
    private static int? GetOneBasedLine(Diagnostic diagnostic)
    {
        if (!diagnostic.Location.IsInSource)
        {
            return null;
        }

        return diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1;
    }

    /// <summary>
    ///     Formats expected diagnostics for inclusion in an <see cref="AssertionException" /> message.
    /// </summary>
    /// <param name="expected">The expected diagnostics to format.</param>
    /// <returns>A readable summary string.</returns>
    private static string FormatExpectedDiagnostics(IReadOnlyList<ExpectedDiagnostic> expected)
    {
        if (expected.Count == 0)
        {
            return "(none)";
        }

        var parts = new string[expected.Count];
        for (var index = 0; index < expected.Count; index++)
        {
            var item = expected[index];
            var details = new List<string>(3);

            if (item.Severity is not null)
            {
                details.Add($"severity={item.Severity.Value}");
            }

            if (item.Line is not null)
            {
                details.Add($"line={item.Line.Value}");
            }

            if (item.MessageContains is not null)
            {
                details.Add($"message contains \"{item.MessageContains}\"");
            }

            parts[index] = details.Count == 0
                ? item.Id
                : $"{item.Id} ({string.Join(", ", details)})";
        }

        return string.Join("; ", parts);
    }

    /// <summary>
    ///     Formats actual diagnostics for inclusion in an <see cref="AssertionException" /> message.
    /// </summary>
    /// <param name="actual">The actual diagnostics to format.</param>
    /// <returns>A readable summary string.</returns>
    private static string FormatActualDiagnostics(IReadOnlyList<Diagnostic> actual)
    {
        if (actual.Count == 0)
        {
            return "(none)";
        }

        var parts = new string[actual.Count];
        for (var index = 0; index < actual.Count; index++)
        {
            var diagnostic = actual[index];
            var line = GetOneBasedLine(diagnostic);
            var location = line is null ? "no-line" : $"line {line.Value}";
            parts[index] = $"{diagnostic.Id} ({diagnostic.Severity}, {location}): {diagnostic.GetMessage(CultureInfo.InvariantCulture)}";
        }

        return string.Join("; ", parts);
    }
}
