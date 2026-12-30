using System.Globalization;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.MySql.Templates;
using MySqlConnector;

namespace LiteVerify.Smoke.Containers;

[Tag("mysql")]
public sealed class MySqlSmokeSuite
{
    [Test]
    [UseFixture<MySqlLedgerTemplate>(Isolation = IsolationMode.Savepoint)]
    public async ValueTask SavepointIsolation_RollsBackInsertA(
        FixtureLease<MySqlLedgerState> lease,
        CancellationToken cancellationToken)
    {
        var before = await lease.State.CountEntriesAsync(cancellationToken);
        Expect.That(before).IsEqualTo(1);

        var after = await lease.State.InsertEntryAsync("SP-A", 250, cancellationToken);
        Expect.That(after).IsEqualTo(2);
    }

    [Test]
    [UseFixture<MySqlLedgerTemplate>(Isolation = IsolationMode.Savepoint)]
    public async ValueTask SavepointIsolation_RollsBackInsertB(
        FixtureLease<MySqlLedgerState> lease,
        CancellationToken cancellationToken)
    {
        var before = await lease.State.CountEntriesAsync(cancellationToken);
        Expect.That(before).IsEqualTo(1);

        var after = await lease.State.InsertEntryAsync("SP-B", 500, cancellationToken);
        Expect.That(after).IsEqualTo(2);
    }

    [Test]
    [UseFixture<MySqlLedgerTemplate>(Isolation = IsolationMode.ClonedDatabase)]
    public async ValueTask ClonedDatabase_SupportsIndependentConnectionAndMutation(
        FixtureLease<MySqlLedgerState> lease,
        CancellationToken cancellationToken)
    {
        await using var connA = new MySqlConnection(lease.State.Lease.ConnectionString);
        await using var connB = new MySqlConnection(lease.State.Lease.ConnectionString);
        await Task.WhenAll(connA.OpenAsync(cancellationToken), connB.OpenAsync(cancellationToken));

        await using (var insertCmd = new MySqlCommand(
            "INSERT INTO ledger_entries (code, amount_cents) VALUES ('CLONE-A', 750);",
            connA))
        {
            var affected = await insertCmd.ExecuteNonQueryAsync(cancellationToken);
            Expect.That(affected).IsEqualTo(1);
        }

        await using var countCmd = new MySqlCommand("SELECT COUNT(*) FROM ledger_entries;", connB);
        var count = Convert.ToInt32(await countCmd.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
        Expect.That(count).IsEqualTo(2);
    }

    [Test]
    [UseFixture<MySqlLedgerTemplate>(Isolation = IsolationMode.ReadOnly)]
    public async ValueTask ReadOnly_ExposesSeededBaselineRow(
        FixtureLease<MySqlLedgerState> lease,
        CancellationToken cancellationToken)
    {
        var hasBaseline = await lease.State.HasBaselineEntryAsync(cancellationToken);
        Expect.That(hasBaseline).IsTrue();

        var count = await lease.State.CountEntriesAsync(cancellationToken);
        Expect.That(count).IsEqualTo(1);
    }

    [Test]
    [UseFixture<MySqlDatabaseFixture>(Isolation = IsolationMode.ClonedDatabase)]
    public async ValueTask DatabaseFixture_CreatesEmptyDatabaseSupportingDdlInsertAndQuery(
        FixtureLease<MySqlLeaseContext> lease,
        CancellationToken cancellationToken)
    {
        await using var conn = new MySqlConnection(lease.State.ConnectionString);
        await conn.OpenAsync(cancellationToken);

        await using (var ddlCmd = new MySqlCommand(
            "CREATE TABLE smoke_items (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(64) NOT NULL) ENGINE=InnoDB;",
            conn))
        {
            await ddlCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var insertCmd = new MySqlCommand(
            "INSERT INTO smoke_items (name) VALUES (@name);",
            conn))
        {
            insertCmd.Parameters.AddWithValue("@name", "mysql-ready");
            var inserted = await insertCmd.ExecuteNonQueryAsync(cancellationToken);
            Expect.That(inserted).IsEqualTo(1);
        }

        await using var queryCmd = new MySqlCommand("SELECT name FROM smoke_items;", conn);
        var name = (string?)await queryCmd.ExecuteScalarAsync(cancellationToken);
        Expect.That(name).IsEqualTo("mysql-ready");
    }
}
