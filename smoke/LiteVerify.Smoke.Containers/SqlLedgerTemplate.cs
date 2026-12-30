using LiteVerify.Fixtures.SqlServer.Host;
using LiteVerify.Fixtures.SqlServer.Templates;
using Microsoft.Data.SqlClient;

namespace LiteVerify.Smoke.Containers;

public sealed class SqlLedgerState
{
    public required SqlServerLeaseContext Lease { get; init; }

    public required string BaselineCode { get; init; }

    public async ValueTask<int> CountEntriesAsync(CancellationToken cancellationToken)
    {
        if (Lease.SavepointConnection is not null)
        {
            await using var cmd = new SqlCommand(
                "SELECT COUNT(*) FROM ledger_entries;",
                Lease.SavepointConnection,
                Lease.SavepointTransaction);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        }

        await using var conn = new SqlConnection(Lease.ConnectionString);
        await conn.OpenAsync(cancellationToken);
        await using var clonedCmd = new SqlCommand("SELECT COUNT(*) FROM ledger_entries;", conn);
        return Convert.ToInt32(await clonedCmd.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    public async ValueTask<int> InsertEntryAsync(string code, long amountCents, CancellationToken cancellationToken)
    {
        if (Lease.SavepointConnection is not null)
        {
            await using var cmd = new SqlCommand(
                "INSERT INTO ledger_entries (code, amount_cents) VALUES (@code, @amount); SELECT COUNT(*) FROM ledger_entries;",
                Lease.SavepointConnection,
                Lease.SavepointTransaction);
            cmd.Parameters.AddWithValue("@code", code);
            cmd.Parameters.AddWithValue("@amount", amountCents);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        }

        await using var conn = new SqlConnection(Lease.ConnectionString);
        await conn.OpenAsync(cancellationToken);
        await using var clonedCmd = new SqlCommand(
            "INSERT INTO ledger_entries (code, amount_cents) VALUES (@code, @amount); SELECT COUNT(*) FROM ledger_entries;",
            conn);
        clonedCmd.Parameters.AddWithValue("@code", code);
        clonedCmd.Parameters.AddWithValue("@amount", amountCents);
        return Convert.ToInt32(await clonedCmd.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    public async ValueTask<bool> HasBaselineEntryAsync(CancellationToken cancellationToken)
    {
        if (Lease.SavepointConnection is not null)
        {
            await using var cmd = new SqlCommand(
                "SELECT COUNT(*) FROM ledger_entries WHERE code = @code;",
                Lease.SavepointConnection,
                Lease.SavepointTransaction);
            cmd.Parameters.AddWithValue("@code", BaselineCode);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture) == 1;
        }

        await using var conn = new SqlConnection(Lease.ConnectionString);
        await conn.OpenAsync(cancellationToken);
        await using var clonedCmd = new SqlCommand(
            "SELECT COUNT(*) FROM ledger_entries WHERE code = @code;",
            conn);
        clonedCmd.Parameters.AddWithValue("@code", BaselineCode);
        return Convert.ToInt32(await clonedCmd.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture) == 1;
    }
}

public sealed class SqlLedgerTemplate : SqlServerTemplate<SqlLedgerState>
{
    public const string SeedCode = "BASELINE-SQL-001";

    public SqlLedgerTemplate(SqlServerServer server)
        : base(server)
    {
    }

    protected override string DatabasePrefix => "lv_sql_smoke";

    protected override async ValueTask SeedTemplateAsync(SqlServerSeedContext context, CancellationToken cancellationToken)
    {
        await using var conn = await context.OpenConnectionAsync(cancellationToken);
        await using var cmd = new SqlCommand(
            """
            CREATE TABLE ledger_entries (
                id INT IDENTITY(1,1) PRIMARY KEY,
                code NVARCHAR(64) NOT NULL UNIQUE,
                amount_cents BIGINT NOT NULL
            );
            INSERT INTO ledger_entries (code, amount_cents) VALUES (@code, 1000);
            """,
            conn);
        cmd.Parameters.AddWithValue("@code", SeedCode);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    protected override ValueTask<SqlLedgerState> CreateLeaseStateAsync(
        SqlServerLeaseContext context,
        CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(new SqlLedgerState
        {
            Lease = context,
            BaselineCode = SeedCode,
        });
    }
}
