using LiteVerify.Fixtures.PostgreSql.Host;
using LiteVerify.Fixtures.PostgreSql.Templates;

namespace LiteVerify.Fixtures.PostgreSql;

/// <summary>
///     Builder extensions wiring a shared PostgreSQL 18 host and pre-baked <see cref="PostgresTemplate{TState}" />
///     fixtures into <see cref="LiteVerifyBuilder" />.
/// </summary>
public static class LiteVerifyPostgresExtensions
{
    /// <summary>
    ///     Creates and registers a single shared <see cref="PostgresHost" /> for the verification session.
    /// </summary>
    /// <param name="builder">The verification builder.</param>
    /// <param name="options">Optional PostgreSQL host options.</param>
    /// <param name="configure">Registers <see cref="PostgresTemplate{TState}" /> fixtures bound to the shared host.</param>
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

        var host = new PostgresHost(options ?? new PostgresHostOptions());
        builder.RegisterSessionResource(host);
        configure(new PostgresRegistration(builder, host));
        return builder;
    }

    /// <summary>
    ///     Creates and registers a single shared <see cref="PostgresHost" /> together with the default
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
    ///     Fluent registration scope binding <see cref="PostgresTemplate{TState}" /> fixtures to one shared host.
    /// </summary>
    public sealed class PostgresRegistration
    {
        private readonly LiteVerifyBuilder _builder;

        private readonly PostgresHost _host;

        internal PostgresRegistration(LiteVerifyBuilder builder, PostgresHost host)
        {
            _builder = builder;
            _host = host;
        }

        /// <summary>
        ///     Shared PostgreSQL 18 host instance.
        /// </summary>
        public PostgresHost Host => _host;

        /// <summary>
        ///     Registers a pre-baked <typeparamref name="TTemplate" /> bound to the shared host.
        /// </summary>
        /// <typeparam name="TTemplate">The concrete template fixture type.</typeparam>
        /// <typeparam name="TState">The typed state exposed to tests.</typeparam>
        /// <param name="factory">Factory creating the template over the shared host.</param>
        /// <returns>This registration scope.</returns>
        /// <exception cref="ArgumentNullException">
        ///     Thrown when <paramref name="factory" /> is <see langword="null" />.
        /// </exception>
        public PostgresRegistration RegisterTemplate<TTemplate, TState>(Func<PostgresHost, TTemplate> factory)
            where TTemplate : PostgresTemplate<TState>
        {
            ArgumentNullException.ThrowIfNull(factory);
            _builder.RegisterFixture<TTemplate, TState>(() => factory(_host));
            return this;
        }

        /// <summary>
        ///     Registers the default <see cref="PostgresDatabaseFixture" /> exposing isolated empty databases per lease.
        /// </summary>
        /// <returns>This registration scope.</returns>
        public PostgresRegistration RegisterDatabaseFixture()
        {
            return RegisterTemplate<PostgresDatabaseFixture, PostgresLeaseContext>(
                static host => new PostgresDatabaseFixture(host));
        }
    }
}
