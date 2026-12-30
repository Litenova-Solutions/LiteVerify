using System.Security.Cryptography;
using System.Text;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Containers;
using LiteVerify.Fixtures.PostgreSql.Host;
using Npgsql;

namespace LiteVerify.Fixtures.PostgreSql.Templates;

/// <summary>
///     Pre-baked PostgreSQL 18 database fixture built once per schema/seed signature (and cached across
///     runs on external servers when <see cref="TemplateCacheKey" /> is set), then leased to tests via
///     pooled <see cref="IsolationMode.Savepoint" /> rollback, PostgreSQL 18 <c>STRATEGY = FILE_COPY</c>
///     <see cref="IsolationMode.ClonedDatabase" /> cloning, or shared <see cref="IsolationMode.ReadOnly" /> leases.
/// </summary>
/// <remarks>
///     Override <see cref="SeedTemplateAsync" /> to apply migrations and baseline seed rows once per session, and
///     override <see cref="CreateLeaseStateAsync" /> to build the typed handle exposed inside each test's
///     <see cref="FixtureLease{TState}" />. All isolation modes are safe for concurrent test execution.
/// </remarks>
/// <example>
///     <code>
///     public sealed class AppDatabaseFixture : PostgresTemplate&lt;string&gt;
///     {
///         public AppDatabaseFixture(PostgresHost host) : base(host) { }
///
///         protected override async ValueTask SeedTemplateAsync(
///             PostgresSeedContext context,
///             CancellationToken cancellationToken)
///         {
///             await using var connection = await context.OpenConnectionAsync(cancellationToken);
///             await using var cmd = connection.CreateCommand();
///             cmd.CommandText = "CREATE TABLE items (id INT PRIMARY KEY);";
///             await cmd.ExecuteNonQueryAsync(cancellationToken);
///         }
///
///         protected override ValueTask&lt;string&gt; CreateLeaseStateAsync(
///             PostgresLeaseContext context,
///             CancellationToken cancellationToken) =&gt;
///             ValueTask.FromResult(context.ConnectionString);
///     }
///
///     builder.UsePostgreSql(
///         options: null,
///         static pg =&gt; pg.RegisterTemplate&lt;AppDatabaseFixture, string&gt;(
///             static host =&gt; new AppDatabaseFixture(host)));
///     </code>
/// </example>
/// <typeparam name="TState">The typed test state exposed inside each <see cref="FixtureLease{TState}" />.</typeparam>
public abstract class PostgresTemplate<TState> : ITestFixture<TState>, IFixtureAvailability
{
    private const int MaximumCloneAttempts = 16;

    private readonly PostgresHost _host;

    private readonly SemaphoreSlim _initializeGate = new(1, 1);

    private readonly SemaphoreSlim _cloneGate = new(1, 1);

    private readonly SemaphoreSlim _readOnlyGate = new(1, 1);

    private readonly Lock _poolLock = new();

    private readonly BackgroundDatabaseDropper _dropper;

    private SavepointDatabasePool? _savepointPool;

    private int _persistentSavepointSlot;

    private string? _cacheShortHash;

    private bool _ownsSavepointDatabases = true;

    private volatile string? _templateDatabaseName;

    private volatile string? _readOnlyDatabaseName;

    private bool _ownsTemplateDatabase = true;

    private int _disposed;

    /// <summary>
    ///     Creates a template fixture backed by the shared <paramref name="host" />.
    /// </summary>
    /// <param name="host">The shared PostgreSQL 18 host.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="host" /> is <see langword="null" />.
    /// </exception>
    protected PostgresTemplate(PostgresHost host)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _dropper = new BackgroundDatabaseDropper(DropDatabaseAsync);
    }

    /// <summary>
    ///     Short database prefix used when naming template and cloned databases.
    /// </summary>
    protected virtual string DatabasePrefix => "lv";

    /// <summary>
    ///     Optional deterministic schema-and-seed cache key (for example, a migration hash or version string).
    ///     When non-null on an external PostgreSQL server, the template database is created once and reused across runs.
    /// </summary>
    protected virtual string? TemplateCacheKey => null;

    /// <summary>
    ///     Maximum number of warm pooled databases serving concurrent <see cref="IsolationMode.Savepoint" /> tests.
    /// </summary>
    protected virtual int MaxSavepointPoolSize => SavepointDatabasePool.DefaultMaxPoolSize;

    /// <summary>
    ///     Whether the last <see cref="InitializeAsync" /> hit a warm cached template database.
    /// </summary>
    public bool ReusedCachedTemplate { get; private set; }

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
        if (_templateDatabaseName is not null)
        {
            return;
        }

        await _initializeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (_templateDatabaseName is not null)
            {
                return;
            }

            await _host.EnsureStartedAsync(cancellationToken).ConfigureAwait(false);
            _ = GetOrCreateSavepointPool();

            var cacheKey = TemplateCacheKey;
            if (!string.IsNullOrWhiteSpace(cacheKey) && _host.IsExternalServer)
            {
                await InitializeCachedTemplateAsync(cacheKey, cancellationToken).ConfigureAwait(false);
                return;
            }

            var suffix = Guid.NewGuid().ToString("N")[..12];
            var templateName = $"{DatabasePrefix}_tpl_{suffix}";
            await CreateAndSeedTemplateAsync(templateName, cancellationToken).ConfigureAwait(false);
            _ownsTemplateDatabase = true;
            _templateDatabaseName = templateName;
            ReusedCachedTemplate = false;
        }
        finally
        {
            _initializeGate.Release();
        }
    }

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this template has already been disposed.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="InitializeAsync" /> has not completed yet.
    /// </exception>
    public async ValueTask<FixtureLease<TState>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        var templateName = _templateDatabaseName
            ?? throw new InvalidOperationException("PostgresTemplate has not been initialized.");

        return isolation switch
        {
            IsolationMode.Savepoint => await LeaseSavepointAsync(templateName, cancellationToken).ConfigureAwait(false),
            IsolationMode.ClonedDatabase => await LeaseClonedDatabaseAsync(templateName, cancellationToken).ConfigureAwait(false),
            IsolationMode.ReadOnly => await LeaseReadOnlyAsync(templateName, cancellationToken).ConfigureAwait(false),
            _ => await LeaseClonedDatabaseAsync(templateName, cancellationToken).ConfigureAwait(false),
        };
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // Wait for any in-flight background clone drops before cleaning up shared template resources.
        await _dropper.DisposeAsync().ConfigureAwait(false);

        List<string> databasesToDrop = [];

        var savepointPool = _savepointPool;
        if (savepointPool is not null)
        {
            var drained = savepointPool.DrainAllCreated();
            if (_ownsSavepointDatabases)
            {
                foreach (var db in drained)
                {
                    ClearConnectionPool(db);
                    databasesToDrop.Add(db);
                }
            }
        }

        var readOnlyDatabase = _readOnlyDatabaseName;
        if (readOnlyDatabase is not null)
        {
            _readOnlyDatabaseName = null;
            ClearConnectionPool(readOnlyDatabase);
            databasesToDrop.Add(readOnlyDatabase);
        }

        var templateDatabase = _templateDatabaseName;
        _templateDatabaseName = null;
        if (_ownsTemplateDatabase && templateDatabase is not null)
        {
            ClearConnectionPool(templateDatabase);
            databasesToDrop.Add(templateDatabase);
        }

        if (databasesToDrop.Count > 0)
        {
            await _dropper.DropManyAsync(databasesToDrop, CancellationToken.None).ConfigureAwait(false);
        }

        // Intentionally leave managed SemaphoreSlim gates undisposed to avoid ObjectDisposedException races.
        GC.SuppressFinalize(this);
    }

    /// <summary>
    ///     Runs migrations and baseline state seeding once on the template database.
    /// </summary>
    /// <param name="context">The template seed context.</param>
    /// <param name="cancellationToken">Cancels seeding; a failed seed drops the partially created template database.</param>
    /// <returns>Completes when schema migration and baseline seeding finish.</returns>
    protected abstract ValueTask SeedTemplateAsync(PostgresSeedContext context, CancellationToken cancellationToken);

    /// <summary>
    ///     Creates the typed test state bound to an isolated database lease.
    /// </summary>
    /// <param name="context">The lease database and optional transaction context.</param>
    /// <param name="cancellationToken">Cancels state creation.</param>
    /// <returns>The typed state instance exposed to the test.</returns>
    protected abstract ValueTask<TState> CreateLeaseStateAsync(PostgresLeaseContext context, CancellationToken cancellationToken);

    private SavepointDatabasePool GetOrCreateSavepointPool()
    {
        if (_savepointPool is { } existing)
        {
            return existing;
        }

        lock (_poolLock)
        {
            return _savepointPool ??= new SavepointDatabasePool(MaxSavepointPoolSize);
        }
    }

    private async ValueTask InitializeCachedTemplateAsync(string cacheKey, CancellationToken cancellationToken)
    {
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{DatabasePrefix}:{cacheKey}"));
        var shortHash = Convert.ToHexStringLower(hashBytes.AsSpan(0, 6));
        var templateName = $"{DatabasePrefix}_cache_{shortHash}";
        _cacheShortHash = shortHash;
        _ownsSavepointDatabases = false;

        var connection = new NpgsqlConnection(_host.MaintenanceConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            var lockCmd = new NpgsqlCommand("SELECT pg_advisory_lock(hashtextextended(@key, 0))", connection);
            await using (lockCmd.ConfigureAwait(false))
            {
                lockCmd.Parameters.AddWithValue("key", templateName);
                await lockCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            try
            {
                var existsCmd = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @name", connection);
                await using (existsCmd.ConfigureAwait(false))
                {
                    existsCmd.Parameters.AddWithValue("name", templateName);
                    var exists = await existsCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null;
                    if (exists)
                    {
                        _ownsTemplateDatabase = false;
                        _templateDatabaseName = templateName;
                        ReusedCachedTemplate = true;
                        return;
                    }
                }

                await CreateAndSeedTemplateAsync(templateName, cancellationToken).ConfigureAwait(false);
                _ownsTemplateDatabase = false;
                _templateDatabaseName = templateName;
                ReusedCachedTemplate = false;
            }
            finally
            {
                var unlockCmd = new NpgsqlCommand("SELECT pg_advisory_unlock(hashtextextended(@key, 0))", connection);
                await using (unlockCmd.ConfigureAwait(false))
                {
                    unlockCmd.Parameters.AddWithValue("key", templateName);
                    await unlockCmd.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
                }
            }
        }
    }

    private async ValueTask CreateAndSeedTemplateAsync(string templateName, CancellationToken cancellationToken)
    {
        await ExecuteOnMaintenanceAsync($"CREATE DATABASE {Quote(templateName)}", cancellationToken).ConfigureAwait(false);

        var templateConnStr = _host.BuildConnectionString(templateName);
        var seeded = false;
        try
        {
            await SeedTemplateAsync(new PostgresSeedContext(templateName, templateConnStr), cancellationToken)
                .ConfigureAwait(false);

            using (var poolTarget = new NpgsqlConnection(templateConnStr))
            {
                NpgsqlConnection.ClearPool(poolTarget);
            }

            await TerminateBackendsAsync(templateName, cancellationToken).ConfigureAwait(false);
            seeded = true;
        }
        finally
        {
            if (!seeded)
            {
                await DropDatabaseAsync(templateName, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private async ValueTask<FixtureLease<TState>> LeaseSavepointAsync(string templateName, CancellationToken cancellationToken)
    {
        var savepointPool = GetOrCreateSavepointPool();
        var dbName = await savepointPool.RentAsync(
            ct =>
            {
                if (_cacheShortHash is not null && _host.IsExternalServer)
                {
                    var slot = Interlocked.Increment(ref _persistentSavepointSlot);
                    return EnsurePersistentSavepointDatabaseAsync(templateName, _cacheShortHash, slot, ct);
                }

                return CloneTemplateAsync(templateName, "sp", ct);
            },
            cancellationToken).ConfigureAwait(false);

        var connStr = _host.BuildConnectionString(dbName);
        var connection = new NpgsqlConnection(connStr);
        NpgsqlTransaction? transaction = null;
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var state = await CreateLeaseStateAsync(
                new PostgresLeaseContext(
                    dbName,
                    connStr,
                    _host.MaintenanceConnectionString,
                    IsolationMode.Savepoint,
                    connection,
                    transaction),
                cancellationToken).ConfigureAwait(false);

            var activeTransaction = transaction;
            return new FixtureLease<TState>(
                state,
                IsolationMode.Savepoint,
                async () =>
                {
                    var poisoned = false;
                    try
                    {
                        await activeTransaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    }
                    catch (NpgsqlException)
                    {
                        poisoned = true;
                    }
                    finally
                    {
                        try
                        {
                            await activeTransaction.DisposeAsync().ConfigureAwait(false);
                        }
                        catch (NpgsqlException)
                        {
                            poisoned = true;
                        }

                        await connection.DisposeAsync().ConfigureAwait(false);

                        if (poisoned)
                        {
                            await ReplacePoisonedSavepointDatabaseAsync(savepointPool, templateName, dbName)
                                .ConfigureAwait(false);
                        }
                        else
                        {
                            savepointPool.Return(dbName);
                        }
                    }
                });
        }
        catch
        {
            if (transaction is not null)
            {
                try
                {
                    await transaction.DisposeAsync().ConfigureAwait(false);
                }
                catch (NpgsqlException)
                {
                    // Suppress teardown failure so the original exception propagates.
                }
            }

            await connection.DisposeAsync().ConfigureAwait(false);
            savepointPool.Return(dbName);
            throw;
        }
    }

    private async ValueTask ReplacePoisonedSavepointDatabaseAsync(
        SavepointDatabasePool savepointPool,
        string templateName,
        string poisonedDatabaseName)
    {
        try
        {
            ClearConnectionPool(poisonedDatabaseName);
            if (_disposed != 0)
            {
                return;
            }

            var isPersistent = _cacheShortHash is not null && _host.IsExternalServer;
            if (isPersistent)
            {
                await DropDatabaseAsync(poisonedDatabaseName, CancellationToken.None).ConfigureAwait(false);
                await CloneNamedDatabaseAsync(templateName, poisonedDatabaseName, CancellationToken.None)
                    .ConfigureAwait(false);
                savepointPool.Return(poisonedDatabaseName);
                return;
            }

            _dropper.Enqueue(poisonedDatabaseName);
            var replacement = await CloneTemplateAsync(templateName, "sp", CancellationToken.None)
                .ConfigureAwait(false);
            savepointPool.TrackCreated(replacement);
            savepointPool.Return(replacement);
        }
        catch (Exception)
        {
            // Suppress teardown errors so rollback/connection failures never mask test outcomes.
        }
    }

    private async ValueTask<FixtureLease<TState>> LeaseClonedDatabaseAsync(string templateName, CancellationToken cancellationToken)
    {
        var dbName = await CloneTemplateAsync(templateName, "cl", cancellationToken).ConfigureAwait(false);
        var connStr = _host.BuildConnectionString(dbName);

        try
        {
            var state = await CreateLeaseStateAsync(
                new PostgresLeaseContext(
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
                    using (var poolTarget = new NpgsqlConnection(connStr))
                    {
                        NpgsqlConnection.ClearPool(poolTarget);
                    }

                    _dropper.Enqueue(dbName);
                    return ValueTask.CompletedTask;
                });
        }
        catch
        {
            using (var poolTarget = new NpgsqlConnection(connStr))
            {
                NpgsqlConnection.ClearPool(poolTarget);
            }

            await DropDatabaseAsync(dbName, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    private async ValueTask<FixtureLease<TState>> LeaseReadOnlyAsync(string templateName, CancellationToken cancellationToken)
    {
        var dbName = await EnsureReadOnlyDatabaseAsync(templateName, cancellationToken).ConfigureAwait(false);
        var connStr = _host.BuildConnectionString(dbName);
        var state = await CreateLeaseStateAsync(
            new PostgresLeaseContext(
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

    private async ValueTask<string> EnsureReadOnlyDatabaseAsync(string templateName, CancellationToken cancellationToken)
    {
        if (_readOnlyDatabaseName is { } existing)
        {
            return existing;
        }

        await _readOnlyGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (_readOnlyDatabaseName is { } ready)
            {
                return ready;
            }

            var dbName = await CloneTemplateAsync(templateName, "ro", cancellationToken).ConfigureAwait(false);
            _readOnlyDatabaseName = dbName;
            return dbName;
        }
        finally
        {
            _readOnlyGate.Release();
        }
    }

    private async ValueTask<string> EnsurePersistentSavepointDatabaseAsync(
        string templateName,
        string shortHash,
        int slot,
        CancellationToken cancellationToken)
    {
        var dbName = $"{DatabasePrefix}_sp_{shortHash}_{slot}";
        var connection = new NpgsqlConnection(_host.MaintenanceConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            var lockCmd = new NpgsqlCommand("SELECT pg_advisory_lock(hashtextextended(@key, 0))", connection);
            await using (lockCmd.ConfigureAwait(false))
            {
                lockCmd.Parameters.AddWithValue("key", dbName);
                await lockCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            try
            {
                var existsCmd = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @name", connection);
                await using (existsCmd.ConfigureAwait(false))
                {
                    existsCmd.Parameters.AddWithValue("name", dbName);
                    if (await existsCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null)
                    {
                        return dbName;
                    }
                }

                await CloneNamedDatabaseAsync(templateName, dbName, cancellationToken).ConfigureAwait(false);
                return dbName;
            }
            finally
            {
                var unlockCmd = new NpgsqlCommand("SELECT pg_advisory_unlock(hashtextextended(@key, 0))", connection);
                await using (unlockCmd.ConfigureAwait(false))
                {
                    unlockCmd.Parameters.AddWithValue("key", dbName);
                    await unlockCmd.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
                }
            }
        }
    }

    private async ValueTask<string> CloneTemplateAsync(string templateName, string tag, CancellationToken cancellationToken)
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var dbName = $"{DatabasePrefix}_{tag}_{suffix}";
        await CloneNamedDatabaseAsync(templateName, dbName, cancellationToken).ConfigureAwait(false);
        return dbName;
    }

    private async ValueTask CloneNamedDatabaseAsync(
        string templateName,
        string databaseName,
        CancellationToken cancellationToken)
    {
        var strategyClause = _host.Options.UseFileCopyStrategy ? " STRATEGY = FILE_COPY" : string.Empty;
        var sql = $"CREATE DATABASE {Quote(databaseName)} TEMPLATE {Quote(templateName)}{strategyClause}";

        await _cloneGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    await ExecuteOnMaintenanceAsync(sql, cancellationToken).ConfigureAwait(false);
                    return;
                }
                catch (PostgresException ex) when (ex.SqlState == "55006" && attempt < MaximumCloneAttempts - 1)
                {
                    await Task.Delay(25 * (attempt + 1), cancellationToken).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _cloneGate.Release();
        }
    }

    private async ValueTask TerminateBackendsAsync(string databaseName, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(_host.MaintenanceConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var command = new NpgsqlCommand(
                "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @db AND pid <> pg_backend_pid()",
                connection);
            await using (command.ConfigureAwait(false))
            {
                command.Parameters.AddWithValue("db", databaseName);
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private void ClearConnectionPool(string databaseName)
    {
        var connStr = _host.BuildConnectionString(databaseName);
        using var poolTarget = new NpgsqlConnection(connStr);
        NpgsqlConnection.ClearPool(poolTarget);
    }

    private ValueTask DropDatabaseAsync(string databaseName, CancellationToken cancellationToken)
    {
        return ExecuteOnMaintenanceAsync($"DROP DATABASE IF EXISTS {Quote(databaseName)} WITH (FORCE)", cancellationToken);
    }

    private async ValueTask ExecuteOnMaintenanceAsync(string sql, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(_host.MaintenanceConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var command = new NpgsqlCommand(sql, connection);
            await using (command.ConfigureAwait(false))
            {
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static string Quote(string identifier)
    {
        return "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
