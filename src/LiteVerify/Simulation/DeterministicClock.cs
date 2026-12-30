using LiteVerify.Abstractions.Determinism;

namespace LiteVerify.Simulation;

/// <summary>
///     Deterministic <see cref="SimulatedClock" /> inheriting <see cref="TimeProvider" /> with instant
///     virtual time progression and deterministic timer firing.
/// </summary>
public sealed class DeterministicClock : SimulatedClock
{
    /// <summary>
    ///     Synchronizes clock advances and timer registration.
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    ///     Tracks active timers registered through <see cref="CreateTimer" />.
    /// </summary>
    private readonly List<SimulatedTimer> _timers = [];

    /// <summary>
    ///     Current virtual UTC timestamp.
    /// </summary>
    private DateTimeOffset _utcNow;

    /// <summary>
    ///     Monotonic virtual timestamp counter in ticks for <see cref="GetTimestamp" />.
    /// </summary>
    private long _timestampTicks;

    /// <summary>
    ///     Current local timezone returned by <see cref="LocalTimeZone" />.
    /// </summary>
    private TimeZoneInfo _localTimeZone;

    /// <summary>
    ///     Creates a deterministic clock starting at <paramref name="startUtc" />.
    /// </summary>
    /// <param name="startUtc">The initial virtual UTC time.</param>
    /// <param name="localTimeZone">Optional local timezone; defaults to <see cref="TimeZoneInfo.Utc" />.</param>
    public DeterministicClock(DateTimeOffset startUtc, TimeZoneInfo? localTimeZone = null)
    {
        _utcNow = startUtc.ToUniversalTime();
        _timestampTicks = 0;
        _localTimeZone = localTimeZone ?? TimeZoneInfo.Utc;
    }

    /// <inheritdoc />
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc />
    public override TimeZoneInfo LocalTimeZone
    {
        get
        {
            lock (_sync)
            {
                return _localTimeZone;
            }
        }
    }

    /// <inheritdoc />
    public override void SetLocalTimeZone(TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);
        lock (_sync)
        {
            _localTimeZone = timeZone;
        }
    }

    /// <inheritdoc />
    public override bool AdvanceToNextTimer()
    {
        SimulatedTimer? earliest = null;

        lock (_sync)
        {
            foreach (var timer in _timers)
            {
                if (!timer.IsActive)
                {
                    continue;
                }

                if (earliest is null || timer.NextDueUtc < earliest.NextDueUtc)
                {
                    earliest = timer;
                }
            }

            if (earliest is null)
            {
                return false;
            }

            var targetUtc = earliest.NextDueUtc > _utcNow ? earliest.NextDueUtc : _utcNow;
            var deltaTicks = (targetUtc - _utcNow).Ticks;
            _utcNow = targetUtc;
            _timestampTicks += deltaTicks;
            earliest.AdvanceSchedule(targetUtc);
        }

        earliest.InvokeCallback();
        return true;
    }

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow()
    {
        lock (_sync)
        {
            return _utcNow;
        }
    }

    /// <inheritdoc />
    public override long GetTimestamp()
    {
        lock (_sync)
        {
            return _timestampTicks;
        }
    }

    /// <inheritdoc />
    public override void Advance(TimeSpan delta)
    {
        if (delta < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(delta), "Virtual clock cannot move backward.");
        }

        DateTimeOffset target;
        SimulatedTimer? dueTimer = null;

        lock (_sync)
        {
            target = _utcNow.Add(delta);
            var nextInstant = target;

            foreach (var timer in _timers)
            {
                if (timer.IsActive &&
                    timer.NextDueUtc <= target &&
                    (dueTimer is null || timer.NextDueUtc < nextInstant))
                {
                    nextInstant = timer.NextDueUtc;
                    dueTimer = timer;
                }
            }

            var deltaTicks = (nextInstant - _utcNow).Ticks;
            _utcNow = nextInstant;
            _timestampTicks += deltaTicks;

            if (dueTimer is null)
            {
                return;
            }

            dueTimer.AdvanceSchedule(nextInstant);
        }

        dueTimer.InvokeCallback();
        AdvanceTo(target);
    }

    /// <inheritdoc />
    public override void AdvanceTo(DateTimeOffset targetUtc)
    {
        var normalizedTarget = targetUtc.ToUniversalTime();

        while (true)
        {
            SimulatedTimer? dueTimer = null;
            DateTimeOffset nextInstant;

            lock (_sync)
            {
                if (normalizedTarget < _utcNow)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(targetUtc),
                        "Target virtual instant cannot precede current virtual time.");
                }

                nextInstant = normalizedTarget;
                foreach (var timer in _timers)
                {
                    if (timer.IsActive &&
                        timer.NextDueUtc <= normalizedTarget &&
                        (dueTimer is null || timer.NextDueUtc < nextInstant))
                    {
                        nextInstant = timer.NextDueUtc;
                        dueTimer = timer;
                    }
                }

                var deltaTicks = (nextInstant - _utcNow).Ticks;
                _utcNow = nextInstant;
                _timestampTicks += deltaTicks;

                if (dueTimer is null)
                {
                    return;
                }

                dueTimer.AdvanceSchedule(nextInstant);
            }

            dueTimer.InvokeCallback();
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="callback" /> is <see langword="null" />.
    /// </exception>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ArgumentNullException.ThrowIfNull(callback);
        var timer = new SimulatedTimer(this, callback, state);
        lock (_sync)
        {
            _timers.Add(timer);
            timer.ChangeCore(_utcNow, dueTime, period);
        }

        return timer;
    }

    /// <summary>
    ///     Updates a timer schedule under the clock lock.
    /// </summary>
    /// <param name="timer">The timer to update.</param>
    /// <param name="dueTime">The new due time.</param>
    /// <param name="period">The new repeat period.</param>
    /// <returns><see langword="true" /> when updated.</returns>
    private bool ChangeTimer(SimulatedTimer timer, TimeSpan dueTime, TimeSpan period)
    {
        lock (_sync)
        {
            return timer.ChangeCore(_utcNow, dueTime, period);
        }
    }

    /// <summary>
    ///     Removes a disposed timer from the active timer list.
    /// </summary>
    /// <param name="timer">The timer to remove.</param>
    private void RemoveTimer(SimulatedTimer timer)
    {
        lock (_sync)
        {
            _timers.Remove(timer);
        }
    }

    /// <summary>
    ///     Deterministic timer controlled entirely by <see cref="DeterministicClock" />.
    /// </summary>
    private sealed class SimulatedTimer : ITimer
    {
        /// <summary>
        ///     Owning simulated clock.
        /// </summary>
        private readonly DeterministicClock _clock;

        /// <summary>
        ///     Timer callback.
        /// </summary>
        private readonly TimerCallback _callback;

        /// <summary>
        ///     Callback state object.
        /// </summary>
        private readonly object? _state;

        /// <summary>
        ///     Whether this timer has been disposed (0 = active, 1 = disposed).
        /// </summary>
        private int _disposed;

        /// <summary>
        ///     Repeat period when periodic, or <see cref="Timeout.InfiniteTimeSpan" />.
        /// </summary>
        private TimeSpan _period = Timeout.InfiniteTimeSpan;

        /// <summary>
        ///     Creates a simulated timer bound to <paramref name="clock" />.
        /// </summary>
        /// <param name="clock">The owning clock.</param>
        /// <param name="callback">The callback to invoke.</param>
        /// <param name="state">The user state.</param>
        public SimulatedTimer(DeterministicClock clock, TimerCallback callback, object? state)
        {
            _clock = clock;
            _callback = callback;
            _state = state;
        }

        /// <summary>
        ///     Whether this timer is currently armed.
        /// </summary>
        public bool IsActive { get; private set; }

        /// <summary>
        ///     Next virtual UTC instant when this timer fires.
        /// </summary>
        public DateTimeOffset NextDueUtc { get; private set; }

        /// <inheritdoc />
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            return _clock.ChangeTimer(this, dueTime, period);
        }

        /// <summary>
        ///     Updates due time and period while the owning clock lock is held.
        /// </summary>
        /// <param name="nowUtc">Current virtual time.</param>
        /// <param name="dueTime">Requested due time.</param>
        /// <param name="period">Requested period.</param>
        /// <returns><see langword="true" /> when not disposed.</returns>
        public bool ChangeCore(DateTimeOffset nowUtc, TimeSpan dueTime, TimeSpan period)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return false;
            }

            if (dueTime == Timeout.InfiniteTimeSpan)
            {
                IsActive = false;
                _period = Timeout.InfiniteTimeSpan;
                return true;
            }

            IsActive = true;
            NextDueUtc = nowUtc.Add(dueTime < TimeSpan.Zero ? TimeSpan.Zero : dueTime);
            _period = period;
            return true;
        }

        /// <summary>
        ///     Advances this timer's next schedule immediately prior to firing.
        /// </summary>
        /// <param name="firedAtUtc">The virtual instant at which the timer fired.</param>
        public void AdvanceSchedule(DateTimeOffset firedAtUtc)
        {
            if (_period == Timeout.InfiniteTimeSpan || _period <= TimeSpan.Zero)
            {
                IsActive = false;
                return;
            }

            NextDueUtc = firedAtUtc.Add(_period);
        }

        /// <summary>
        ///     Invokes the registered callback outside the clock lock.
        /// </summary>
        public void InvokeCallback()
        {
            if (Volatile.Read(ref _disposed) == 0)
            {
                _callback(_state);
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            IsActive = false;
            _clock.RemoveTimer(this);
        }

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
