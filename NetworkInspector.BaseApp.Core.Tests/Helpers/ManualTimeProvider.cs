// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Helpers;

/// <summary>
/// A clock that moves only when a test moves it: the wall time and the timestamp advance together, and timers created
/// through
/// <see cref="CreateTimer"/> fire inside <see cref="Advance"/> when their due time is reached. Thread-safe: the time is
/// read and
/// written with Interlocked, the timer list under a lock; callbacks run on the thread that advances, outside the lock.
/// </summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    /// <summary>Guards <see cref="_Timers"/>.</summary>
    private readonly Lock _Lock = new();

    /// <summary>Every timer that is not disposed.</summary>
    private readonly List<ManualTimer> _Timers = [];

    /// <summary>The wall time in UTC ticks; Interlocked access only. The timestamp uses the same ticks.</summary>
    private long _UtcTicks = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks;

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _UtcTicks), TimeSpan.Zero);

    /// <summary>The timestamp now: the manual time in ticks, so a monotonic reader follows the same clock.</summary>
    /// <returns>The timestamp.</returns>
    public override long GetTimestamp() => Interlocked.Read(ref _UtcTicks);

    /// <summary>Ticks per second of <see cref="GetTimestamp"/>.</summary>
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <summary>Timers whose due time is not infinite.</summary>
    internal int ArmedTimers
    {
        get
        {
            lock (_Lock)
            {
                return _Timers.Count(static timer => timer.IsArmed);
            }
        }
    }

    /// <summary>Sets the wall time; timers do not fire.</summary>
    /// <param name="time">The new time.</param>
    internal void SetUtcNow(DateTimeOffset time) => Interlocked.Exchange(ref _UtcTicks, time.UtcTicks);

    /// <summary>Moves the time forward and fires every timer that became due, in due order.</summary>
    /// <param name="delta">How far; at least zero.</param>
    internal void Advance(TimeSpan delta)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(delta, TimeSpan.Zero);
        long now = Interlocked.Add(ref _UtcTicks, delta.Ticks);
        while (true)
        {
            ManualTimer? due;
            lock (_Lock)
            {
                due = _Timers.Where(timer => timer.IsArmed && timer.DueTicks <= now).OrderBy(static timer => timer
                    .DueTicks).FirstOrDefault();
                due?.Reschedule();
            }

            if (due is null)
            {
                return;
            }

            due.Fire();
        }
    }

    /// <inheritdoc/>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ManualTimer timer = new(this, callback, state);
        lock (_Lock)
        {
            _Timers.Add(timer);
        }

        _ = timer.Change(dueTime, period);
        return timer;
    }

    /// <summary>A timer of the manual clock.</summary>
    /// <param name="owner">The clock.</param>
    /// <param name="callback">The callback.</param>
    /// <param name="state">Its state.</param>
    private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        /// <summary>Period in ticks; 0 for a one-shot timer.</summary>
        private long _PeriodTicks;

        /// <summary>Due time in ticks; <see cref="long.MaxValue"/> when not armed.</summary>
        internal long DueTicks { get; private set; } = long.MaxValue;

        /// <summary>Whether the timer has a due time.</summary>
        internal bool IsArmed => DueTicks != long.MaxValue;

        /// <inheritdoc/>
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (owner._Lock)
            {
                DueTicks = dueTime == Timeout.InfiniteTimeSpan
                    ? long.MaxValue
                    : Interlocked.Read(ref owner._UtcTicks) + dueTime.Ticks;
                _PeriodTicks = period == Timeout.InfiniteTimeSpan
                    ? 0
                    : period.Ticks;
            }

            return true;
        }

        /// <summary>Moves the due time to the next period, or disarms a one-shot timer. Called under the clock
        /// lock.</summary>
        internal void Reschedule()
        {
            DueTicks = _PeriodTicks > 0
                ? DueTicks + _PeriodTicks
                : long.MaxValue;
        }

        /// <summary>Runs the callback.</summary>
        internal void Fire() => callback(state);

        /// <inheritdoc/>
        public void Dispose()
        {
            lock (owner._Lock)
            {
                _ = owner._Timers.Remove(this);
            }
        }

        /// <inheritdoc/>
        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
