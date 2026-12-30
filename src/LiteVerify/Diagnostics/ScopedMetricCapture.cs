using System.Diagnostics.Metrics;

namespace LiteVerify.Diagnostics;

/// <summary>
///     Captures typed <see cref="Meter" /> measurements filtered by meter name and optional tag or ambient
///     async-local scope tag so parallel verification tests remain isolated.
/// </summary>
/// <remarks>
///     <para>
///         Dispose the capture scope when the test finishes to detach the underlying <see cref="MeterListener" />.
///         <see cref="Dispose" /> is idempotent and <see cref="Measurements" /> returns a thread-safe snapshot.
///         When isolating concurrent async tests against a shared meter, pair this capture with
///         <see cref="EnterScope" /> to apply an instance-scoped async-local tag filter.
///     </para>
///     <para>
///         Null tag filter semantics: when <c>filterTagKey</c> (or <c>tagKey</c>) is <see langword="null" />,
///         no tag key is required. When a key is provided and its corresponding value is <see langword="null" />,
///         any measurement containing that tag key matches regardless of the tag value.
///     </para>
/// </remarks>
public sealed class ScopedMetricCapture : IDisposable
{
    /// <summary>
    ///     Instance-scoped ambient async-local tag filter applied when active on the current execution context.
    /// </summary>
    private readonly AsyncLocal<ScopeFilter?> _ambientFilter = new();

    /// <summary>
    ///     Set of meter names observed by this capture instance.
    /// </summary>
    private readonly HashSet<string> _meterNames;

    /// <summary>
    ///     Optional explicit tag key required on captured measurements.
    /// </summary>
    private readonly string? _filterTagKey;

    /// <summary>
    ///     Optional explicit tag value paired with <see cref="_filterTagKey" />.
    /// </summary>
    private readonly object? _filterTagValue;

    /// <summary>
    ///     Underlying metrics listener.
    /// </summary>
    private readonly MeterListener _listener;

    /// <summary>
    ///     Synchronizes access to <see cref="_measurements" />.
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    ///     Captured measurements matching this scope's filters.
    /// </summary>
    private readonly List<RecordedMeasurement> _measurements = [];

    /// <summary>
    ///     Tracks whether this capture scope has already been disposed.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Creates a metric capture scope listening to a single meter.
    /// </summary>
    /// <param name="meterName">The meter name to observe.</param>
    /// <param name="filterTagKey">Optional tag key that measurements must contain.</param>
    /// <param name="filterTagValue">
    ///     Optional tag value that measurements must match for <paramref name="filterTagKey" />. When
    ///     <see langword="null" />, any measurement containing <paramref name="filterTagKey" /> matches.
    /// </param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="meterName" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public ScopedMetricCapture(string meterName, string? filterTagKey = null, object? filterTagValue = null)
        : this([ValidateMeterName(meterName)], filterTagKey, filterTagValue)
    {
    }

    /// <summary>
    ///     Creates a metric capture scope listening to the specified meters.
    /// </summary>
    /// <param name="meterNames">The meter names to observe.</param>
    /// <param name="filterTagKey">Optional tag key that measurements must contain.</param>
    /// <param name="filterTagValue">
    ///     Optional tag value that measurements must match for <paramref name="filterTagKey" />. When
    ///     <see langword="null" />, any measurement containing <paramref name="filterTagKey" /> matches.
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="meterNames" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="meterNames" /> is empty or contains blank entries.
    /// </exception>
    public ScopedMetricCapture(
        IReadOnlyCollection<string> meterNames,
        string? filterTagKey = null,
        object? filterTagValue = null)
    {
        ArgumentNullException.ThrowIfNull(meterNames);
        if (meterNames.Count == 0)
        {
            throw new ArgumentException("At least one meter name is required.", nameof(meterNames));
        }

        _meterNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in meterNames)
        {
            _meterNames.Add(ValidateMeterName(name));
        }

        _filterTagKey = filterTagKey;
        _filterTagValue = filterTagValue;

        _listener = new MeterListener
        {
            InstrumentPublished = OnInstrumentPublished,
        };
        _listener.SetMeasurementEventCallback<long>(OnLongMeasurement);
        _listener.SetMeasurementEventCallback<int>(OnIntMeasurement);
        _listener.SetMeasurementEventCallback<short>(OnShortMeasurement);
        _listener.SetMeasurementEventCallback<byte>(OnByteMeasurement);
        _listener.SetMeasurementEventCallback<double>(OnDoubleMeasurement);
        _listener.SetMeasurementEventCallback<float>(OnFloatMeasurement);
        _listener.SetMeasurementEventCallback<decimal>(OnDecimalMeasurement);
        _listener.Start();
    }

    /// <summary>
    ///     Thread-safe snapshot of recorded measurements matching this capture scope.
    /// </summary>
    public IReadOnlyList<RecordedMeasurement> Measurements
    {
        get
        {
            lock (_sync)
            {
                return [.. _measurements];
            }
        }
    }

    /// <summary>
    ///     Activates an async-local tag filter scoped to this <see cref="ScopedMetricCapture" /> instance
    ///     for the duration of the returned scope.
    /// </summary>
    /// <param name="tagKey">The required tag key.</param>
    /// <param name="tagValue">
    ///     The required tag value. When <see langword="null" />, any measurement containing
    ///     <paramref name="tagKey" /> matches regardless of value.
    /// </param>
    /// <returns>An idempotent disposable scope restoring the previous ambient filter.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="tagKey" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public IDisposable EnterScope(string tagKey, object? tagValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tagKey);
        var previous = _ambientFilter.Value;
        _ambientFilter.Value = new ScopeFilter(tagKey, tagValue);
        return new ScopeRestore(_ambientFilter, previous);
    }

    /// <summary>
    ///     Stops listening for metric measurements and releases listener resources.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _listener.Dispose();
    }

    /// <summary>
    ///     Enables measurement events for instruments published by configured meters.
    /// </summary>
    /// <param name="instrument">The newly published instrument.</param>
    /// <param name="listener">The active listener.</param>
    private void OnInstrumentPublished(Instrument instrument, MeterListener listener)
    {
        if (_meterNames.Contains(instrument.Meter.Name))
        {
            listener.EnableMeasurementEvents(instrument);
        }
    }

    /// <summary>
    ///     Handles a <see cref="long" /> measurement event.
    /// </summary>
    /// <param name="instrument">The source instrument.</param>
    /// <param name="measurement">The recorded integer value.</param>
    /// <param name="tags">Associated measurement tags.</param>
    /// <param name="state">Optional listener state.</param>
    private void OnLongMeasurement(
        Instrument instrument,
        long measurement,
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        object? state)
    {
        Record(instrument, measurement, measurement, tags);
    }

    /// <summary>
    ///     Handles an <see cref="int" /> measurement event.
    /// </summary>
    /// <param name="instrument">The source instrument.</param>
    /// <param name="measurement">The recorded integer value.</param>
    /// <param name="tags">Associated measurement tags.</param>
    /// <param name="state">Optional listener state.</param>
    private void OnIntMeasurement(
        Instrument instrument,
        int measurement,
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        object? state)
    {
        Record(instrument, measurement, measurement, tags);
    }

    /// <summary>
    ///     Handles a <see cref="short" /> measurement event.
    /// </summary>
    /// <param name="instrument">The source instrument.</param>
    /// <param name="measurement">The recorded integer value.</param>
    /// <param name="tags">Associated measurement tags.</param>
    /// <param name="state">Optional listener state.</param>
    private void OnShortMeasurement(
        Instrument instrument,
        short measurement,
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        object? state)
    {
        Record(instrument, measurement, measurement, tags);
    }

    /// <summary>
    ///     Handles a <see cref="byte" /> measurement event.
    /// </summary>
    /// <param name="instrument">The source instrument.</param>
    /// <param name="measurement">The recorded byte value.</param>
    /// <param name="tags">Associated measurement tags.</param>
    /// <param name="state">Optional listener state.</param>
    private void OnByteMeasurement(
        Instrument instrument,
        byte measurement,
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        object? state)
    {
        Record(instrument, measurement, measurement, tags);
    }

    /// <summary>
    ///     Handles a <see cref="double" /> measurement event.
    /// </summary>
    /// <param name="instrument">The source instrument.</param>
    /// <param name="measurement">The recorded floating-point value.</param>
    /// <param name="tags">Associated measurement tags.</param>
    /// <param name="state">Optional listener state.</param>
    private void OnDoubleMeasurement(
        Instrument instrument,
        double measurement,
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        object? state)
    {
        Record(instrument, measurement, null, tags);
    }

    /// <summary>
    ///     Handles a <see cref="float" /> measurement event.
    /// </summary>
    /// <param name="instrument">The source instrument.</param>
    /// <param name="measurement">The recorded floating-point value.</param>
    /// <param name="tags">Associated measurement tags.</param>
    /// <param name="state">Optional listener state.</param>
    private void OnFloatMeasurement(
        Instrument instrument,
        float measurement,
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        object? state)
    {
        Record(instrument, measurement, null, tags);
    }

    /// <summary>
    ///     Handles a <see cref="decimal" /> measurement event.
    /// </summary>
    /// <param name="instrument">The source instrument.</param>
    /// <param name="measurement">The recorded decimal value.</param>
    /// <param name="tags">Associated measurement tags.</param>
    /// <param name="state">Optional listener state.</param>
    private void OnDecimalMeasurement(
        Instrument instrument,
        decimal measurement,
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        object? state)
    {
        Record(instrument, (double)measurement, null, tags);
    }

    /// <summary>
    ///     Filters and appends a captured measurement under the instance lock.
    /// </summary>
    /// <param name="instrument">The source instrument.</param>
    /// <param name="value">The numeric value as a double.</param>
    /// <param name="longValue">The exact integer value when recorded as an integer.</param>
    /// <param name="tags">Associated tags.</param>
    private void Record(
        Instrument instrument,
        double value,
        long? longValue,
        ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        if (!MatchesFilter(tags, _filterTagKey, _filterTagValue))
        {
            return;
        }

        if (_ambientFilter.Value is { } ambient && !MatchesFilter(tags, ambient.TagKey, ambient.TagValue))
        {
            return;
        }

        var tagMap = new Dictionary<string, object?>(tags.Length, StringComparer.Ordinal);
        foreach (var pair in tags)
        {
            tagMap[pair.Key] = pair.Value;
        }

        var entry = new RecordedMeasurement
        {
            MeterName = instrument.Meter.Name,
            InstrumentName = instrument.Name,
            Value = value,
            LongValue = longValue,
            Tags = tagMap,
        };

        lock (_sync)
        {
            _measurements.Add(entry);
        }
    }

    /// <summary>
    ///     Returns whether <paramref name="tags" /> satisfies the optional key/value filter.
    /// </summary>
    /// <param name="tags">The measurement tags.</param>
    /// <param name="requiredKey">The optional required tag key.</param>
    /// <param name="requiredValue">
    ///     The optional required tag value; <see langword="null" /> matches any measurement containing
    ///     <paramref name="requiredKey" />.
    /// </param>
    /// <returns><see langword="true" /> when the measurement matches.</returns>
    private static bool MatchesFilter(
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        string? requiredKey,
        object? requiredValue)
    {
        if (requiredKey is null)
        {
            return true;
        }

        foreach (var pair in tags)
        {
            if (string.Equals(pair.Key, requiredKey, StringComparison.Ordinal))
            {
                return requiredValue is null || Equals(pair.Value, requiredValue);
            }
        }

        return false;
    }

    /// <summary>
    ///     Validates a non-empty meter name.
    /// </summary>
    /// <param name="meterName">The candidate meter name.</param>
    /// <returns>The validated meter name.</returns>
    private static string ValidateMeterName(string meterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(meterName);
        return meterName;
    }

    /// <summary>
    ///     Stores an ambient tag filter key/value pair.
    /// </summary>
    /// <param name="TagKey">The required tag key.</param>
    /// <param name="TagValue">The required tag value.</param>
    private sealed record ScopeFilter(string TagKey, object? TagValue);

    /// <summary>
    ///     Restores the previous ambient metric scope filter on disposal.
    /// </summary>
    private sealed class ScopeRestore : IDisposable
    {
        /// <summary>
        ///     The owning capture's async-local filter slot.
        /// </summary>
        private readonly AsyncLocal<ScopeFilter?> _filterSlot;

        /// <summary>
        ///     Previous ambient filter captured before entering the scope.
        /// </summary>
        private readonly ScopeFilter? _previous;

        /// <summary>
        ///     Tracks whether this scope has already been disposed.
        /// </summary>
        private int _disposed;

        /// <summary>
        ///     Captures the prior ambient filter to restore on disposal.
        /// </summary>
        /// <param name="filterSlot">The owning capture's async-local filter slot.</param>
        /// <param name="previous">The prior ambient filter.</param>
        public ScopeRestore(AsyncLocal<ScopeFilter?> filterSlot, ScopeFilter? previous)
        {
            _filterSlot = filterSlot;
            _previous = previous;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _filterSlot.Value = _previous;
        }
    }
}
