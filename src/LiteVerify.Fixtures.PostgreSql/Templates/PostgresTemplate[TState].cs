using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.PostgreSql.Host;
using Npgsql;

namespace LiteVerify.Fixtures.PostgreSql.Templates;

/// <summary>
///     Pre-baked PostgreSQL 18 database fixture built once per schema/seed signature (and cached across
///     runs on external servers when <see cref="TemplateCacheKey" /> is set), then leased to tests via
///     pooled <see cref="IsolationMode.Savepoint" /> rollback, PostgreSQL 18 <c>STRATEGY = FILE_COPY</c>
///     <see cref="IsolationMode.ClonedDatabase" /> cloning, or <see cref="IsolationMode.ReadOnly" /> leases.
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
///         public AppDatabaseFixture(PostgresServer server) : base(server) { }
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
///             static server =&gt; new AppDatabaseFixture(server)));
///     </code>
/// </example>
/// <typeparam name="TState">The typed test state exposed inside each <see cref="FixtureLease{TState}" />.</typeparam>
public abstract class PostgresTemplate<TState> : ITestFixture<TState>, IFixtureAvailability
{
    /// <summary>
    ///     Maximum retry attempts when concurrent processes clone the same template database (SQLSTATE 55006).
    /// </summary>
    private const int MaximumCloneAttempts = 16;

    /// <summary>
    ///     Shared PostgreSQL 18 server.
    /// </summary>
    private readonly PostgresServer _server;

    /// <summary>
    ///     Serializes <c>CREATE DATABASE ... TEMPLATE</c> operations against this template.
    /// </summary>
    private readonly SemaphoreSlim _cloneGate = new(1, 1);

    /// <summary>
    ///     Tracks cloned databases created for savepoint pooling and cleanup.
    /// </summary>
    private readonly List<string> _savepointDatabases = [];

    /// <summary>
    ///     Pool of warm database names leased to concurrent <see cref="IsolationMode.Savepoint" /> tests.
    /// </summary>
    private readonly Channel<string> _savepointPool = Channel.CreateUnbounded<string>();

    /// <summary>
    ///     Tracks active database names created for cleanup.
    /// </summary>
    private readonly Lock _trackingSync = new();

    /// <summary>
    ///     Counts how many warm savepoint databases have been created up to <see cref="MaxSavepointPoolSize" />.
    /// </summary>
    private int _savepointDatabaseCount;

    /// <summary>
    ///     Short deterministic cache hash prefix when running against a cached external template, or <see langword="null" />.
    /// </summary>
    private string? _cacheShortHash;

    /// <summary>
    ///     Whether this fixture owns dropping its pooled savepoint databases on disposal (false for persistent warm pools).
    /// </summary>
    private bool _ownsSavepointDatabases = true;

    /// <summary>
    ///     The migrated and seeded template database name.
    /// </summary>
    private string? _templateDatabaseName;

    /// <summary>
    ///     Whether this fixture owns dropping the template database on disposal (false when reused from cache).
    /// </summary>
    private bool _ownsTemplateDatabase = true;

    /// <summary>
    ///     Whether disposal has run.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Creates a template fixture backed by the shared <paramref name="server" />.
    /// </summary>
    /// <param name="server">The shared PostgreSQL 18 server.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="server" /> is <see langword="null" />.
    /// </exception>
    protected PostgresTemplate(PostgresServer server)
    {
        _server = server ?? throw new ArgumentNullException(nameof(server));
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
    protected virtual int MaxSavepointPoolSize => Math.Clamp(Environment.ProcessorCount, 2, 8);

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
        return _server.CheckAvailabilityAsync(cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this template has already been disposed.
    /// </exception>
    public async ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        await _server.EnsureStartedAsync(cancellationToken).ConfigureAwait(false);

        var cacheKey = TemplateCacheKey;
        if (!string.IsNullOrWhiteSpace(cacheKey) && _server.IsExternalServer)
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

        string[] savepointDbs;
        lock (_trackingSync)
        {
            savepointDbs = [.. _savepointDatabases];
            _savepointDatabases.Clear();
        }

        if (_ownsSavepointDatabases)
        {
            foreach (var db in savepointDbs)
            {
                var connStr = _server.BuildConnectionString(db);
                using (var poolTarget = new NpgsqlConnection(connStr))
                {
                    NpgsqlConnection.ClearPool(poolTarget);
                }

                await DropDatabaseAsync(db, CancellationToken.None).ConfigureAwait(false);
            }
        }

        if (_ownsTemplateDatabase && _templateDatabaseName is not null)
        {
            await DropDatabaseAsync(_templateDatabaseName, CancellationToken.None).ConfigureAwait(false);
        }

        _templateDatabaseName = null;
        _cloneGate.Dispose();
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

    /// <summary>
    ///     Reuses an existing schema-hash cached template database on an external server, or creates and seeds it once
    ///     under a PostgreSQL advisory lock so concurrent processes never collide.
    /// </summary>
    /// <param name="cacheKey">The deterministic schema-and-seed cache key.</param>
    /// <param name="cancellationToken">Cancels initialization.</param>
    /// <returns>Completes when the cached template is located or created and seeded.</returns>
    private async ValueTask InitializeCachedTemplateAsync(string cacheKey, CancellationToken cancellationToken)
    {
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{DatabasePrefix}:{cacheKey}"));
        var shortHash = Convert.ToHexStringLower(hashBytes.AsSpan(0, 6));
        var templateName = $"{DatabasePrefix}_cache_{shortHash}";
        _cacheShortHash = shortHash;
        _ownsSavepointDatabases = false;

        var connection = new NpgsqlConnection(_server.MaintenanceConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            var lockCmd = new NpgsqlCommand("SELECT pg_advisory_lock(hashtext(@key))", connection);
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
                var unlockCmd = new NpgsqlCommand("SELECT pg_advisory_unlock(hashtext(@key))", connection);
                await using (unlockCmd.ConfigureAwait(false))
                {
                    unlockCmd.Parameters.AddWithValue("key", templateName);
                    await unlockCmd.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
                }
            }
        }
    }

    /// <summary>
    ///     Creates a template database, runs <see cref="SeedTemplateAsync" />, evicts its pool, and terminates backends.
    /// </summary>
    /// <param name="templateName">The template database name to create.</param>
    /// <param name="cancellationToken">Cancels creation.</param>
    /// <returns>Completes when the template database is created, seeded, and quiesced.</returns>
    private async ValueTask CreateAndSeedTemplateAsync(string templateName, CancellationToken cancellationToken)
    {
        await ExecuteOnMaintenanceAsync($"CREATE DATABASE {Quote(templateName)}", cancellationToken).ConfigureAwait(false);

        var templateConnStr = _server.BuildConnectionString(templateName);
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

    /// <summary>
    ///     Acquires a warm pooled cloned database (growing up to <see cref="MaxSavepointPoolSize" />),
    ///     opens a transaction rolled back on disposal for microsecond/low-millisecond isolation.
    /// </summary>
    /// <param name="templateName">The template database name.</param>
    /// <param name="cancellationToken">Cancels lease acquisition.</param>
    /// <returns>The savepoint lease.</returns>
    private async ValueTask<FixtureLease<TState>> LeaseSavepointAsync(string templateName, CancellationToken cancellationToken)
    {
        if (!_savepointPool.Reader.TryRead(out var dbName))
        {
            var slot = Interlocked.Increment(ref _savepointDatabaseCount);
            if (slot <= MaxSavepointPoolSize)
            {
                try
                {
                    dbName = _cacheShortHash is not null && _server.IsExternalServer
                        ? await EnsurePersistentSavepointDatabaseAsync(templateName, _cacheShortHash, slot, cancellationToken).ConfigureAwait(false)
                        : await CloneTemplateAsync(templateName, "sp", cancellationToken).ConfigureAwait(false);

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
        var connection = new NpgsqlConnection(connStr);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var state = await CreateLeaseStateAsync(
                new PostgresLeaseContext(dbName, connStr, IsolationMode.Savepoint, connection, transaction, _server.MaintenanceConnectionString),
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
            await transaction.DisposeAsync().ConfigureAwait(false);
            await connection.DisposeAsync().ConfigureAwait(false);
            _savepointPool.Writer.TryWrite(dbName);
            throw;
        }
    }

    /// <summary>
    ///     Clones an independent database from the template using PostgreSQL 18 <c>STRATEGY = FILE_COPY</c>.
    /// </summary>
    /// <param name="templateName">The template database name.</param>
    /// <param name="cancellationToken">Cancels cloning.</param>
    /// <returns>The cloned database lease.</returns>
    private async ValueTask<FixtureLease<TState>> LeaseClonedDatabaseAsync(string templateName, CancellationToken cancellationToken)
    {
        var dbName = await CloneTemplateAsync(templateName, "cl", cancellationToken).ConfigureAwait(false);
        var connStr = _server.BuildConnectionString(dbName);

        try
        {
            var state = await CreateLeaseStateAsync(
                new PostgresLeaseContext(dbName, connStr, IsolationMode.ClonedDatabase, maintenanceConnectionString: _server.MaintenanceConnectionString),
                cancellationToken).ConfigureAwait(false);

            return new FixtureLease<TState>(
                state,
                IsolationMode.ClonedDatabase,
                async () =>
                {
                    using (var poolTarget = new NpgsqlConnection(connStr))
                    {
                        NpgsqlConnection.ClearPool(poolTarget);
                    }

                    await DropDatabaseAsync(dbName, CancellationToken.None).ConfigureAwait(false);
                });
        }
        catch
        {
            await DropDatabaseAsync(dbName, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    ///     Clones an isolated database from the template for read-only checks so read connections never hold
    ///     locks against the template database during concurrent <c>FILE_COPY</c> cloning.
    /// </summary>
    /// <param name="templateName">The template database name.</param>
    /// <param name="cancellationToken">Cancels lease acquisition.</param>
    /// <returns>The read-only lease.</returns>
    private async ValueTask<FixtureLease<TState>> LeaseReadOnlyAsync(string templateName, CancellationToken cancellationToken)
    {
        var dbName = await CloneTemplateAsync(templateName, "ro", cancellationToken).ConfigureAwait(false);
        var connStr = _server.BuildConnectionString(dbName);
        var state = await CreateLeaseStateAsync(
            new PostgresLeaseContext(dbName, connStr, IsolationMode.ReadOnly, maintenanceConnectionString: _server.MaintenanceConnectionString),
            cancellationToken).ConfigureAwait(false);

        return new FixtureLease<TState>(
            state,
            IsolationMode.ReadOnly,
            async () => await DropDatabaseAsync(dbName, CancellationToken.None).ConfigureAwait(false));
    }

    /// <summary>
    ///     Reuses a persistent warm savepoint database slot on an external PostgreSQL server, cloning it
    ///     from <paramref name="templateName" /> once under an advisory lock if it does not yet exist.
    /// </summary>
    /// <param name="templateName">The cached template database name.</param>
    /// <param name="shortHash">The deterministic schema-and-seed hash.</param>
    /// <param name="slot">The 1-based savepoint pool slot index.</param>
    /// <param name="cancellationToken">Cancels initialization.</param>
    /// <returns>The persistent warm savepoint database name.</returns>
    private async ValueTask<string> EnsurePersistentSavepointDatabaseAsync(
        string templateName,
        string shortHash,
        int slot,
        CancellationToken cancellationToken)
    {
        var dbName = $"{DatabasePrefix}_sp_{shortHash}_{slot}";
        var connection = new NpgsqlConnection(_server.MaintenanceConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            var lockCmd = new NpgsqlCommand("SELECT pg_advisory_lock(hashtext(@key))", connection);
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
                var unlockCmd = new NpgsqlCommand("SELECT pg_advisory_unlock(hashtext(@key))", connection);
                await using (unlockCmd.ConfigureAwait(false))
                {
                    unlockCmd.Parameters.AddWithValue("key", dbName);
                    await unlockCmd.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
                }
            }
        }
    }

    /// <summary>
    ///     Executes <c>CREATE DATABASE ... TEMPLATE ... STRATEGY = FILE_COPY</c> with a generated name.
    /// </summary>
    /// <param name="templateName">The template database name.</param>
    /// <param name="tag">Short clone kind tag.</param>
    /// <param name="cancellationToken">Cancels cloning.</param>
    /// <returns>The newly cloned database name.</returns>
    private async ValueTask<string> CloneTemplateAsync(string templateName, string tag, CancellationToken cancellationToken)
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var dbName = $"{DatabasePrefix}_{tag}_{suffix}";
        await CloneNamedDatabaseAsync(templateName, dbName, cancellationToken).ConfigureAwait(false);
        return dbName;
    }

    /// <summary>
    ///     Executes <c>CREATE DATABASE <paramref name="databaseName" /> TEMPLATE <paramref name="templateName" /></c>
    ///     with retry on SQLSTATE 55006.
    /// </summary>
    /// <param name="templateName">The source template database name.</param>
    /// <param name="databaseName">The target cloned database name.</param>
    /// <param name="cancellationToken">Cancels cloning.</param>
    /// <returns>Completes when the clone database is created.</returns>
    private async ValueTask CloneNamedDatabaseAsync(
        string templateName,
        string databaseName,
        CancellationToken cancellationToken)
    {
        var strategyClause = _server.Options.UseFileCopyStrategy ? " STRATEGY = FILE_COPY" : string.Empty;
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

    /// <summary>
    ///     Terminates any remaining backend connections to <paramref name="databaseName" /> before cloning.
    /// </summary>
    /// <param name="databaseName">The target database name.</param>
    /// <param name="cancellationToken">Cancels termination.</param>
    /// <returns>Completes when backend termination finishes.</returns>
    private async ValueTask TerminateBackendsAsync(string databaseName, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(_server.MaintenanceConnectionString);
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

    /// <summary>
    ///     Drops a database forcefully via the maintenance database.
    /// </summary>
    /// <param name="databaseName">The database to drop.</param>
    /// <param name="cancellationToken">Cancels the drop.</param>
    /// <returns>Completes when the database is dropped.</returns>
    private ValueTask DropDatabaseAsync(string databaseName, CancellationToken cancellationToken)
    {
        return ExecuteOnMaintenanceAsync($"DROP DATABASE IF EXISTS {Quote(databaseName)} WITH (FORCE)", cancellationToken);
    }

    /// <summary>
    ///     Executes a DDL statement against the maintenance database.
    /// </summary>
    /// <param name="sql">The SQL statement.</param>
    /// <param name="cancellationToken">Cancels executing the DDL statement.</param>
    /// <returns>Completes when the DDL statement finishes.</returns>
    private async ValueTask ExecuteOnMaintenanceAsync(string sql, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(_server.MaintenanceConnectionString);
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

    /// <summary>
    ///     Quotes a PostgreSQL identifier safely.
    /// </summary>
    /// <param name="identifier">The raw identifier.</param>
    /// <returns>The double-quoted identifier.</returns>
    private static string Quote(string identifier)
    {
        return "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
