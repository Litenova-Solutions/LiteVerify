using LiteVerify.Abstractions.Determinism;
using LiteVerify.Simulation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LiteVerify.Extensions.Microsoft.DependencyInjection;

/// <summary>
///     Extension methods for registering LiteVerify deterministic clocks in an <see cref="IServiceCollection" />.
/// </summary>
public static class LiteVerifyServiceCollectionExtensions
{
    /// <summary>
    ///     Default UTC epoch used when <see cref="AddLiteVerifyClock" /> is called without an explicit start instant.
    /// </summary>
    private static readonly DateTimeOffset DefaultEpochUtc = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    ///     Registers <paramref name="clock" /> as both <see cref="TimeProvider" /> and <see cref="SimulatedClock" />,
    ///     replacing any existing registrations for those services.
    /// </summary>
    /// <remarks>
    ///     Calling this method removes any wall-clock <see cref="TimeProvider" /> previously added to
    ///     <paramref name="services" /> so components resolved from the container observe only virtual time.
    /// </remarks>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="clock">The deterministic clock instance to register as a singleton.</param>
    /// <returns>The same <see cref="IServiceCollection" /> for method chaining.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="services" /> or <paramref name="clock" /> is <see langword="null" />.
    /// </exception>
    /// <example>
    ///     <code>
    /// var services = new ServiceCollection();
    /// services.UseLiteVerifyClock(sim.Clock);
    ///     </code>
    /// </example>
    public static IServiceCollection UseLiteVerifyClock(this IServiceCollection services, SimulatedClock clock)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(clock);

        services.RemoveAll<TimeProvider>();
        services.RemoveAll<SimulatedClock>();
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton(clock);
        return services;
    }

    /// <summary>
    ///     Creates a <see cref="DeterministicClock" /> starting at <paramref name="startUtc" /> and registers it as
    ///     both <see cref="TimeProvider" /> and <see cref="SimulatedClock" />, replacing any prior registrations.
    /// </summary>
    /// <remarks>
    ///     When <paramref name="startUtc" /> is omitted, the clock starts at <c>2026-01-01T00:00:00Z</c>. Resolve
    ///     <see cref="SimulatedClock" /> from the built <see cref="IServiceProvider" /> to advance logical time.
    /// </remarks>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="startUtc">Optional initial UTC instant for the deterministic clock.</param>
    /// <returns>The same <see cref="IServiceCollection" /> for method chaining.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="services" /> is <see langword="null" />.
    /// </exception>
    public static IServiceCollection AddLiteVerifyClock(
        this IServiceCollection services,
        DateTimeOffset? startUtc = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.UseLiteVerifyClock(new DeterministicClock(startUtc ?? DefaultEpochUtc));
    }
}
