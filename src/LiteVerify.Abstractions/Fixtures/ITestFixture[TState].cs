namespace LiteVerify.Abstractions.Fixtures;

/// <summary>
///     Prepares reusable baseline test state once per session and leases isolated copies to individual tests.
/// </summary>
/// <remarks>
///     Implementations are initialized lazily on first lease request by the session fixture registry and disposed
///     once when the verification session ends. <see cref="LeaseAsync" /> may be called concurrently by parallel
///     tests and must be thread-safe.
/// </remarks>
/// <typeparam name="TState">The state type exposed inside each <see cref="FixtureLease{TState}" />.</typeparam>
public interface ITestFixture<TState> : IAsyncDisposable
{
    /// <summary>
    ///     Initializes shared fixture resources (such as a migrated and seeded database template) once per session.
    /// </summary>
    /// <param name="cancellationToken">Cancels initialization.</param>
    /// <returns>Completes once shared fixture resources are ready to serve leases.</returns>
    ValueTask InitializeAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Acquires an isolated lease for one test under the requested <paramref name="isolation" /> mode.
    /// </summary>
    /// <param name="isolation">The requested isolation mode.</param>
    /// <param name="cancellationToken">Cancels lease acquisition.</param>
    /// <returns>A scoped fixture lease.</returns>
    ValueTask<FixtureLease<TState>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken);
}
