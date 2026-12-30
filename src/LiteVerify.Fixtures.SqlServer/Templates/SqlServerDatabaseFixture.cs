using LiteVerify.Fixtures.SqlServer.Host;

namespace LiteVerify.Fixtures.SqlServer.Templates;

/// <summary>
///     Ready-to-use <see cref="SqlServerTemplate{TState}" /> exposing empty isolated databases as
///     <see cref="SqlServerLeaseContext" /> without requiring a custom subclass.
/// </summary>
public sealed class SqlServerDatabaseFixture : SqlServerTemplate<SqlServerLeaseContext>
{
    /// <summary>
    ///     Creates a database fixture bound to the shared <paramref name="server" />.
    /// </summary>
    /// <param name="server">The shared SQL Server instance.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="server" /> is <see langword="null" />.
    /// </exception>
    public SqlServerDatabaseFixture(SqlServerServer server)
        : base(server)
    {
    }

    /// <inheritdoc />
    protected override ValueTask SeedTemplateAsync(SqlServerSeedContext context, CancellationToken cancellationToken)
    {
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override ValueTask<SqlServerLeaseContext> CreateLeaseStateAsync(
        SqlServerLeaseContext context,
        CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(context);
    }
}
