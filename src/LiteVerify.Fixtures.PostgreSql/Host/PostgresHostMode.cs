namespace LiteVerify.Fixtures.PostgreSql.Host;

/// <summary>
///     Closed hierarchy describing how <see cref="PostgresServer" /> provisions its single shared PostgreSQL 18 instance.
/// </summary>
public abstract class PostgresHostMode
{
    /// <summary>
    ///     Restricts direct instantiation to the nested closed-union mode types.
    /// </summary>
    private PostgresHostMode()
    {
    }

    /// <summary>
    ///     Uses an external PostgreSQL URL when <c>LITEVERIFY_POSTGRES_URL</c> is set, otherwise starts
    ///     one shared tmpfs PostgreSQL 18 container.
    /// </summary>
    public static PostgresHostMode Auto { get; } = new AutoMode();

    /// <summary>
    ///     Connects directly to an already-running PostgreSQL server using <paramref name="connectionString" />.
    /// </summary>
    /// <param name="connectionString">The maintenance or admin connection string.</param>
    /// <returns>An external-server mode instance.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="connectionString" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public static PostgresHostMode External(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        return new ExternalMode { ConnectionString = connectionString };
    }

    /// <summary>
    ///     Starts one shared tmpfs Docker container using <paramref name="image" />.
    /// </summary>
    /// <param name="image">The PostgreSQL image tag (defaults to <c>postgres:18-alpine</c>).</param>
    /// <returns>A container mode instance.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="image" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public static PostgresHostMode Container(string image = "postgres:18-alpine")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(image);
        return new ContainerMode { Image = image };
    }

    /// <summary>
    ///     Automatic selection mode checking <c>LITEVERIFY_POSTGRES_URL</c> before starting a container.
    /// </summary>
    public sealed class AutoMode : PostgresHostMode
    {
    }

    /// <summary>
    ///     External server mode reusing a pre-started PostgreSQL server.
    /// </summary>
    public sealed class ExternalMode : PostgresHostMode
    {
        /// <summary>
        ///     Server connection string.
        /// </summary>
        public required string ConnectionString { get; init; }
    }

    /// <summary>
    ///     Managed tmpfs container mode.
    /// </summary>
    public sealed class ContainerMode : PostgresHostMode
    {
        /// <summary>
        ///     Container image tag.
        /// </summary>
        public required string Image { get; init; }
    }
}
