using Microsoft.Data.SqlClient;

namespace LiteVerify.Fixtures.SqlServer.Templates;

/// <summary>
///     Context passed to <see cref="SqlServerTemplate{TState}.SeedTemplateAsync" /> to initialize a database schema and
///     baseline rows.
/// </summary>
public sealed class SqlServerSeedContext
{
    /// <summary>
    ///     Creates a seed context targeting the database being seeded.
    /// </summary>
    /// <param name="databaseName">The database name being seeded.</param>
    /// <param name="connectionString">The connection string targeting the database.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="databaseName" /> or <paramref name="connectionString" /> is
    ///     <see langword="null" />, empty, or whitespace.
    /// </exception>
    public SqlServerSeedContext(string databaseName, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        DatabaseName = databaseName;
        ConnectionString = connectionString;
    }

    /// <summary>
    ///     Database name being seeded.
    /// </summary>
    public string DatabaseName { get; }

    /// <summary>
    ///     Connection string targeting the database during seeding.
    /// </summary>
    public string ConnectionString { get; }

    /// <summary>
    ///     Opens a new <see cref="SqlConnection" /> against the database being seeded.
    /// </summary>
    /// <param name="cancellationToken">Cancels opening the SQL Server connection.</param>
    /// <returns>An open SQL Server connection.</returns>
    public async ValueTask<SqlConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        var connection = new SqlConnection(ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
