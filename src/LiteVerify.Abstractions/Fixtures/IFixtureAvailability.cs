namespace LiteVerify.Abstractions.Fixtures;

/// <summary>
///     Optional capability interface implemented by <see cref="ITestFixture{TState}" /> types backed by external
///     infrastructure (such as Docker, emulators, or toolchains) so the runner can probe availability before
///     initializing and report clean skips (or failures under strict skip mode).
/// </summary>
public interface IFixtureAvailability
{
    /// <summary>
    ///     Probes whether the backing environment is available before <see cref="ITestFixture{TState}.InitializeAsync" /> runs.
    /// </summary>
    /// <param name="cancellationToken">Cancels probing.</param>
    /// <returns>The availability result.</returns>
    ValueTask<FixtureAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken);
}
