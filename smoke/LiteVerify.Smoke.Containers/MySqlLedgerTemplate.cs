using System.Globalization;
using LiteVerify.Fixtures.MySql.Host;
using LiteVerify.Fixtures.MySql.Templates;
using MySqlConnector;

namespace LiteVerify.Smoke.Containers;

public sealed class MySqlLedgerState
{
    public required MySqlLeaseContext Lease { get; init; }

    public required string BaselineCode { get; init; }

    public async ValueTask<int> CountEntriesAsync(CancellationToken cancellationToken)
    {
        if (Lease.SavepointConnection is not null)
        {
            await using var cmd = new MySqlCommand(
                "SELECT COUNT(*) FROM ledger_entries;",
                Lease.SavepointConnection,
                Lease.SavepointTransaction);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
        }

        await using var conn = new MySqlConnection(Lease.ConnectionString);
        await conn.OpenAsync(cancellationToken);
        await using var clonedCmd = new MySqlCommand("SELECT COUNT(*) FROM ledger_entries;", conn);
        return Convert.ToInt32(await clonedCmd.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
    }

    public async ValueTask<int> InsertEntryAsync(string code, long amountCents, CancellationToken cancellationToken)
    {
        if (Lease.SavepointConnection is not null)
        {
            await using var cmd = new MySqlCommand(
                "INSERT INTO ledger_entries (code, amount_cents) VALUES (@code, @amount); SELECT COUNT(*) FROM ledger_entries;",
                Lease.SavepointConnection,
                Lease.SavepointTransaction);
            cmd.Parameters.AddWithValue("@code", code);
            cmd.Parameters.AddWithValue("@amount", amountCents);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
        }

        await using var conn = new MySqlConnection(Lease.ConnectionString);
        await conn.OpenAsync(cancellationToken);
        await using var clonedCmd = new MySqlCommand(
            "INSERT INTO ledger_entries (code, amount_cents) VALUES (@code, @amount); SELECT COUNT(*) FROM ledger_entries;",
            conn);
        clonedCmd.Parameters.AddWithValue("@code", code);
        clonedCmd.Parameters.AddWithValue("@amount", amountCents);
        return Convert.ToInt32(await clonedCmd.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
    }

    public async ValueTask<bool> HasBaselineEntryAsync(CancellationToken cancellationToken)
    {
        if (Lease.SavepointConnection is not null)
        {
            await using var cmd = new MySqlCommand(
                "SELECT COUNT(*) FROM ledger_entries WHERE code = @code;",
                Lease.SavepointConnection,
                Lease.SavepointTransaction);
            cmd.Parameters.AddWithValue("@code", BaselineCode);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) == 1;
        }

        await using var conn = new MySqlConnection(Lease.ConnectionString);
        await conn.OpenAsync(cancellationToken);
        await using var clonedCmd = new MySqlCommand(
            "SELECT COUNT(*) FROM ledger_entries WHERE code = @code;",
            conn);
        clonedCmd.Parameters.AddWithValue("@code", BaselineCode);
        return Convert.ToInt32(await clonedCmd.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) == 1;
    }
}

public sealed class MySqlLedgerTemplate : MySqlTemplate<MySqlLedgerState>
{
    public const string SeedCode = "BASELINE-MYSQL-001";
    public const string SeedAccountCode = "ACC-MAIN-001";

    public MySqlLedgerTemplate(MySqlHost server)
        : base(server)
    {
    }

    protected override string DatabasePrefix => "lv_mysql_smoke";

    protected override async ValueTask SeedTemplateAsync(MySqlSeedContext context, CancellationToken cancellationToken)
    {
        await using var conn = await context.OpenConnectionAsync(cancellationToken);
        await using var cmd = new MySqlCommand(
            """
            CREATE TABLE ledger_accounts (
                id INT AUTO_INCREMENT PRIMARY KEY,
                account_code VARCHAR(64) NOT NULL UNIQUE
            ) ENGINE=InnoDB;
            CREATE TABLE ledger_entries (
                id INT AUTO_INCREMENT PRIMARY KEY,
                account_id INT NULL,
                code VARCHAR(64) NOT NULL UNIQUE,
                amount_cents BIGINT NOT NULL,
                CONSTRAINT fk_ledger_entries_account
                    FOREIGN KEY (account_id) REFERENCES ledger_accounts (id)
            ) ENGINE=InnoDB;
            INSERT INTO ledger_accounts (account_code) VALUES (@accountCode);
            INSERT INTO ledger_entries (account_id, code, amount_cents)
            VALUES (LAST_INSERT_ID(), @code, 1000);
            """,
            conn);
        cmd.Parameters.AddWithValue("@accountCode", SeedAccountCode);
        cmd.Parameters.AddWithValue("@code", SeedCode);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    protected override ValueTask<MySqlLedgerState> CreateLeaseStateAsync(
        MySqlLeaseContext context,
        CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(new MySqlLedgerState
        {
            Lease = context,
            BaselineCode = SeedCode,
        });
    }
}
