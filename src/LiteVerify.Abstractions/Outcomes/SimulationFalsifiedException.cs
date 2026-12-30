using LiteVerify.Abstractions.Determinism;

namespace LiteVerify.Abstractions.Outcomes;

/// <summary>
///     Exception raised by a structured simulation (such as <c>StateMachine&lt;TState&gt;</c>) after
///     delta-debugging shrinking reduces a failing sequence to its minimal causal steps.
/// </summary>
public sealed class SimulationFalsifiedException : Exception
{
    /// <summary>
    ///     Creates a falsification exception carrying the reproducing seed and minimal shrunk trace.
    /// </summary>
    /// <param name="seed">The exact seed reproducing the failure.</param>
    /// <param name="message">The failure explanation.</param>
    /// <param name="originalSteps">The original number of steps before shrinking.</param>
    /// <param name="shrinkSteps">The number of delta-debugging attempts performed.</param>
    /// <param name="minimalTrace">The minimal causal step sequence reproducing the violation.</param>
    /// <param name="innerException">The underlying assertion or runtime exception.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="message" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="minimalTrace" /> is <see langword="null" />.
    /// </exception>
    public SimulationFalsifiedException(
        Seed seed,
        string message,
        int originalSteps,
        int shrinkSteps,
        IReadOnlyList<string> minimalTrace,
        Exception? innerException = null)
        : base(message, innerException)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        Seed = seed;
        OriginalSteps = originalSteps;
        ShrinkSteps = shrinkSteps;
        MinimalTrace = minimalTrace ?? throw new ArgumentNullException(nameof(minimalTrace));
    }

    /// <summary>
    ///     Exact seed reproducing the failure.
    /// </summary>
    public Seed Seed { get; }

    /// <summary>
    ///     Length of the failing sequence prior to delta shrinking.
    /// </summary>
    public int OriginalSteps { get; }

    /// <summary>
    ///     Number of shrinking attempts performed.
    /// </summary>
    public int ShrinkSteps { get; }

    /// <summary>
    ///     Minimal causal trace lines reproducing the violation.
    /// </summary>
    public IReadOnlyList<string> MinimalTrace { get; }
}
