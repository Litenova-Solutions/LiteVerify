namespace LiteVerify.Harnesses.LiteBus.Outbox;

/// <summary>
///     Summary returned after draining pending LiteBus outbox work synchronously.
/// </summary>
public sealed class OutboxDrainSummary
{
    /// <summary>
    ///     Number of synchronous processor passes executed.
    /// </summary>
    public required int PassesExecuted { get; init; }

    /// <summary>
    ///     Total number of envelopes leased across all passes.
    /// </summary>
    public required int TotalLeased { get; init; }

    /// <summary>
    ///     Total number of envelopes that succeeded across all passes.
    /// </summary>
    public required int TotalSucceeded { get; init; }

    /// <summary>
    ///     Total number of envelopes that failed during passes.
    /// </summary>
    public required int TotalFailed { get; init; }

    /// <summary>
    ///     Total number of envelopes moved to dead-letter state during passes.
    /// </summary>
    public required int TotalDeadLettered { get; init; }

    /// <summary>
    ///     Remaining outbox status counts when the drain stopped.
    /// </summary>
    public required OutboxCounts Remaining { get; init; }
}
