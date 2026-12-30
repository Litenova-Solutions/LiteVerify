using LiteVerify.Abstractions.Fixtures;
using MySqlConnector;

namespace LiteVerify.Fixtures.MySql.Templates;

/// <summary>
///     Context passed to <see cref="MySqlTemplate{TState}.CreateLeaseStateAsync" /> supplying the isolated database
///     connection string, server maintenance connection string, and optional active savepoint transaction.
/// </summary>
public sealed class MySqlLeaseContext
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="MySqlLeaseContext" /> class.
    /// </summary>
    /// <param name="databaseName">The isolated database name serving this lease.</param>
    /// <param name="connectionString">The database connection string targeting <paramref name="databaseName" />.</param>
    /// <param name="serverConnectionString">The server maintenance connection string.</param>
    /// <param name="isolation">The active isolation mode.</param>
    /// <param name="savepointConnection">The open connection holding the active transaction in savepoint mode.</param>
    /// <param name="savepointTransaction">The active transaction rolled back on lease disposal in savepoint mode.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="databaseName" />, <paramref name="connectionString" />, or
    ///     <paramref name="serverConnectionString" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public MySqlLeaseContext(
        string databaseName,
        string connectionString,
        string serverConnectionString,
        IsolationMode isolation,
        MySqlConnection? savepointConnection = null,
        MySqlTransaction? savepointTransaction = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(serverConnectionString);

        DatabaseName = databaseName;
        ConnectionString = connectionString;
        ServerConnectionString = serverConnectionString;
        Isolation = isolation;
        SavepointConnection = savepointConnection;
        SavepointTransaction = savepointTransaction;
    }

    /// <summary>
    ///     Database name serving this lease.
    /// </summary>
    public string DatabaseName { get; }

    /// <summary>
    ///     Connection string targeting the database serving this lease.
    /// </summary>
    public string ConnectionString { get; }

    /// <summary>
    ///     Base connection string targeting the shared MySQL server.
    /// </summary>
    public string ServerConnectionString { get; }

    /// <summary>
    ///     Active isolation mode.
    /// </summary>
    public IsolationMode Isolation { get; }

    /// <summary>
    ///     Open connection when <see cref="Isolation" /> is <see cref="IsolationMode.Savepoint" />.
    /// </summary>
    public MySqlConnection? SavepointConnection { get; }

    /// <summary>
    ///     Rolled-back transaction when <see cref="Isolation" /> is <see cref="IsolationMode.Savepoint" />.
    /// </summary>
    public MySqlTransaction? SavepointTransaction { get; }
}
