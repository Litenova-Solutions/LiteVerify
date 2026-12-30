namespace LiteVerify.Snapshots;

/// <summary>
///     Configures snapshot file resolution, normalization, and update behavior for <see cref="ExpectSnapshot" />.
/// </summary>
public sealed class SnapshotOptions
{
    /// <summary>
    ///     Relative directory name created beside the caller source file when <see cref="SnapshotDirectory" /> is not set.
    /// </summary>
    public string DirectoryName { get; init; } = "__snapshots__";

    /// <summary>
    ///     Explicit directory override where snapshot files are read and written.
    /// </summary>
    public string? SnapshotDirectory { get; init; }

    /// <summary>
    ///     File extension appended to generated snapshot file names.
    /// </summary>
    public string Extension { get; init; } = ".snap";

    /// <summary>
    ///     Whether CRLF and CR line endings are normalized to LF before comparison and persistence.
    /// </summary>
    public bool NormalizeLineEndings { get; init; } = true;

    /// <summary>
    ///     Per-call override for snapshot update mode. When <see langword="null" />,
    ///     <see cref="SnapshotSettings.IsUpdateEnabled" /> determines whether snapshots are overwritten.
    /// </summary>
    public bool? UpdateSnapshots { get; init; }
}
