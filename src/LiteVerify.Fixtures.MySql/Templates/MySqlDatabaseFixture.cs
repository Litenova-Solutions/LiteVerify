using LiteVerify.Fixtures.MySql.Host;

namespace LiteVerify.Fixtures.MySql.Templates;

/// <summary>
///     Ready-to-use MySQL database fixture exposing <see cref="MySqlLeaseContext" /> directly with no custom seeding.
/// </summary>
public sealed class MySqlDatabaseFixture : MySqlTemplate<MySqlLeaseContext>
{
    /// <summary>
    ///     Creates a database fixture bound to the shared <paramref name="server" />.
    /// </summary>
    /// <param name="server">The shared MySQL server.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="server" /> is <see langword="null" />.
    /// </exception>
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
