using LiteVerify.Fixtures.Sqlite.Host;
using LiteVerify.Fixtures.Sqlite.Templates;
using Microsoft.Data.Sqlite;

namespace LiteVerify.Smoke.Sqlite;

public sealed class SqliteLedgerState
{
    public SqliteLedgerState(SqliteLeaseContext lease, Guid invoiceId)
    {
        Lease = lease;
        InvoiceId = invoiceId;
    }

    public SqliteLeaseContext Lease { get; }

    public Guid InvoiceId { get; }

    public async ValueTask<long> ReadTotalCreditedAsync(CancellationToken cancellationToken)
    {
        if (Lease.SavepointConnection is not null)
        {
            using var cmd = Lease.SavepointConnection.CreateCommand();
            cmd.Transaction = Lease.SavepointTransaction;
            cmd.CommandText = "SELECT COALESCE(SUM(amount_cents), 0) FROM credit_notes WHERE invoice_id = @id;";
            cmd.Parameters.AddWithValue("@id", InvoiceId.ToString("D"));
            return Convert.ToInt64(await cmd.ExecuteScalarAsync(cancellationToken));
        }

        await using var conn = new SqliteConnection(Lease.ConnectionString);
        await conn.OpenAsync(cancellationToken);
        using var readCmd = conn.CreateCommand();
        readCmd.CommandText = "SELECT COALESCE(SUM(amount_cents), 0) FROM credit_notes WHERE invoice_id = @id;";
        readCmd.Parameters.AddWithValue("@id", InvoiceId.ToString("D"));
        return Convert.ToInt64(await readCmd.ExecuteScalarAsync(cancellationToken));
    }

    public async ValueTask<long> InsertCreditNoteAsync(long cents, CancellationToken cancellationToken)
    {
        var conn = Lease.SavepointConnection ?? throw new InvalidOperationException("Expected savepoint connection.");
        using var cmd = conn.CreateCommand();
        cmd.Transaction = Lease.SavepointTransaction;
        cmd.CommandText = "INSERT INTO credit_notes (id, invoice_id, amount_cents) VALUES (@id, @inv, @amt);";
        cmd.Parameters.AddWithValue("@id", Guid.NewGuid().ToString("D"));
        cmd.Parameters.AddWithValue("@inv", InvoiceId.ToString("D"));
        cmd.Parameters.AddWithValue("@amt", cents);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
        return await ReadTotalCreditedAsync(cancellationToken);
    }
}

public sealed class SqliteLedgerTemplate : SqliteTemplate<SqliteLedgerState>
{
    private static readonly Guid SeededInvoiceId = Guid.Parse("01960000-0000-7000-8000-000000000042");

    public SqliteLedgerTemplate(SqliteTemplateOptions options)
        : base(options)
    {
    }

    protected override string DatabasePrefix => "lv_smoke";

    protected override async ValueTask SeedTemplateAsync(SqliteSeedContext context, CancellationToken cancellationToken)
    {
        await using var conn = await context.OpenConnectionAsync(cancellationToken);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE invoices (
                id TEXT NOT NULL PRIMARY KEY,
                version INTEGER NOT NULL
            ) STRICT;
            CREATE TABLE credit_notes (
                id TEXT NOT NULL PRIMARY KEY,
                invoice_id TEXT NOT NULL,
                amount_cents INTEGER NOT NULL
            ) STRICT;
            INSERT INTO invoices (id, version) VALUES (@id, 1);
            """;
        cmd.Parameters.AddWithValue("@id", SeededInvoiceId.ToString("D"));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    protected override ValueTask<SqliteLedgerState> CreateLeaseStateAsync(
        SqliteLeaseContext context,
        CancellationToken cancellationToken) =>
        ValueTask.FromResult(new SqliteLedgerState(context, SeededInvoiceId));
}
