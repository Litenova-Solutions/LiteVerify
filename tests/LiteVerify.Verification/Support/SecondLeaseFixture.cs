using LiteVerify.Abstractions.Fixtures;

namespace LiteVerify.Verification.Support;

/// <summary>
///     Second leased integer fixture used to verify multi-fixture binding on a single test method.
/// </summary>
public sealed class SecondLeaseFixture : ITestFixture<int>
{
    /// <inheritdoc />
    public ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask<FixtureLease<int>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(
            new FixtureLease<int>(42, isolation, static () => ValueTask.CompletedTask));
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }
}
