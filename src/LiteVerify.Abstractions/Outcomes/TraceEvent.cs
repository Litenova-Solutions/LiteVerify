namespace LiteVerify.Abstractions.Outcomes;

/// <summary>
///     One structured transition or observation recorded during a verification or simulation run.
/// </summary>
public sealed class TraceEvent
{
    /// <summary>
    ///     Logical step index within the run.
    /// </summary>
    public required int Step { get; init; }

    /// <summary>
    ///     Simulated UTC timestamp at the moment of the event.
    /// </summary>
    public required DateTimeOffset TimestampUtc { get; init; }

    /// <summary>
    ///     Short action or transition name.
    /// </summary>
    public required string Action { get; init; }

    /// <summary>
    ///     Optional human-readable detail payload.
    /// </summary>
    public string? Detail { get; init; }
}
