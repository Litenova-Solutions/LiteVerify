using LiteVerify.Fixtures.MySql.Host;
using LiteVerify.Fixtures.MySql.Templates;

namespace LiteVerify.Fixtures.MySql;

/// <summary>
///     Builder extensions wiring a shared MySQL server and <see cref="MySqlTemplate{TState}" /> fixtures into
///     <see cref="LiteVerifyBuilder" />.
/// </summary>
public static class LiteVerifyMySqlExtensions
{
    /// <summary>
    ///     Creates and registers a single shared <see cref="MySqlServer" /> for the verification session and invokes
    ///     <paramref name="configure" /> to register fixtures bound to it.
    /// </summary>
    /// <param name="builder">The verification builder.</param>
    /// <param name="options">Optional MySQL host options.</param>
    /// <param name="configure">Registers <see cref="MySqlTemplate{TState}" /> fixtures bound to the shared server.</param>
    /// <returns>The same builder instance.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="builder" /> or <paramref name="configure" /> is <see langword="null" />.
    /// </exception>
    public static LiteVerifyBuilder UseMySql(
        this LiteVerifyBuilder builder,
        MySqlHostOptions? options,
        Action<MySqlRegistration> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        var server = new MySqlServer(options ?? new MySqlHostOptions());
        builder.RegisterSessionResource(server);
        configure(new MySqlRegistration(builder, server));
        return builder;
    }

    /// <summary>
    ///     Creates and registers a single shared <see cref="MySqlServer" /> together with the default
    ///     <see cref="MySqlDatabaseFixture" />.
    /// </summary>
    /// <param name="builder">The verification builder.</param>
    /// <param name="options">Optional MySQL host options.</param>
    /// <returns>The same builder instance.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="builder" /> is <see langword="null" />.
    /// </exception>
    public static LiteVerifyBuilder UseMySql(
        this LiteVerifyBuilder builder,
        MySqlHostOptions? options = null)
    {
        return builder.UseMySql(options, static registration => registration.RegisterDatabaseFixture());
    }

    /// <summary>
    ///     Fluent registration scope binding <see cref="MySqlTemplate{TState}" /> fixtures to one shared server.
    /// </summary>
    public sealed class MySqlRegistration
    {
        /// <summary>
        ///     Parent verification builder.
        /// </summary>
        private readonly LiteVerifyBuilder _builder;

        /// <summary>
        ///     Shared MySQL server.
        /// </summary>
        private readonly MySqlServer _server;

        /// <summary>
        ///     Creates a registration scope bound to <paramref name="builder" /> and <paramref name="server" />.
        /// </summary>
        /// <param name="builder">The parent builder.</param>
        /// <param name="server">The shared server.</param>
        internal MySqlRegistration(LiteVerifyBuilder builder, MySqlServer server)
        {
            _builder = builder;
            _server = server;
        }

        /// <summary>
        ///     Shared MySQL server instance.
        /// </summary>
        public MySqlServer Server => _server;

        /// <summary>
        ///     Registers a <typeparamref name="TTemplate" /> bound to the shared server.
        /// </summary>
        /// <typeparam name="TTemplate">The concrete template fixture type.</typeparam>
        /// <typeparam name="TState">The typed state exposed to tests.</typeparam>
        /// <param name="factory">Factory creating the template over the shared server.</param>
        /// <returns>This registration scope.</returns>
        /// <exception cref="ArgumentNullException">
        ///     Thrown when <paramref name="factory" /> is <see langword="null" />.
        /// </exception>
        public MySqlRegistration RegisterTemplate<TTemplate, TState>(Func<MySqlServer, TTemplate> factory)
            where TTemplate : MySqlTemplate<TState>
        {
            ArgumentNullException.ThrowIfNull(factory);
            _builder.RegisterFixture<TTemplate, TState>(() => factory(_server));
            return this;
        }

        /// <summary>
        ///     Registers the default <see cref="MySqlDatabaseFixture" /> bound to the shared server.
        /// </summary>
        /// <returns>This registration scope.</returns>
        public MySqlRegistration RegisterDatabaseFixture()
        {
            return RegisterTemplate<MySqlDatabaseFixture, MySqlLeaseContext>(
                static server => new MySqlDatabaseFixture(server));
        }
    }
}
