namespace LiteVerify.SourceGen.Discovery.Models;

/// <summary>
///     Binding role of a discovered verification method parameter.
/// </summary>
internal enum ParameterKind
{
    /// <summary>
    ///     Fixture lease parameter.
    /// </summary>
    FixtureLease,

    /// <summary>
    ///     Deterministic simulated clock parameter.
    /// </summary>
    SimulatedClock,

    /// <summary>
    ///     Property context parameter.
    /// </summary>
    PropertyContext,

    /// <summary>
    ///     Simulation context parameter.
    /// </summary>
    SimulationContext,

    /// <summary>
    ///     Execution context parameter.
    /// </summary>
    ExecutionContext,

    /// <summary>
    ///     Cancellation token parameter.
    /// </summary>
    CancellationToken,

    /// <summary>
    ///     Literal tabular case value or case-source argument.
    /// </summary>
    CaseValue,

    /// <summary>
    ///     Adapter-registered service (such as <c>SmtSolver</c>).
    /// </summary>
    Service,
}
