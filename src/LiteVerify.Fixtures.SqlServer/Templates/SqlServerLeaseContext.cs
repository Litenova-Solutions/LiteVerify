using LiteVerify.Abstractions.Fixtures;
using Microsoft.Data.SqlClient;

namespace LiteVerify.Fixtures.SqlServer.Templates;

/// <summary>
///     Context passed to <see cref="SqlServerTemplate{TState}.CreateLeaseStateAsync" /> supplying the isolated database
///     connection details and optional active savepoint transaction.
/// </summary>
public sealed class SqlServerLeaseContext
{
    /// <summary>
    ///     Creates a lease context describing the leased database and optional savepoint transaction.
    /// </summary>
    /// <param name="databaseName">The isolated database name serving this lease.</param>
    /// <param name="connectionString">The connection string targeting the lease database.</param>
    /// <param name="maintenanceConnectionString">The connection string targeting the <c>master</c> database.</param>
    /// <param name="isolation">The active isolation mode.</param>
    /// <param name="savepointConnection">The open connection holding the active transaction in savepoint mode.</param>
    /// <param name="savepointTransaction">The active transaction rolled back on lease disposal in savepoint mode.</param>
    public SqlServerLeaseContext(
        string databaseName,
        string connectionString,
        string maintenanceConnectionString,
        IsolationMode isolation,
        SqlConnection? savepointConnection = null,
        SqlTransaction? savepointTransaction = null)
    {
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
    ///     Connection string targeting the <c>master</c> maintenance database on the same server.
    /// </summary>
    public string MaintenanceConnectionString { get; }

    /// <summary>
    ///     Active isolation mode.
    /// </summary>
    public IsolationMode Isolation { get; }

    /// <summary>
    ///     Open connection when <see cref="Isolation" /> is <see cref="IsolationMode.Savepoint" />.
    /// </summary>
    public SqlConnection? SavepointConnection { get; }

    /// <summary>
    ///     Rolled-back transaction when <see cref="Isolation" /> is <see cref="IsolationMode.Savepoint" />.
    /// </summary>
    public SqlTransaction? SavepointTransaction { get; }
}
