using LiteVerify.Fixtures.SqlServer.Host;

namespace LiteVerify.Fixtures.SqlServer.Templates;

/// <summary>
///     Ready-to-use <see cref="SqlServerTemplate{TState}" /> exposing empty isolated databases as
///     <see cref="SqlServerLeaseContext" /> without requiring a custom subclass.
/// </summary>
public sealed class SqlServerDatabaseFixture : SqlServerTemplate<SqlServerLeaseContext>
{
    /// <summary>
    ///     Creates a database fixture bound to the shared <paramref name="host" />.
    /// </summary>
    /// <param name="host">The shared SQL Server host.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="host" /> is <see langword="null" />.
    /// </exception>
    public SqlServerDatabaseFixture(SqlServerHost host)
        : base(host)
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
