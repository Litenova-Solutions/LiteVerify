using LiteVerify.Fixtures.MySql.Host;
using LiteVerify.Fixtures.MySql.Templates;

namespace LiteVerify.Fixtures.MySql;

/// <summary>
///     Builder extensions wiring a shared MySQL host and <see cref="MySqlTemplate{TState}" /> fixtures into
///     <see cref="LiteVerifyBuilder" />.
/// </summary>
public static class LiteVerifyMySqlExtensions
{
    /// <summary>
    ///     Creates and registers a single shared <see cref="MySqlHost" /> for the verification session and invokes
    ///     <paramref name="configure" /> to register fixtures bound to it.
    /// </summary>
    /// <param name="builder">The verification builder.</param>
    /// <param name="options">Optional MySQL host options.</param>
    /// <param name="configure">Registers <see cref="MySqlTemplate{TState}" /> fixtures bound to the shared host.</param>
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

        var host = new MySqlHost(options ?? new MySqlHostOptions());
        builder.RegisterSessionResource(host);
        configure(new MySqlRegistration(builder, host));
        return builder;
    }

    /// <summary>
    ///     Creates and registers a single shared <see cref="MySqlHost" /> together with the default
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
        ArgumentNullException.ThrowIfNull(builder);
        return builder.UseMySql(options, static registration => registration.RegisterDatabaseFixture());
    }

    /// <summary>
    ///     Fluent registration scope binding <see cref="MySqlTemplate{TState}" /> fixtures to one shared host.
    /// </summary>
    public sealed class MySqlRegistration
    {
        private readonly LiteVerifyBuilder _builder;

        private readonly MySqlHost _host;

        internal MySqlRegistration(LiteVerifyBuilder builder, MySqlHost host)
        {
            _builder = builder;
            _host = host;
        }

        /// <summary>
        ///     Shared MySQL host instance.
        /// </summary>
        public MySqlHost Host => _host;

        /// <summary>
        ///     Registers a <typeparamref name="TTemplate" /> bound to the shared host.
        /// </summary>
        /// <typeparam name="TTemplate">The concrete template fixture type.</typeparam>
        /// <typeparam name="TState">The typed state exposed to tests.</typeparam>
        /// <param name="factory">Factory creating the template over the shared host.</param>
        /// <returns>This registration scope.</returns>
        /// <exception cref="ArgumentNullException">
        ///     Thrown when <paramref name="factory" /> is <see langword="null" />.
        /// </exception>
        public MySqlRegistration RegisterTemplate<TTemplate, TState>(Func<MySqlHost, TTemplate> factory)
            where TTemplate : MySqlTemplate<TState>
        {
            ArgumentNullException.ThrowIfNull(factory);
            _builder.RegisterFixture<TTemplate, TState>(() => factory(_host));
            return this;
        }

        /// <summary>
        ///     Registers the default <see cref="MySqlDatabaseFixture" /> bound to the shared host.
        /// </summary>
        /// <returns>This registration scope.</returns>
        public MySqlRegistration RegisterDatabaseFixture()
        {
            return RegisterTemplate<MySqlDatabaseFixture, MySqlLeaseContext>(
                static host => new MySqlDatabaseFixture(host));
        }
    }
}
