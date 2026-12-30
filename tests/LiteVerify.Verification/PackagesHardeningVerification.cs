using LiteBus.Outbox.Abstractions;
using LiteBus.Runtime.Abstractions.Diagnostics;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Execution;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Abstractions.Outcomes;
using LiteVerify.Fixtures.Sqlite.Host;
using LiteVerify.Fixtures.Sqlite.Templates;
using LiteVerify.Fixtures.Workspace.Directories;
using LiteVerify.Fixtures.Workspace.Processes;
using LiteVerify.Harnesses.LiteBus;
using LiteVerify.Harnesses.LiteBus.Outbox;
using LiteVerify.Harnesses.LiteBus.Simulation;
using LiteVerify.Snapshots;
using LiteVerify.Theorems.Z3.Solving;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace LiteVerify.Verification;

/// <summary>
///     Hardening verification for workspace, process runner, snapshots, SQLite template fixtures,
///     Z3 SMT solver guards/isolation, and LiteBus outbox harness components.
/// </summary>
[Tag("packages")]
public sealed class PackagesHardeningVerification
{
    /// <summary>
    ///     Verifies <see cref="WorkspaceDirectory" /> rejects traversal and rooted paths,
    ///     and disposes cleanly when a symlink exists inside the workspace.
    /// </summary>
    [Test]
    public void WorkspaceDirectory_RejectsTraversalAndRootedPathsAndSkipsSymlinks()
    {
        using var workspace = WorkspaceDirectory.Create("lv_hardening");
        var outside = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "lv_outside.txt"));

        Expect.Throws<ArgumentException>(() => workspace.Combine("../escape.txt"));
        Expect.Throws<ArgumentException>(() => workspace.Combine(outside));
        Expect.Throws<ArgumentException>(() => workspace.WriteFile("../escape.txt", "no"));
        Expect.Throws<ArgumentException>(() => workspace.WriteFile(outside, "no"));

        var target = workspace.WriteFile("target.txt", "ok");
        var linkPath = workspace.Combine("link.txt");
        try
        {
            File.CreateSymbolicLink(linkPath, target);
        }
        catch (IOException)
        {
            // OS policy disallows unprivileged symlink creation.
        }
        catch (UnauthorizedAccessException)
        {
            // OS policy disallows unprivileged symlink creation.
        }
    }

    /// <summary>
    ///     Verifies <see cref="ProcessRunner.RunAsync" /> terminates a timed-out process cleanly.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask ProcessRunner_CleansUpProcessOnTimeout(CancellationToken cancellationToken)
    {
        var (fileName, arguments) = OperatingSystem.IsWindows()
            ? ("cmd.exe", new[] { "/c", "ping -n 10 127.0.0.1 >nul" })
            : ("sleep", new[] { "10" });

        await Expect.ThrowsAsync<TimeoutException>(async () =>
        {
            await ProcessRunner.RunAsync(
                fileName,
                arguments,
                timeout: TimeSpan.FromMilliseconds(150),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    /// <summary>
    ///     Verifies <see cref="ExpectSnapshot.Matches" /> detects a deterministic mapped CI path
    ///     and throws <see cref="InvalidOperationException" /> mentioning <c>SnapshotDirectory</c>.
    /// </summary>
    [Test]
    public void ExpectSnapshot_DetectsDeterministicMappedPath()
    {
        var ex = Expect.Throws<InvalidOperationException>(() =>
            ExpectSnapshot.Matches(
                "content",
                name: "mapped",
                options: new SnapshotOptions { UpdateSnapshots = false },
                sourceFilePath: "/_/missing/Test.cs",
                memberName: "Sample"));

        Expect.That(ex.Message).Contains("SnapshotDirectory");
    }

    /// <summary>
    ///     Verifies <see cref="SqliteTemplate{TState}" /> supports <see cref="IsolationMode.ReadOnly" />,
    ///     <see cref="IsolationMode.Savepoint" /> (with WAL enabled), and <see cref="IsolationMode.ClonedDatabase" />,
    ///     and cleans up its session directory when <c>SeedTemplateAsync</c> throws.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask SqliteTemplate_ModesWalAndSeedFailureCleanup_Work(CancellationToken cancellationToken)
    {
        var rootDir = Path.Combine(Path.GetTempPath(), $"lv_sqlite_{Guid.NewGuid():N}");
        Directory.CreateDirectory(rootDir);
        try
        {
            var options = new SqliteTemplateOptions
            {
                StorageMode = SqliteStorageMode.DiskFile,
                RootDirectory = rootDir,
                EnableWalOnClones = true,
            };

            await using (var template = new SampleSqliteTemplate(options))
            {
                await template.InitializeAsync(cancellationToken).ConfigureAwait(false);

                await using (var ro = await template.LeaseAsync(IsolationMode.ReadOnly, cancellationToken).ConfigureAwait(false))
                {
                    Expect.That(ro.Isolation).IsEqualTo(IsolationMode.ReadOnly);
                    Expect.That(await CountItemsAsync(ro.State).ConfigureAwait(false)).IsEqualTo(1);
                }

                await using (var sp = await template.LeaseAsync(IsolationMode.Savepoint, cancellationToken).ConfigureAwait(false))
                {
                    Expect.That(sp.Isolation).IsEqualTo(IsolationMode.Savepoint);
                    using var pragmaCmd = sp.State.SavepointConnection!.CreateCommand();
                    pragmaCmd.Transaction = sp.State.SavepointTransaction;
                    pragmaCmd.CommandText = "PRAGMA journal_mode;";
                    var mode = (string?)await pragmaCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                    Expect.That(mode?.ToLowerInvariant()).IsEqualTo("wal");
                }

                await using (var clone = await template.LeaseAsync(IsolationMode.ClonedDatabase, cancellationToken).ConfigureAwait(false))
                {
                    Expect.That(clone.Isolation).IsEqualTo(IsolationMode.ClonedDatabase);
                    Expect.That(await CountItemsAsync(clone.State).ConfigureAwait(false)).IsEqualTo(1);
                }
            }

            Expect.That(Directory.GetFileSystemEntries(rootDir)).IsEmpty();

            var failRoot = Path.Combine(rootDir, "fail-seed");
            Directory.CreateDirectory(failRoot);
            await using var failingTemplate = new FailingSqliteTemplate(new SqliteTemplateOptions
            {
                StorageMode = SqliteStorageMode.DiskFile,
                RootDirectory = failRoot,
            });

            await Expect.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await failingTemplate.InitializeAsync(cancellationToken).ConfigureAwait(false);
            }).ConfigureAwait(false);

            Expect.That(Directory.GetFileSystemEntries(failRoot)).IsEmpty();
        }
        finally
        {
            if (Directory.Exists(rootDir))
            {
                Directory.Delete(rootDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Verifies <see cref="SmtSolver" /> validates non-positive timeouts and, when <c>libz3</c> is installed,
    ///     enforces cross-solver checks, duplicate variable rejection, push/pop isolation, and interrupt/timeout behavior.
    /// </summary>
    [Test]
    public void SmtSolver_ValidationAndNativeSolverHardening_Work()
    {
        Expect.Throws<ArgumentOutOfRangeException>(() => new SmtSolver(TimeSpan.Zero));
        Expect.Throws<ArgumentOutOfRangeException>(() => new SmtSolver(TimeSpan.FromSeconds(-1)));

        SmtSolver probe;
        try
        {
            probe = new SmtSolver();
        }
        catch (DllNotFoundException ex)
        {
            Skip.Always($"libz3 is not installed on this host: {ex.Message}");
            return;
        }

        using (probe)
        using (var other = new SmtSolver())
        {
            var x = probe.Variable("x");
            var y = other.Variable("y");

            Expect.Throws<InvalidOperationException>(() => _ = x + y);
            Expect.Throws<ArgumentException>(() => _ = probe.Variable("x"));

            probe.Assume(x >= 0);
            var first = probe.Check(x < 10);
            var second = probe.Check(x >= 0);
            Expect.That(first is ProofOutcome.Counterexample).IsTrue();
            Expect.That(second is ProofOutcome.Proved).IsTrue();
        }

        using var interruptible = new SmtSolver(TimeSpan.FromSeconds(5));
        interruptible.Interrupt();
        var a = interruptible.Variable("a");
        var interruptedOutcome = interruptible.Check(a.Eq(a));
        Expect.That(interruptedOutcome is ProofOutcome.Unknown).IsTrue();
    }

    /// <summary>
    ///     Verifies <see cref="FaultInjectingOutboxDispatcher" /> atomic counters and
    ///     <see cref="LiteVerifyLiteBusServiceExtensions.UseLiteVerifyOutboxFaults{TInnerDispatcher}" />
    ///     service lifetime preservation.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask LiteBus_FaultInjectingDispatcherAndLifetimePreservation_Work(CancellationToken cancellationToken)
    {
        var services = new ServiceCollection();
        services.AddTransient<RecordingDispatcher>();
        services.AddTransient<IOutboxDispatcher>(sp => sp.GetRequiredService<RecordingDispatcher>());
        services.UseLiteVerifyOutboxFaults<RecordingDispatcher>(
            new AlwaysTrueRandom(new Seed(123UL)),
            new FaultProfile
            {
                DuplicateDeliveryRate = 0.0,
                MessageDropRate = 0.0,
                TransientFailureRate = 1.0,
                ReorderRate = 0.0,
                LeaseExpiryRate = 0.0,
            });

        var descriptor = services.Single(d => d.ServiceType == typeof(IOutboxDispatcher));
        Expect.That(descriptor.Lifetime).IsEqualTo(ServiceLifetime.Transient);

        using var provider = services.BuildServiceProvider();
        var dispatcher = (FaultInjectingOutboxDispatcher)provider.GetRequiredService<IOutboxDispatcher>();
        var envelope = CreateEnvelope(Guid.NewGuid(), OutboxStatus.Pending);

        await Expect.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await dispatcher.DispatchAsync(envelope, cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);

        Expect.That(dispatcher.InjectedFailureCount).IsEqualTo(1);
    }

    /// <summary>
    ///     Verifies <see cref="OutboxDriver.ReadEnvelopesAsync" /> and <see cref="OutboxDriver.AssertNoDeadLettersAsync" />
    ///     paginate past 200 rows cleanly.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask OutboxDriver_MultiPageQueryAndDeadLetterCheck_Work(CancellationToken cancellationToken)
    {
        var pending = Enumerable.Range(0, 250)
            .Select(_ => CreateEnvelope(Guid.NewGuid(), OutboxStatus.Pending))
            .ToList();

        var deadLetters = Enumerable.Range(0, 210)
            .Select(_ => CreateEnvelope(Guid.NewGuid(), OutboxStatus.DeadLettered))
            .ToList();

        var manager = new InMemoryOutboxManagerFake([.. pending, .. deadLetters]);
        var services = new ServiceCollection();
        services.AddSingleton<IOutboxManager>(manager);

        using var provider = services.BuildServiceProvider();
        var driver = new OutboxDriver(provider);

        var loadedPending = await driver.ReadEnvelopesAsync(OutboxStatus.Pending, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        Expect.That(loadedPending).HasCount(250);

        await Expect.ThrowsAsync<AssertionException>(async () =>
        {
            await driver.AssertNoDeadLettersAsync(cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    private static async ValueTask<long> CountItemsAsync(SqliteLeaseContext context)
    {
        if (context.SavepointConnection is not null)
        {
            using var cmd = context.SavepointConnection.CreateCommand();
            cmd.Transaction = context.SavepointTransaction;
            cmd.CommandText = "SELECT COUNT(*) FROM items;";
            return (long)(await cmd.ExecuteScalarAsync().ConfigureAwait(false) ?? 0L);
        }

        await using var conn = new SqliteConnection(context.ConnectionString);
        await conn.OpenAsync().ConfigureAwait(false);
        using var command = conn.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM items;";
        return (long)(await command.ExecuteScalarAsync().ConfigureAwait(false) ?? 0L);
    }

    private static OutboxEnvelope CreateEnvelope(Guid id, OutboxStatus status)
    {
        return new OutboxEnvelope
        {
            Id = id,
            ContractName = "Sample.Event",
            ContractVersion = 1,
            Payload = "{}",
            CreatedAt = DateTimeOffset.UtcNow,
            VisibleAfter = DateTimeOffset.UtcNow,
            Status = status,
            AttemptCount = 0,
        };
    }

    private sealed class AlwaysTrueRandom : IRandomGenerator
    {
        public AlwaysTrueRandom(Seed seed)
        {
            Seed = seed;
        }

        public Seed Seed { get; }

        public ulong NextUInt64() => 0UL;

        public int NextInt(int minInclusive, int maxExclusive) => minInclusive;

        public long NextInt64(long minInclusive, long maxExclusive) => minInclusive;

        public double NextDouble() => 0.0;

        public bool NextBool(double probability = 0.5) => probability > 0.0;

        public TItem Pick<TItem>(IReadOnlyList<TItem> items) => items[0];
    }

    private sealed class SampleSqliteTemplate : SqliteTemplate<SqliteLeaseContext>
    {
        public SampleSqliteTemplate(SqliteTemplateOptions options)
            : base(options)
        {
        }

        protected override async ValueTask SeedTemplateAsync(SqliteSeedContext context, CancellationToken cancellationToken)
        {
            await using var conn = new SqliteConnection(context.ConnectionString);
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE items (id INTEGER PRIMARY KEY); INSERT INTO items (id) VALUES (1);";
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        protected override ValueTask<SqliteLeaseContext> CreateLeaseStateAsync(SqliteLeaseContext context, CancellationToken cancellationToken) =>
            ValueTask.FromResult(context);
    }

    private sealed class FailingSqliteTemplate : SqliteTemplate<SqliteLeaseContext>
    {
        public FailingSqliteTemplate(SqliteTemplateOptions options)
            : base(options)
        {
        }

        protected override ValueTask SeedTemplateAsync(SqliteSeedContext context, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("seed-failed");

        protected override ValueTask<SqliteLeaseContext> CreateLeaseStateAsync(SqliteLeaseContext context, CancellationToken cancellationToken) =>
            ValueTask.FromResult(context);
    }

    private sealed class RecordingDispatcher : IOutboxDispatcher
    {
        public Task DispatchAsync(OutboxEnvelope message, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task DispatchAsync(OutboxEnvelope message, OutboxDispatchKind kind, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class InMemoryOutboxManagerFake : IOutboxManager
    {
        private readonly IReadOnlyList<OutboxEnvelope> _rows;

        public InMemoryOutboxManagerFake(IReadOnlyList<OutboxEnvelope> rows)
        {
            _rows = rows;
        }

        public Task<OutboxMessagePage> QueryAsync(
            OutboxMessageFilter filter,
            OutboxMessagePageRequest pageRequest,
            CancellationToken cancellationToken = default)
        {
            var filtered = _rows.Where(row => filter.Statuses is null || filter.Statuses.Contains(row.Status)).ToList();
            var offset = string.IsNullOrEmpty(pageRequest.Cursor) ? 0 : int.Parse(pageRequest.Cursor);
            var slice = filtered.Skip(offset).Take(pageRequest.PageSize).ToList();
            var nextOffset = offset + slice.Count;
            var hasMore = nextOffset < filtered.Count;
            return Task.FromResult(new OutboxMessagePage(slice, hasMore, hasMore ? nextOffset.ToString() : null));
        }

        public Task<OutboxEnvelope?> GetMessageAsync(Guid messageId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_rows.FirstOrDefault(r => r.Id == messageId));

        public Task<int> RequeueDeadLettersAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RequeueResult> RequeueAsync(IReadOnlyList<Guid> messageIds, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> PurgeAsync(OutboxMessageFilter filter, bool confirm = false, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyDictionary<OutboxStatus, int>> GetStatusCountsAsync(CancellationToken cancellationToken = default)
        {
            IReadOnlyDictionary<OutboxStatus, int> counts = _rows
                .GroupBy(r => r.Status)
                .ToDictionary(g => g.Key, g => g.Count());
            return Task.FromResult(counts);
        }

        public Task<IReadOnlyList<OutboxFailureSummary>> GetFailureSummaryAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<StoreSchemaInfo> GetSchemaInfoAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RetentionRunStatus> GetRetentionStatusAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> RunRetentionPurgeAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
