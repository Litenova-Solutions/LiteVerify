using Microsoft.CodeAnalysis;

namespace LiteVerify.Fixtures.Roslyn.Verification;

/// <summary>
///     Declares one expected Roslyn diagnostic produced during analyzer verification.
/// </summary>
public sealed class ExpectedDiagnostic
{
    /// <summary>
    ///     Diagnostic identifier to match, such as <c>LV1001</c> or <c>CS0168</c>.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    ///     Optional diagnostic severity that the actual diagnostic must match.
    /// </summary>
    public DiagnosticSeverity? Severity { get; init; }

    /// <summary>
    ///     Optional source file path that the diagnostic location must match using ordinal comparison.
    /// </summary>
    public string? FilePath { get; init; }

    /// <summary>
    ///     Optional 1-based source line number where the diagnostic span starts.
    /// </summary>
    public int? Line { get; init; }

    /// <summary>
    ///     Optional 1-based source column number where the diagnostic span starts.
    /// </summary>
    public int? Column { get; init; }

    /// <summary>
    ///     Optional substring that must appear in the formatted diagnostic message using ordinal comparison.
    /// </summary>
    public string? MessageContains { get; init; }
}
