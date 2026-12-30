using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Discovery;
using LiteVerify.Abstractions.Execution;

namespace LiteVerify.Abstractions.Outcomes;

/// <summary>
///     Completed execution report for one verification item.
/// </summary>
public sealed class TestReport
{
    /// <summary>
    ///     Executed test descriptor.
    /// </summary>
    public required TestDescriptor Descriptor { get; init; }

    /// <summary>
    ///     Terminal outcome.
    /// </summary>
    public required TestOutcome Outcome { get; init; }

    /// <summary>
    ///     UTC timestamp when execution started.
    /// </summary>
    public required DateTimeOffset StartedAtUtc { get; init; }

    /// <summary>
    ///     Wall-clock execution duration.
    /// </summary>
    public required TimeSpan Duration { get; init; }

    /// <summary>
    ///     Root seed used when the item ran a property or simulation.
    /// </summary>
    public Seed? RootSeed { get; init; }

    /// <summary>
    ///     Optional diagnostic output lines captured during execution.
    /// </summary>
    public string? StandardOutput { get; init; }

    /// <summary>
    ///     Diagnostic log lines emitted through <see cref="TestExecutionContext.Log" />.
    /// </summary>
    public IReadOnlyList<string> Logs { get; init; } = [];

    /// <summary>
    ///     Diagnostic artifacts attached through <see cref="TestExecutionContext" />.
    /// </summary>
    public IReadOnlyList<TestArtifact> Artifacts { get; init; } = [];
}
