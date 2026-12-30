using LiteVerify.Abstractions.Fixtures;
using Microsoft.Data.Sqlite;

namespace LiteVerify.Fixtures.Sqlite.Templates;

/// <summary>
///     Context passed to <see cref="SqliteTemplate{TState}.CreateLeaseStateAsync" /> supplying the isolated SQLite database path,
///     connection string, and optional active savepoint transaction.
/// </summary>
public sealed class SqliteLeaseContext
{
    /// <summary>
    ///     Creates a lease context describing the leased SQLite file and optional savepoint transaction.
    /// </summary>
    /// <param name="databasePath">The absolute path of the database file serving this lease.</param>
    /// <param name="connectionString">The SQLite connection string for this lease.</param>
    /// <param name="isolation">The active isolation mode.</param>
    /// <param name="savepointConnection">The open connection holding the active transaction in savepoint mode.</param>
    /// <param name="savepointTransaction">The active transaction rolled back on lease disposal in savepoint mode.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="databasePath" /> or <paramref name="connectionString" /> is
    ///     <see langword="null" />, empty, or whitespace.
    /// </exception>
    public SqliteLeaseContext(
        string databasePath,
        string connectionString,
        IsolationMode isolation,
        SqliteConnection? savepointConnection = null,
        SqliteTransaction? savepointTransaction = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        DatabasePath = databasePath;
        ConnectionString = connectionString;
        Isolation = isolation;
        SavepointConnection = savepointConnection;
        SavepointTransaction = savepointTransaction;
    }

    /// <summary>
    ///     Absolute path of the SQLite database file serving this lease.
    /// </summary>
    public string DatabasePath { get; }

    /// <summary>
    ///     SQLite connection string targeting this lease's database.
    /// </summary>
    public string ConnectionString { get; }

    /// <summary>
    ///     Active isolation mode.
    /// </summary>
    public IsolationMode Isolation { get; }

    /// <summary>
    ///     Open connection when <see cref="Isolation" /> is <see cref="IsolationMode.Savepoint" />.
    /// </summary>
    public SqliteConnection? SavepointConnection { get; }

    /// <summary>
    ///     Rolled-back transaction when <see cref="Isolation" /> is <see cref="IsolationMode.Savepoint" />.
    /// </summary>
    public SqliteTransaction? SavepointTransaction { get; }
}
