using LiteVerify.Fixtures.Sqlite.Host;
using LiteVerify.Fixtures.Sqlite.Templates;

namespace LiteVerify.Fixtures.Sqlite;

/// <summary>
///     Builder extensions wiring <see cref="SqliteTemplate{TState}" /> fixtures into <see cref="LiteVerifyBuilder" />.
/// </summary>
public static class LiteVerifySqliteExtensions
{
    /// <summary>
    ///     Configures SQLite verification options and registers one or more <see cref="SqliteTemplate{TState}" /> fixtures.
    /// </summary>
    /// <param name="builder">The verification builder.</param>
    /// <param name="options">Optional SQLite storage options.</param>
    /// <param name="configure">Registers <see cref="SqliteTemplate{TState}" /> fixtures bound to the shared options.</param>
    /// <returns>The same builder instance.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="builder" /> or <paramref name="configure" /> is <see langword="null" />.
    /// </exception>
    public static LiteVerifyBuilder UseSqlite(
        this LiteVerifyBuilder builder,
        SqliteTemplateOptions? options,
        Action<SqliteRegistration> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        var resolvedOptions = options ?? new SqliteTemplateOptions();
        configure(new SqliteRegistration(builder, resolvedOptions));
        return builder;
    }

    /// <summary>
    ///     Fluent registration scope binding <see cref="SqliteTemplate{TState}" /> fixtures to one shared <see cref="SqliteTemplateOptions" />.
    /// </summary>
    public sealed class SqliteRegistration
    {
        /// <summary>
        ///     Parent verification builder.
        /// </summary>
        private readonly LiteVerifyBuilder _builder;

        /// <summary>
        ///     Shared SQLite storage options.
        /// </summary>
        private readonly SqliteTemplateOptions _options;

        /// <summary>
        ///     Creates a registration scope bound to <paramref name="builder" /> and <paramref name="options" />.
        /// </summary>
        /// <param name="builder">The parent builder.</param>
        /// <param name="options">The shared SQLite template options.</param>
        internal SqliteRegistration(LiteVerifyBuilder builder, SqliteTemplateOptions options)
        {
            _builder = builder;
            _options = options;
        }

        /// <summary>
        ///     Shared SQLite template options.
        /// </summary>
        public SqliteTemplateOptions Options => _options;

        /// <summary>
        ///     Registers a pre-baked <typeparamref name="TTemplate" /> bound to the shared SQLite options.
        /// </summary>
        /// <typeparam name="TTemplate">The concrete SQLite template fixture type.</typeparam>
        /// <typeparam name="TState">The typed state exposed to tests.</typeparam>
        /// <param name="factory">Factory creating the template over the shared options.</param>
        /// <returns>This registration scope.</returns>
        /// <exception cref="ArgumentNullException">
        ///     Thrown when <paramref name="factory" /> is <see langword="null" />.
        /// </exception>
        public SqliteRegistration RegisterTemplate<TTemplate, TState>(Func<SqliteTemplateOptions, TTemplate> factory)
            where TTemplate : SqliteTemplate<TState>
        {
            ArgumentNullException.ThrowIfNull(factory);
            _builder.RegisterFixture<TTemplate, TState>(() => factory(_options));
            return this;
        }
    }
}
