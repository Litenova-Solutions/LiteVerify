using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Outcomes;

namespace LiteVerify.Simulation;

/// <summary>
///     In-memory structured trace recorder capturing simulation steps for shrunk failure diagnostics and
///     external trace analysis.
/// </summary>
internal sealed class SimulationTrace : ITraceSink
{
    /// <summary>
    ///     Owning simulated clock for timestamping events.
    /// </summary>
    private readonly SimulatedClock _clock;

    /// <summary>
    ///     Stored chronological trace events.
    /// </summary>
    private readonly List<TraceEvent> _events = [];

    /// <summary>
    ///     Creates an in-memory trace sink stamped by <paramref name="clock" />.
    /// </summary>
    /// <param name="clock">The virtual clock stamping recorded events.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="clock" /> is <see langword="null" />.
    /// </exception>
    public SimulationTrace(SimulatedClock clock)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <inheritdoc />
    public IReadOnlyList<TraceEvent> Events => _events;

    /// <inheritdoc />
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="action" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public void Record(string action, string? detail = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        _events.Add(new TraceEvent
        {
            Step = _events.Count,
            TimestampUtc = _clock.GetUtcNow(),
            Action = action,
            Detail = detail,
        });
    }

    /// <summary>
    ///     Formats the trailing events into concise diagnostic lines.
    /// </summary>
    /// <param name="maxLines">The maximum number of trailing events to include.</param>
    /// <returns>Formatted trace lines.</returns>
    public IReadOnlyList<string> FormatTail(int maxLines = 25)
    {
        if (_events.Count == 0)
        {
            return [];
        }

        var start = Math.Max(0, _events.Count - maxLines);
        var lines = new List<string>(_events.Count - start);
        for (var i = start; i < _events.Count; i++)
        {
            var e = _events[i];
            var line = e.Detail is null
                ? $"#{e.Step} [{e.TimestampUtc:O}] {e.Action}"
                : $"#{e.Step} [{e.TimestampUtc:O}] {e.Action}: {e.Detail}";
            lines.Add(line);
        }

        return lines;
    }
}
