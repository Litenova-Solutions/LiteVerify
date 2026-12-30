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
///         on generator errors, duplicate hint names, and, by default, on compilation errors in the updated output compilation.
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
    ///     Thrown when <paramref name="compilation" /> or <paramref name="analyzers" /> is <see langword="null" />.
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
    ///     is <see langword="null" />.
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
    ///     is <see langword="null" />.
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
    ///     When <see langword="true" />, fails if the updated compilation reports any error-severity diagnostics.
    /// </param>
    /// <param name="cancellationToken">Token observed while Roslyn executes the generator driver.</param>
    /// <returns>The summary of the generator run and updated compilation.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="source" /> or <paramref name="generator" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the generator driver does not return a <see cref="CSharpCompilation" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when duplicate hint names occur, generator errors occur, or when
    ///     <paramref name="requireZeroCompilationErrors" /> is <see langword="true" /> and compilation errors occur.
    /// </exception>
    [AssertionMethod]
    public static GeneratorRunSummary VerifyGenerator(
        string source,
        IIncrementalGenerator generator,
        RoslynVerificationOptions? options = null,
        bool requireZeroCompilationErrors = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        return VerifyGenerator(
            [new RoslynSourceFile { Path = RoslynCompilationFactory.DefaultSourcePath, Content = source }],
            generator,
            options,
            requireZeroCompilationErrors,
            cancellationToken);
    }

    /// <summary>
    ///     Runs <paramref name="generator" /> against multiple source files, asserts zero generator errors and
    ///     optionally zero compiler errors on the updated compilation, and returns a <see cref="GeneratorRunSummary" />.
    /// </summary>
    /// <param name="sources">The C# source files fed to the generator.</param>
    /// <param name="generator">The incremental source generator under test.</param>
    /// <param name="options">Optional compilation and analyzer configuration.</param>
    /// <param name="requireZeroCompilationErrors">
    ///     When <see langword="true" />, fails if the updated compilation reports any error-severity diagnostics.
    /// </param>
    /// <param name="cancellationToken">Token observed while Roslyn executes the generator driver.</param>
    /// <returns>The summary of the generator run and updated compilation.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="sources" /> or <paramref name="generator" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the generator driver does not return a <see cref="CSharpCompilation" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when duplicate hint names occur, generator errors occur, or when
    ///     <paramref name="requireZeroCompilationErrors" /> is <see langword="true" /> and compilation errors occur.
    /// </exception>
    [AssertionMethod]
    public static GeneratorRunSummary VerifyGenerator(
        IReadOnlyList<RoslynSourceFile> sources,
        IIncrementalGenerator generator,
        RoslynVerificationOptions? options = null,
        bool requireZeroCompilationErrors = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(generator);

        var effectiveOptions = options ?? new RoslynVerificationOptions();
        var compilation = RoslynCompilationFactory.Create(sources, effectiveOptions);
        var driver = CreateGeneratorDriver(generator, effectiveOptions, trackSteps: false);

        return ExecuteGeneratorRun(
            driver,
            compilation,
            generator.GetType().Name,
            requireZeroCompilationErrors,
            cancellationToken,
            out _);
    }

    /// <summary>
    ///     Runs <paramref name="generator" /> twice with incremental step tracking enabled, applying a
    ///     benign source transformation between passes, and returns both runs alongside tracked step reasons.
    /// </summary>
    /// <param name="initialSource">The C# source text for the first generator pass.</param>
    /// <param name="modifiedSource">The modified C# source text for the second generator pass.</param>
    /// <param name="generator">The incremental source generator under test.</param>
    /// <param name="options">Optional compilation and analyzer configuration.</param>
    /// <param name="requireZeroCompilationErrors">
    ///     When <see langword="true" />, fails if either updated compilation reports error-severity diagnostics.
    /// </param>
    /// <param name="cancellationToken">Token observed while Roslyn executes the generator driver.</param>
    /// <returns>A summary containing both run results and tracked incremental step run reasons.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="initialSource" />, <paramref name="modifiedSource" />, or
    ///     <paramref name="generator" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the generator driver does not return a <see cref="CSharpCompilation" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when duplicate hint names occur, generator errors occur, or compilation errors occur.
    /// </exception>
    [AssertionMethod]
    public static IncrementalGeneratorCachingSummary VerifyGeneratorIncremental(
        string initialSource,
        string modifiedSource,
        IIncrementalGenerator generator,
        RoslynVerificationOptions? options = null,
        bool requireZeroCompilationErrors = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(initialSource);
        ArgumentNullException.ThrowIfNull(modifiedSource);

        return VerifyGeneratorIncremental(
            [new RoslynSourceFile { Path = RoslynCompilationFactory.DefaultSourcePath, Content = initialSource }],
            [new RoslynSourceFile { Path = RoslynCompilationFactory.DefaultSourcePath, Content = modifiedSource }],
            generator,
            options,
            requireZeroCompilationErrors,
            cancellationToken);
    }

    /// <summary>
    ///     Runs <paramref name="generator" /> twice with incremental step tracking enabled across
    ///     multi-file inputs and returns both runs alongside tracked step run reasons.
    /// </summary>
    /// <param name="initialSources">The C# source files for the first generator pass.</param>
    /// <param name="modifiedSources">The C# source files for the second generator pass.</param>
    /// <param name="generator">The incremental source generator under test.</param>
    /// <param name="options">Optional compilation and analyzer configuration.</param>
    /// <param name="requireZeroCompilationErrors">
    ///     When <see langword="true" />, fails if either updated compilation reports error-severity diagnostics.
    /// </param>
    /// <param name="cancellationToken">Token observed while Roslyn executes the generator driver.</param>
    /// <returns>A summary containing both run results and tracked incremental step run reasons.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="initialSources" />, <paramref name="modifiedSources" />, or
    ///     <paramref name="generator" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the generator driver does not return a <see cref="CSharpCompilation" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when duplicate hint names occur, generator errors occur, or compilation errors occur.
    /// </exception>
    [AssertionMethod]
    public static IncrementalGeneratorCachingSummary VerifyGeneratorIncremental(
        IReadOnlyList<RoslynSourceFile> initialSources,
        IReadOnlyList<RoslynSourceFile> modifiedSources,
        IIncrementalGenerator generator,
        RoslynVerificationOptions? options = null,
        bool requireZeroCompilationErrors = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(initialSources);
        ArgumentNullException.ThrowIfNull(modifiedSources);
        ArgumentNullException.ThrowIfNull(generator);

        var effectiveOptions = options ?? new RoslynVerificationOptions();
        var initialCompilation = RoslynCompilationFactory.Create(initialSources, effectiveOptions);
        var modifiedCompilation = RoslynCompilationFactory.Create(modifiedSources, effectiveOptions);
        var generatorName = generator.GetType().Name;

        GeneratorDriver driver = CreateGeneratorDriver(generator, effectiveOptions, trackSteps: true);
        var firstRun = ExecuteGeneratorRun(
            driver,
            initialCompilation,
            generatorName,
            requireZeroCompilationErrors,
            cancellationToken,
            out driver);

        var secondRun = ExecuteGeneratorRun(
            driver,
            modifiedCompilation,
            generatorName,
            requireZeroCompilationErrors,
            cancellationToken,
            out driver);

        var trackedReasons = new Dictionary<string, IReadOnlyList<IncrementalStepRunReason>>(StringComparer.Ordinal);
        foreach (var result in driver.GetRunResult().Results)
        {
            foreach (var entry in result.TrackedSteps)
            {
                var reasons = new List<IncrementalStepRunReason>();
                foreach (var step in entry.Value)
                {
                    foreach (var output in step.Outputs)
                    {
                        reasons.Add(output.Reason);
                    }
                }

                trackedReasons[entry.Key] = reasons;
            }
        }

        return new IncrementalGeneratorCachingSummary
        {
            FirstRun = firstRun,
            SecondRun = secondRun,
            StepRunReasons = trackedReasons,
        };
    }

    private static CSharpGeneratorDriver CreateGeneratorDriver(
        IIncrementalGenerator generator,
        RoslynVerificationOptions options,
        bool trackSteps)
    {
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(options.LanguageVersion);
        var configProvider = new InMemoryAnalyzerConfigOptionsProvider(
            options.GlobalAnalyzerOptions,
            options.FileAnalyzerOptions);
        var driverOptions = new GeneratorDriverOptions(
            disabledOutputs: IncrementalGeneratorOutputKind.None,
            trackIncrementalGeneratorSteps: trackSteps);

        return CSharpGeneratorDriver.Create(
            generators: [generator.AsSourceGenerator()],
            additionalTexts: options.AdditionalTexts,
            parseOptions: parseOptions,
            optionsProvider: configProvider,
            driverOptions: driverOptions);
    }

    private static GeneratorRunSummary ExecuteGeneratorRun(
        GeneratorDriver driver,
        CSharpCompilation compilation,
        string generatorName,
        bool requireZeroCompilationErrors,
        CancellationToken cancellationToken,
        out GeneratorDriver updatedDriver)
    {
        updatedDriver = driver.RunGeneratorsAndUpdateCompilation(
            compilation,
            out var outputCompilation,
            out var generatorDiagnostics,
            cancellationToken);

        if (outputCompilation is not CSharpCompilation csharpOutput)
        {
            throw new InvalidOperationException("Generator driver did not return a CSharpCompilation.");
        }

        var generatedSources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var result in updatedDriver.GetRunResult().Results)
        {
            foreach (var generated in result.GeneratedSources)
            {
                if (!generatedSources.TryAdd(generated.HintName, generated.SourceText.ToString()))
                {
                    throw new AssertionException(
                        new AssertionFailure
                        {
                            Expression = generatorName,
                            Message = $"Source generator emitted duplicate hint name '{generated.HintName}'.",
                            Expected = "Unique generated hint names",
                            Actual = $"Duplicate hint name '{generated.HintName}'",
                        });
                }
            }
        }

        var compilationDiagnostics = csharpOutput.GetDiagnostics(cancellationToken);
        var generatorErrors = generatorDiagnostics
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToArray();

        if (generatorErrors.Length > 0)
        {
            throw new AssertionException(
                new AssertionFailure
                {
                    Expression = generatorName,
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
                        Expression = generatorName,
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
    ///     Determines whether every expected diagnostic can be paired with a distinct actual diagnostic
    ///     using maximum bipartite matching ordered from most specific to least specific expectation.
    /// </summary>
    private static bool MatchesAll(
        IReadOnlyList<Diagnostic> actual,
        IReadOnlyList<ExpectedDiagnostic> expected)
    {
        for (var i = 0; i < expected.Count; i++)
        {
            ArgumentNullException.ThrowIfNull(expected[i]);
        }

        var orderedExpected = expected
            .OrderByDescending(static e => SpecificityScore(e))
            .ToArray();

        var matchForActual = new int[actual.Count];
        Array.Fill(matchForActual, -1);

        for (var expIndex = 0; expIndex < orderedExpected.Length; expIndex++)
        {
            var visited = new bool[actual.Count];
            if (!TryAssign(expIndex, orderedExpected, actual, matchForActual, visited))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryAssign(
        int expIndex,
        ExpectedDiagnostic[] expected,
        IReadOnlyList<Diagnostic> actual,
        int[] matchForActual,
        bool[] visited)
    {
        var expectation = expected[expIndex];
        for (var actIndex = 0; actIndex < actual.Count; actIndex++)
        {
            if (visited[actIndex] || !Matches(actual[actIndex], expectation))
            {
                continue;
            }

            visited[actIndex] = true;
            if (matchForActual[actIndex] == -1 ||
                TryAssign(matchForActual[actIndex], expected, actual, matchForActual, visited))
            {
                matchForActual[actIndex] = expIndex;
                return true;
            }
        }

        return false;
    }

    private static int SpecificityScore(ExpectedDiagnostic expected)
    {
        var score = 0;
        if (expected.Severity is not null)
        {
            score++;
        }

        if (expected.FilePath is not null)
        {
            score++;
        }

        if (expected.Line is not null)
        {
            score++;
        }

        if (expected.Column is not null)
        {
            score++;
        }

        if (expected.MessageContains is not null)
        {
            score++;
        }

        return score;
    }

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

        if (expected.FilePath is not null)
        {
            var actualPath = GetFilePath(actual);
            if (!string.Equals(actualPath, expected.FilePath, StringComparison.Ordinal))
            {
                return false;
            }
        }

        if (expected.Line is not null && GetOneBasedLine(actual) != expected.Line.Value)
        {
            return false;
        }

        if (expected.Column is not null && GetOneBasedColumn(actual) != expected.Column.Value)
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

    private static string? GetFilePath(Diagnostic diagnostic)
    {
        if (!diagnostic.Location.IsInSource)
        {
            return null;
        }

        return diagnostic.Location.GetLineSpan().Path;
    }

    private static int? GetOneBasedLine(Diagnostic diagnostic)
    {
        if (!diagnostic.Location.IsInSource)
        {
            return null;
        }

        return diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1;
    }

    private static int? GetOneBasedColumn(Diagnostic diagnostic)
    {
        if (!diagnostic.Location.IsInSource)
        {
            return null;
        }

        return diagnostic.Location.GetLineSpan().StartLinePosition.Character + 1;
    }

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
            var details = new List<string>(5);

            if (item.Severity is not null)
            {
                details.Add($"severity={item.Severity.Value}");
            }

            if (item.FilePath is not null)
            {
                details.Add($"file={item.FilePath}");
            }

            if (item.Line is not null)
            {
                details.Add($"line={item.Line.Value}");
            }

            if (item.Column is not null)
            {
                details.Add($"column={item.Column.Value}");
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
            var file = GetFilePath(diagnostic);
            var line = GetOneBasedLine(diagnostic);
            var column = GetOneBasedColumn(diagnostic);
            var location = (file, line, column) switch
            {
                (not null, not null, not null) => $"{file}:{line.Value}:{column.Value}",
                (null, not null, not null) => $"line {line.Value}, column {column.Value}",
                _ => "no-location",
            };
            parts[index] = $"{diagnostic.Id} ({diagnostic.Severity}, {location}): {diagnostic.GetMessage(CultureInfo.InvariantCulture)}";
        }

        return string.Join("; ", parts);
    }
}
