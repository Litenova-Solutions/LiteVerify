using LiteVerify.Abstractions.Fixtures;

namespace LiteVerify.Verification.Support;

/// <summary>
///     First leased string fixture used to verify multi-fixture binding on a single test method.
/// </summary>
public sealed class FirstLeaseFixture : ITestFixture<string>
{
    /// <inheritdoc />
    public ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask<FixtureLease<string>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(
            new FixtureLease<string>($"first:{isolation}", isolation, static () => ValueTask.CompletedTask));
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }
}
