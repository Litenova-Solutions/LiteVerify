namespace LiteVerify.Abstractions.Attributes;

/// <summary>
///     Marks a public method as a single-process deterministic simulation run across seeded virtual universes.
/// </summary>
/// <remarks>
///     Accept a <see cref="Determinism.SimulationContext" /> parameter providing a virtual
///     <see cref="Determinism.SimulatedClock" />, cooperative <see cref="Determinism.IDeterministicScheduler" />,
///     seeded <see cref="Determinism.IRandomGenerator" />, and per-seed <see cref="Determinism.FaultProfile" />.
///     Analyzer <c>LV1001</c> rejects non-deterministic calls (<c>DateTime.UtcNow</c>, <c>Task.Delay</c>,
///     <c>Thread.Sleep</c>, <c>Random.Shared</c>, and <c>Guid.NewGuid</c>) inside simulation bodies at compile time.
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class SimulationAttribute : Attribute
{
    /// <summary>
    ///     Number of seeded simulation universes to execute. Defaults to <c>100</c>.
    /// </summary>
    public int Runs { get; init; } = 100;

    /// <summary>
    ///     Maximum number of logical steps per universe. Defaults to <c>250</c>.
    /// </summary>
    public int MaxSteps { get; init; } = 250;

    /// <summary>
    ///     Optional display name.
    /// </summary>
    public string? DisplayName { get; init; }

    /// <summary>
    ///     Optional skip reason.
    /// </summary>
    public string? Skip { get; init; }

    /// <summary>
    ///     Optional timeout in milliseconds for the full simulation sweep; zero disables timeouts.
    /// </summary>
    public int TimeoutMilliseconds { get; init; }
}
