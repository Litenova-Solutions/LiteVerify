using LiteVerify.Fixtures.MySql.Host;

namespace LiteVerify.Fixtures.MySql.Templates;

/// <summary>
///     Ready-to-use MySQL database fixture exposing <see cref="MySqlLeaseContext" /> directly with no custom seeding.
/// </summary>
public sealed class MySqlDatabaseFixture : MySqlTemplate<MySqlLeaseContext>
{
    /// <summary>
    ///     Creates a database fixture bound to the shared <paramref name="host" />.
    /// </summary>
    /// <param name="host">The shared MySQL host.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="host" /> is <see langword="null" />.
    /// </exception>
    public MySqlDatabaseFixture(MySqlHost host)
        : base(host)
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
