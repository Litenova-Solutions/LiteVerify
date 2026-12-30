using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LiteVerify.Fixtures.Roslyn.Compilation;

/// <summary>
///     In-memory <see cref="AnalyzerConfigOptionsProvider" /> supporting global MSBuild properties and
///     per-file <c>.editorconfig</c> overrides without touching the file system.
/// </summary>
internal sealed class InMemoryAnalyzerConfigOptionsProvider : AnalyzerConfigOptionsProvider
{
    /// <summary>
    ///     Global analyzer configuration options shared across all syntax trees and additional texts.
    /// </summary>
    private readonly InMemoryAnalyzerConfigOptions _globalOptions;

    /// <summary>
    ///     Per-file analyzer configuration options keyed by logical file path.
    /// </summary>
    private readonly Dictionary<string, InMemoryAnalyzerConfigOptions> _fileOptions;

    /// <summary>
    ///     Creates an options provider backed by global and per-file dictionaries.
    /// </summary>
    /// <param name="globalOptions">Global analyzer options such as <c>build_property.*</c> entries.</param>
    /// <param name="fileOptions">Per-file analyzer options keyed by syntax-tree or additional-text path.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="globalOptions" /> or <paramref name="fileOptions" /> is <see langword="null" />.
    /// </exception>
    public InMemoryAnalyzerConfigOptionsProvider(
        IReadOnlyDictionary<string, string> globalOptions,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> fileOptions)
    {
        ArgumentNullException.ThrowIfNull(globalOptions);
        ArgumentNullException.ThrowIfNull(fileOptions);

        _globalOptions = new InMemoryAnalyzerConfigOptions(globalOptions, fallback: null);
        _fileOptions = new Dictionary<string, InMemoryAnalyzerConfigOptions>(StringComparer.Ordinal);

        foreach (var entry in fileOptions)
        {
            _fileOptions[entry.Key] = new InMemoryAnalyzerConfigOptions(entry.Value, _globalOptions);
        }
    }

    /// <summary>
    ///     Global analyzer configuration options exposed to analyzers and generators.
    /// </summary>
    public override AnalyzerConfigOptions GlobalOptions => _globalOptions;

    /// <summary>
    ///     Resolves analyzer configuration options for the specified syntax tree, falling back to
    ///     <see cref="GlobalOptions" /> when no per-file entry matches.
    /// </summary>
    /// <param name="tree">The syntax tree whose options are requested.</param>
    /// <returns>The resolved analyzer configuration options.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="tree" /> is <see langword="null" />.
    /// </exception>
    public override AnalyzerConfigOptions GetOptions(SyntaxTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);

        return _fileOptions.TryGetValue(tree.FilePath, out var perFile)
            ? perFile
            : _globalOptions;
    }

    /// <summary>
    ///     Resolves analyzer configuration options for the specified additional text, falling back to
    ///     <see cref="GlobalOptions" /> when no per-file entry matches.
    /// </summary>
    /// <param name="textFile">The additional text file whose options are requested.</param>
    /// <returns>The resolved analyzer configuration options.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="textFile" /> is <see langword="null" />.
    /// </exception>
    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile)
    {
        ArgumentNullException.ThrowIfNull(textFile);

        return _fileOptions.TryGetValue(textFile.Path, out var perFile)
            ? perFile
            : _globalOptions;
    }

    /// <summary>
    ///     Dictionary-backed <see cref="AnalyzerConfigOptions" /> with an optional fallback scope.
    /// </summary>
    private sealed class InMemoryAnalyzerConfigOptions : AnalyzerConfigOptions
    {
        /// <summary>
        ///     Key-value entries defined directly on this scope.
        /// </summary>
        private readonly IReadOnlyDictionary<string, string> _values;

        /// <summary>
        ///     Optional fallback scope queried when a key is absent from <see cref="_values" />.
        /// </summary>
        private readonly AnalyzerConfigOptions? _fallback;

        /// <summary>
        ///     Creates an options scope backed by <paramref name="values" /> with an optional fallback scope.
        /// </summary>
        /// <param name="values">The key-value entries for this scope.</param>
        /// <param name="fallback">Optional fallback options queried when a key is not present locally.</param>
        public InMemoryAnalyzerConfigOptions(
            IReadOnlyDictionary<string, string> values,
            AnalyzerConfigOptions? fallback)
        {
            _values = values;
            _fallback = fallback;
        }

        /// <summary>
        ///     Attempts to retrieve the option value associated with <paramref name="key" />.
        /// </summary>
        /// <param name="key">The configuration key to look up.</param>
        /// <param name="value">Receives the matching value when found, or an empty string otherwise.</param>
        /// <returns><see langword="true" /> when the key exists in this scope or its fallback; otherwise, <see langword="false" />.</returns>
        public override bool TryGetValue(string key, out string value)
        {
            if (_values.TryGetValue(key, out var found))
            {
                value = found;
                return true;
            }

            if (_fallback is not null && _fallback.TryGetValue(key, out var fallbackValue))
            {
                value = fallbackValue;
                return true;
            }

            value = string.Empty;
            return false;
        }
    }
}
