namespace LiteVerify.Abstractions.Fixtures;

/// <summary>
///     Resolves registered <see cref="ITestFixture{TState}" /> instances and manages their session lifecycle.
/// </summary>
public interface IFixtureRegistry : IAsyncDisposable
{
    /// <summary>
    ///     Acquires an isolated lease from the registered fixture of type <typeparamref name="TFixture" />.
    /// </summary>
    /// <typeparam name="TFixture">The registered fixture implementation type.</typeparam>
    /// <typeparam name="TState">The state exposed by the fixture.</typeparam>
    /// <param name="isolation">The requested isolation mode.</param>
    /// <param name="cancellationToken">Cancels lease acquisition.</param>
    /// <returns>A scoped fixture lease.</returns>
    ValueTask<FixtureLease<TState>> LeaseAsync<TFixture, TState>(
        IsolationMode isolation,
        CancellationToken cancellationToken)
        where TFixture : ITestFixture<TState>;
}
