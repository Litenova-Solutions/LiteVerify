using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Discovery;

namespace LiteVerify.Execution;

/// <summary>
///     Runtime tuning and consumer-agnostic filtering options for one verification run.
/// </summary>
public sealed class RunOptions
{
    /// <summary>
    ///     Maximum number of verification items allowed to execute concurrently.
    /// </summary>
    public int MaxConcurrency { get; init; } = Math.Max(1, Environment.ProcessorCount);

    /// <summary>
    ///     Optional explicit root seed overriding random seed selection for deterministic replay.
    /// </summary>
    public Seed? ExplicitSeed { get; init; }

    /// <summary>
    ///     Whether execution should stop scheduling new items after the first failure.
    /// </summary>
    public bool FailFast { get; init; }

    /// <summary>
    ///     Optional case-insensitive name/glob patterns (<c>--filter</c>) matched against test identifiers.
    /// </summary>
    public IReadOnlyList<string> NameFilters { get; init; } = [];

    /// <summary>
    ///     Optional classification tags (<c>--tag</c>) required on executed tests.
    /// </summary>
    public IReadOnlyList<string> TagFilters { get; init; } = [];

    /// <summary>
    ///     Optional verification kinds (<c>--kind</c>) limiting which primitives run.
    /// </summary>
    public IReadOnlyList<TestKind> KindFilters { get; init; } = [];

    /// <summary>
    ///     Optional number of slowest tests to print at session end (<c>--slowest</c>).
    /// </summary>
    public int SlowestCount { get; init; }

    /// <summary>
    ///     Optional destination path for a structured NativeAOT JSON report (<c>--report-json</c>).
    /// </summary>
    public string? ReportJsonPath { get; init; }
}
