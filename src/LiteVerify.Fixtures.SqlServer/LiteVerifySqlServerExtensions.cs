using LiteVerify.Fixtures.SqlServer.Host;
using LiteVerify.Fixtures.SqlServer.Templates;

namespace LiteVerify.Fixtures.SqlServer;

/// <summary>
///     Builder extensions wiring a shared SQL Server instance and <see cref="SqlServerTemplate{TState}" /> fixtures into
///     <see cref="LiteVerifyBuilder" />.
/// </summary>
public static class LiteVerifySqlServerExtensions
{
    /// <summary>
    ///     Creates and registers a single shared <see cref="SqlServerServer" /> for the verification session and invokes
    ///     <paramref name="configure" /> to register templates bound to that server.
    /// </summary>
    /// <param name="builder">The verification builder.</param>
    /// <param name="options">Optional SQL Server host options.</param>
    /// <param name="configure">Registers <see cref="SqlServerTemplate{TState}" /> fixtures bound to the shared server.</param>
    /// <returns>The same builder instance.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="builder" /> or <paramref name="configure" /> is <see langword="null" />.
    /// </exception>
    public static LiteVerifyBuilder UseSqlServer(
        this LiteVerifyBuilder builder,
        SqlServerHostOptions? options,
        Action<SqlServerRegistration> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        var server = new SqlServerServer(options ?? new SqlServerHostOptions());
        builder.RegisterSessionResource(server);
        configure(new SqlServerRegistration(builder, server));
        return builder;
    }

    /// <summary>
    ///     Creates and registers a single shared <see cref="SqlServerServer" /> and the default
    ///     <see cref="SqlServerDatabaseFixture" /> exposing empty isolated databases per lease.
    /// </summary>
    /// <param name="builder">The verification builder.</param>
    /// <param name="options">Optional SQL Server host options.</param>
    /// <returns>The same builder instance.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="builder" /> is <see langword="null" />.
    /// </exception>
    public static LiteVerifyBuilder UseSqlServer(
        this LiteVerifyBuilder builder,
        SqlServerHostOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.UseSqlServer(options, static registration => registration.RegisterDatabaseFixture());
    }

    /// <summary>
    ///     Fluent registration scope binding <see cref="SqlServerTemplate{TState}" /> fixtures to one shared server.
    /// </summary>
    public sealed class SqlServerRegistration
    {
        /// <summary>
        ///     Parent verification builder.
        /// </summary>
        private readonly LiteVerifyBuilder _builder;

        /// <summary>
        ///     Shared SQL Server instance.
        /// </summary>
        private readonly SqlServerServer _server;

        /// <summary>
        ///     Creates a registration scope bound to <paramref name="builder" /> and <paramref name="server" />.
        /// </summary>
        /// <param name="builder">The parent builder.</param>
        /// <param name="server">The shared server.</param>
        internal SqlServerRegistration(LiteVerifyBuilder builder, SqlServerServer server)
        {
            _builder = builder;
            _server = server;
        }

        /// <summary>
        ///     Shared SQL Server instance.
        /// </summary>
        public SqlServerServer Server => _server;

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
        public SqlServerRegistration RegisterTemplate<TTemplate, TState>(Func<SqlServerServer, TTemplate> factory)
            where TTemplate : SqlServerTemplate<TState>
        {
            ArgumentNullException.ThrowIfNull(factory);
            _builder.RegisterFixture<TTemplate, TState>(() => factory(_server));
            return this;
        }

        /// <summary>
        ///     Registers the default <see cref="SqlServerDatabaseFixture" /> exposing empty isolated databases per lease.
        /// </summary>
        /// <returns>This registration scope.</returns>
        public SqlServerRegistration RegisterDatabaseFixture()
        {
            _builder.RegisterFixture<SqlServerDatabaseFixture, SqlServerLeaseContext>(
                () => new SqlServerDatabaseFixture(_server));
            return this;
        }
    }
}
