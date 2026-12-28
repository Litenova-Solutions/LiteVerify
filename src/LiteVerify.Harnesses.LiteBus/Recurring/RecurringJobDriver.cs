using LiteBus.Commands.Recurring;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Harnesses.LiteBus.Outbox;
using Microsoft.Extensions.DependencyInjection;

namespace LiteVerify.Harnesses.LiteBus.Recurring;

/// <summary>
///     Deterministic, zero-reflection controller driving registered LiteBus recurring commands on virtual time.
/// </summary>
public sealed class RecurringJobDriver
{
    /// <summary>
    ///     Service provider resolving <see cref="IRecurringCommandRunner" />.
    /// </summary>
    private readonly IServiceProvider _services;

    /// <summary>
    ///     Optional virtual clock advanced prior to recurring passes.
    /// </summary>
    private readonly SimulatedClock? _clock;

    /// <summary>
    ///     Outbox driver used when draining staged work after a recurring pass.
    /// </summary>
    private readonly OutboxDriver _outbox;

    /// <summary>
    ///     Initializes a new instance of the <see cref="RecurringJobDriver" /> class.
    /// </summary>
    /// <param name="services">The host service provider.</param>
    /// <param name="clock">Optional virtual clock backing the host.</param>
    /// <param name="outbox">The paired outbox driver.</param>
    public RecurringJobDriver(IServiceProvider services, SimulatedClock? clock, OutboxDriver outbox)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _clock = clock;
        _outbox = outbox ?? throw new ArgumentNullException(nameof(outbox));
    }

    /// <summary>
    ///     Executes one deterministic pass over every recurring command due at the current virtual clock instant.
    /// </summary>
    /// <param name="drainOutbox">Whether to drain staged outbox envelopes synchronously afterward.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task completing when due recurring jobs (and optional outbox drain) finish.</returns>
    public async ValueTask RunDueOnceAsync(bool drainOutbox = true, CancellationToken cancellationToken = default)
    {
        var runner = _services.GetService<IRecurringCommandRunner>()
            ?? throw new InvalidOperationException(
                "No IRecurringCommandRunner is registered in the host service provider.");

        await runner.RunDueOnceAsync(cancellationToken).ConfigureAwait(false);

        if (drainOutbox && _services.GetService<global::LiteBus.Outbox.Abstractions.IOutboxProcessor>() is not null)
        {
            await _outbox.DrainToSettledAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Advances the virtual clock by <paramref name="delta" /> instantaneously and executes all due recurring
    ///     commands without background timers or wall-clock waits.
    /// </summary>
    /// <param name="delta">The virtual duration to advance.</param>
    /// <param name="drainOutbox">Whether to drain staged outbox envelopes synchronously afterward.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task completing when the pass finishes.</returns>
    public ValueTask AdvanceAndRunDueAsync(
        TimeSpan delta,
        bool drainOutbox = true,
        CancellationToken cancellationToken = default)
    {
        if (_clock is null)
        {
            throw new InvalidOperationException(
                "AdvanceAndRunDueAsync requires a SimulatedClock registered on LiteBusVerificationHost.");
        }

        _clock.Advance(delta);
        return RunDueOnceAsync(drainOutbox, cancellationToken);
    }
}
