using LiteBus.Outbox.Abstractions;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Outcomes;

namespace LiteVerify.Harnesses.LiteBus.Simulation;

/// <summary>
///     Deterministic fault-injecting decorator over <see cref="IOutboxDispatcher" /> driven by a
///     <see cref="FaultProfile" /> and seeded <see cref="IRandomGenerator" />.
/// </summary>
public sealed class FaultInjectingOutboxDispatcher : IOutboxDispatcher
{
    /// <summary>
    ///     Inner real dispatcher (for example, LiteBus in-process outbox dispatcher).
    /// </summary>
    private readonly IOutboxDispatcher _inner;

    /// <summary>
    ///     Seeded deterministic random generator.
    /// </summary>
    private readonly IRandomGenerator _random;

    /// <summary>
    ///     Active fault probabilities.
    /// </summary>
    private readonly FaultProfile _faults;

    /// <summary>
    ///     Optional trace sink recording every dispatch, duplicate, and injected fault.
    /// </summary>
    private readonly ITraceSink? _trace;

    /// <summary>
    ///     Initializes a new instance of the <see cref="FaultInjectingOutboxDispatcher" /> class.
    /// </summary>
    /// <param name="inner">The underlying outbox dispatcher.</param>
    /// <param name="random">The deterministic PRNG.</param>
    /// <param name="faults">The per-seed fault profile.</param>
    /// <param name="trace">Optional trace sink.</param>
    public FaultInjectingOutboxDispatcher(
        IOutboxDispatcher inner,
        IRandomGenerator random,
        FaultProfile faults,
        ITraceSink? trace = null)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _random = random ?? throw new ArgumentNullException(nameof(random));
        _faults = faults ?? throw new ArgumentNullException(nameof(faults));
        _trace = trace;
    }

    /// <summary>
    ///     Number of simulated transient faults injected so far.
    /// </summary>
    public int InjectedFailureCount { get; private set; }

    /// <summary>
    ///     Number of simulated duplicate deliveries injected so far.
    /// </summary>
    public int InjectedDuplicateCount { get; private set; }

    /// <inheritdoc />
    public Task DispatchAsync(OutboxEnvelope message, CancellationToken cancellationToken = default)
    {
        return DispatchCoreAsync(message, kind: null, cancellationToken);
    }

    /// <inheritdoc />
    public Task DispatchAsync(OutboxEnvelope message, OutboxDispatchKind kind, CancellationToken cancellationToken = default)
    {
        return DispatchCoreAsync(message, kind, cancellationToken);
    }

    /// <summary>
    ///     Applies deterministic transient failure and duplicate-delivery fault injection around the inner dispatcher.
    /// </summary>
    /// <param name="message">The leased envelope.</param>
    /// <param name="kind">Optional dispatch kind.</param>
    /// <param name="cancellationToken">Cancels dispatch.</param>
    /// <returns>A task representing dispatch completion.</returns>
    private async Task DispatchCoreAsync(
        OutboxEnvelope message,
        OutboxDispatchKind? kind,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (_faults.TransientFailureRate > 0.0 && _random.NextBool(_faults.TransientFailureRate))
        {
            InjectedFailureCount++;
            _trace?.Record("outbox.fault.transient", $"{message.ContractName}:{message.Id}");
            throw new InvalidOperationException($"Simulated transient outbox dispatch failure for '{message.ContractName}'.");
        }

        _trace?.Record("outbox.dispatch", $"{message.ContractName}:{message.Id}");
        await InvokeInnerAsync(message, kind, cancellationToken).ConfigureAwait(false);

        if (_faults.DuplicateDeliveryRate > 0.0 && _random.NextBool(_faults.DuplicateDeliveryRate))
        {
            InjectedDuplicateCount++;
            _trace?.Record("outbox.fault.duplicate", $"{message.ContractName}:{message.Id}");
            await InvokeInnerAsync(message, kind, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Invokes the appropriate overload on the wrapped <see cref="IOutboxDispatcher" />.
    /// </summary>
    /// <param name="message">The envelope.</param>
    /// <param name="kind">Optional dispatch kind.</param>
    /// <param name="cancellationToken">Cancels dispatch.</param>
    /// <returns>The inner dispatch task.</returns>
    private Task InvokeInnerAsync(
        OutboxEnvelope message,
        OutboxDispatchKind? kind,
        CancellationToken cancellationToken)
    {
        return kind.HasValue
            ? _inner.DispatchAsync(message, kind.Value, cancellationToken)
            : _inner.DispatchAsync(message, cancellationToken);
    }
}
