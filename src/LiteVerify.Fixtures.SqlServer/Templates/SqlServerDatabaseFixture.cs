using LiteVerify.Fixtures.SqlServer.Host;

namespace LiteVerify.Fixtures.SqlServer.Templates;

/// <summary>
///     Ready-to-use <see cref="SqlServerTemplate{TState}" /> exposing empty isolated databases as
///     <see cref="SqlServerLeaseContext" /> without requiring a custom subclass.
/// </summary>
public sealed class SqlServerDatabaseFixture : SqlServerTemplate<SqlServerLeaseContext>
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="SqlServerDatabaseFixture" /> class.
    /// </summary>
    /// <param name="server">The shared SQL Server instance.</param>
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
