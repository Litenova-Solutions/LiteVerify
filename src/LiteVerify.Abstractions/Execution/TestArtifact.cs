namespace LiteVerify.Abstractions.Execution;

/// <summary>
///     Diagnostic artifact attached during verification execution (for example, engine logs, ledgers, or diffs).
/// </summary>
public sealed class TestArtifact
{
    /// <summary>
    ///     Logical artifact display name or filename.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    ///     Optional path to an existing file on disk.
    /// </summary>
    public string? FilePath { get; init; }

    /// <summary>
    ///     Optional inline text content when the artifact is not backed by an existing file.
    /// </summary>
    public string? TextContent { get; init; }

    /// <summary>
    ///     Optional description explaining the artifact's role.
    /// </summary>
    public string? Description { get; init; }
}
