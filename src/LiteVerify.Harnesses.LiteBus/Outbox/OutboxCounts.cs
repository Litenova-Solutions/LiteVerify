namespace LiteVerify.Harnesses.LiteBus.Outbox;

/// <summary>
///     Snapshot of stored outbox message counts grouped by publication status.
/// </summary>
public sealed class OutboxCounts
{
    /// <summary>
    ///     Number of pending messages waiting for delivery.
    /// </summary>
    public required int Pending { get; init; }

    /// <summary>
    ///     Number of messages currently leased for publication.
    /// </summary>
    public required int Publishing { get; init; }

    /// <summary>
    ///     Number of published messages.
    /// </summary>
    public required int Published { get; init; }

    /// <summary>
    ///     Number of failed messages awaiting retry.
    /// </summary>
    public required int Failed { get; init; }

    /// <summary>
    ///     Number of dead-lettered messages that exhausted retries.
    /// </summary>
    public required int DeadLettered { get; init; }

    /// <summary>
    ///     Whether any message is pending, publishing, or awaiting retry.
    /// </summary>
    public bool HasUnsettledWork => Pending > 0 || Publishing > 0 || Failed > 0;
}
