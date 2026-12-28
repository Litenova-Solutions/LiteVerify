using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Fixtures;
using Microsoft.Data.Sqlite;

namespace LiteVerify.Smoke.Sqlite;

public sealed class SqliteSmokeSuite
{
    [Test]
    [UseFixture<SqliteLedgerTemplate>(Isolation = IsolationMode.Savepoint)]
    public async ValueTask SavepointIsolation_RollsBackInsertedCreditNoteA(
        FixtureLease<SqliteLedgerState> lease,
        CancellationToken cancellationToken)
    {
        var before = await lease.State.ReadTotalCreditedAsync(cancellationToken);
        Expect.That(before).IsEqualTo(0L);

        var after = await lease.State.InsertCreditNoteAsync(1250, cancellationToken);
        Expect.That(after).IsEqualTo(1250L);
    }

    [Test]
    [UseFixture<SqliteLedgerTemplate>(Isolation = IsolationMode.Savepoint)]
    public async ValueTask SavepointIsolation_RollsBackInsertedCreditNoteB(
        FixtureLease<SqliteLedgerState> lease,
        CancellationToken cancellationToken)
    {
        var before = await lease.State.ReadTotalCreditedAsync(cancellationToken);
        Expect.That(before).IsEqualTo(0L);

        var after = await lease.State.InsertCreditNoteAsync(2500, cancellationToken);
        Expect.That(after).IsEqualTo(2500L);
    }

    [Test]
    [UseFixture<SqliteLedgerTemplate>(Isolation = IsolationMode.ClonedDatabase)]
    public async ValueTask ClonedDatabase_SupportsIndependentOptimisticLockAndCleanup(
        FixtureLease<SqliteLedgerState> lease,
        CancellationToken cancellationToken)
    {
        var first = await TryBumpVersionAsync(lease.State.Lease.ConnectionString, lease.State.InvoiceId, cancellationToken);
        var second = await TryBumpVersionAsync(lease.State.Lease.ConnectionString, lease.State.InvoiceId, cancellationToken);
        Expect.That(first).IsTrue();
        Expect.That(second).IsFalse();
    }

    [Test]
    [UseFixture<SqliteLedgerTemplate>(Isolation = IsolationMode.ReadOnly)]
    public async ValueTask ReadOnlyLease_ReadsSeededInvoiceCleanly(
        FixtureLease<SqliteLedgerState> lease,
        CancellationToken cancellationToken)
    {
        var total = await lease.State.ReadTotalCreditedAsync(cancellationToken);
        Expect.That(total).IsEqualTo(0L);
    }

    private static async Task<bool> TryBumpVersionAsync(
        string connectionString,
        Guid invoiceId,
        CancellationToken cancellationToken)
    {
        await using var conn = new SqliteConnection(connectionString);
        await conn.OpenAsync(cancellationToken);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE invoices SET version = version + 1 WHERE id = @id AND version = 1;";
        cmd.Parameters.AddWithValue("@id", invoiceId.ToString("D"));
        return await cmd.ExecuteNonQueryAsync(cancellationToken) == 1;
    }
}
