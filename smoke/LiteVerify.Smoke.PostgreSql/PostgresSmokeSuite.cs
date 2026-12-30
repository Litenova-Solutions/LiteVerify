using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.PostgreSql.Templates;
using Npgsql;

namespace LiteVerify.Smoke.PostgreSql;

public sealed class PostgresSmokeSuite
{
    [Test]
    [UseFixture<BillingLedgerTemplate>(Isolation = IsolationMode.Savepoint)]
    public async ValueTask SavepointIsolation_RollsBackInsertedCreditNoteA(
        FixtureLease<BillingLedgerState> lease,
        CancellationToken cancellationToken)
    {
        var before = await lease.State.ReadTotalCreditedAsync(cancellationToken);
        Expect.That(before).IsEqualTo(0L);

        var after = await lease.State.InsertCreditNoteAsync(1250, cancellationToken);
        Expect.That(after).IsEqualTo(1250L);
    }

    [Test]
    [UseFixture<BillingLedgerTemplate>(Isolation = IsolationMode.Savepoint)]
    public async ValueTask SavepointIsolation_RollsBackInsertedCreditNoteB(
        FixtureLease<BillingLedgerState> lease,
        CancellationToken cancellationToken)
    {
        var before = await lease.State.ReadTotalCreditedAsync(cancellationToken);
        Expect.That(before).IsEqualTo(0L);

        var after = await lease.State.InsertCreditNoteAsync(2500, cancellationToken);
        Expect.That(after).IsEqualTo(2500L);
    }

    [Test]
    [UseFixture<BillingLedgerTemplate>(Isolation = IsolationMode.ClonedDatabase)]
    public async ValueTask ClonedDatabase_SupportsIndependentConcurrentOptimisticLocks(
        FixtureLease<BillingLedgerState> lease,
        CancellationToken cancellationToken)
    {
        var results = await Task.WhenAll(
            TryBumpVersionAsync(lease.State.Lease.ConnectionString, lease.State.InvoiceId, cancellationToken),
            TryBumpVersionAsync(lease.State.Lease.ConnectionString, lease.State.InvoiceId, cancellationToken));

        var winners = results.Count(updated => updated);
        Expect.That(winners).IsEqualTo(1);
    }

    [Test]
    [UseFixture<BillingLedgerTemplate>(Isolation = IsolationMode.ReadOnly)]
    public async ValueTask ReadOnlyIsolation_SharesSeededDatabaseAcrossLeases(
        FixtureLease<BillingLedgerState> lease,
        CancellationToken cancellationToken)
    {
        var total = await lease.State.ReadTotalCreditedAsync(cancellationToken);
        Expect.That(total).IsEqualTo(0L);
    }

    [Test]
    [UseFixture<PostgresDatabaseFixture>(Isolation = IsolationMode.ClonedDatabase)]
    public async ValueTask DatabaseFixture_ProvidesEmptyIsolatedDatabaseAndMaintenanceString(
        FixtureLease<PostgresLeaseContext> lease,
        CancellationToken cancellationToken)
    {
        Expect.That(lease.State.DatabaseName).IsNotNullOrWhiteSpace();
        Expect.That(lease.State.MaintenanceConnectionString).IsNotNullOrWhiteSpace();

        await using var conn = new NpgsqlConnection(lease.State.ConnectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand("SELECT current_database();", conn);
        var currentDb = (string)(await cmd.ExecuteScalarAsync(cancellationToken))!;
        Expect.That(currentDb).IsEqualTo(lease.State.DatabaseName);
    }

    private static async Task<bool> TryBumpVersionAsync(
        string connectionString,
        Guid invoiceId,
        CancellationToken cancellationToken)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(
            "UPDATE invoices SET version = version + 1 WHERE id = @id AND version = 1;",
            conn);
        cmd.Parameters.AddWithValue("id", invoiceId);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) == 1;
    }
}
