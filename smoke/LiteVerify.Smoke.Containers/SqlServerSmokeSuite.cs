using System.Globalization;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.SqlServer.Templates;
using Microsoft.Data.SqlClient;

namespace LiteVerify.Smoke.Containers;

[Tag("sqlserver")]
public sealed class SqlServerSmokeSuite
{
    [Test]
    [UseFixture<SqlLedgerTemplate>(Isolation = IsolationMode.Savepoint)]
    public async ValueTask SavepointIsolation_RollsBackInsertA(
        FixtureLease<SqlLedgerState> lease,
        CancellationToken cancellationToken)
    {
        var before = await lease.State.CountEntriesAsync(cancellationToken);
        Expect.That(before).IsEqualTo(1);

        var after = await lease.State.InsertEntryAsync("SP-A", 250, cancellationToken);
        Expect.That(after).IsEqualTo(2);
    }

    [Test]
    [UseFixture<SqlLedgerTemplate>(Isolation = IsolationMode.Savepoint)]
    public async ValueTask SavepointIsolation_RollsBackInsertB(
        FixtureLease<SqlLedgerState> lease,
        CancellationToken cancellationToken)
    {
        var before = await lease.State.CountEntriesAsync(cancellationToken);
        Expect.That(before).IsEqualTo(1);

        var after = await lease.State.InsertEntryAsync("SP-B", 500, cancellationToken);
        Expect.That(after).IsEqualTo(2);
    }

    [Test]
    [UseFixture<SqlLedgerTemplate>(Isolation = IsolationMode.ClonedDatabase)]
    public async ValueTask ClonedDatabase_SupportsConcurrentConnectionsAndIsolatedMutation(
        FixtureLease<SqlLedgerState> lease,
        CancellationToken cancellationToken)
    {
        await using var connA = new SqlConnection(lease.State.Lease.ConnectionString);
        await using var connB = new SqlConnection(lease.State.Lease.ConnectionString);
        await Task.WhenAll(connA.OpenAsync(cancellationToken), connB.OpenAsync(cancellationToken));

        await using (var baselineCmd = new SqlCommand(
            "SELECT COUNT(*) FROM ledger_entries WHERE code = @code;",
            connA))
        {
            baselineCmd.Parameters.AddWithValue("@code", SqlLedgerTemplate.SeedCode);
            var baselineCount = Convert.ToInt32(await baselineCmd.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
            Expect.That(baselineCount).IsEqualTo(1);
        }

        await using (var insertCmd = new SqlCommand(
            "INSERT INTO ledger_entries (code, amount_cents) VALUES ('CLONE-A', 750);",
            connA))
        {
            var affected = await insertCmd.ExecuteNonQueryAsync(cancellationToken);
            Expect.That(affected).IsEqualTo(1);
        }

        await using var countCmd = new SqlCommand("SELECT COUNT(*) FROM ledger_entries;", connB);
        var count = Convert.ToInt32(await countCmd.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
        Expect.That(count).IsEqualTo(2);
    }

    [Test]
    [UseFixture<SqlLedgerTemplate>(Isolation = IsolationMode.ReadOnly)]
    public async ValueTask ReadOnly_ExposesSeededBaselineRow(
        FixtureLease<SqlLedgerState> lease,
        CancellationToken cancellationToken)
    {
        var hasBaseline = await lease.State.HasBaselineEntryAsync(cancellationToken);
        Expect.That(hasBaseline).IsTrue();

        var count = await lease.State.CountEntriesAsync(cancellationToken);
        Expect.That(count).IsEqualTo(1);
    }

    [Test]
    [UseFixture<SqlServerDatabaseFixture>(Isolation = IsolationMode.ClonedDatabase)]
    public async ValueTask DatabaseFixture_CreatesEmptyDatabaseSupportingDdlInsertAndQuery(
        FixtureLease<SqlServerLeaseContext> lease,
        CancellationToken cancellationToken)
    {
        await using var conn = new SqlConnection(lease.State.ConnectionString);
        await conn.OpenAsync(cancellationToken);

        await using (var ddlCmd = new SqlCommand(
            "CREATE TABLE smoke_items (id INT IDENTITY(1,1) PRIMARY KEY, name NVARCHAR(64) NOT NULL);",
            conn))
        {
            await ddlCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var insertCmd = new SqlCommand(
            "INSERT INTO smoke_items (name) VALUES (@name);",
            conn))
        {
            insertCmd.Parameters.AddWithValue("@name", "sqlserver-ready");
            var inserted = await insertCmd.ExecuteNonQueryAsync(cancellationToken);
            Expect.That(inserted).IsEqualTo(1);
        }

        await using var queryCmd = new SqlCommand("SELECT name FROM smoke_items;", conn);
        var name = (string?)await queryCmd.ExecuteScalarAsync(cancellationToken);
        Expect.That(name).IsEqualTo("sqlserver-ready");
    }
}
