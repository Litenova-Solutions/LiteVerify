using System.Text;

namespace LiteVerify.Fixtures.Workspace.Directories;

/// <summary>
///     Manages an isolated temporary workspace directory with UTF-8 file helpers and retry-based recursive cleanup.
/// </summary>
/// <remarks>
///     Disposing the workspace clears read-only attributes (such as files under <c>.git/objects/</c>) before deleting
///     the directory tree. Set <see cref="KeepOnDispose" /> to <see langword="true" /> to retain the directory on disk
///     for diagnostic inspection after a failure.
/// </remarks>
/// <example>
///     <code>
/// using var workspace = WorkspaceDirectory.Create("my_test");
/// workspace.WriteFile("src/Program.cs", "Console.WriteLine(\"hello\");");
/// var fullPath = workspace.Combine("src", "Program.cs");
/// var content = workspace.ReadFile("src/Program.cs");
///     </code>
/// </example>
public sealed class WorkspaceDirectory : IAsyncDisposable, IDisposable
{
    /// <summary>
    ///     Maximum number of deletion attempts when transient locks interfere with cleanup.
    /// </summary>
    private const int MaxDeleteAttempts = 5;

    /// <summary>
    ///     UTF-8 encoding without a byte-order mark for text reads and writes.
    /// </summary>
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    ///     Tracks whether disposal has already executed.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Wraps an existing directory path as a disposable workspace root.
    /// </summary>
    /// <param name="rootPath">The absolute path of the created workspace root directory.</param>
    private WorkspaceDirectory(string rootPath)
    {
        RootPath = rootPath;
    }

    /// <summary>
    ///     Absolute path to the root of this workspace directory.
    /// </summary>
    public string RootPath { get; }

    /// <summary>
    ///     Whether disposal leaves the directory on disk instead of deleting it.
    /// </summary>
    public bool KeepOnDispose { get; set; }

    /// <summary>
    ///     Creates a new unique workspace directory under <paramref name="rootDirectory" /> or the system temp path.
    /// </summary>
    /// <param name="prefix">Optional directory name prefix; defaults to <c>lv_ws</c>.</param>
    /// <param name="rootDirectory">Optional parent directory; defaults to <see cref="Path.GetTempPath" />.</param>
    /// <returns>A new <see cref="WorkspaceDirectory" /> instance owning the created directory.</returns>
    public static WorkspaceDirectory Create(string? prefix = null, string? rootDirectory = null)
    {
        var baseDirectory = string.IsNullOrWhiteSpace(rootDirectory)
            ? Path.GetTempPath()
            : Path.GetFullPath(rootDirectory);

        Directory.CreateDirectory(baseDirectory);

        var effectivePrefix = string.IsNullOrWhiteSpace(prefix) ? "lv_ws" : prefix.Trim();
        var path = Path.Combine(baseDirectory, $"{effectivePrefix}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return new WorkspaceDirectory(path);
    }

    /// <summary>
    ///     Combines <see cref="RootPath" /> with one or more relative path segments.
    /// </summary>
    /// <param name="segments">The relative path segments to append to <see cref="RootPath" />.</param>
    /// <returns>The normalized absolute path inside <see cref="RootPath" />.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when any segment is rooted or the combined path resolves outside <see cref="RootPath" />.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="segments" /> or any element inside it is <see langword="null" />.
    /// </exception>
    public string Combine(params string[] segments)
    {
        ArgumentNullException.ThrowIfNull(segments);

        if (segments.Length == 0)
        {
            return RootPath;
        }

        var relativePath = string.Empty;
        foreach (var segment in segments)
        {
            ArgumentNullException.ThrowIfNull(segment);
            if (Path.IsPathRooted(segment))
            {
                throw new ArgumentException($"Path segment '{segment}' must be relative to the workspace root.", nameof(segments));
            }

            relativePath = relativePath.Length == 0 ? segment : Path.Combine(relativePath, segment);
        }

        return relativePath.Length == 0 ? RootPath : ResolveContainedPath(RootPath, relativePath);
    }

    /// <summary>
    ///     Writes UTF-8 text (without a byte-order mark) to <paramref name="relativePath" />, creating parent directories as needed.
    /// </summary>
    /// <param name="relativePath">The path relative to <see cref="RootPath" />.</param>
    /// <param name="content">The text content to write.</param>
    /// <returns>The full path of the written file.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="relativePath" /> is empty or consists only of whitespace.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="relativePath" /> or <paramref name="content" /> is <see langword="null" />.
    /// </exception>
    public string WriteFile(string relativePath, string content)
    {
        return WriteTextFile(RootPath, relativePath, content);
    }

    /// <summary>
    ///     Writes raw bytes to <paramref name="relativePath" />, creating parent directories as needed.
    /// </summary>
    /// <param name="relativePath">The path relative to <see cref="RootPath" />.</param>
    /// <param name="bytes">The binary content to write.</param>
    /// <returns>The full path of the written file.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="relativePath" /> is empty, consists only of whitespace, is rooted, or resolves outside <see cref="RootPath" />.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="relativePath" /> or <paramref name="bytes" /> is <see langword="null" />.
    /// </exception>
    public string WriteBytes(string relativePath, byte[] bytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        ArgumentNullException.ThrowIfNull(bytes);

        var fullPath = ResolveContainedPath(RootPath, relativePath);
        EnsureParentDirectory(fullPath);
        File.WriteAllBytes(fullPath, bytes);
        return fullPath;
    }

    /// <summary>
    ///     Reads UTF-8 text from <paramref name="relativePath" /> inside this workspace.
    /// </summary>
    /// <param name="relativePath">The path relative to <see cref="RootPath" />.</param>
    /// <returns>The file text content.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="relativePath" /> is empty or consists only of whitespace.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="relativePath" /> is <see langword="null" />.
    /// </exception>
    public string ReadFile(string relativePath)
    {
        return ReadTextFile(RootPath, relativePath);
    }

    /// <summary>
    ///     Deletes the workspace directory unless <see cref="KeepOnDispose" /> is <see langword="true" />.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (!KeepOnDispose)
        {
            DeleteDirectoryWithRetry(RootPath);
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>
    ///     Deletes the workspace directory unless <see cref="KeepOnDispose" /> is <see langword="true" />.
    /// </summary>
    /// <returns><see cref="ValueTask.CompletedTask" /> after synchronous cleanup finishes.</returns>
    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>
    ///     Writes UTF-8 text (without a byte-order mark) under <paramref name="rootPath" />, creating parent directories as needed.
    /// </summary>
    /// <param name="rootPath">The base directory path.</param>
    /// <param name="relativePath">The relative target file path.</param>
    /// <param name="content">The text content to write.</param>
    /// <returns>The full path of the written file.</returns>
    internal static string WriteTextFile(string rootPath, string relativePath, string content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        ArgumentNullException.ThrowIfNull(content);

        var fullPath = ResolveContainedPath(rootPath, relativePath);
        EnsureParentDirectory(fullPath);
        File.WriteAllText(fullPath, content, Utf8NoBom);
        return fullPath;
    }

    /// <summary>
    ///     Reads UTF-8 text from a relative file path under <paramref name="rootPath" />.
    /// </summary>
    /// <param name="rootPath">The base directory path.</param>
    /// <param name="relativePath">The relative source file path.</param>
    /// <returns>The file text content.</returns>
    internal static string ReadTextFile(string rootPath, string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        var fullPath = ResolveContainedPath(rootPath, relativePath);
        return File.ReadAllText(fullPath, Utf8NoBom);
    }

    /// <summary>
    ///     Clears read-only attributes recursively and deletes <paramref name="path" /> with bounded retries.
    /// </summary>
    /// <param name="path">The directory path to delete.</param>
    internal static void DeleteDirectoryWithRetry(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return;
        }

        for (var attempt = 0; attempt < MaxDeleteAttempts; attempt++)
        {
            try
            {
                ClearReadOnlyAttributes(path);
                Directory.Delete(path, recursive: true);
                return;
            }
            catch (IOException) when (attempt + 1 < MaxDeleteAttempts)
            {
                Thread.Sleep(25 * (attempt + 1));
            }
            catch (UnauthorizedAccessException) when (attempt + 1 < MaxDeleteAttempts)
            {
                Thread.Sleep(25 * (attempt + 1));
            }
            catch (IOException)
            {
                // Best-effort cleanup after bounded retries.
                return;
            }
            catch (UnauthorizedAccessException)
            {
                // Best-effort cleanup after bounded retries.
                return;
            }
        }
    }

    /// <summary>
    ///     Resolves <paramref name="relativePath" /> against <paramref name="rootPath" /> and verifies the result stays strictly inside the root directory.
    /// </summary>
    /// <param name="rootPath">The workspace root directory path.</param>
    /// <param name="relativePath">The relative path to resolve.</param>
    /// <returns>The normalized absolute path contained within <paramref name="rootPath" />.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="relativePath" /> is rooted or resolves outside <paramref name="rootPath" />.
    /// </exception>
    private static string ResolveContainedPath(string rootPath, string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        if (Path.IsPathRooted(relativePath))
        {
            throw new ArgumentException($"Path '{relativePath}' must be relative to the workspace root.", nameof(relativePath));
        }

        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));
        var rootWithSeparator = fullRoot + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(Path.Combine(fullRoot, relativePath));
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (!fullPath.StartsWith(rootWithSeparator, comparison))
        {
            throw new ArgumentException($"Path '{relativePath}' resolves outside the workspace root.", nameof(relativePath));
        }

        return fullPath;
    }

    /// <summary>
    ///     Creates the parent directory for <paramref name="fullPath" /> when it does not yet exist.
    /// </summary>
    /// <param name="fullPath">The target file path.</param>
    private static void EnsureParentDirectory(string fullPath)
    {
        var parentDirectory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(parentDirectory))
        {
            Directory.CreateDirectory(parentDirectory);
        }
    }

    /// <summary>
    ///     Removes the read-only attribute from files and subdirectories beneath <paramref name="rootPath" />.
    /// </summary>
    /// <param name="rootPath">The directory tree root.</param>
    private static void ClearReadOnlyAttributes(string rootPath)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = 0,
            IgnoreInaccessible = true,
        };

        try
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(rootPath, "*", options))
            {
                try
                {
                    var attributes = File.GetAttributes(entry);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }

                    if ((attributes & FileAttributes.ReadOnly) != 0)
                    {
                        File.SetAttributes(entry, attributes & ~FileAttributes.ReadOnly);
                    }
                }
                catch (IOException)
                {
                    // Ignore entries that disappear during cleanup.
                }
                catch (UnauthorizedAccessException)
                {
                    // Ignore entries that cannot be adjusted here; deletion retry will surface remaining locks.
                }
            }
        }
        catch (IOException)
        {
            // Ignore enumeration races while deleting.
        }
        catch (UnauthorizedAccessException)
        {
            // Ignore enumeration permission errors while deleting.
        }
    }
}
