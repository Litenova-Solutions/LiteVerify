using System.Globalization;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Containers;
using LiteVerify.Fixtures.Containers.Naming;
using LiteVerify.Fixtures.MySql.Host;
using MySqlConnector;

namespace LiteVerify.Fixtures.MySql.Templates;

/// <summary>
///     MySQL database fixture backed by a single shared <see cref="MySqlHost" />, leasing isolated databases to tests
///     via warm pooled <see cref="IsolationMode.Savepoint" /> transactions, fresh per-lease
///     <see cref="IsolationMode.ClonedDatabase" /> databases, or a shared session-scoped
///     <see cref="IsolationMode.ReadOnly" /> database.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="InitializeAsync" /> seeds one template database once and inspects its schema via
///         <c>information_schema</c>. When the schema contains only base tables (no views, triggers, or routines),
///         subsequent clones replay cached <c>SHOW CREATE TABLE</c> statements and copy rows from non-empty tables
///         without re-running <see cref="SeedTemplateAsync" />. If views, triggers, or routines are present, or if a
///         MySQL error interrupts cloning, the fixture falls back to creating and seeding a fresh database.
///     </para>
///     <para>
///         Override <see cref="SeedTemplateAsync" /> to apply migrations and baseline seed rows, and override
///         <see cref="CreateLeaseStateAsync" /> to build the typed handle exposed inside each test's
///         <see cref="FixtureLease{TState}" />. All isolation modes are safe for concurrent test execution.
///     </para>
/// </remarks>
/// <example>
///     <code>
///     public sealed class AppMySqlFixture : MySqlTemplate&lt;string&gt;
///     {
///         public AppMySqlFixture(MySqlHost host) : base(host) { }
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
///             static host =&gt; new AppMySqlFixture(host)));
///     </code>
/// </example>
/// <typeparam name="TState">The typed test state exposed inside each <see cref="FixtureLease{TState}" />.</typeparam>
public abstract class MySqlTemplate<TState> : ITestFixture<TState>, IFixtureAvailability
{
    private readonly MySqlHost _host;

    private readonly BackgroundDatabaseDropper _dropper;

    private readonly SemaphoreSlim _initGate = new(1, 1);

    private readonly SemaphoreSlim _readOnlyGate = new(1, 1);

    private readonly Lock _poolLock = new();

    private SavepointDatabasePool? _savepointPool;

    private volatile string? _templateDatabaseName;

    private TableSnapshot[] _templateTables = [];

    private volatile bool _canFastClone;

    private volatile bool _initialized;

    private volatile string? _readOnlyDatabaseName;

    private int _disposed;

    /// <summary>
    ///     Creates a template fixture backed by the shared <paramref name="host" />.
    /// </summary>
    /// <param name="host">The shared MySQL host.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="host" /> is <see langword="null" />.
    /// </exception>
    protected MySqlTemplate(MySqlHost host)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _dropper = new BackgroundDatabaseDropper(
            (dbName, _) => ClearPoolAndDropDatabaseAsync(dbName),
            maxConcurrency: 4);
    }

    /// <summary>
    ///     Short database prefix used when naming per-lease databases.
    /// </summary>
    protected virtual string DatabasePrefix => "lv";

    /// <summary>
    ///     Maximum number of warm pooled databases serving concurrent <see cref="IsolationMode.Savepoint" /> tests.
    /// </summary>
    protected virtual int MaxSavepointPoolSize => SavepointDatabasePool.DefaultMaxPoolSize;

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this template has already been disposed.
    /// </exception>
    public ValueTask<FixtureAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        return _host.CheckAvailabilityAsync(cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this template has already been disposed.
    /// </exception>
    public async ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (_initialized)
        {
            return;
        }

        await _initGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (_initialized)
            {
                return;
            }

            await _host.EnsureStartedAsync(cancellationToken).ConfigureAwait(false);

            var templateDb = await CreateAndSeedDatabaseAsync("tpl", cancellationToken).ConfigureAwait(false);
            try
            {
                var (canFastClone, tables) = await InspectTemplateSchemaAsync(templateDb, cancellationToken)
                    .ConfigureAwait(false);
                _templateDatabaseName = templateDb;
                _templateTables = tables;
                _canFastClone = canFastClone;
                _initialized = true;
            }
            catch
            {
                await ClearPoolAndDropDatabaseAsync(templateDb).ConfigureAwait(false);
                throw;
            }
        }
        finally
        {
            _initGate.Release();
        }
    }

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this template has already been disposed.
    /// </exception>
    public async ValueTask<FixtureLease<TState>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        await InitializeAsync(cancellationToken).ConfigureAwait(false);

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

        // Wait for any in-flight initialization to finish so _templateDatabaseName is settled before dropping.
        // Intentionally leave managed SemaphoreSlim gates undisposed to avoid ObjectDisposedException races.
        List<string> toDrop = [];
        await _initGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_savepointPool is { } pool)
            {
                toDrop.AddRange(pool.DrainAllCreated());
            }

            if (_readOnlyDatabaseName is { } readOnlyDb)
            {
                _readOnlyDatabaseName = null;
                toDrop.Add(readOnlyDb);
            }

            if (_templateDatabaseName is { } templateDb)
            {
                _templateDatabaseName = null;
                toDrop.Add(templateDb);
            }

            _templateTables = [];
            _canFastClone = false;
            _initialized = false;
        }
        finally
        {
            _initGate.Release();
        }

        if (toDrop.Count > 0)
        {
            await _dropper.DropManyAsync(toDrop).ConfigureAwait(false);
        }

        await _dropper.DisposeAsync().ConfigureAwait(false);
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

    private SavepointDatabasePool GetSavepointPool()
    {
        var existing = _savepointPool;
        if (existing is not null)
        {
            return existing;
        }

        lock (_poolLock)
        {
            _savepointPool ??= new SavepointDatabasePool(
                MaxSavepointPoolSize,
                dbName => _dropper.Enqueue(dbName));
            return _savepointPool;
        }
    }

    private async ValueTask<FixtureLease<TState>> LeaseSavepointAsync(CancellationToken cancellationToken)
    {
        var pool = GetSavepointPool();
        var dbName = await pool.RentAsync(
            ct => CreateClonedOrSeededDatabaseAsync("sp", ct),
            cancellationToken).ConfigureAwait(false);

        var connStr = _host.BuildConnectionString(dbName);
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
                    _host.MaintenanceConnectionString,
                    IsolationMode.Savepoint,
                    connection,
                    transaction),
                cancellationToken).ConfigureAwait(false);

            return new FixtureLease<TState>(
                state,
                IsolationMode.Savepoint,
                async () =>
                {
                    var healthy = false;
                    try
                    {
                        await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                        healthy = true;
                    }
                    catch (MySqlException)
                    {
                        // Connection or transaction broke during the test; drop this database instead of returning it.
                    }
                    finally
                    {
                        await transaction.DisposeAsync().ConfigureAwait(false);
                        await connection.DisposeAsync().ConfigureAwait(false);

                        if (healthy)
                        {
                            pool.Return(dbName);
                        }
                        else
                        {
                            _dropper.Enqueue(dbName);
                        }
                    }
                });
        }
        catch (MySqlException)
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync().ConfigureAwait(false);
            }

            await connection.DisposeAsync().ConfigureAwait(false);
            _dropper.Enqueue(dbName);
            throw;
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync().ConfigureAwait(false);
            }

            await connection.DisposeAsync().ConfigureAwait(false);
            pool.Return(dbName);
            throw;
        }
    }

    private async ValueTask<FixtureLease<TState>> LeaseClonedDatabaseAsync(CancellationToken cancellationToken)
    {
        var dbName = await CreateClonedOrSeededDatabaseAsync("cl", cancellationToken).ConfigureAwait(false);
        var connStr = _host.BuildConnectionString(dbName);

        try
        {
            var state = await CreateLeaseStateAsync(
                new MySqlLeaseContext(
                    dbName,
                    connStr,
                    _host.MaintenanceConnectionString,
                    IsolationMode.ClonedDatabase),
                cancellationToken).ConfigureAwait(false);

            return new FixtureLease<TState>(
                state,
                IsolationMode.ClonedDatabase,
                () =>
                {
                    _dropper.Enqueue(dbName);
                    return ValueTask.CompletedTask;
                });
        }
        catch
        {
            _dropper.Enqueue(dbName);
            throw;
        }
    }

    private async ValueTask<FixtureLease<TState>> LeaseReadOnlyAsync(CancellationToken cancellationToken)
    {
        var dbName = await EnsureReadOnlyDatabaseAsync(cancellationToken).ConfigureAwait(false);
        var connStr = _host.BuildConnectionString(dbName);
        var state = await CreateLeaseStateAsync(
            new MySqlLeaseContext(
                dbName,
                connStr,
                _host.MaintenanceConnectionString,
                IsolationMode.ReadOnly),
            cancellationToken).ConfigureAwait(false);

        return new FixtureLease<TState>(
            state,
            IsolationMode.ReadOnly,
            static () => ValueTask.CompletedTask);
    }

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

            var created = await CreateClonedOrSeededDatabaseAsync("ro", cancellationToken).ConfigureAwait(false);
            _readOnlyDatabaseName = created;
            return created;
        }
        finally
        {
            _readOnlyGate.Release();
        }
    }

    private async ValueTask<(bool CanFastClone, TableSnapshot[] Tables)> InspectTemplateSchemaAsync(
        string templateDb,
        CancellationToken cancellationToken)
    {
        var connection = new MySqlConnection(_host.MaintenanceConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            var hasComplexObjects = await HasAnyAsync(
                connection,
                """
                SELECT EXISTS(
                    SELECT 1 FROM information_schema.tables
                    WHERE TABLE_SCHEMA = @db AND TABLE_TYPE = 'VIEW'
                )
                OR EXISTS(
                    SELECT 1 FROM information_schema.triggers
                    WHERE TRIGGER_SCHEMA = @db
                )
                OR EXISTS(
                    SELECT 1 FROM information_schema.routines
                    WHERE ROUTINE_SCHEMA = @db
                );
                """,
                templateDb,
                cancellationToken).ConfigureAwait(false);

            if (hasComplexObjects)
            {
                return (false, []);
            }

            List<string> tableNames = [];
            var tableQuery = new MySqlCommand(
                """
                SELECT TABLE_NAME
                FROM information_schema.tables
                WHERE TABLE_SCHEMA = @db AND TABLE_TYPE = 'BASE TABLE'
                ORDER BY TABLE_NAME;
                """,
                connection);
            await using (tableQuery.ConfigureAwait(false))
            {
                tableQuery.Parameters.AddWithValue("@db", templateDb);
                var reader = await tableQuery.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                await using (reader.ConfigureAwait(false))
                {
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        tableNames.Add(reader.GetString(0));
                    }
                }
            }

            if (tableNames.Count == 0)
            {
                return (true, []);
            }

            var quotedTemplateDb = Quote(templateDb);
            List<TableSnapshot> snapshots = new(tableNames.Count);

            foreach (var tableName in tableNames)
            {
                var quotedTable = Quote(tableName);

                string createTableSql;
                var showCreate = new MySqlCommand(
                    $"SHOW CREATE TABLE {quotedTemplateDb}.{quotedTable};",
                    connection);
                await using (showCreate.ConfigureAwait(false))
                {
                    var reader = await showCreate.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                    await using (reader.ConfigureAwait(false))
                    {
                        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                        {
                            return (false, []);
                        }

                        createTableSql = reader.GetString(1);
                    }
                }

                var hasRows = await ScalarExistsAsync(
                    connection,
                    $"SELECT EXISTS(SELECT 1 FROM {quotedTemplateDb}.{quotedTable} LIMIT 1);",
                    cancellationToken).ConfigureAwait(false);

                string? quotedColumnList = null;
                if (hasRows)
                {
                    List<string> columns = [];
                    var colQuery = new MySqlCommand(
                        """
                        SELECT COLUMN_NAME
                        FROM information_schema.columns
                        WHERE TABLE_SCHEMA = @db
                          AND TABLE_NAME = @tbl
                          AND EXTRA NOT LIKE '%GENERATED%'
                        ORDER BY ORDINAL_POSITION;
                        """,
                        connection);
                    await using (colQuery.ConfigureAwait(false))
                    {
                        colQuery.Parameters.AddWithValue("@db", templateDb);
                        colQuery.Parameters.AddWithValue("@tbl", tableName);
                        var reader = await colQuery.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                        await using (reader.ConfigureAwait(false))
                        {
                            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                            {
                                columns.Add(Quote(reader.GetString(0)));
                            }
                        }
                    }

                    if (columns.Count > 0)
                    {
                        quotedColumnList = string.Join(", ", columns);
                    }
                }

                snapshots.Add(new TableSnapshot
                {
                    Name = tableName,
                    CreateTableSql = createTableSql,
                    QuotedColumnList = quotedColumnList,
                    HasRows = hasRows,
                });
            }

            return (true, [.. snapshots]);
        }
    }

    private async ValueTask<string> CreateClonedOrSeededDatabaseAsync(string tag, CancellationToken cancellationToken)
    {
        var templateDb = _templateDatabaseName;
        if (!_canFastClone || templateDb is null)
        {
            return await CreateAndSeedDatabaseAsync(tag, cancellationToken).ConfigureAwait(false);
        }

        var dbName = LeaseIdentifier.Next($"{DatabasePrefix}_{tag}", separator: '_', suffixLength: 12, maxLength: 63);
        await ExecuteOnMaintenanceAsync($"CREATE DATABASE {Quote(dbName)}", cancellationToken).ConfigureAwait(false);

        var tables = _templateTables;
        if (tables.Length == 0)
        {
            return dbName;
        }

        var cloned = false;
        var fellBack = false;
        try
        {
            var connStr = _host.BuildConnectionString(dbName);
            var connection = new MySqlConnection(connStr);
            await using (connection.ConfigureAwait(false))
            {
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                await ExecuteNonQueryAsync(connection, "SET FOREIGN_KEY_CHECKS = 0;", cancellationToken)
                    .ConfigureAwait(false);

                foreach (var table in tables)
                {
                    await ExecuteNonQueryAsync(connection, table.CreateTableSql, cancellationToken)
                        .ConfigureAwait(false);
                }

                var quotedTemplateDb = Quote(templateDb);
                var quotedTargetDb = Quote(dbName);
                foreach (var table in tables)
                {
                    if (!table.HasRows || table.QuotedColumnList is null)
                    {
                        continue;
                    }

                    var quotedTable = Quote(table.Name);
                    var copySql =
                        $"INSERT INTO {quotedTargetDb}.{quotedTable} ({table.QuotedColumnList}) " +
                        $"SELECT {table.QuotedColumnList} FROM {quotedTemplateDb}.{quotedTable};";
                    await ExecuteNonQueryAsync(connection, copySql, cancellationToken).ConfigureAwait(false);
                }

                await ExecuteNonQueryAsync(connection, "SET FOREIGN_KEY_CHECKS = 1;", cancellationToken)
                    .ConfigureAwait(false);
            }

            cloned = true;
            return dbName;
        }
        catch (MySqlException) when (!cancellationToken.IsCancellationRequested)
        {
            fellBack = true;
            await ClearPoolAndDropDatabaseAsync(dbName).ConfigureAwait(false);
            return await CreateAndSeedDatabaseAsync(tag, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (!cloned && !fellBack)
            {
                await ClearPoolAndDropDatabaseAsync(dbName).ConfigureAwait(false);
            }
        }
    }

    private async ValueTask<string> CreateAndSeedDatabaseAsync(string tag, CancellationToken cancellationToken)
    {
        var dbName = LeaseIdentifier.Next($"{DatabasePrefix}_{tag}", separator: '_', suffixLength: 12, maxLength: 63);
        await ExecuteOnMaintenanceAsync($"CREATE DATABASE {Quote(dbName)}", cancellationToken).ConfigureAwait(false);

        var connStr = _host.BuildConnectionString(dbName);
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

    private async ValueTask ClearPoolAndDropDatabaseAsync(string databaseName)
    {
        var connStr = _host.BuildConnectionString(databaseName);
        var poolTarget = new MySqlConnection(connStr);
        await using (poolTarget.ConfigureAwait(false))
        {
            await MySqlConnection.ClearPoolAsync(poolTarget, CancellationToken.None).ConfigureAwait(false);
        }

        await TerminateSessionsAsync(databaseName, CancellationToken.None).ConfigureAwait(false);
        await ExecuteOnMaintenanceAsync($"DROP DATABASE IF EXISTS {Quote(databaseName)}", CancellationToken.None)
            .ConfigureAwait(false);
    }

    private async ValueTask TerminateSessionsAsync(string databaseName, CancellationToken cancellationToken)
    {
        var connection = new MySqlConnection(_host.MaintenanceConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            List<ulong> sessionIds = [];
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

    private async ValueTask ExecuteOnMaintenanceAsync(string sql, CancellationToken cancellationToken)
    {
        var connection = new MySqlConnection(_host.MaintenanceConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await ExecuteNonQueryAsync(connection, sql, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask ExecuteNonQueryAsync(
        MySqlConnection connection,
        string sql,
        CancellationToken cancellationToken)
    {
        var command = new MySqlCommand(sql, connection);
        await using (command.ConfigureAwait(false))
        {
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask<bool> HasAnyAsync(
        MySqlConnection connection,
        string sql,
        string databaseName,
        CancellationToken cancellationToken)
    {
        var command = new MySqlCommand(sql, connection);
        await using (command.ConfigureAwait(false))
        {
            command.Parameters.AddWithValue("@db", databaseName);
            var scalar = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return Convert.ToInt64(scalar, CultureInfo.InvariantCulture) != 0;
        }
    }

    private static async ValueTask<bool> ScalarExistsAsync(
        MySqlConnection connection,
        string sql,
        CancellationToken cancellationToken)
    {
        var command = new MySqlCommand(sql, connection);
        await using (command.ConfigureAwait(false))
        {
            var scalar = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return Convert.ToInt64(scalar, CultureInfo.InvariantCulture) != 0;
        }
    }

    private static string Quote(string identifier)
    {
        return "`" + identifier.Replace("`", "``", StringComparison.Ordinal) + "`";
    }

    private sealed class TableSnapshot
    {
        public required string Name { get; init; }

        public required string CreateTableSql { get; init; }

        public string? QuotedColumnList { get; init; }

        public bool HasRows { get; init; }
    }
}
