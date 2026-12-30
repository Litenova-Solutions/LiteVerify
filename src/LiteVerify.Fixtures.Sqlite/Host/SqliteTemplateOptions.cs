using Microsoft.Data.Sqlite;

namespace LiteVerify.Fixtures.Sqlite.Host;

/// <summary>
///     Configuration controlling where <see cref="Templates.SqliteTemplate{TState}" /> stores quiesced template snapshots
///     and per-test SQLite clones.
/// </summary>
public sealed class SqliteTemplateOptions
{
    /// <summary>
    ///     Storage placement strategy for template and clone files. Defaults to <see cref="SqliteStorageMode.AutoTmpfs" />.
    /// </summary>
    public SqliteStorageMode StorageMode { get; init; } = SqliteStorageMode.AutoTmpfs;

    /// <summary>
    ///     Explicit root directory for SQLite template and clone files. When <see langword="null" />, a session-scoped
    ///     directory is created under <c>/dev/shm</c> (on Linux with <see cref="SqliteStorageMode.AutoTmpfs" />) or
    ///     <see cref="Path.GetTempPath()" />.
    /// </summary>
    public string? RootDirectory { get; init; }

    /// <summary>
    ///     Whether cloned test databases enable WAL journal mode after copying the quiesced template snapshot.
    ///     Defaults to <see langword="true" />.
    /// </summary>
    public bool EnableWalOnClones { get; init; } = true;

    /// <summary>
    ///     SQLite cache mode applied to template and clone connection strings. Defaults to
    ///     <see cref="SqliteCacheMode.Private" /> to avoid shared-cache lock deadlocks when multi-connection WAL
    ///     concurrency tests run on <see cref="LiteVerify.Abstractions.Fixtures.IsolationMode.ClonedDatabase" /> leases.
    /// </summary>
    public SqliteCacheMode CacheMode { get; init; } = SqliteCacheMode.Private;

    /// <summary>
    ///     Resolves and creates a unique session directory under the configured storage root.
    /// </summary>
    /// <returns>An absolute directory path guaranteed to exist on disk or <c>tmpfs</c>.</returns>
    internal string ResolveSessionDirectory()
    {
        string baseDir;
        if (!string.IsNullOrWhiteSpace(RootDirectory))
        {
            baseDir = Path.GetFullPath(RootDirectory);
        }
        else if (StorageMode == SqliteStorageMode.AutoTmpfs && OperatingSystem.IsLinux() && Directory.Exists("/dev/shm"))
        {
            baseDir = Path.Combine("/dev/shm", "liteverify-sqlite");
        }
        else
        {
            baseDir = Path.Combine(Path.GetTempPath(), "liteverify-sqlite");
        }

        var sessionDir = Path.Combine(baseDir, $"s-{Guid.NewGuid():N}"[..14]);
        Directory.CreateDirectory(sessionDir);
        return sessionDir;
    }
}
