using System.Threading.Channels;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Containers.Naming;
using LiteVerify.Fixtures.MySql.Host;
using MySqlConnector;

namespace LiteVerify.Fixtures.MySql.Templates;

/// <summary>
///     MySQL database fixture backed by a single shared <see cref="MySqlServer" />, leasing isolated databases to tests
///     via warm pooled <see cref="IsolationMode.Savepoint" /> transactions, fresh per-lease
///     <see cref="IsolationMode.ClonedDatabase" /> databases, or a shared session-scoped
///     <see cref="IsolationMode.ReadOnly" /> database.
/// </summary>
/// <remarks>
///     Override <see cref="SeedTemplateAsync" /> to apply migrations and baseline seed rows, and override
///     <see cref="CreateLeaseStateAsync" /> to build the typed handle exposed inside each test's
///     <see cref="FixtureLease{TState}" />. All isolation modes are safe for concurrent test execution.
/// </remarks>
/// <example>
///     <code>
///     public sealed class AppMySqlFixture : MySqlTemplate&lt;string&gt;
///     {
///         public AppMySqlFixture(MySqlServer server) : base(server) { }
///
///         protected override async ValueTask SeedTemplateAsync(
///             MySqlSeedContext context,
///             CancellationToken cancellationToken)
///         {
///             await using var connection = await context.OpenConnectionAsync(cancellationToken);
///             await using var cmd = connection.CreateCommand();
///             cmd.CommandText = "CREATE TABLE items (id INT PRIMARY KEY);";
///             await cmd.ExecuteNonQueryAsync(cancellationToken);
///         }
///
///         protected override ValueTask&lt;string&gt; CreateLeaseStateAsync(
///             MySqlLeaseContext context,
///             CancellationToken cancellationToken) =&gt;
///             ValueTask.FromResult(context.ConnectionString);
///     }
///
///     builder.UseMySql(
///         options: null,
///         static mysql =&gt; mysql.RegisterTemplate&lt;AppMySqlFixture, string&gt;(
///             static server =&gt; new AppMySqlFixture(server)));
///     </code>
/// </example>
/// <typeparam name="TState">The typed test state exposed inside each <see cref="FixtureLease{TState}" />.</typeparam>
public abstract class MySqlTemplate<TState> : ITestFixture<TState>, IFixtureAvailability
{
    /// <summary>
    ///     Shared MySQL server.
    /// </summary>
    private readonly MySqlServer _server;

    /// <summary>
    ///     Tracks warm savepoint database names created for cleanup on disposal.
    /// </summary>
    private readonly List<string> _savepointDatabases = [];

    /// <summary>
    ///     Pool of warm database names leased to concurrent <see cref="IsolationMode.Savepoint" /> tests.
    /// </summary>
    private readonly Channel<string> _savepointPool = Channel.CreateUnbounded<string>();

    /// <summary>
    ///     Guards <see cref="_savepointDatabases" />.
    /// </summary>
    private readonly Lock _trackingSync = new();

    /// <summary>
    ///     Serializes lazy creation of the shared <see cref="IsolationMode.ReadOnly" /> database.
    /// </summary>
    private readonly SemaphoreSlim _readOnlyGate = new(1, 1);

    /// <summary>
    ///     Counts how many warm savepoint databases have been created up to <see cref="MaxSavepointPoolSize" />.
    /// </summary>
    private int _savepointDatabaseCount;

    /// <summary>
    ///     Shared database name created lazily for <see cref="IsolationMode.ReadOnly" /> leases.
    /// </summary>
    private volatile string? _readOnlyDatabaseName;

    /// <summary>
    ///     Whether disposal has run.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Creates a template fixture backed by the shared <paramref name="server" />.
    /// </summary>
    /// <param name="server">The shared MySQL server.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="server" /> is <see langword="null" />.
    /// </exception>
    protected MySqlTemplate(MySqlServer server)
    {
        _server = server ?? throw new ArgumentNullException(nameof(server));
    }

    /// <summary>
    ///     Short database prefix used when naming per-lease databases.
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
            await ClearPoolAndDropDatabaseAsync(db).ConfigureAwait(false);
        }

        var readOnlyDb = _readOnlyDatabaseName;
        if (readOnlyDb is not null)
        {
            _readOnlyDatabaseName = null;
            await ClearPoolAndDropDatabaseAsync(readOnlyDb).ConfigureAwait(false);
        }

        _readOnlyGate.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    ///     Runs migrations and baseline state seeding on a newly created database.
    /// </summary>
    /// <param name="context">The seed context for the database.</param>
    /// <param name="cancellationToken">Cancels seeding; a failed seed drops the partially created database.</param>
    /// <returns>Completes when schema migration and baseline seeding finish.</returns>
    protected abstract ValueTask SeedTemplateAsync(MySqlSeedContext context, CancellationToken cancellationToken);

    /// <summary>
    ///     Creates the typed test state bound to an isolated database lease.
    /// </summary>
    /// <param name="context">The lease database and optional transaction context.</param>
    /// <param name="cancellationToken">Cancels state creation.</param>
    /// <returns>The typed state instance exposed to the test.</returns>
    protected abstract ValueTask<TState> CreateLeaseStateAsync(MySqlLeaseContext context, CancellationToken cancellationToken);

    /// <summary>
    ///     Acquires a warm pooled database (growing up to <see cref="MaxSavepointPoolSize" />), opens a transaction
    ///     rolled back on disposal, and returns the database to the pool.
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
        var connection = new MySqlConnection(connStr);
        MySqlTransaction? transaction = null;
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var state = await CreateLeaseStateAsync(
                new MySqlLeaseContext(
                    dbName,
                    connStr,
                    _server.MaintenanceConnectionString,
                    IsolationMode.Savepoint,
                    connection,
                    transaction),
                cancellationToken).ConfigureAwait(false);

            return new FixtureLease<TState>(
                state,
                IsolationMode.Savepoint,
                async () =>
                {
                    try
                    {
                        await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    }
                    finally
                    {
                        await transaction.DisposeAsync().ConfigureAwait(false);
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
    ///     Creates and seeds a fresh isolated database for a single lease and drops it on disposal.
    /// </summary>
    /// <param name="cancellationToken">Cancels creation and seeding.</param>
    /// <returns>The cloned database lease.</returns>
    private async ValueTask<FixtureLease<TState>> LeaseClonedDatabaseAsync(CancellationToken cancellationToken)
    {
        var dbName = await CreateAndSeedDatabaseAsync("cl", cancellationToken).ConfigureAwait(false);
        var connStr = _server.BuildConnectionString(dbName);

        try
        {
            var state = await CreateLeaseStateAsync(
                new MySqlLeaseContext(
                    dbName,
                    connStr,
                    _server.MaintenanceConnectionString,
                    IsolationMode.ClonedDatabase),
                cancellationToken).ConfigureAwait(false);

            return new FixtureLease<TState>(
                state,
                IsolationMode.ClonedDatabase,
                async () => await ClearPoolAndDropDatabaseAsync(dbName).ConfigureAwait(false));
        }
        catch
        {
            await ClearPoolAndDropDatabaseAsync(dbName).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    ///     Lazily creates one shared seeded database for the session and hands out <see cref="IsolationMode.ReadOnly" /> leases.
    /// </summary>
    /// <param name="cancellationToken">Cancels creation and state initialization.</param>
    /// <returns>The read-only lease.</returns>
    private async ValueTask<FixtureLease<TState>> LeaseReadOnlyAsync(CancellationToken cancellationToken)
    {
        var dbName = await EnsureReadOnlyDatabaseAsync(cancellationToken).ConfigureAwait(false);
        var connStr = _server.BuildConnectionString(dbName);
        var state = await CreateLeaseStateAsync(
            new MySqlLeaseContext(
                dbName,
                connStr,
                _server.MaintenanceConnectionString,
                IsolationMode.ReadOnly),
            cancellationToken).ConfigureAwait(false);

        return new FixtureLease<TState>(
            state,
            IsolationMode.ReadOnly,
            static () => ValueTask.CompletedTask);
    }

    /// <summary>
    ///     Ensures the shared session-scoped read-only database has been created and seeded.
    /// </summary>
    /// <param name="cancellationToken">Cancels creation and seeding.</param>
    /// <returns>The shared read-only database name.</returns>
    private async ValueTask<string> EnsureReadOnlyDatabaseAsync(CancellationToken cancellationToken)
    {
        var existing = _readOnlyDatabaseName;
        if (existing is not null)
        {
            return existing;
        }

        await _readOnlyGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            existing = _readOnlyDatabaseName;
            if (existing is not null)
            {
                return existing;
            }

            var created = await CreateAndSeedDatabaseAsync("ro", cancellationToken).ConfigureAwait(false);
            _readOnlyDatabaseName = created;
            return created;
        }
        finally
        {
            _readOnlyGate.Release();
        }
    }

    /// <summary>
    ///     Creates a uniquely named database and invokes <see cref="SeedTemplateAsync" /> once on it.
    /// </summary>
    /// <param name="tag">Short lease kind tag (<c>sp</c>, <c>cl</c>, or <c>ro</c>).</param>
    /// <param name="cancellationToken">Cancels creation and seeding.</param>
    /// <returns>The newly created and seeded database name.</returns>
    private async ValueTask<string> CreateAndSeedDatabaseAsync(string tag, CancellationToken cancellationToken)
    {
        var dbName = LeaseIdentifier.Next($"{DatabasePrefix}_{tag}", separator: '_', suffixLength: 12, maxLength: 63);
        await ExecuteOnMaintenanceAsync($"CREATE DATABASE {Quote(dbName)}", cancellationToken).ConfigureAwait(false);

        var connStr = _server.BuildConnectionString(dbName);
        var seeded = false;
        try
        {
            await SeedTemplateAsync(new MySqlSeedContext(dbName, connStr), cancellationToken)
                .ConfigureAwait(false);
            seeded = true;
            return dbName;
        }
        finally
        {
            if (!seeded)
            {
                await ClearPoolAndDropDatabaseAsync(dbName).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    ///     Evicts pooled connections targeting <paramref name="databaseName" />, terminates remaining server sessions on
    ///     that database (including sessions held by third-party MySQL drivers), and drops the database.
    /// </summary>
    /// <param name="databaseName">The database name to clean up.</param>
    /// <returns>Completes when pooled connections are cleared, active sessions are terminated, and the database is dropped.</returns>
    private async ValueTask ClearPoolAndDropDatabaseAsync(string databaseName)
    {
        var connStr = _server.BuildConnectionString(databaseName);
        var poolTarget = new MySqlConnection(connStr);
        await using (poolTarget.ConfigureAwait(false))
        {
            await MySqlConnection.ClearPoolAsync(poolTarget, CancellationToken.None).ConfigureAwait(false);
        }

        await TerminateSessionsAsync(databaseName, CancellationToken.None).ConfigureAwait(false);
        await ExecuteOnMaintenanceAsync($"DROP DATABASE IF EXISTS {Quote(databaseName)}", CancellationToken.None)
            .ConfigureAwait(false);
    }

    /// <summary>
    ///     Terminates active server sessions connected to <paramref name="databaseName" /> so connection slots are freed
    ///     immediately across all client drivers.
    /// </summary>
    /// <param name="databaseName">The database name whose sessions should be terminated.</param>
    /// <param name="cancellationToken">Cancels querying or terminating sessions.</param>
    /// <returns>Completes when active sessions targeting the database have been signaled to terminate.</returns>
    private async ValueTask TerminateSessionsAsync(string databaseName, CancellationToken cancellationToken)
    {
        var connection = new MySqlConnection(_server.MaintenanceConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            var sessionIds = new List<ulong>();
            var query = new MySqlCommand(
                "SELECT id FROM information_schema.processlist WHERE db = @db AND id <> CONNECTION_ID();",
                connection);
            await using (query.ConfigureAwait(false))
            {
                query.Parameters.AddWithValue("@db", databaseName);
                var reader = await query.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                await using (reader.ConfigureAwait(false))
                {
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        sessionIds.Add(reader.GetUInt64(0));
                    }
                }
            }

            foreach (var sessionId in sessionIds)
            {
                try
                {
                    var kill = new MySqlCommand($"KILL {sessionId};", connection);
                    await using (kill.ConfigureAwait(false))
                    {
                        await kill.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    }
                }
                catch (MySqlException ex) when (ex.Number == 1094)
                {
                    // Session already exited before KILL ran.
                }
            }
        }
    }

    /// <summary>
    ///     Executes a DDL statement against the shared server maintenance connection.
    /// </summary>
    /// <param name="sql">The SQL DDL statement.</param>
    /// <param name="cancellationToken">Cancels executing the DDL statement.</param>
    /// <returns>Completes when the DDL statement finishes.</returns>
    private async ValueTask ExecuteOnMaintenanceAsync(string sql, CancellationToken cancellationToken)
    {
        var connection = new MySqlConnection(_server.MaintenanceConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var command = new MySqlCommand(sql, connection);
            await using (command.ConfigureAwait(false))
            {
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    ///     Quotes a MySQL identifier safely using backticks.
    /// </summary>
    /// <param name="identifier">The raw identifier.</param>
    /// <returns>The backtick-quoted identifier.</returns>
    private static string Quote(string identifier)
    {
        return "`" + identifier.Replace("`", "``", StringComparison.Ordinal) + "`";
    }
}
