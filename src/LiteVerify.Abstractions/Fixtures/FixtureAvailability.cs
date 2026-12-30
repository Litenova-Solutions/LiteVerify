namespace LiteVerify.Abstractions.Fixtures;

/// <summary>
///     Reports whether an external test fixture dependency (such as Docker, an emulator, or a native tool)
///     is available in the current environment.
/// </summary>
public readonly record struct FixtureAvailability
{
    /// <summary>
    ///     Creates a fixture availability result with an optional diagnostic reason.
    /// </summary>
    /// <param name="isAvailable">Whether the fixture environment is ready to initialize.</param>
    /// <param name="unavailableReason">Diagnostic reason when unavailable.</param>
    private FixtureAvailability(bool isAvailable, string? unavailableReason)
    {
        IsAvailable = isAvailable;
        UnavailableReason = unavailableReason;
    }

    /// <summary>
    ///     Indicates that the fixture can initialize and serve leases.
    /// </summary>
    public static FixtureAvailability Available { get; } = new(true, null);

    /// <summary>
    ///     Whether the fixture environment is available.
    /// </summary>
    public bool IsAvailable { get; }

    /// <summary>
    ///     Human-readable reason explaining why the fixture is unavailable.
    /// </summary>
    public string? UnavailableReason { get; }

    /// <summary>
    ///     Creates an unavailable result explaining why tests depending on this fixture must skip or fail in strict mode.
    /// </summary>
    /// <param name="reason">The non-empty explanation.</param>
    /// <returns>An unavailable <see cref="FixtureAvailability" /> value.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="reason" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public static FixtureAvailability Unavailable(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new FixtureAvailability(false, reason.Trim());
    }
}
