using LiteVerify.Abstractions.Fixtures;
using Npgsql;

namespace LiteVerify.Fixtures.PostgreSql.Templates;

/// <summary>
///     Context passed to <see cref="PostgresTemplate{TState}.CreateLeaseStateAsync" /> supplying the
///     isolated database connection string and optional active savepoint transaction.
/// </summary>
public sealed class PostgresLeaseContext
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="PostgresLeaseContext" /> class.
    /// </summary>
    /// <param name="databaseName">The isolated database name.</param>
    /// <param name="connectionString">The database connection string.</param>
    /// <param name="isolation">The active isolation mode.</param>
    /// <param name="savepointConnection">The open connection holding the active transaction in savepoint mode.</param>
    /// <param name="savepointTransaction">The active transaction rolled back on lease disposal in savepoint mode.</param>
    /// <param name="maintenanceConnectionString">Optional connection string targeting the <c>postgres</c> maintenance database.</param>
    public PostgresLeaseContext(
        string databaseName,
        string connectionString,
        IsolationMode isolation,
        NpgsqlConnection? savepointConnection = null,
        NpgsqlTransaction? savepointTransaction = null,
        string? maintenanceConnectionString = null)
    {
        DatabaseName = databaseName;
        ConnectionString = connectionString;
        Isolation = isolation;
        SavepointConnection = savepointConnection;
        SavepointTransaction = savepointTransaction;
        MaintenanceConnectionString = maintenanceConnectionString;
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
    ///     Connection string targeting the <c>postgres</c> maintenance database on the same server, when provided.
    /// </summary>
    public string? MaintenanceConnectionString { get; }

    /// <summary>
    ///     Active isolation mode.
    /// </summary>
    public IsolationMode Isolation { get; }

    /// <summary>
    ///     Open connection when <see cref="Isolation" /> is <see cref="IsolationMode.Savepoint" />.
    /// </summary>
    public NpgsqlConnection? SavepointConnection { get; }

    /// <summary>
    ///     Rolled-back transaction when <see cref="Isolation" /> is <see cref="IsolationMode.Savepoint" />.
    /// </summary>
    public NpgsqlTransaction? SavepointTransaction { get; }
}
