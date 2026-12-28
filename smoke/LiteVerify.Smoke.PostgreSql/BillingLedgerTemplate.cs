using LiteVerify.Fixtures.PostgreSql.Host;
using LiteVerify.Fixtures.PostgreSql.Templates;
using Npgsql;

namespace LiteVerify.Smoke.PostgreSql;

public sealed class BillingLedgerState
{
    public required PostgresLeaseContext Lease { get; init; }

    public required Guid InvoiceId { get; init; }

    public required long InvoicedNetCents { get; init; }

    public async ValueTask<long> InsertCreditNoteAsync(long netCents, CancellationToken cancellationToken)
    {
        if (Lease.SavepointConnection is not null)
        {
            await using var cmd = new NpgsqlCommand(
                "INSERT INTO credit_notes (id, invoice_id, net_cents) VALUES (@id, @invoiceId, @net); SELECT COALESCE(SUM(net_cents), 0)::bigint FROM credit_notes WHERE invoice_id = @invoiceId;",
                Lease.SavepointConnection,
                Lease.SavepointTransaction);
            cmd.Parameters.AddWithValue("id", Guid.NewGuid());
            cmd.Parameters.AddWithValue("invoiceId", InvoiceId);
            cmd.Parameters.AddWithValue("net", netCents);
            return (long)(await cmd.ExecuteScalarAsync(cancellationToken))!;
        }

        await using var conn = new NpgsqlConnection(Lease.ConnectionString);
        await conn.OpenAsync(cancellationToken);
        await using var clonedCmd = new NpgsqlCommand(
            "INSERT INTO credit_notes (id, invoice_id, net_cents) VALUES (@id, @invoiceId, @net); SELECT COALESCE(SUM(net_cents), 0)::bigint FROM credit_notes WHERE invoice_id = @invoiceId;",
            conn);
        clonedCmd.Parameters.AddWithValue("id", Guid.NewGuid());
        clonedCmd.Parameters.AddWithValue("invoiceId", InvoiceId);
        clonedCmd.Parameters.AddWithValue("net", netCents);
        return (long)(await clonedCmd.ExecuteScalarAsync(cancellationToken))!;
    }

    public async ValueTask<long> ReadTotalCreditedAsync(CancellationToken cancellationToken)
    {
        if (Lease.SavepointConnection is not null)
        {
            await using var cmd = new NpgsqlCommand(
                "SELECT COALESCE(SUM(net_cents), 0)::bigint FROM credit_notes WHERE invoice_id = @invoiceId;",
                Lease.SavepointConnection,
                Lease.SavepointTransaction);
            cmd.Parameters.AddWithValue("invoiceId", InvoiceId);
            return (long)(await cmd.ExecuteScalarAsync(cancellationToken))!;
        }

        await using var conn = new NpgsqlConnection(Lease.ConnectionString);
        await conn.OpenAsync(cancellationToken);
        await using var clonedCmd = new NpgsqlCommand(
            "SELECT COALESCE(SUM(net_cents), 0)::bigint FROM credit_notes WHERE invoice_id = @invoiceId;",
            conn);
        clonedCmd.Parameters.AddWithValue("invoiceId", InvoiceId);
        return (long)(await clonedCmd.ExecuteScalarAsync(cancellationToken))!;
    }
}

public sealed class BillingLedgerTemplate : PostgresTemplate<BillingLedgerState>
{
    public static readonly Guid BaselineInvoiceId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    public BillingLedgerTemplate(PostgresServer server)
        : base(server)
    {
    }

    protected override string DatabasePrefix => "lv_billing";

    protected override async ValueTask SeedTemplateAsync(PostgresSeedContext context, CancellationToken cancellationToken)
    {
        await using var conn = await context.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(
            """
            CREATE TABLE invoices (
                id uuid PRIMARY KEY,
                net_cents bigint NOT NULL CHECK (net_cents > 0),
                version bigint NOT NULL DEFAULT 1
            );
            CREATE TABLE credit_notes (
                id uuid PRIMARY KEY,
                invoice_id uuid NOT NULL REFERENCES invoices(id),
                net_cents bigint NOT NULL CHECK (net_cents > 0)
            );
            INSERT INTO invoices (id, net_cents, version) VALUES (@id, 50000, 1);
            """,
            conn);
        cmd.Parameters.AddWithValue("id", BaselineInvoiceId);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    protected override ValueTask<BillingLedgerState> CreateLeaseStateAsync(
        PostgresLeaseContext context,
        CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(new BillingLedgerState
        {
            Lease = context,
            InvoiceId = BaselineInvoiceId,
            InvoicedNetCents = 50000,
        });
    }
}
