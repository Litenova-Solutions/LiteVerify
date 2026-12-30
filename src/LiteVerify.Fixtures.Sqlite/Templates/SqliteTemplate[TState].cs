using System.Collections.Concurrent;
using System.Data;
using System.Threading.Channels;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Sqlite.Host;
using Microsoft.Data.Sqlite;

namespace LiteVerify.Fixtures.Sqlite.Templates;

/// <summary>
///     Pre-baked real SQLite database fixture built and quiesced once per session (WAL checkpointed and closed into a clean binary snapshot),
///     then leased to tests via <c>/dev/shm</c> <see cref="IsolationMode.ClonedDatabase" /> file copies,
///     pooled <see cref="IsolationMode.Savepoint" /> transactions, or <see cref="IsolationMode.ReadOnly" /> leases.
/// </summary>
/// <remarks>
///     Override <see cref="SeedTemplateAsync" /> to create schema and baseline rows once per session, and override
///     <see cref="CreateLeaseStateAsync" /> to build the typed state exposed inside each test's
///     <see cref="FixtureLease{TState}" />. Temporary session directories and cloned files are deleted automatically
///     when the template is disposed.
/// </remarks>
/// <typeparam name="TState">The typed test state exposed inside each <see cref="FixtureLease{TState}" />.</typeparam>
public abstract class SqliteTemplate<TState> : ITestFixture<TState>
{
    /// <summary>
    ///     Template storage and cloning options.
    /// </summary>
    private readonly SqliteTemplateOptions _options;

    /// <summary>
    ///     Tracks created clone paths for cleanup on disposal.
    /// </summary>
    private readonly List<string> _trackedFiles = [];

    /// <summary>
    ///     Cached formatted connection strings keyed by database file path and read-only mode.
    /// </summary>
    private readonly ConcurrentDictionary<(string Path, bool ReadOnly), string> _connectionStrings = new();

    /// <summary>
    ///     Serializes initialization so concurrent callers initialize the template once.
    ///     Intentionally not disposed during <see cref="DisposeAsync" /> to avoid racing concurrent waiters.
    /// </summary>
    private readonly SemaphoreSlim _initGate = new(1, 1);

    /// <summary>
    ///     Synchronizes file tracking and warm savepoint pool growth.
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    ///     Bounded pool of warm cloned database file paths serving concurrent <see cref="IsolationMode.Savepoint" /> tests.
    /// </summary>
    private Channel<string>? _savepointPool;

    /// <summary>
    ///     Counts how many warm savepoint clone files have been created up to <see cref="MaxSavepointPoolSize" />.
    /// </summary>
    private int _savepointCloneCount;

    /// <summary>
    ///     Session directory holding the template and clones.
    /// </summary>
    private string? _sessionDirectory;

    /// <summary>
    ///     Path to the quiesced binary template database file.
    /// </summary>
    private string? _templatePath;

    /// <summary>
    ///     Whether disposal has run.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Creates a SQLite template fixture configured by <paramref name="options" />.
    /// </summary>
    /// <param name="options">Optional SQLite template options.</param>
    protected SqliteTemplate(SqliteTemplateOptions? options = null)
    {
        _options = options ?? new SqliteTemplateOptions();
    }

    /// <summary>
    ///     Short filename prefix used when naming template and cloned SQLite files.
    /// </summary>
    protected virtual string DatabasePrefix => "lv";

    /// <summary>
    ///     Maximum number of warm pooled database files serving concurrent <see cref="IsolationMode.Savepoint" /> tests.
    /// </summary>
    protected virtual int MaxSavepointPoolSize => Math.Clamp(Environment.ProcessorCount, 2, 8);

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this template has already been disposed.
    /// </exception>
    public async ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (Volatile.Read(ref _templatePath) is not null)
        {
            return;
        }

        await _initGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            if (_templatePath is not null)
            {
                return;
            }

            var poolCapacity = Math.Max(1, MaxSavepointPoolSize);
            _savepointPool = Channel.CreateBounded<string>(new BoundedChannelOptions(poolCapacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
            });

            var sessionDir = _options.ResolveSessionDirectory();
            var templatePath = Path.Combine(sessionDir, $"{DatabasePrefix}_tpl.db");
            var seedConnString = BuildConnectionString(templatePath, readOnly: false);

            try
            {
                await SeedTemplateAsync(new SqliteSeedContext(templatePath, seedConnString), cancellationToken).ConfigureAwait(false);
                await QuiesceTemplateAsync(seedConnString, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                ClearPoolAndDeleteFiles(templatePath);
                TryDeleteDirectory(sessionDir);
                throw;
            }

            _sessionDirectory = sessionDir;
            Volatile.Write(ref _templatePath, templatePath);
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
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="InitializeAsync" /> has not completed yet.
    /// </exception>
    public async ValueTask<FixtureLease<TState>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        var templatePath = _templatePath
            ?? throw new InvalidOperationException("SqliteTemplate has not been initialized.");

        return isolation switch
        {
            IsolationMode.Savepoint => await LeaseSavepointAsync(templatePath, cancellationToken).ConfigureAwait(false),
            IsolationMode.ClonedDatabase => await LeaseClonedDatabaseAsync(templatePath, cancellationToken).ConfigureAwait(false),
            IsolationMode.ReadOnly => await LeaseReadOnlyAsync(templatePath, cancellationToken).ConfigureAwait(false),
            _ => await LeaseClonedDatabaseAsync(templatePath, cancellationToken).ConfigureAwait(false),
        };
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return ValueTask.CompletedTask;
        }

        _savepointPool?.Writer.TryComplete();

        string[] files;
        lock (_sync)
        {
            files = [.. _trackedFiles];
            _trackedFiles.Clear();
        }

        foreach (var path in files)
        {
            ClearPoolAndDeleteFiles(path);
        }

        var templatePath = Interlocked.Exchange(ref _templatePath, null);
        if (templatePath is not null)
        {
            ClearPoolAndDeleteFiles(templatePath);
        }

        var sessionDirectory = Interlocked.Exchange(ref _sessionDirectory, null);
        if (sessionDirectory is not null)
        {
            TryDeleteDirectory(sessionDirectory);
        }

        _connectionStrings.Clear();

        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    /// <summary>
    ///     Creates schema and seeds baseline data once on the template database.
    /// </summary>
    /// <param name="context">The template seed context.</param>
    /// <param name="cancellationToken">Cancels seeding during template creation.</param>
    /// <returns>Completes when schema creation and baseline seeding finish.</returns>
    protected abstract ValueTask SeedTemplateAsync(SqliteSeedContext context, CancellationToken cancellationToken);

    /// <summary>
    ///     Creates the typed test state bound to an isolated SQLite lease.
    /// </summary>
    /// <param name="context">The lease database and optional transaction context.</param>
    /// <param name="cancellationToken">Cancels state creation.</param>
    /// <returns>The typed state instance exposed to the test.</returns>
    protected abstract ValueTask<TState> CreateLeaseStateAsync(SqliteLeaseContext context, CancellationToken cancellationToken);

    /// <summary>
    ///     Flushes any WAL journal frames back into the main database file and switches back to DELETE mode so
    ///     <see cref="File.Copy(string, string, bool)" /> copies a 100% consistent standalone snapshot.
    /// </summary>
    /// <param name="connectionString">The template connection string.</param>
    /// <param name="cancellationToken">Cancels quiescing.</param>
    /// <returns>Completes when WAL frames are checkpointed and the template is switched back to DELETE mode.</returns>
    private static async ValueTask QuiesceTemplateAsync(string connectionString, CancellationToken cancellationToken)
    {
        var conn = new SqliteConnection(connectionString);
        await using (conn.ConfigureAwait(false))
        {
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE); PRAGMA journal_mode = DELETE;";
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            await conn.CloseAsync().ConfigureAwait(false);
            SqliteConnection.ClearPool(conn);
        }
    }

    /// <summary>
    ///     Applies WAL journal settings to a newly cloned database when <see cref="SqliteTemplateOptions.EnableWalOnClones" /> is enabled.
    /// </summary>
    /// <param name="connectionString">The cloned database connection string.</param>
    /// <param name="cancellationToken">Cancels pragma execution.</param>
    /// <returns>Completes when WAL configuration finishes or is skipped.</returns>
    private async ValueTask ConfigureWalIfEnabledAsync(string connectionString, CancellationToken cancellationToken)
    {
        if (!_options.EnableWalOnClones)
        {
            return;
        }

        var conn = new SqliteConnection(connectionString);
        await using (conn.ConfigureAwait(false))
        {
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL; PRAGMA foreign_keys = ON;";
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Leases a fresh isolated SQLite file cloned directly from the quiesced template binary.
    /// </summary>
    /// <param name="templatePath">The quiesced template file path.</param>
    /// <param name="cancellationToken">Cancels leasing.</param>
    /// <returns>A fixture lease owning the cloned database file.</returns>
    private async ValueTask<FixtureLease<TState>> LeaseClonedDatabaseAsync(string templatePath, CancellationToken cancellationToken)
    {
        var clonePath = CreateCloneFile(templatePath, "clone");
        var connString = BuildConnectionString(clonePath, readOnly: false);

        try
        {
            await ConfigureWalIfEnabledAsync(connString, cancellationToken).ConfigureAwait(false);
            var leaseContext = new SqliteLeaseContext(clonePath, connString, IsolationMode.ClonedDatabase);
            var state = await CreateLeaseStateAsync(leaseContext, cancellationToken).ConfigureAwait(false);
            return new FixtureLease<TState>(
                state,
                IsolationMode.ClonedDatabase,
                () =>
                {
                    ClearPoolAndDeleteFiles(clonePath);
                    return ValueTask.CompletedTask;
                });
        }
        catch
        {
            ClearPoolAndDeleteFiles(clonePath);
            throw;
        }
    }

    /// <summary>
    ///     Leases a pooled warm cloned database with an open <c>BEGIN IMMEDIATE</c> transaction rolled back on lease disposal.
    /// </summary>
    /// <param name="templatePath">The quiesced template file path.</param>
    /// <param name="cancellationToken">Cancels leasing.</param>
    /// <returns>A fixture lease holding the savepoint transaction.</returns>
    private async ValueTask<FixtureLease<TState>> LeaseSavepointAsync(string templatePath, CancellationToken cancellationToken)
    {
        var savepointPool = _savepointPool
            ?? throw new InvalidOperationException("SqliteTemplate has not been initialized.");

        var dbPath = await AcquireSavepointCloneAsync(templatePath, savepointPool, cancellationToken).ConfigureAwait(false);
        var connString = BuildConnectionString(dbPath, readOnly: false);
        var connection = new SqliteConnection(connString);
        SqliteTransaction? transaction = null;

        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            transaction = connection.BeginTransaction(IsolationLevel.Serializable, deferred: false);
            var leaseContext = new SqliteLeaseContext(dbPath, connString, IsolationMode.Savepoint, connection, transaction);
            var state = await CreateLeaseStateAsync(leaseContext, cancellationToken).ConfigureAwait(false);

            return new FixtureLease<TState>(
                state,
                IsolationMode.Savepoint,
                async () =>
                {
                    try
                    {
                        await transaction.RollbackAsync().ConfigureAwait(false);
                    }
                    catch (SqliteException)
                    {
                        // Ignore rollback failures on broken connections.
                    }
                    finally
                    {
                        await transaction.DisposeAsync().ConfigureAwait(false);
                        await connection.DisposeAsync().ConfigureAwait(false);
                        savepointPool.Writer.TryWrite(dbPath);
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
            savepointPool.Writer.TryWrite(dbPath);
            throw;
        }
    }

    /// <summary>
    ///     Leases direct read-only access to the quiesced template file.
    /// </summary>
    /// <param name="templatePath">The quiesced template file path.</param>
    /// <param name="cancellationToken">Cancels leasing.</param>
    /// <returns>A read-only fixture lease.</returns>
    private async ValueTask<FixtureLease<TState>> LeaseReadOnlyAsync(string templatePath, CancellationToken cancellationToken)
    {
        var connString = BuildConnectionString(templatePath, readOnly: true);
        var leaseContext = new SqliteLeaseContext(templatePath, connString, IsolationMode.ReadOnly);
        var state = await CreateLeaseStateAsync(leaseContext, cancellationToken).ConfigureAwait(false);
        return new FixtureLease<TState>(state, IsolationMode.ReadOnly, static () => ValueTask.CompletedTask);
    }

    /// <summary>
    ///     Acquires a warm savepoint clone from the channel, creating up to <see cref="MaxSavepointPoolSize" /> clones lazily.
    /// </summary>
    /// <param name="templatePath">The quiesced template file path.</param>
    /// <param name="savepointPool">The initialized bounded savepoint pool channel.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>The leased warm clone path.</returns>
    private async ValueTask<string> AcquireSavepointCloneAsync(
        string templatePath,
        Channel<string> savepointPool,
        CancellationToken cancellationToken)
    {
        if (savepointPool.Reader.TryRead(out var pooled))
        {
            return pooled;
        }

        var shouldCreate = false;
        lock (_sync)
        {
            if (_savepointCloneCount < MaxSavepointPoolSize)
            {
                _savepointCloneCount++;
                shouldCreate = true;
            }
        }

        if (shouldCreate)
        {
            var clonePath = CreateCloneFile(templatePath, "sp");
            try
            {
                await ConfigureWalIfEnabledAsync(BuildConnectionString(clonePath, readOnly: false), cancellationToken).ConfigureAwait(false);
                return clonePath;
            }
            catch
            {
                ClearPoolAndDeleteFiles(clonePath);
                lock (_sync)
                {
                    _savepointCloneCount--;
                }

                throw;
            }
        }

        return await savepointPool.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Copies the quiesced binary template to a unique clone file inside the session directory.
    /// </summary>
    /// <param name="templatePath">The source template path.</param>
    /// <param name="kind">The clone kind tag (<c>clone</c> or <c>sp</c>).</param>
    /// <returns>The created clone file path.</returns>
    private string CreateCloneFile(string templatePath, string kind)
    {
        var dir = _sessionDirectory ?? Path.GetDirectoryName(templatePath)!;
        var clonePath = Path.Combine(dir, $"{DatabasePrefix}_{kind}_{Guid.NewGuid():N}.db");
        File.Copy(templatePath, clonePath, overwrite: true);

        lock (_sync)
        {
            _trackedFiles.Add(clonePath);
        }

        return clonePath;
    }

    /// <summary>
    ///     Builds a canonical <see cref="SqliteConnectionStringBuilder" /> string targeting <paramref name="path" />.
    /// </summary>
    /// <param name="path">The database file path.</param>
    /// <param name="readOnly">Whether to open in read-only mode.</param>
    /// <returns>The connection string.</returns>
    private string BuildConnectionString(string path, bool readOnly) =>
        _connectionStrings.GetOrAdd(
            (path, readOnly),
            key => new SqliteConnectionStringBuilder
            {
                DataSource = key.Path,
                Mode = key.ReadOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
                Cache = _options.CacheMode,
            }.ToString());

    /// <summary>
    ///     Clears any read-write and read-only pooled connections for <paramref name="dbPath" /> and deletes the main,
    ///     WAL, and SHM files.
    /// </summary>
    /// <param name="dbPath">The SQLite database path.</param>
    private void ClearPoolAndDeleteFiles(string dbPath)
    {
        ClearPool(dbPath, readOnly: false);
        ClearPool(dbPath, readOnly: true);

        TryDeleteFile(dbPath);
        TryDeleteFile($"{dbPath}-wal");
        TryDeleteFile($"{dbPath}-shm");
    }

    /// <summary>
    ///     Clears the <see cref="SqliteConnection" /> pool associated with <paramref name="dbPath" /> and access mode.
    /// </summary>
    /// <param name="dbPath">The SQLite database path.</param>
    /// <param name="readOnly">Whether to clear the read-only or read-write connection pool.</param>
    private void ClearPool(string dbPath, bool readOnly)
    {
        try
        {
            using var conn = new SqliteConnection(BuildConnectionString(dbPath, readOnly));
            SqliteConnection.ClearPool(conn);
        }
        catch (SqliteException)
        {
            // Ignore cleanup errors.
        }
    }

    /// <summary>
    ///     Deletes a file if present, ignoring transient OS cleanup failures.
    /// </summary>
    /// <param name="path">The path to delete.</param>
    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // Ignore cleanup races.
        }
    }

    /// <summary>
    ///     Deletes the session directory if empty or removable.
    /// </summary>
    /// <param name="directory">The session directory path.</param>
    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Ignore cleanup races.
        }
    }
}
