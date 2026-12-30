using System.Diagnostics;

namespace LiteVerify.Diagnostics;

/// <summary>
///     Captures <see cref="Activity" /> instances belonging to a single scoped <see cref="ActivityTraceId" />
///     so parallel verification tests never observe one another's traces.
/// </summary>
/// <remarks>
///     Dispose the capture scope when the test finishes to unregister the <see cref="ActivityListener" />,
///     stop any synthetic root activity, and restore the previous <see cref="Activity.Current" />.
///     <see cref="Dispose" /> is idempotent and <see cref="Activities" /> returns a thread-safe snapshot.
/// </remarks>
public sealed class ScopedActivityCapture : IDisposable
{
    /// <summary>
    ///     Set of <see cref="ActivitySource" /> names listened to by this capture scope.
    /// </summary>
    private readonly HashSet<string> _sourceNames;

    /// <summary>
    ///     Listener registered for the lifetime of this capture scope.
    /// </summary>
    private readonly ActivityListener _listener;

    /// <summary>
    ///     Optional root activity started by this scope when no ambient activity existed.
    /// </summary>
    private readonly Activity? _rootActivity;

    /// <summary>
    ///     Previous <see cref="Activity.Current" /> restored when this scope disposes.
    /// </summary>
    private readonly Activity? _previousActivity;

    /// <summary>
    ///     Trace identifier used to isolate captured activities to this scope.
    /// </summary>
    private readonly ActivityTraceId _traceId;

    /// <summary>
    ///     Synchronizes access to <see cref="_activities" />.
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    ///     Recorded activities belonging to <see cref="_traceId" />.
    /// </summary>
    private readonly List<Activity> _activities = [];

    /// <summary>
    ///     Tracks whether this scope has already been disposed.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Creates an activity capture scope listening to a single <see cref="ActivitySource" />.
    /// </summary>
    /// <param name="sourceName">The <see cref="ActivitySource" /> name to capture.</param>
    /// <param name="operationName">Optional operation name when creating a new root activity.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="sourceName" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public ScopedActivityCapture(string sourceName, string? operationName = null)
        : this([ValidateSourceName(sourceName)], operationName)
    {
    }

    /// <summary>
    ///     Creates an activity capture scope listening to the specified <see cref="ActivitySource" /> names.
    /// </summary>
    /// <param name="sourceNames">The <see cref="ActivitySource" /> names to capture.</param>
    /// <param name="operationName">Optional operation name when creating a new root activity.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="sourceNames" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="sourceNames" /> is empty or contains blank entries.
    /// </exception>
    public ScopedActivityCapture(IReadOnlyCollection<string> sourceNames, string? operationName = null)
    {
        ArgumentNullException.ThrowIfNull(sourceNames);
        if (sourceNames.Count == 0)
        {
            throw new ArgumentException("At least one activity source name is required.", nameof(sourceNames));
        }

        _sourceNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in sourceNames)
        {
            _sourceNames.Add(ValidateSourceName(name));
        }

        _previousActivity = Activity.Current;
        if (_previousActivity is not null)
        {
            _traceId = _previousActivity.TraceId;
        }
        else
        {
            var root = new Activity(string.IsNullOrWhiteSpace(operationName) ? "LiteVerify.Scope" : operationName);
            root.SetIdFormat(ActivityIdFormat.W3C);
            root.Start();
            _rootActivity = root;
            _traceId = root.TraceId;
        }

        _listener = new ActivityListener
        {
            ShouldListenTo = source => _sourceNames.Contains(source.Name),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = OnActivityStopped,
        };

        ActivitySource.AddActivityListener(_listener);
    }

    /// <summary>
    ///     Trace identifier bound to this capture scope.
    /// </summary>
    public ActivityTraceId TraceId => _traceId;

    /// <summary>
    ///     Thread-safe snapshot of completed activities recorded for <see cref="TraceId" />.
    /// </summary>
    public IReadOnlyList<Activity> Activities
    {
        get
        {
            lock (_sync)
            {
                return [.. _activities];
            }
        }
    }

    /// <summary>
    ///     Stops listening and restores the previous ambient <see cref="Activity.Current" />.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _listener.Dispose();
        if (_rootActivity is not null)
        {
            _rootActivity.Stop();
            _rootActivity.Dispose();
        }

        Activity.Current = _previousActivity;
    }

    /// <summary>
    ///     Records a stopped activity if it belongs to this scope's trace identifier.
    /// </summary>
    /// <param name="activity">The stopped activity.</param>
    private void OnActivityStopped(Activity activity)
    {
        if (activity.TraceId != _traceId)
        {
            return;
        }

        lock (_sync)
        {
            _activities.Add(activity);
        }
    }

    /// <summary>
    ///     Validates a non-empty activity source name.
    /// </summary>
    /// <param name="sourceName">The candidate source name.</param>
    /// <returns>The validated source name.</returns>
    private static string ValidateSourceName(string sourceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceName);
        return sourceName;
    }
}
