namespace LiteVerify.Abstractions.Outcomes;

/// <summary>
///     Records structured execution traces for minimal failure reproducers and external trace analysis.
/// </summary>
public interface ITraceSink
{
    /// <summary>
    ///     Recorded events in chronological order.
    /// </summary>
    IReadOnlyList<TraceEvent> Events { get; }

    /// <summary>
    ///     Appends one structured event to the trace.
    /// </summary>
    /// <param name="action">The short action or transition name.</param>
    /// <param name="detail">Optional detail text.</param>
    void Record(string action, string? detail = null);
}
