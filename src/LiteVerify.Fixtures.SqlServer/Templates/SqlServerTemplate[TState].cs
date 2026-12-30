using System.Threading.Channels;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Containers.Naming;
using LiteVerify.Fixtures.SqlServer.Host;
using Microsoft.Data.SqlClient;

namespace LiteVerify.Fixtures.SqlServer.Templates;

/// <summary>
///     SQL Server database fixture supporting warm pooled <see cref="IsolationMode.Savepoint" /> rollback databases,
///     fresh per-lease <see cref="IsolationMode.ClonedDatabase" /> databases, and a shared session-scoped
///     <see cref="IsolationMode.ReadOnly" /> database across both managed containers and external SQL Server instances.
/// </summary>
/// <remarks>
///     Override <see cref="SeedTemplateAsync" /> to apply schema migrations and baseline seed rows, and override
///     <see cref="CreateLeaseStateAsync" /> to build the typed handle exposed inside each test's
///     <see cref="FixtureLease{TState}" />. All isolation modes are safe for concurrent test execution.
/// </remarks>
/// <example>
///     <code>
///     public sealed class AppSqlServerFixture : SqlServerTemplate&lt;string&gt;
///     {
///         public AppSqlServerFixture(SqlServerServer server) : base(server) { }
///
///         protected override async ValueTask SeedTemplateAsync(
///             SqlServerSeedContext context,
///             CancellationToken cancellationToken)
///         {
///             await using var connection = await context.OpenConnectionAsync(cancellationToken);
///             await using var cmd = connection.CreateCommand();
///             cmd.CommandText = "CREATE TABLE items (id INT PRIMARY KEY);";
///             await cmd.ExecuteNonQueryAsync(cancellationToken);
///         }
///
///         protected override ValueTask&lt;string&gt; CreateLeaseStateAsync(
///             SqlServerLeaseContext context,
///             CancellationToken cancellationToken) =&gt;
///             ValueTask.FromResult(context.ConnectionString);
///     }
///
///     builder.UseSqlServer(
///         options: null,
///         static sql =&gt; sql.RegisterTemplate&lt;AppSqlServerFixture, string&gt;(
///             static server =&gt; new AppSqlServerFixture(server)));
///     </code>
/// </example>
/// <typeparam name="TState">The typed test state exposed inside each <see cref="FixtureLease{TState}" />.</typeparam>
public abstract class SqlServerTemplate<TState> : ITestFixture<TState>, IFixtureAvailability
{
    /// <summary>
    ///     Shared SQL Server instance.
    /// </summary>
    private readonly SqlServerServer _server;

    /// <summary>
    ///     Pool of warm database names leased to concurrent <see cref="IsolationMode.Savepoint" /> tests.
    /// </summary>
    private readonly Channel<string> _savepointPool = Channel.CreateUnbounded<string>();

    /// <summary>
    ///     Tracks warm savepoint databases created for disposal cleanup.
    /// </summary>
    private readonly List<string> _savepointDatabases = [];

    /// <summary>
    ///     Serializes creation of the single shared read-only database per session.
    /// </summary>
    private readonly SemaphoreSlim _readOnlyGate = new(1, 1);

    /// <summary>
    ///     Synchronizes access to <see cref="_savepointDatabases" />.
    /// </summary>
    private readonly Lock _trackingSync = new();

    /// <summary>
    ///     Counts how many warm savepoint databases have been created up to <see cref="MaxSavepointPoolSize" />.
    /// </summary>
    private int _savepointDatabaseCount;

    /// <summary>
    ///     Name of the lazily created shared read-only database, or <see langword="null" />.
    /// </summary>
    private string? _readOnlyDatabaseName;

    /// <summary>
    ///     Whether disposal has run.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Creates a template fixture backed by the shared <paramref name="server" />.
    /// </summary>
    /// <param name="server">The shared SQL Server instance.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="server" /> is <see langword="null" />.
    /// </exception>
    protected SqlServerTemplate(SqlServerServer server)
    {
        _server = server ?? throw new ArgumentNullException(nameof(server));
    }

    /// <summary>
    ///     Short database name prefix used when creating per-lease, savepoint, and read-only databases.
    /// </summary>
    protected virtual string DatabasePrefix => "lv";

    /// <summary>
    ///     Maximum number of warm pooled databases serving concurrent <see cref="IsolationMode.Savepoint" /> tests.
    /// </summary>
    protected virtual int MaxSavepointPoolSize => Math.Clamp(Environment.ProcessorCount, 2, 8);

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this template has already been disposed.
    /// </exception>
    public ValueTask<FixtureAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        return _server.CheckAvailabilityAsync(cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this template has already been disposed.
    /// </exception>
    public ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        return _server.EnsureStartedAsync(cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this template has already been disposed.
    /// </exception>
    public async ValueTask<FixtureLease<TState>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        return isolation switch
        {
            IsolationMode.Savepoint => await LeaseSavepointAsync(cancellationToken).ConfigureAwait(false),
            IsolationMode.ClonedDatabase => await LeaseClonedDatabaseAsync(cancellationToken).ConfigureAwait(false),
            IsolationMode.ReadOnly => await LeaseReadOnlyAsync(cancellationToken).ConfigureAwait(false),
            _ => await LeaseClonedDatabaseAsync(cancellationToken).ConfigureAwait(false),
        };
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        string[] savepointDbs;
        lock (_trackingSync)
        {
            savepointDbs = [.. _savepointDatabases];
            _savepointDatabases.Clear();
        }

        foreach (var db in savepointDbs)
        {
            ClearDatabasePool(db);
            await DropDatabaseAsync(db, CancellationToken.None).ConfigureAwait(false);
        }

        var readOnlyDb = _readOnlyDatabaseName;
        _readOnlyDatabaseName = null;
        if (readOnlyDb is not null)
        {
            ClearDatabasePool(readOnlyDb);
            await DropDatabaseAsync(readOnlyDb, CancellationToken.None).ConfigureAwait(false);
        }

        _readOnlyGate.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    ///     Runs migrations and baseline state seeding on a newly created database.
    /// </summary>
    /// <param name="context">The seed context.</param>
    /// <param name="cancellationToken">Cancels seeding; a failed seed drops the partially created database.</param>
    /// <returns>Completes when schema migration and baseline seeding finish.</returns>
    protected abstract ValueTask SeedTemplateAsync(SqlServerSeedContext context, CancellationToken cancellationToken);

    /// <summary>
    ///     Creates the typed test state bound to an isolated database lease.
    /// </summary>
    /// <param name="context">The lease database and optional transaction context.</param>
    /// <param name="cancellationToken">Cancels state creation.</param>
    /// <returns>The typed state instance exposed to the test.</returns>
    protected abstract ValueTask<TState> CreateLeaseStateAsync(SqlServerLeaseContext context, CancellationToken cancellationToken);

    /// <summary>
    ///     Acquires a warm pooled database (lazily created and seeded up to <see cref="MaxSavepointPoolSize" />),
    ///     opens a transaction rolled back on disposal, and returns the database to the pool.
    /// </summary>
    /// <param name="cancellationToken">Cancels lease acquisition.</param>
    /// <returns>The savepoint lease.</returns>
    private async ValueTask<FixtureLease<TState>> LeaseSavepointAsync(CancellationToken cancellationToken)
    {
        if (!_savepointPool.Reader.TryRead(out var dbName))
        {
            var slot = Interlocked.Increment(ref _savepointDatabaseCount);
            if (slot <= MaxSavepointPoolSize)
            {
                try
                {
                    dbName = await CreateAndSeedDatabaseAsync("sp", cancellationToken).ConfigureAwait(false);
                    lock (_trackingSync)
                    {
                        _savepointDatabases.Add(dbName);
                    }
                }
                catch
                {
                    Interlocked.Decrement(ref _savepointDatabaseCount);
                    throw;
                }
            }
            else
            {
                Interlocked.Decrement(ref _savepointDatabaseCount);
                dbName = await _savepointPool.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        var connStr = _server.BuildConnectionString(dbName);
        var connection = new SqlConnection(connStr);
        SqlTransaction? transaction = null;
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var context = new SqlServerLeaseContext(
                dbName,
                connStr,
                _server.MaintenanceConnectionString,
                IsolationMode.Savepoint,
                connection,
                transaction);
            var state = await CreateLeaseStateAsync(context, cancellationToken).ConfigureAwait(false);

            var activeTransaction = transaction;
            return new FixtureLease<TState>(
                state,
                IsolationMode.Savepoint,
                async () =>
                {
                    try
                    {
                        await activeTransaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    }
                    finally
                    {
                        await activeTransaction.DisposeAsync().ConfigureAwait(false);
                        await connection.DisposeAsync().ConfigureAwait(false);
                        _savepointPool.Writer.TryWrite(dbName);
                    }
                });
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync().ConfigureAwait(false);
            }

            await connection.DisposeAsync().ConfigureAwait(false);
            _savepointPool.Writer.TryWrite(dbName);
            throw;
        }
    }

    /// <summary>
    ///     Creates and seeds a fresh isolated database for a single lease and drops it forcefully on lease disposal.
    /// </summary>
    /// <param name="cancellationToken">Cancels database creation or seeding.</param>
    /// <returns>The isolated database lease.</returns>
    private async ValueTask<FixtureLease<TState>> LeaseClonedDatabaseAsync(CancellationToken cancellationToken)
    {
        var dbName = await CreateAndSeedDatabaseAsync("cl", cancellationToken).ConfigureAwait(false);
        var connStr = _server.BuildConnectionString(dbName);

        try
        {
            var context = new SqlServerLeaseContext(
                dbName,
                connStr,
                _server.MaintenanceConnectionString,
                IsolationMode.ClonedDatabase);
            var state = await CreateLeaseStateAsync(context, cancellationToken).ConfigureAwait(false);

            return new FixtureLease<TState>(
                state,
                IsolationMode.ClonedDatabase,
                async () =>
                {
                    ClearDatabasePool(dbName);
                    await DropDatabaseAsync(dbName, CancellationToken.None).ConfigureAwait(false);
                });
        }
        catch
        {
            ClearDatabasePool(dbName);
            await DropDatabaseAsync(dbName, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    ///     Lazily creates one shared seeded database for the session and hands out read-only leases against it.
    /// </summary>
    /// <param name="cancellationToken">Cancels initialization or state creation.</param>
    /// <returns>The read-only lease.</returns>
    private async ValueTask<FixtureLease<TState>> LeaseReadOnlyAsync(CancellationToken cancellationToken)
    {
        var dbName = _readOnlyDatabaseName;
        if (dbName is null)
        {
            await _readOnlyGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                dbName = _readOnlyDatabaseName;
                if (dbName is null)
                {
                    dbName = await CreateAndSeedDatabaseAsync("ro", cancellationToken).ConfigureAwait(false);
                    _readOnlyDatabaseName = dbName;
                }
            }
            finally
            {
                _readOnlyGate.Release();
            }
        }

        var connStr = _server.BuildConnectionString(dbName);
        var context = new SqlServerLeaseContext(
            dbName,
            connStr,
            _server.MaintenanceConnectionString,
            IsolationMode.ReadOnly);
        var state = await CreateLeaseStateAsync(context, cancellationToken).ConfigureAwait(false);

        return new FixtureLease<TState>(
            state,
            IsolationMode.ReadOnly,
            static () => ValueTask.CompletedTask);
    }

    /// <summary>
    ///     Creates a uniquely named database on the server and runs <see cref="SeedTemplateAsync" /> against it,
    ///     dropping the database if seeding fails.
    /// </summary>
    /// <param name="tag">Short database role tag such as <c>sp</c>, <c>cl</c>, or <c>ro</c>.</param>
    /// <param name="cancellationToken">Cancels creation or seeding.</param>
    /// <returns>The newly created database name.</returns>
    private async ValueTask<string> CreateAndSeedDatabaseAsync(string tag, CancellationToken cancellationToken)
    {
        var dbName = LeaseIdentifier.Next($"{DatabasePrefix}_{tag}", separator: '_');
        await ExecuteOnMasterAsync($"CREATE DATABASE {QuoteIdentifier(dbName)}", cancellationToken).ConfigureAwait(false);

        var connStr = _server.BuildConnectionString(dbName);
        var seeded = false;
        try
        {
            await SeedTemplateAsync(new SqlServerSeedContext(dbName, connStr), cancellationToken).ConfigureAwait(false);
            seeded = true;
            return dbName;
        }
        finally
        {
            if (!seeded)
            {
                ClearDatabasePool(dbName);
                await DropDatabaseAsync(dbName, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    ///     Clears the <see cref="SqlConnection" /> pool associated with <paramref name="databaseName" />.
    /// </summary>
    /// <param name="databaseName">The target database name.</param>
    private void ClearDatabasePool(string databaseName)
    {
        using var poolTarget = new SqlConnection(_server.BuildConnectionString(databaseName));
        SqlConnection.ClearPool(poolTarget);
    }

    /// <summary>
    ///     Drops a database forcefully via the <c>master</c> database if it exists.
    /// </summary>
    /// <param name="databaseName">The database name to drop.</param>
    /// <param name="cancellationToken">Cancels the drop command.</param>
    /// <returns>Completes when the database is dropped.</returns>
    private ValueTask DropDatabaseAsync(string databaseName, CancellationToken cancellationToken)
    {
        var quoted = QuoteIdentifier(databaseName);
        var literal = EscapeStringLiteral(databaseName);
        var sql =
            $"IF DB_ID(N'{literal}') IS NOT NULL BEGIN " +
            $"ALTER DATABASE {quoted} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
            $"DROP DATABASE {quoted}; END";
        return ExecuteOnMasterAsync(sql, cancellationToken);
    }

    /// <summary>
    ///     Executes a DDL statement against the <c>master</c> maintenance database.
    /// </summary>
    /// <param name="sql">The SQL statement to execute.</param>
    /// <param name="cancellationToken">Cancels executing the DDL statement.</param>
    /// <returns>Completes when the DDL statement finishes.</returns>
    private async ValueTask ExecuteOnMasterAsync(string sql, CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(_server.MaintenanceConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
#pragma warning disable CA2100 // SQL Server DDL database identifiers cannot be parameterized; callers quote/escape names.
            var command = new SqlCommand(sql, connection);
#pragma warning restore CA2100
            await using (command.ConfigureAwait(false))
            {
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    ///     Quotes a SQL Server identifier using bracket escaping.
    /// </summary>
    /// <param name="identifier">The raw identifier.</param>
    /// <returns>The bracket-quoted identifier.</returns>
    private static string QuoteIdentifier(string identifier)
    {
        return "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";
    }

    /// <summary>
    ///     Escapes single quotes inside a SQL Server string literal.
    /// </summary>
    /// <param name="value">The raw string value.</param>
    /// <returns>The escaped literal content.</returns>
    private static string EscapeStringLiteral(string value)
    {
        return value.Replace("'", "''", StringComparison.Ordinal);
    }
}
