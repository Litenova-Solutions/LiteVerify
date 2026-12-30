using LiteVerify.Fixtures.MySql.Host;

namespace LiteVerify.Fixtures.MySql.Templates;

/// <summary>
///     Ready-to-use MySQL database fixture exposing <see cref="MySqlLeaseContext" /> directly with no custom seeding.
/// </summary>
public sealed class MySqlDatabaseFixture : MySqlTemplate<MySqlLeaseContext>
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="MySqlDatabaseFixture" /> class.
    /// </summary>
    /// <param name="server">The shared MySQL server.</param>
    public MySqlDatabaseFixture(MySqlServer server)
        : base(server)
    {
    }

    /// <inheritdoc />
    protected override ValueTask SeedTemplateAsync(MySqlSeedContext context, CancellationToken cancellationToken)
    {
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override ValueTask<MySqlLeaseContext> CreateLeaseStateAsync(
        MySqlLeaseContext context,
        CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(context);
    }
}
