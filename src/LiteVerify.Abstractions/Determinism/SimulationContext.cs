using LiteVerify.Abstractions.Outcomes;

namespace LiteVerify.Abstractions.Determinism;

/// <summary>
///     Execution context passed into every <c>[Simulation]</c> method.
/// </summary>
public sealed class SimulationContext
{
    /// <summary>
    ///     64-bit seed governing this simulation universe.
    /// </summary>
    public required Seed Seed { get; init; }

    /// <summary>
    ///     Virtual clock inheriting <see cref="TimeProvider" />.
    /// </summary>
    public required SimulatedClock Clock { get; init; }

    /// <summary>
    ///     Deterministic PRNG initialized from <see cref="Seed" />.
    /// </summary>
    public required IRandomGenerator Random { get; init; }

    /// <summary>
    ///     Cooperative discrete-event scheduler.
    /// </summary>
    public required IDeterministicScheduler Scheduler { get; init; }

    /// <summary>
    ///     Per-seed randomized fault profile.
    /// </summary>
    public required FaultProfile Faults { get; init; }

    /// <summary>
    ///     Zero-based run index within the simulation sweep.
    /// </summary>
    public required int RunIndex { get; init; }

    /// <summary>
    ///     Maximum logical step budget for this universe.
    /// </summary>
    public required int MaxSteps { get; init; }

    /// <summary>
    ///     Structured trace sink recording state transitions for reproducers and formal trace validation.
    /// </summary>
    public required ITraceSink Trace { get; init; }
}
