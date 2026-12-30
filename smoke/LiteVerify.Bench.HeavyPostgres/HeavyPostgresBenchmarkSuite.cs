using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Concurrency;
using LiteVerify.Abstractions.Fixtures;
using Npgsql;

namespace LiteVerify.Bench.HeavyPostgres;

/// <summary>
///     120-test PostgreSQL 18 stress suite against a 150-table, 300-index database:
///     100 Savepoint-isolated transactional checks + 20 ClonedDatabase (STRATEGY = FILE_COPY) 4-way concurrency races.
/// </summary>
[Tag("postgres")]
public sealed class HeavyPostgresBenchmarkSuite
{
    [Test]
    [Tag("savepoint")]
    [Case(0)]
    [Case(1)]
    [Case(2)]
    [Case(3)]
    [Case(4)]
    [Case(5)]
    [Case(6)]
    [Case(7)]
    [Case(8)]
    [Case(9)]
    [Case(10)]
    [Case(11)]
    [Case(12)]
    [Case(13)]
    [Case(14)]
    [Case(15)]
    [Case(16)]
    [Case(17)]
    [Case(18)]
    [Case(19)]
    [Case(20)]
    [Case(21)]
    [Case(22)]
    [Case(23)]
    [Case(24)]
    [Case(25)]
    [Case(26)]
    [Case(27)]
    [Case(28)]
    [Case(29)]
    [Case(30)]
    [Case(31)]
    [Case(32)]
    [Case(33)]
    [Case(34)]
    [Case(35)]
    [Case(36)]
    [Case(37)]
    [Case(38)]
    [Case(39)]
    [Case(40)]
    [Case(41)]
    [Case(42)]
    [Case(43)]
    [Case(44)]
    [Case(45)]
    [Case(46)]
    [Case(47)]
    [Case(48)]
    [Case(49)]
    [Case(50)]
    [Case(51)]
    [Case(52)]
    [Case(53)]
    [Case(54)]
    [Case(55)]
    [Case(56)]
    [Case(57)]
    [Case(58)]
    [Case(59)]
    [Case(60)]
    [Case(61)]
    [Case(62)]
    [Case(63)]
    [Case(64)]
    [Case(65)]
    [Case(66)]
    [Case(67)]
    [Case(68)]
    [Case(69)]
    [Case(70)]
    [Case(71)]
    [Case(72)]
    [Case(73)]
    [Case(74)]
    [Case(75)]
    [Case(76)]
    [Case(77)]
    [Case(78)]
    [Case(79)]
    [Case(80)]
    [Case(81)]
    [Case(82)]
    [Case(83)]
    [Case(84)]
    [Case(85)]
    [Case(86)]
    [Case(87)]
    [Case(88)]
    [Case(89)]
    [Case(90)]
    [Case(91)]
    [Case(92)]
    [Case(93)]
    [Case(94)]
    [Case(95)]
    [Case(96)]
    [Case(97)]
    [Case(98)]
    [Case(99)]
    [UseFixture<HeavySchemaTemplate>(Isolation = IsolationMode.Savepoint)]
    public async ValueTask SavepointWriteAndRead_On150TableSchema_IsolatesCleanly(
        int tableIndex,
        FixtureLease<HeavySchemaState> lease,
        CancellationToken cancellationToken)
    {
        var table = $"mod_entity_{tableIndex:D3}";
        var conn = lease.State.Lease.SavepointConnection!;
        var tx = lease.State.Lease.SavepointTransaction;

        // 1. Insert new row with real FK + UNIQUE + JSONB + CHECK constraints.
        await using (var insert = new NpgsqlCommand(
            $"INSERT INTO {table} (id, tenant_id, code, amount_cents, data) VALUES (@id, @tenant, @code, @amount, '{{\"case\":{tableIndex}}}'::jsonb);",
            conn,
            tx))
        {
            insert.Parameters.AddWithValue("id", Guid.NewGuid());
            insert.Parameters.AddWithValue("tenant", lease.State.BaselineTenantId);
            insert.Parameters.AddWithValue("code", $"case-row-{tableIndex}");
            insert.Parameters.AddWithValue("amount", 2500L + tableIndex);
            var inserted = await insert.ExecuteNonQueryAsync(cancellationToken);
            Expect.That(inserted).IsEqualTo(1);
        }

        // 2. Update baseline row with optimistic version check + joined tenant verification.
        await using (var update = new NpgsqlCommand(
            $"UPDATE {table} SET version = version + 1, amount_cents = amount_cents + 100 WHERE id = @id AND version = 1;",
            conn,
            tx))
        {
            update.Parameters.AddWithValue("id", lease.State.BaselineRowId);
            var updated = await update.ExecuteNonQueryAsync(cancellationToken);
            Expect.That(updated).IsEqualTo(1);
        }

        await using (var countCmd = new NpgsqlCommand(
            $"SELECT COUNT(*)::int FROM {table} e JOIN tenants t ON t.id = e.tenant_id WHERE t.slug = 'demo-tenant';",
            conn,
            tx))
        {
            var count = (int)(await countCmd.ExecuteScalarAsync(cancellationToken))!;
            Expect.That(count).IsEqualTo(2);
        }
    }

    [Test]
    [Tag("cloned")]
    [Tag("concurrency")]
    [Case(0)]
    [Case(1)]
    [Case(2)]
    [Case(3)]
    [Case(4)]
    [Case(5)]
    [Case(6)]
    [Case(7)]
    [Case(8)]
    [Case(9)]
    [Case(10)]
    [Case(11)]
    [Case(12)]
    [Case(13)]
    [Case(14)]
    [Case(15)]
    [Case(16)]
    [Case(17)]
    [Case(18)]
    [Case(19)]
    [UseFixture<HeavySchemaTemplate>(Isolation = IsolationMode.ClonedDatabase)]
    public async ValueTask ClonedDatabase150Tables_FourWayOptimisticLockRace_HasSingleWinner(
        int tableIndex,
        FixtureLease<HeavySchemaState> lease,
        CancellationToken cancellationToken)
    {
        var table = $"mod_entity_{tableIndex:D3}";
        var connStr = lease.State.Lease.ConnectionString;
        var rowId = lease.State.BaselineRowId;

        var results = await Verify.RaceAsync(
            4,
            (_, ct) => TryBumpVersionAsync(connStr, table, rowId, ct),
            cancellationToken);

        var winners = results.Count(ok => ok);
        Expect.That(winners).IsEqualTo(1);
    }

    private static async ValueTask<bool> TryBumpVersionAsync(
        string connectionString,
        string table,
        Guid rowId,
        CancellationToken cancellationToken)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(
            $"UPDATE {table} SET version = version + 1 WHERE id = @id AND version = 1;",
            conn);
        cmd.Parameters.AddWithValue("id", rowId);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) == 1;
    }
}
