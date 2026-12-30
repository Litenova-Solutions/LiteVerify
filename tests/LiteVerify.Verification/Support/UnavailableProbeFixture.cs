using LiteVerify.Abstractions.Fixtures;

namespace LiteVerify.Verification.Support;

/// <summary>
///     Fixture reporting itself unavailable through <see cref="IFixtureAvailability" /> to verify skip behavior.
/// </summary>
public sealed class UnavailableProbeFixture : ITestFixture<string>, IFixtureAvailability
{
    /// <inheritdoc />
    public ValueTask<FixtureAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(FixtureAvailability.Unavailable("Simulated missing prerequisite."));
    }

    /// <inheritdoc />
    public ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        throw new InvalidOperationException("InitializeAsync must not run when fixture is unavailable.");
    }

    /// <inheritdoc />
    public ValueTask<FixtureLease<string>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken)
    {
        throw new InvalidOperationException("LeaseAsync must not run when fixture is unavailable.");
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }
}
