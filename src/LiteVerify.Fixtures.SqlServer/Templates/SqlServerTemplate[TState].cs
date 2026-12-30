using System.Data;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Containers;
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
///     <para>
///         Override <see cref="SeedTemplateAsync" /> to apply schema migrations and baseline seed rows, and override
///         <see cref="CreateLeaseStateAsync" /> to build the typed handle exposed inside each test's
///         <see cref="FixtureLease{TState}" />. All isolation modes are safe for concurrent test execution.
///     </para>
///     <para>
///         Against managed containers, <see cref="InitializeAsync" /> seeds one template database and takes a
///         compressed backup so subsequent savepoint pool slots, cloned databases, and the read-only database are
///         restored via <c>RESTORE DATABASE ... WITH MOVE</c>. When targeting an external server or if backup fails,
///         each database falls back to running <see cref="SeedTemplateAsync" /> directly.
///     </para>
/// </remarks>
/// <example>
///     <code>
///     public sealed class AppSqlServerFixture : SqlServerTemplate&lt;string&gt;
///     {
///         public AppSqlServerFixture(SqlServerHost host) : base(host) { }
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
///             static host =&gt; new AppSqlServerFixture(host)));
///     </code>
/// </example>
/// <typeparam name="TState">The typed test state exposed inside each <see cref="FixtureLease{TState}" />.</typeparam>
public abstract class SqlServerTemplate<TState> : ITestFixture<TState>, IFixtureAvailability
{
    private const string ContainerDataDirectory = "/var/opt/mssql/data";

    private readonly SqlServerHost _host;

    private readonly BackgroundDatabaseDropper _dropper;

    private readonly SemaphoreSlim _initGate = new(1, 1);

    private readonly SemaphoreSlim _readOnlyGate = new(1, 1);

    private SavepointDatabasePool? _savepointPool;

    private string? _templateDatabaseName;

    private string? _backupFilePath;

    private string? _logicalDataName;

    private string? _logicalLogName;

    private bool _useBackupRestore;

    private string? _readOnlyDatabaseName;

    private volatile bool _initialized;

    private int _disposed;

    /// <summary>
    ///     Creates a template fixture backed by the shared <paramref name="host" />.
    /// </summary>
    /// <param name="host">The shared SQL Server host.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="host" /> is <see langword="null" />.
    /// </exception>
    protected SqlServerTemplate(SqlServerHost host)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _dropper = new BackgroundDatabaseDropper(ClearAndDropDatabaseAsync, maxConcurrency: 4);
    }

    /// <summary>
    ///     Short database name prefix used when creating per-lease, savepoint, read-only, and template databases.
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
            _savepointPool = new SavepointDatabasePool(MaxSavepointPoolSize, _dropper.Enqueue);

            if (!_host.IsExternalServer)
            {
                await TryCreateTemplateBackupAsync(cancellationToken).ConfigureAwait(false);
            }

            _initialized = true;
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

        List<string> databasesToDrop = [];
        if (_savepointPool is { } pool)
        {
            databasesToDrop.AddRange(pool.DrainAllCreated());
        }

        var readOnlyDb = Interlocked.Exchange(ref _readOnlyDatabaseName, null);
        if (readOnlyDb is not null)
        {
            databasesToDrop.Add(readOnlyDb);
        }

        var templateDb = Interlocked.Exchange(ref _templateDatabaseName, null);
        if (templateDb is not null)
        {
            databasesToDrop.Add(templateDb);
        }

        _backupFilePath = null;
        _logicalDataName = null;
        _logicalLogName = null;
        _useBackupRestore = false;

        // Wait for any background drops queued by prior lease disposals before host teardown.
        // Intentionally leave managed SemaphoreSlim gates undisposed to avoid ObjectDisposedException races.
        await _dropper.DisposeAsync().ConfigureAwait(false);
        if (databasesToDrop.Count > 0)
        {
            await _dropper.DropManyAsync(databasesToDrop, CancellationToken.None).ConfigureAwait(false);
        }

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

    private static string QuoteIdentifier(string identifier)
    {
        return "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";
    }

    private static string EscapeStringLiteral(string value)
    {
        return value.Replace("'", "''", StringComparison.Ordinal);
    }

    private async ValueTask<FixtureLease<TState>> LeaseSavepointAsync(CancellationToken cancellationToken)
    {
        var savepointPool = _savepointPool
            ?? throw new InvalidOperationException($"{GetType().Name} has not been initialized yet.");

        var dbName = await savepointPool
            .RentAsync(ct => ProvisionDatabaseAsync("sp", ct), cancellationToken)
            .ConfigureAwait(false);

        var connStr = _host.BuildConnectionString(dbName);
        var connection = new SqlConnection(connStr);
        SqlTransaction? transaction = null;
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var context = new SqlServerLeaseContext(
                dbName,
                connStr,
                _host.MaintenanceConnectionString,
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
                    var rollbackSucceeded = false;
                    try
                    {
                        await activeTransaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                        rollbackSucceeded = true;
                    }
                    catch (SqlException)
                    {
                        // Do not return a database whose rollback failed or whose connection is broken.
                    }
                    finally
                    {
                        await activeTransaction.DisposeAsync().ConfigureAwait(false);
                        await connection.DisposeAsync().ConfigureAwait(false);
                        if (rollbackSucceeded)
                        {
                            savepointPool.Return(dbName);
                        }
                        else
                        {
                            _dropper.Enqueue(dbName);
                        }
                    }
                });
        }
        catch
        {
            var isBroken = connection.State == ConnectionState.Broken;
            if (transaction is not null)
            {
                await transaction.DisposeAsync().ConfigureAwait(false);
            }

            await connection.DisposeAsync().ConfigureAwait(false);
            if (isBroken)
            {
                _dropper.Enqueue(dbName);
            }
            else
            {
                savepointPool.Return(dbName);
            }

            throw;
        }
    }

    private async ValueTask<FixtureLease<TState>> LeaseClonedDatabaseAsync(CancellationToken cancellationToken)
    {
        var dbName = await ProvisionDatabaseAsync("cl", cancellationToken).ConfigureAwait(false);
        var connStr = _host.BuildConnectionString(dbName);

        try
        {
            var context = new SqlServerLeaseContext(
                dbName,
                connStr,
                _host.MaintenanceConnectionString,
                IsolationMode.ClonedDatabase);
            var state = await CreateLeaseStateAsync(context, cancellationToken).ConfigureAwait(false);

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
            await DropDatabaseQuietlyAsync(dbName).ConfigureAwait(false);
            throw;
        }
    }

    private async ValueTask<FixtureLease<TState>> LeaseReadOnlyAsync(CancellationToken cancellationToken)
    {
        var dbName = Volatile.Read(ref _readOnlyDatabaseName);
        if (dbName is null)
        {
            await _readOnlyGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                dbName = _readOnlyDatabaseName;
                if (dbName is null)
                {
                    dbName = await ProvisionDatabaseAsync("ro", cancellationToken).ConfigureAwait(false);
                    Volatile.Write(ref _readOnlyDatabaseName, dbName);
                }
            }
            finally
            {
                _readOnlyGate.Release();
            }
        }

        var connStr = _host.BuildConnectionString(dbName);
        var context = new SqlServerLeaseContext(
            dbName,
            connStr,
            _host.MaintenanceConnectionString,
            IsolationMode.ReadOnly);
        var state = await CreateLeaseStateAsync(context, cancellationToken).ConfigureAwait(false);

        return new FixtureLease<TState>(
            state,
            IsolationMode.ReadOnly,
            static () => ValueTask.CompletedTask);
    }

    private async ValueTask TryCreateTemplateBackupAsync(CancellationToken cancellationToken)
    {
        var templateDbName = await CreateAndSeedDatabaseAsync("tpl", cancellationToken).ConfigureAwait(false);
        var backupPath = $"{ContainerDataDirectory}/{templateDbName}.bak";

        try
        {
            ClearDatabasePool(templateDbName);
            var (logicalData, logicalLog) = await ReadLogicalFileNamesAsync(templateDbName, cancellationToken)
                .ConfigureAwait(false);
            if (logicalData is null || logicalLog is null)
            {
                await DropDatabaseQuietlyAsync(templateDbName).ConfigureAwait(false);
                return;
            }

            var backupSql =
                $"BACKUP DATABASE {QuoteIdentifier(templateDbName)} " +
                $"TO DISK = N'{EscapeStringLiteral(backupPath)}' " +
                "WITH INIT, FORMAT, COMPRESSION;";
            await ExecuteOnMasterAsync(backupSql, cancellationToken).ConfigureAwait(false);

            _templateDatabaseName = templateDbName;
            _backupFilePath = backupPath;
            _logicalDataName = logicalData;
            _logicalLogName = logicalLog;
            _useBackupRestore = true;
        }
        catch (SqlException) when (!cancellationToken.IsCancellationRequested)
        {
            // Fall back to direct CREATE DATABASE + SeedTemplateAsync when backup is unsupported or denied.
            await DropDatabaseQuietlyAsync(templateDbName).ConfigureAwait(false);
        }
        catch
        {
            await DropDatabaseQuietlyAsync(templateDbName).ConfigureAwait(false);
            throw;
        }
    }

    private async ValueTask<(string? DataName, string? LogName)> ReadLogicalFileNamesAsync(
        string databaseName,
        CancellationToken cancellationToken)
    {
        var sql = $"SELECT name, type FROM {QuoteIdentifier(databaseName)}.sys.database_files WHERE type IN (0, 1);";
        string? dataName = null;
        string? logName = null;

        var connection = new SqlConnection(_host.MaintenanceConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
#pragma warning disable CA2100 // SQL Server DDL database identifiers cannot be parameterized; callers quote names.
            var command = new SqlCommand(sql, connection);
#pragma warning restore CA2100
            await using (command.ConfigureAwait(false))
            {
                var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                await using (reader.ConfigureAwait(false))
                {
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        var fileName = reader.GetString(0);
                        var fileType = reader.GetByte(1);
                        if (fileType == 0 && dataName is null)
                        {
                            dataName = fileName;
                        }
                        else if (fileType == 1 && logName is null)
                        {
                            logName = fileName;
                        }
                    }
                }
            }
        }

        return (dataName, logName);
    }

    private async ValueTask<string> ProvisionDatabaseAsync(string tag, CancellationToken cancellationToken)
    {
        if (!_useBackupRestore || _backupFilePath is null || _logicalDataName is null || _logicalLogName is null)
        {
            return await CreateAndSeedDatabaseAsync(tag, cancellationToken).ConfigureAwait(false);
        }

        var dbName = LeaseIdentifier.Next($"{DatabasePrefix}_{tag}", separator: '_');
        var quoted = QuoteIdentifier(dbName);
        var backupLiteral = EscapeStringLiteral(_backupFilePath);
        var dataLogical = EscapeStringLiteral(_logicalDataName);
        var logLogical = EscapeStringLiteral(_logicalLogName);
        var dataPhysical = EscapeStringLiteral($"{ContainerDataDirectory}/{dbName}.mdf");
        var logPhysical = EscapeStringLiteral($"{ContainerDataDirectory}/{dbName}_log.ldf");

        var restoreSql =
            $"RESTORE DATABASE {quoted} " +
            $"FROM DISK = N'{backupLiteral}' " +
            $"WITH MOVE N'{dataLogical}' TO N'{dataPhysical}', " +
            $"MOVE N'{logLogical}' TO N'{logPhysical}', " +
            "RECOVERY, REPLACE;";

        try
        {
            await ExecuteOnMasterAsync(restoreSql, cancellationToken).ConfigureAwait(false);
            return dbName;
        }
        catch
        {
            await DropDatabaseQuietlyAsync(dbName).ConfigureAwait(false);
            throw;
        }
    }

    private async ValueTask<string> CreateAndSeedDatabaseAsync(string tag, CancellationToken cancellationToken)
    {
        var dbName = LeaseIdentifier.Next($"{DatabasePrefix}_{tag}", separator: '_');
        await ExecuteOnMasterAsync($"CREATE DATABASE {QuoteIdentifier(dbName)}", cancellationToken).ConfigureAwait(false);

        var connStr = _host.BuildConnectionString(dbName);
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
                await DropDatabaseQuietlyAsync(dbName).ConfigureAwait(false);
            }
        }
    }

    private void ClearDatabasePool(string databaseName)
    {
        using var poolTarget = new SqlConnection(_host.BuildConnectionString(databaseName));
        SqlConnection.ClearPool(poolTarget);
    }

    private async ValueTask ClearAndDropDatabaseAsync(string databaseName, CancellationToken cancellationToken)
    {
        ClearDatabasePool(databaseName);
        await DropDatabaseAsync(databaseName, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask DropDatabaseQuietlyAsync(string databaseName)
    {
        try
        {
            await ClearAndDropDatabaseAsync(databaseName, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Best-effort cleanup so the primary failure is preserved.
        }
    }

    private async ValueTask DropDatabaseAsync(string databaseName, CancellationToken cancellationToken)
    {
        const int maxAttempts = 5;
        var quoted = QuoteIdentifier(databaseName);
        var literal = EscapeStringLiteral(databaseName);
        var sql =
            $"IF DB_ID(N'{literal}') IS NOT NULL BEGIN " +
            $"ALTER DATABASE {quoted} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
            $"DROP DATABASE {quoted}; END";

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                await ExecuteOnMasterAsync(sql, cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (SqlException ex) when (attempt < maxAttempts && ex.Number is 3702 or 1205 or 5064)
            {
                var delayMs = Math.Min(attempt * 50, 150);
                await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async ValueTask ExecuteOnMasterAsync(string sql, CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(_host.MaintenanceConnectionString);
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
}
