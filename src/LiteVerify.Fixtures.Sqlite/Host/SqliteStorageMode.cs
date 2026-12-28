namespace LiteVerify.Fixtures.Sqlite.Host;

/// <summary>
///     Storage placement strategy for SQLite template and cloned verification databases.
/// </summary>
public enum SqliteStorageMode
{
    /// <summary>
    ///     Uses <c>/dev/shm</c> tmpfs on Linux when available and writable, falling back automatically to the OS temp directory.
    /// </summary>
    AutoTmpfs = 0,

    /// <summary>
    ///     Always stores template and cloned databases under the configured disk directory or OS temp directory.
    /// </summary>
    DiskFile = 1,
}
