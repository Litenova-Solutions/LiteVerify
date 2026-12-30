using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Extensions.Microsoft.DependencyInjection;
using LiteVerify.Simulation;
using Microsoft.Extensions.DependencyInjection;

namespace LiteVerify.Verification;

/// <summary>
///     Verifies <see cref="LiteVerifyServiceCollectionExtensions" /> deterministic clock registration behavior.
/// </summary>
[Tag("di")]
public sealed class DependencyInjectionVerification
{
    /// <summary>
    ///     Verifies <see cref="LiteVerifyServiceCollectionExtensions.UseLiteVerifyClock" /> replaces existing
    ///     <see cref="TimeProvider" /> registrations and exposes the exact <see cref="SimulatedClock" /> instance.
    /// </summary>
    [Test]
    public void UseLiteVerifyClock_ReplacesExistingTimeProvider_AndExposesSimulatedClock()
    {
        var start = new DateTimeOffset(2026, 6, 15, 9, 30, 0, TimeSpan.Zero);
        var clock = new DeterministicClock(start);

        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        var returned = services.UseLiteVerifyClock(clock);

        Expect.That(returned).IsSameAs(services);

        using var provider = services.BuildServiceProvider();
        var timeProvider = provider.GetRequiredService<TimeProvider>();
        var simulatedClock = provider.GetRequiredService<SimulatedClock>();

        Expect.That(timeProvider).IsSameAs(clock);
        Expect.That(simulatedClock).IsSameAs(clock);
        Expect.That(timeProvider.GetUtcNow()).IsEqualTo(start);

        clock.Advance(TimeSpan.FromMinutes(15));
        Expect.That(timeProvider.GetUtcNow()).IsEqualTo(start.AddMinutes(15));
    }

    /// <summary>
    ///     Verifies <see cref="LiteVerifyServiceCollectionExtensions.AddLiteVerifyClock" /> uses the default UTC epoch
    ///     when omitted and honors an explicit start instant when provided.
    /// </summary>
    [Test]
    public void AddLiteVerifyClock_DefaultsToEpochAndSupportsExplicitStart()
    {
        var defaultServices = new ServiceCollection();
        defaultServices.AddLiteVerifyClock();
        using (var defaultProvider = defaultServices.BuildServiceProvider())
        {
            var resolved = defaultProvider.GetRequiredService<SimulatedClock>();
            Expect.That(resolved.GetUtcNow()).IsEqualTo(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
            Expect.That(defaultProvider.GetRequiredService<TimeProvider>()).IsSameAs(resolved);
        }

        var customStart = new DateTimeOffset(2030, 3, 20, 14, 0, 0, TimeSpan.Zero);
        var customServices = new ServiceCollection();
        customServices.AddLiteVerifyClock(customStart);
        using var customProvider = customServices.BuildServiceProvider();
        Expect.That(customProvider.GetRequiredService<TimeProvider>().GetUtcNow()).IsEqualTo(customStart);
    }

    /// <summary>
    ///     Verifies null guards on <see cref="LiteVerifyServiceCollectionExtensions" />.
    /// </summary>
    [Test]
    public void ServiceCollectionExtensions_RejectNullArguments()
    {
        var clock = new DeterministicClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var services = new ServiceCollection();

        Expect.Throws<ArgumentNullException>(() => LiteVerifyServiceCollectionExtensions.UseLiteVerifyClock(null!, clock));
        Expect.Throws<ArgumentNullException>(() => services.UseLiteVerifyClock(null!));
        Expect.Throws<ArgumentNullException>(() => LiteVerifyServiceCollectionExtensions.AddLiteVerifyClock(null!));
    }
}
