namespace LiteVerify.Snapshots;

/// <summary>
///     Global runtime settings controlling snapshot update mode.
/// </summary>
public static class SnapshotSettings
{
    /// <summary>
    ///     Environment variable name checked when <see cref="UpdateOverride" /> is <see langword="null" />.
    /// </summary>
    private const string UpdateEnvironmentVariable = "LITEVERIFY_UPDATE_SNAPSHOTS";

    /// <summary>
    ///     Explicit process-wide override for snapshot update mode. When <see langword="null" />,
    ///     the <c>LITEVERIFY_UPDATE_SNAPSHOTS</c> environment variable is inspected.
    /// </summary>
    public static bool? UpdateOverride { get; set; }

    /// <summary>
    ///     Indicates whether snapshot update mode is active for calls that do not specify
    ///     <see cref="SnapshotOptions.UpdateSnapshots" />.
    /// </summary>
    public static bool IsUpdateEnabled =>
        UpdateOverride ??
        (string.Equals(Environment.GetEnvironmentVariable(UpdateEnvironmentVariable), "1", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(Environment.GetEnvironmentVariable(UpdateEnvironmentVariable), "true", StringComparison.OrdinalIgnoreCase));
}
