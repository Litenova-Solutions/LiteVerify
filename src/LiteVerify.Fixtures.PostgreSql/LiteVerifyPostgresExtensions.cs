using LiteVerify.Fixtures.PostgreSql.Host;
using LiteVerify.Fixtures.PostgreSql.Templates;

namespace LiteVerify.Fixtures.PostgreSql;

/// <summary>
///     Builder extensions wiring a shared PostgreSQL 18 server and pre-baked <see cref="PostgresTemplate{TState}" />
///     fixtures into <see cref="LiteVerifyBuilder" />.
/// </summary>
public static class LiteVerifyPostgresExtensions
{
    /// <summary>
    ///     Creates and registers a single shared <see cref="PostgresServer" /> for the verification session.
    /// </summary>
    /// <param name="builder">The verification builder.</param>
    /// <param name="options">Optional PostgreSQL host options.</param>
    /// <param name="configure">Registers <see cref="PostgresTemplate{TState}" /> fixtures bound to the shared server.</param>
    /// <returns>The same builder instance.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="builder" /> or <paramref name="configure" /> is <see langword="null" />.
    /// </exception>
    public static LiteVerifyBuilder UsePostgreSql(
        this LiteVerifyBuilder builder,
        PostgresHostOptions? options,
        Action<PostgresRegistration> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        var server = new PostgresServer(options ?? new PostgresHostOptions());
        builder.RegisterSessionResource(server);
        configure(new PostgresRegistration(builder, server));
        return builder;
    }

    /// <summary>
    ///     Creates and registers a single shared <see cref="PostgresServer" /> together with the default
    ///     <see cref="PostgresDatabaseFixture" /> exposing isolated empty databases per lease.
    /// </summary>
    /// <param name="builder">The verification builder.</param>
    /// <param name="options">Optional PostgreSQL host options.</param>
    /// <returns>The same builder instance.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="builder" /> is <see langword="null" />.
    /// </exception>
    public static LiteVerifyBuilder UsePostgreSql(
        this LiteVerifyBuilder builder,
        PostgresHostOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.UsePostgreSql(options, static registration => registration.RegisterDatabaseFixture());
    }

    /// <summary>
    ///     Fluent registration scope binding <see cref="PostgresTemplate{TState}" /> fixtures to one shared server.
    /// </summary>
    public sealed class PostgresRegistration
    {
        /// <summary>
        ///     Parent verification builder.
        /// </summary>
        private readonly LiteVerifyBuilder _builder;

        /// <summary>
        ///     Shared PostgreSQL 18 server.
        /// </summary>
        private readonly PostgresServer _server;

        /// <summary>
        ///     Creates a registration scope bound to <paramref name="builder" /> and <paramref name="server" />.
        /// </summary>
        /// <param name="builder">The parent builder.</param>
        /// <param name="server">The shared server.</param>
        internal PostgresRegistration(LiteVerifyBuilder builder, PostgresServer server)
        {
            _builder = builder;
            _server = server;
        }

        /// <summary>
        ///     Shared PostgreSQL 18 server instance.
        /// </summary>
        public PostgresServer Server => _server;

        /// <summary>
        ///     Registers a pre-baked <typeparamref name="TTemplate" /> bound to the shared server.
        /// </summary>
        /// <typeparam name="TTemplate">The concrete template fixture type.</typeparam>
        /// <typeparam name="TState">The typed state exposed to tests.</typeparam>
        /// <param name="factory">Factory creating the template over the shared server.</param>
        /// <returns>This registration scope.</returns>
        /// <exception cref="ArgumentNullException">
        ///     Thrown when <paramref name="factory" /> is <see langword="null" />.
        /// </exception>
        public PostgresRegistration RegisterTemplate<TTemplate, TState>(Func<PostgresServer, TTemplate> factory)
            where TTemplate : PostgresTemplate<TState>
        {
            ArgumentNullException.ThrowIfNull(factory);
            _builder.RegisterFixture<TTemplate, TState>(() => factory(_server));
            return this;
        }

        /// <summary>
        ///     Registers the default <see cref="PostgresDatabaseFixture" /> exposing isolated empty databases per lease.
        /// </summary>
        /// <returns>This registration scope.</returns>
        public PostgresRegistration RegisterDatabaseFixture()
        {
            return RegisterTemplate<PostgresDatabaseFixture, PostgresLeaseContext>(
                static server => new PostgresDatabaseFixture(server));
        }
    }
}
