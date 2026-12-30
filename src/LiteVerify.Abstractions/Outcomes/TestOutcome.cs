using LiteVerify.Abstractions.Determinism;

namespace LiteVerify.Abstractions.Outcomes;

/// <summary>
///     Closed polymorphic union describing the terminal outcome of one verification item.
/// </summary>
public abstract class TestOutcome
{
    /// <summary>
    ///     Restricts derivation to the nested outcome cases defined inside <see cref="TestOutcome" />.
    /// </summary>
    private TestOutcome()
    {
    }

    /// <summary>
    ///     Indicates that the verification passed all expectations or proofs.
    /// </summary>
    public sealed class Passed : TestOutcome
    {
        /// <summary>
        ///     Optional concise summary (for example, runs completed or SMT proof time).
        /// </summary>
        public string? Summary { get; init; }
    }

    /// <summary>
    ///     Indicates that the verification was intentionally skipped.
    /// </summary>
    public sealed class Skipped : TestOutcome
    {
        /// <summary>
        ///     Reason the verification was skipped.
        /// </summary>
        public required string Reason { get; init; }
    }

    /// <summary>
    ///     Indicates that a deterministic test failed an expectation or threw an unhandled exception.
    /// </summary>
    public sealed class Failed : TestOutcome
    {
        /// <summary>
        ///     Primary failure message.
        /// </summary>
        public required string Message { get; init; }

        /// <summary>
        ///     Underlying exception when available.
        /// </summary>
        public Exception? Exception { get; init; }
    }

    /// <summary>
    ///     Indicates that a property or simulation found a counterexample under a deterministic seed.
    /// </summary>
    public sealed class Falsified : TestOutcome
    {
        /// <summary>
        ///     Exact seed reproducing the failure.
        /// </summary>
        public required Seed Seed { get; init; }

        /// <summary>
        ///     Failure explanation.
        /// </summary>
        public required string Message { get; init; }

        /// <summary>
        ///     Number of shrink steps performed to minimize the counterexample.
        /// </summary>
        public int ShrinkSteps { get; init; }

        /// <summary>
        ///     Minimal trace lines leading to the violation.
        /// </summary>
        public IReadOnlyList<string> TraceLines { get; init; } = [];

        /// <summary>
        ///     Underlying exception when available.
        /// </summary>
        public Exception? Exception { get; init; }
    }

    /// <summary>
    ///     Indicates that an SMT theorem was mathematically refuted with concrete counterexample assignments.
    /// </summary>
    public sealed class Refuted : TestOutcome
    {
        /// <summary>
        ///     Explanation of the refuted theorem.
        /// </summary>
        public required string Message { get; init; }

        /// <summary>
        ///     Concrete variable assignments refuting the theorem.
        /// </summary>
        public required IReadOnlyDictionary<string, string> Counterexample { get; init; }
    }
}
