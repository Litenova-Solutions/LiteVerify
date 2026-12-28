namespace LiteVerify.Abstractions.Determinism;

/// <summary>
///     Deterministic clock inheriting <see cref="TimeProvider" /> so any .NET component accepting a
///     <see cref="TimeProvider" /> runs on virtual simulation time without wall-clock sleeps.
/// </summary>
/// <remarks>
///     Time advances only when <see cref="Advance(TimeSpan)" /> or <see cref="AdvanceTo(DateTimeOffset)" /> is
///     called. Registered timers fire synchronously in virtual timestamp order during clock advancement.
/// </remarks>
public abstract class SimulatedClock : TimeProvider
{
    /// <summary>
    ///     Advances virtual time by <paramref name="delta" /> and fires due timers in timestamp order.
    /// </summary>
    /// <param name="delta">The non-negative duration to advance.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="delta" /> is negative.
    /// </exception>
    public abstract void Advance(TimeSpan delta);

    /// <summary>
    ///     Advances virtual time to <paramref name="targetUtc" /> and fires due timers in timestamp order.
    /// </summary>
    /// <param name="targetUtc">The target UTC instant, which must not precede the current virtual time.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="targetUtc" /> is earlier than the current virtual time.
    /// </exception>
    public abstract void AdvanceTo(DateTimeOffset targetUtc);
}
