using System.Diagnostics.CodeAnalysis;
using LiteBus.Outbox.Abstractions;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Outcomes;
using LiteVerify.Harnesses.LiteBus.Simulation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LiteVerify.Harnesses.LiteBus;

/// <summary>
///     Dependency injection helpers for decorating LiteBus outbox dispatch with deterministic fault injection.
/// </summary>
public static class LiteVerifyLiteBusServiceExtensions
{
    /// <summary>
    ///     Decorates <typeparamref name="TInnerDispatcher" /> with <see cref="FaultInjectingOutboxDispatcher" />
    ///     without reflection so outbox simulations can deterministically inject transient failures and duplicate deliveries.
    /// </summary>
    /// <remarks>
    ///     When both <see cref="FaultProfile.TransientFailureRate" /> and <see cref="FaultProfile.DuplicateDeliveryRate" />
    ///     are zero, the existing <see cref="IOutboxDispatcher" /> registration is left unchanged.
    /// </remarks>
    /// <typeparam name="TInnerDispatcher">The concrete underlying outbox dispatcher type to wrap.</typeparam>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="random">The deterministic PRNG governing fault rolls.</param>
    /// <param name="faults">The per-seed fault probabilities.</param>
    /// <param name="trace">Optional trace sink recording injected faults and duplicates.</param>
    /// <returns>The same <see cref="IServiceCollection" /> for method chaining.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="services" />, <paramref name="random" />, or <paramref name="faults" /> is <see langword="null" />.
    /// </exception>
    public static IServiceCollection UseLiteVerifyOutboxFaults<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TInnerDispatcher>(
        this IServiceCollection services,
        IRandomGenerator random,
        FaultProfile faults,
        ITraceSink? trace = null)
        where TInnerDispatcher : class, IOutboxDispatcher
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(faults);

        if (faults.TransientFailureRate <= 0.0 && faults.DuplicateDeliveryRate <= 0.0)
        {
            return services;
        }

        services.RemoveAll<IOutboxDispatcher>();
        services.TryAddScoped<TInnerDispatcher>();
        services.AddScoped<IOutboxDispatcher>(sp => new FaultInjectingOutboxDispatcher(
            sp.GetRequiredService<TInnerDispatcher>(),
            random,
            faults,
            trace));
        return services;
    }
}
