using Npgsql;

namespace LiteVerify.Fixtures.PostgreSql.Templates;

/// <summary>
///     Context passed to <see cref="PostgresTemplate{TState}.SeedTemplateAsync" /> to build a pre-baked database once.
/// </summary>
public sealed class PostgresSeedContext
{
    /// <summary>
    ///     Creates a seed context targeting the template database.
    /// </summary>
    /// <param name="databaseName">The template database name.</param>
    /// <param name="connectionString">The template database connection string.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="databaseName" /> or <paramref name="connectionString" /> is
    ///     <see langword="null" />, empty, or whitespace.
    /// </exception>
    public PostgresSeedContext(string databaseName, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        DatabaseName = databaseName;
        ConnectionString = connectionString;
    }

    /// <summary>
    ///     Template database name.
    /// </summary>
    public string DatabaseName { get; }

    /// <summary>
    ///     Connection string targeting the template database during one-time seeding.
    /// </summary>
    public string ConnectionString { get; }

    /// <summary>
    ///     Opens a new <see cref="NpgsqlConnection" /> against the template database.
    /// </summary>
    /// <param name="cancellationToken">Cancels opening the PostgreSQL connection.</param>
    /// <returns>An open PostgreSQL connection.</returns>
    public async ValueTask<NpgsqlConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }
}
