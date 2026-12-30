using Microsoft.Data.Sqlite;

namespace LiteVerify.Fixtures.Sqlite.Templates;

/// <summary>
///     Context passed to <see cref="SqliteTemplate{TState}.SeedTemplateAsync" /> to migrate and seed a SQLite template database once per session.
/// </summary>
public sealed class SqliteSeedContext
{
    /// <summary>
    ///     Creates a seed context targeting the SQLite template database.
    /// </summary>
    /// <param name="databasePath">The absolute path of the SQLite template database file.</param>
    /// <param name="connectionString">The connection string targeting the template database.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="databasePath" /> or <paramref name="connectionString" /> is
    ///     <see langword="null" />, empty, or whitespace.
    /// </exception>
    public SqliteSeedContext(string databasePath, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        DatabasePath = databasePath;
        ConnectionString = connectionString;
    }

    /// <summary>
    ///     Absolute path of the SQLite template database file.
    /// </summary>
    public string DatabasePath { get; }

    /// <summary>
    ///     Connection string targeting the template database during one-time seeding.
    /// </summary>
    public string ConnectionString { get; }

    /// <summary>
    ///     Opens a new <see cref="SqliteConnection" /> against the template database.
    /// </summary>
    /// <param name="cancellationToken">Cancels opening the SQLite connection.</param>
    /// <returns>An open SQLite connection.</returns>
    public async ValueTask<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }
}
