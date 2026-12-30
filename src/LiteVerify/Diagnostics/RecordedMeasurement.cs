namespace LiteVerify.Diagnostics;

/// <summary>
///     Represents a single typed metric measurement captured by <see cref="ScopedMetricCapture" />.
/// </summary>
public sealed class RecordedMeasurement
{
    /// <summary>
    ///     Name of the <see cref="System.Diagnostics.Metrics.Meter" /> that emitted the measurement.
    /// </summary>
    public required string MeterName { get; init; }

    /// <summary>
    ///     Name of the instrument that recorded the measurement.
    /// </summary>
    public required string InstrumentName { get; init; }

    /// <summary>
    ///     Captured numeric value represented as a double.
    /// </summary>
    public required double Value { get; init; }

    /// <summary>
    ///     Exact integer value when the instrument recorded a <see cref="long" /> measurement; otherwise
    ///     <see langword="null" />.
    /// </summary>
    public long? LongValue { get; init; }

    /// <summary>
    ///     Tags attached to the measurement at record time.
    /// </summary>
    public required IReadOnlyDictionary<string, object?> Tags { get; init; }
}
