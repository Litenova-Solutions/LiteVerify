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
    ///     Creates a lease context describing the leased database and optional savepoint transaction.
    /// </summary>
    /// <param name="databaseName">The isolated database name serving this lease.</param>
    /// <param name="connectionString">The database connection string targeting <paramref name="databaseName" />.</param>
    /// <param name="maintenanceConnectionString">The server maintenance connection string.</param>
    /// <param name="isolation">The active isolation mode.</param>
    /// <param name="savepointConnection">The open connection holding the active transaction in savepoint mode.</param>
    /// <param name="savepointTransaction">The active transaction rolled back on lease disposal in savepoint mode.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="databaseName" />, <paramref name="connectionString" />, or
    ///     <paramref name="maintenanceConnectionString" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public MySqlLeaseContext(
        string databaseName,
        string connectionString,
        string maintenanceConnectionString,
        IsolationMode isolation,
        MySqlConnection? savepointConnection = null,
        MySqlTransaction? savepointTransaction = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(maintenanceConnectionString);

        DatabaseName = databaseName;
        ConnectionString = connectionString;
        MaintenanceConnectionString = maintenanceConnectionString;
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
    ///     Base maintenance connection string targeting the shared MySQL server.
    /// </summary>
    public string MaintenanceConnectionString { get; }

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
