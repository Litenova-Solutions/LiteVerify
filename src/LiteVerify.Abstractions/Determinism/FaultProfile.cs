namespace LiteVerify.Abstractions.Determinism;

/// <summary>
///     Per-seed fault probabilities controlling randomized fault injection during a simulation run.
/// </summary>
public sealed class FaultProfile
{
    /// <summary>
    ///     Profile with all fault probabilities set to zero.
    /// </summary>
    public static FaultProfile None { get; } = new()
    {
        DuplicateDeliveryRate = 0.0,
        MessageDropRate = 0.0,
        TransientFailureRate = 0.0,
        ReorderRate = 0.0,
        LeaseExpiryRate = 0.0,
    };

    /// <summary>
    ///     Probability of delivering a queued message more than once.
    /// </summary>
    public required double DuplicateDeliveryRate { get; init; }

    /// <summary>
    ///     Probability of dropping an in-flight delivery attempt.
    /// </summary>
    public required double MessageDropRate { get; init; }

    /// <summary>
    ///     Probability of injecting a transient external port or concurrency failure.
    /// </summary>
    public required double TransientFailureRate { get; init; }

    /// <summary>
    ///     Probability of delivering queued events out of FIFO order.
    /// </summary>
    public required double ReorderRate { get; init; }

    /// <summary>
    ///     Probability of expiring a worker lease before completion.
    /// </summary>
    public required double LeaseExpiryRate { get; init; }
}
