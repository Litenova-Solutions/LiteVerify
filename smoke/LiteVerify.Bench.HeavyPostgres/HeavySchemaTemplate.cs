using System.Text;
using LiteVerify.Fixtures.PostgreSql.Host;
using LiteVerify.Fixtures.PostgreSql.Templates;
using Npgsql;

namespace LiteVerify.Bench.HeavyPostgres;

/// <summary>
///     State handle bound to a 150-table, 300-index PostgreSQL 18 benchmark database lease.
/// </summary>
public sealed class HeavySchemaState
{
    public required PostgresLeaseContext Lease { get; init; }

    public required Guid BaselineTenantId { get; init; }

    public required Guid BaselineRowId { get; init; }
}

/// <summary>
///     Creates a 150-table, 300-index PostgreSQL 18 schema (relational and JSONB tables, foreign keys,
///     unique constraints, check constraints, and B-tree/GIN indexes) once and caches it by hash.
/// </summary>
public sealed class HeavySchemaTemplate : PostgresTemplate<HeavySchemaState>
{
    public const int TableCount = 150;

    public static readonly Guid TenantId = Guid.Parse("10000000-0000-0000-0000-000000000001");

    public static readonly Guid SeededRecordId = Guid.Parse("20000000-0000-0000-0000-000000000001");

    public HeavySchemaTemplate(PostgresServer server)
        : base(server)
    {
    }

    protected override string DatabasePrefix => "hv150";

    protected override string? TemplateCacheKey => "heavy-150-tables-300-indexes-v1";

    protected override int MaxSavepointPoolSize => 8;

    protected override async ValueTask SeedTemplateAsync(PostgresSeedContext context, CancellationToken cancellationToken)
    {
        var ddl = new StringBuilder(64 * 1024);
        ddl.AppendLine(
            """
            CREATE TABLE tenants (
                id uuid PRIMARY KEY,
                slug text NOT NULL UNIQUE,
                created_at timestamptz NOT NULL DEFAULT now()
            );
            INSERT INTO tenants (id, slug) VALUES ('10000000-0000-0000-0000-000000000001', 'demo-tenant');
            """);

        for (var i = 0; i < TableCount; i++)
        {
            ddl.AppendLine(
                $$"""
                CREATE TABLE mod_entity_{{i:D3}} (
                    id uuid PRIMARY KEY,
                    tenant_id uuid NOT NULL REFERENCES tenants(id),
                    code text NOT NULL,
                    state_code text NOT NULL DEFAULT 'active',
                    amount_cents bigint NOT NULL CHECK (amount_cents >= 0),
                    version bigint NOT NULL DEFAULT 1,
                    schema_version int NOT NULL DEFAULT 1,
                    data jsonb NOT NULL DEFAULT '{}'::jsonb,
                    created_at timestamptz NOT NULL DEFAULT now(),
                    UNIQUE (tenant_id, code)
                );
                CREATE INDEX ix_mod_entity_{{i:D3}}_tenant_state ON mod_entity_{{i:D3}} (tenant_id, state_code, created_at DESC);
                CREATE INDEX ix_mod_entity_{{i:D3}}_data_gin ON mod_entity_{{i:D3}} USING gin (data);
                INSERT INTO mod_entity_{{i:D3}} (id, tenant_id, code, amount_cents, data)
                VALUES ('20000000-0000-0000-0000-000000000001', '10000000-0000-0000-0000-000000000001', 'seed-{{i:D3}}', 10000, '{"module":{{i}},"seeded":true}'::jsonb);
                """);
        }

        await using var conn = await context.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(ddl.ToString(), conn) { CommandTimeout = 120 };
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    protected override ValueTask<HeavySchemaState> CreateLeaseStateAsync(
        PostgresLeaseContext context,
        CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(new HeavySchemaState
        {
            Lease = context,
            BaselineTenantId = TenantId,
            BaselineRowId = SeededRecordId,
        });
    }
}
