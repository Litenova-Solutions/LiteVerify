using LiteVerify.Fixtures.PostgreSql.Host;

namespace LiteVerify.Fixtures.PostgreSql.Templates;

/// <summary>
///     Ready-to-use PostgreSQL 18 fixture exposing isolated empty databases per lease without requiring a custom
///     <see cref="PostgresTemplate{TState}" /> subclass.
/// </summary>
public sealed class PostgresDatabaseFixture : PostgresTemplate<PostgresLeaseContext>
{
    /// <summary>
    ///     Creates a database fixture bound to the shared <paramref name="server" />.
    /// </summary>
    /// <param name="server">The shared PostgreSQL 18 server.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="server" /> is <see langword="null" />.
    /// </exception>
    public PostgresDatabaseFixture(PostgresServer server)
        : base(server)
    {
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="context" /> is <see langword="null" />.
    /// </exception>
    protected override ValueTask SeedTemplateAsync(PostgresSeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="context" /> is <see langword="null" />.
    /// </exception>
    protected override ValueTask<PostgresLeaseContext> CreateLeaseStateAsync(
        PostgresLeaseContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ValueTask.FromResult(context);
    }
}
