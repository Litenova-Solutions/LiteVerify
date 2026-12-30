using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using LiteVerify.Abstractions.Assertions;

namespace LiteVerify.Snapshots;

/// <summary>
///     NativeAOT-compatible golden snapshot assertions with line-ending normalization, canonical JSON formatting,
///     unified ASCII diffs, and atomic update mode.
/// </summary>
/// <remarks>
///     <para>
///         Snapshot files are stored under a <c>__snapshots__</c> directory beside the caller source file (resolved
///         from <see cref="CallerFilePathAttribute" />), unless <see cref="SnapshotOptions.SnapshotDirectory" /> or
///         <see cref="SnapshotOptions.DirectoryName" /> overrides it.
///     </para>
///     <para>
///         When update mode is enabled via <c>LITEVERIFY_UPDATE_SNAPSHOTS=1</c>, the <c>--update-snapshots</c> CLI
///         flag, <see cref="SnapshotSettings.UpdateOverride" />, or <see cref="SnapshotOptions.UpdateSnapshots" />,
///         snapshots are written atomically as UTF-8 without a byte-order mark and any stale <c>.received</c> file is
///         removed. When comparison fails outside update mode, the observed output is written to
///         <c>&lt;snapshot&gt;.received</c> alongside a bounded unified ASCII diff in the assertion message.
///     </para>
///     <para>
///         When <see cref="SnapshotOptions.NormalizeLineEndings" /> is <see langword="true" /> (the default), CRLF and
///         CR line endings are normalized to LF before comparison and persistence.
///         <see cref="MatchesJson" /> additionally parses the payload with <see cref="JsonDocument" /> and emits
///         indented UTF-8 JSON with object properties sorted in ordinal order.
///     </para>
///     <para>
///         All snapshot operations are reflection-free and fully compatible with NativeAOT publishing.
///     </para>
/// </remarks>
/// <example>
///     <code>
/// ExpectSnapshot.Matches("line 1\nline 2", name: "basic");
///
/// ExpectSnapshot.MatchesJson(
///     "{\"b\":2,\"a\":1}",
///     name: "payload",
///     options: new SnapshotOptions { Extension = ".json" });
///     </code>
/// </example>
public static class ExpectSnapshot
{
    /// <summary>
    ///     UTF-8 encoding without a byte-order mark for deterministic snapshot persistence.
    /// </summary>
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    ///     Default JSON writer options producing canonical indented output.
    /// </summary>
    private static readonly JsonWriterOptions CanonicalJsonWriterOptions = new()
    {
        Indented = true,
    };

    /// <summary>
    ///     Cross-platform characters disallowed in generated snapshot file name segments.
    /// </summary>
    private static readonly char[] CrossPlatformInvalidChars =
    [
        '<', '>', ':', '"', '/', '\\', '|', '?', '*',
    ];

    /// <summary>
    ///     Asserts that <paramref name="actual" /> matches the stored snapshot resolved from the caller location
    ///     and optional <paramref name="name" />.
    /// </summary>
    /// <param name="actual">The observed text to compare against the snapshot.</param>
    /// <param name="name">An optional discriminator appended to the snapshot file name.</param>
    /// <param name="options">Optional directory, extension, normalization, and update settings.</param>
    /// <param name="sourceFilePath">The caller source file path supplied by the compiler.</param>
    /// <param name="memberName">The caller member name supplied by the compiler.</param>
    /// <exception cref="ArgumentNullException"><paramref name="actual" /> is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="SnapshotOptions.SnapshotDirectory" /> is not set and the compiler-supplied
    ///     <paramref name="sourceFilePath" /> is a mapped deterministic CI path that does not exist on disk.
    /// </exception>
    /// <exception cref="AssertionException">The snapshot file is missing or its content differs from <paramref name="actual" />.</exception>
    [AssertionMethod]
    public static void Matches(
        string actual,
        string? name = null,
        SnapshotOptions? options = null,
        [CallerFilePath] string sourceFilePath = "",
        [CallerMemberName] string memberName = "")
    {
        ArgumentNullException.ThrowIfNull(actual);

        var effectiveOptions = options ?? new SnapshotOptions();
        var (snapshotPath, expression) = ResolveSnapshotPath(sourceFilePath, memberName, name, effectiveOptions);
        var receivedPath = $"{snapshotPath}.received";
        var normalizedActual = effectiveOptions.NormalizeLineEndings ? NormalizeLineEndings(actual) : actual;
        var updateEnabled = effectiveOptions.UpdateSnapshots ?? SnapshotSettings.IsUpdateEnabled;

        if (updateEnabled)
        {
            WriteFileAtomically(snapshotPath, normalizedActual);
            TryDeleteFile(receivedPath);
            return;
        }

        if (!File.Exists(snapshotPath))
        {
            throw new AssertionException(new AssertionFailure
            {
                Expression = expression,
                Message = $"Snapshot file does not exist: {snapshotPath}. Re-run with --update-snapshots or set LITEVERIFY_UPDATE_SNAPSHOTS=1 to create it.",
            });
        }

        var expectedRaw = File.ReadAllText(snapshotPath, Encoding.UTF8);
        var expected = effectiveOptions.NormalizeLineEndings ? NormalizeLineEndings(expectedRaw) : expectedRaw;

        if (string.Equals(expected, normalizedActual, StringComparison.Ordinal))
        {
            TryDeleteFile(receivedPath);
            return;
        }

        WriteFileAtomically(receivedPath, normalizedActual);
        var diff = UnifiedDiffFormatter.Format(expected, normalizedActual);

        throw new AssertionException(new AssertionFailure
        {
            Expression = expression,
            Message = $"Snapshot mismatch at {snapshotPath}. Received output written to {receivedPath}.\n{diff}",
        });
    }

    /// <summary>
    ///     Parses <paramref name="actualJson" />, formats it as canonical indented UTF-8 JSON with sorted object
    ///     properties, and compares it against the stored snapshot.
    /// </summary>
    /// <param name="actualJson">The observed JSON text.</param>
    /// <param name="name">An optional discriminator appended to the snapshot file name.</param>
    /// <param name="options">
    ///     Optional directory, extension, normalization, and update settings. When <see langword="null" />,
    ///     <see cref="SnapshotOptions.Extension" /> defaults to <c>.json</c>.
    /// </param>
    /// <param name="sourceFilePath">The caller source file path supplied by the compiler.</param>
    /// <param name="memberName">The caller member name supplied by the compiler.</param>
    /// <exception cref="ArgumentNullException"><paramref name="actualJson" /> is <see langword="null" />.</exception>
    /// <exception cref="JsonException"><paramref name="actualJson" /> is not valid JSON.</exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="SnapshotOptions.SnapshotDirectory" /> is not set and the compiler-supplied
    ///     <paramref name="sourceFilePath" /> is a mapped deterministic CI path that does not exist on disk.
    /// </exception>
    /// <exception cref="AssertionException">The snapshot file is missing or its canonical JSON differs.</exception>
    [AssertionMethod]
    public static void MatchesJson(
        string actualJson,
        string? name = null,
        SnapshotOptions? options = null,
        [CallerFilePath] string sourceFilePath = "",
        [CallerMemberName] string memberName = "")
    {
        ArgumentNullException.ThrowIfNull(actualJson);

        using var document = JsonDocument.Parse(actualJson);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, CanonicalJsonWriterOptions))
        {
            WriteCanonicalJson(writer, document.RootElement);
        }

        var canonicalJson = Encoding.UTF8.GetString(buffer.WrittenSpan);
        var effectiveOptions = options ?? new SnapshotOptions
        {
            Extension = ".json",
        };

        Matches(canonicalJson, name, effectiveOptions, sourceFilePath, memberName);
    }

    /// <summary>
    ///     Writes a <see cref="JsonElement" /> recursively with object properties sorted in ordinal order.
    /// </summary>
    /// <param name="writer">The target UTF-8 JSON writer.</param>
    /// <param name="element">The JSON element to emit.</param>
    private static void WriteCanonicalJson(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                List<JsonProperty> properties = [];
                foreach (var property in element.EnumerateObject())
                {
                    properties.Add(property);
                }

                properties.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));

                writer.WriteStartObject();
                foreach (var property in properties)
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonicalJson(writer, property.Value);
                }

                writer.WriteEndObject();
                return;

            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteCanonicalJson(writer, item);
                }

                writer.WriteEndArray();
                return;

            default:
                element.WriteTo(writer);
                return;
        }
    }

    /// <summary>
    ///     Computes the deterministic snapshot file path and display expression for a caller site.
    /// </summary>
    /// <param name="sourceFilePath">The caller source file path.</param>
    /// <param name="memberName">The caller member name.</param>
    /// <param name="name">An optional snapshot discriminator.</param>
    /// <param name="options">The effective snapshot options.</param>
    /// <returns>The resolved snapshot file path and expression label.</returns>
    private static (string SnapshotPath, string Expression) ResolveSnapshotPath(
        string sourceFilePath,
        string memberName,
        string? name,
        SnapshotOptions options)
    {
        string directory;
        if (!string.IsNullOrWhiteSpace(options.SnapshotDirectory))
        {
            directory = options.SnapshotDirectory;
        }
        else
        {
            var sourceDirectory = Path.GetDirectoryName(sourceFilePath);
            if (IsDeterministicMappedPath(sourceFilePath, sourceDirectory))
            {
                throw new InvalidOperationException(
                    $"Cannot resolve snapshot directory from deterministic mapped source path '{sourceFilePath}'. "
                    + "When compiling with <DeterministicSourcePaths>true</DeterministicSourcePaths>, set SnapshotOptions.SnapshotDirectory.");
            }

            if (string.IsNullOrWhiteSpace(sourceDirectory))
            {
                sourceDirectory = Environment.CurrentDirectory;
            }

            directory = Path.Combine(sourceDirectory, options.DirectoryName);
        }

        var rawStem = Path.GetFileNameWithoutExtension(sourceFilePath);
        var fileStem = string.IsNullOrWhiteSpace(rawStem) ? "Snapshot" : SanitizeSegment(rawStem);
        var sanitizedMember = string.IsNullOrWhiteSpace(memberName) ? "Test" : SanitizeSegment(memberName);
        var suffix = string.IsNullOrWhiteSpace(name) ? string.Empty : $".{SanitizeSegment(name)}";
        var extension = NormalizeExtension(options.Extension);
        var expression = $"{fileStem}.{sanitizedMember}{suffix}";
        var fileName = $"{expression}{extension}";

        return (Path.Combine(directory, fileName), expression);
    }

    /// <summary>
    ///     Determines whether a compiler-supplied source path appears to be a deterministic mapped CI path whose parent directory does not exist on disk.
    /// </summary>
    /// <param name="sourceFilePath">The raw caller file path.</param>
    /// <param name="sourceDirectory">The parent directory extracted from <paramref name="sourceFilePath" />.</param>
    /// <returns><see langword="true" /> when the path is a missing mapped CI path.</returns>
    private static bool IsDeterministicMappedPath(string sourceFilePath, string? sourceDirectory)
    {
        if (string.IsNullOrWhiteSpace(sourceDirectory))
        {
            return false;
        }

        var isMappedPrefix = sourceFilePath.StartsWith("/_/", StringComparison.Ordinal)
            || sourceFilePath.StartsWith("\\_\\", StringComparison.Ordinal);

        return isMappedPrefix && !Directory.Exists(sourceDirectory);
    }

    /// <summary>
    ///     Normalizes a snapshot file extension so it is non-empty and begins with a period.
    /// </summary>
    /// <param name="extension">The configured extension.</param>
    /// <returns>The normalized extension.</returns>
    private static string NormalizeExtension(string extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return ".snap";
        }

        return extension.StartsWith('.') ? extension : $".{extension}";
    }

    /// <summary>
    ///     Replaces invalid file name characters with underscores so snapshot names are portable across platforms.
    /// </summary>
    /// <param name="value">The raw file name segment.</param>
    /// <returns>The sanitized file name segment.</returns>
    private static string SanitizeSegment(string value)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(value.Length);

        foreach (var ch in value)
        {
            if (Array.IndexOf(invalidChars, ch) >= 0 || Array.IndexOf(CrossPlatformInvalidChars, ch) >= 0)
            {
                builder.Append('_');
            }
            else
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Normalizes CRLF and CR line endings to LF.
    /// </summary>
    /// <param name="value">The text to normalize.</param>
    /// <returns>The normalized text.</returns>
    private static string NormalizeLineEndings(string value)
    {
        return value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }

    /// <summary>
    ///     Writes UTF-8 text without a BOM to a temporary file beside <paramref name="targetPath" /> and moves it into place.
    /// </summary>
    /// <param name="targetPath">The destination file path.</param>
    /// <param name="content">The text content to persist.</param>
    private static void WriteFileAtomically(string targetPath, string content)
    {
        var parentDirectory = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrWhiteSpace(parentDirectory))
        {
            Directory.CreateDirectory(parentDirectory);
        }

        const int maxMoveAttempts = 5;
        var tempPath = $"{targetPath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempPath, content, Utf8NoBom);
            for (var attempt = 0; attempt < maxMoveAttempts; attempt++)
            {
                try
                {
                    File.Move(tempPath, targetPath, overwrite: true);
                    return;
                }
                catch (IOException) when (attempt + 1 < maxMoveAttempts)
                {
                    Thread.Sleep(Math.Min(10 * (attempt + 1), 50));
                }
                catch (UnauthorizedAccessException) when (attempt + 1 < maxMoveAttempts)
                {
                    Thread.Sleep(Math.Min(10 * (attempt + 1), 50));
                }
            }
        }
        catch
        {
            TryDeleteFile(tempPath);
            throw;
        }
    }

    /// <summary>
    ///     Deletes a file if it exists, ignoring transient I/O or permission errors during cleanup.
    /// </summary>
    /// <param name="path">The file path to remove.</param>
    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
