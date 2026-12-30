using LiteVerify.Abstractions.Assertions;
using Microsoft.CodeAnalysis;

namespace LiteVerify.Fixtures.Roslyn.Verification;

/// <summary>
///     Captures both passes and tracked incremental step run reasons from an incremental source
///     generator caching verification run.
/// </summary>
public sealed class IncrementalGeneratorCachingSummary
{
    /// <summary>
    ///     Summary of the initial generator run before applying the source edit.
    /// </summary>
    public required GeneratorRunSummary FirstRun { get; init; }

    /// <summary>
    ///     Summary of the second generator run after applying the source edit on the same driver.
    /// </summary>
    public required GeneratorRunSummary SecondRun { get; init; }

    /// <summary>
    ///     Incremental step run reasons recorded during <see cref="SecondRun" />, keyed by tracking step name.
    /// </summary>
    public required IReadOnlyDictionary<string, IReadOnlyList<IncrementalStepRunReason>> StepRunReasons { get; init; }

    /// <summary>
    ///     Asserts that the named incremental generator step was tracked on the second run and that
    ///     every output was <see cref="IncrementalStepRunReason.Cached" /> or
    ///     <see cref="IncrementalStepRunReason.Unchanged" />.
    /// </summary>
    /// <param name="stepName">The step name registered with <c>WithTrackingName</c>.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="stepName" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when the step was not recorded or any output was recomputed instead of cached or unchanged.
    /// </exception>
    [AssertionMethod]
    public void AssertStepCached(string stepName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stepName);

        if (!StepRunReasons.TryGetValue(stepName, out var reasons) || reasons.Count == 0)
        {
            throw new AssertionException(
                new AssertionFailure
                {
                    Expression = stepName,
                    Message = $"Incremental step '{stepName}' was not recorded during the second generator run.",
                    Expected = "Step present with Cached or Unchanged outputs",
                    Actual = StepRunReasons.Count == 0
                        ? "(no tracked steps)"
                        : $"Recorded steps: {string.Join(", ", StepRunReasons.Keys)}",
                });
        }

        for (var i = 0; i < reasons.Count; i++)
        {
            if (reasons[i] is not (IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged))
            {
                throw new AssertionException(
                    new AssertionFailure
                    {
                        Expression = stepName,
                        Message = $"Incremental step '{stepName}' recomputed output at index {i} instead of reusing cached state.",
                        Expected = "Cached or Unchanged",
                        Actual = string.Join(", ", reasons),
                    });
            }
        }
    }
}
