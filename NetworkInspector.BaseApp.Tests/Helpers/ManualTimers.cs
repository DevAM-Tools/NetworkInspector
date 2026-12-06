// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>A clock with timers that only move when the test advances it: timestamps in 100 ns ticks, timers fire
/// inside
/// <see cref="Advance"/> on the calling thread in due order.</summary>
/// <remarks>Thread-safe: one lock guards the timer list and the clock; callbacks run outside the lock, so a callback
/// may arm a timer.</remarks>
internal sealed class ManualTimers : TimeProvider
{
    /// <summary>Guards the clock and the timers.</summary>
    private readonly Lock _Lock = new();

    /// <summary>The timers.</summary>
    private readonly List<Timer> _Timers = [];

    /// <summary>The clock in ticks.</summary>
    private long _Now;

    /// <inheritdoc/>
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc/>
    public override long GetTimestamp()
    {
        lock (_Lock)
        {
            return _Now;
        }
    }

    /// <inheritdoc/>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Timer timer = new(this, callback, state);
        lock (_Lock)
        {
            _Timers.Add(timer);
        }

        _ = timer.Change(dueTime, period);
        return timer;
    }

    /// <summary>How many timers are armed now.</summary>
    public int Armed
    {
        get
        {
            lock (_Lock)
            {
                return _Timers.Count(static timer => timer.Due is not null);
            }
        }
    }

    /// <summary>Moves the clock and fires every timer that falls due, in due order (a timer armed by a callback fires
    /// too when due).</summary>
    /// <param name="delta">How far.</param>
    public void Advance(TimeSpan delta)
    {
        long end;
        lock (_Lock)
        {
            end = _Now + delta.Ticks;
        }

        while (true)
        {
            Timer? next;
            lock (_Lock)
            {
                next = _Timers.Where(timer => timer.Due is { } due && due <= end).MinBy(static timer => timer.Due);
                if (next is null)
                {
                    _Now = end;
                    return;
                }

                _Now = Math.Max(_Now, next.Due!.Value);
                next.Due = null;
            }

            next.Fire();
        }
    }

    /// <summary>One manual timer (one-shot; a period is not used by the code under test).</summary>
    /// <param name="owner">The clock.</param>
    /// <param name="callback">The callback.</param>
    /// <param name="state">Its state.</param>
    private sealed class Timer(ManualTimers owner, TimerCallback callback, object? state) : ITimer
    {
        /// <summary>The due tick, or null while disarmed (guarded by the owner's lock).</summary>
        internal long? Due { get; set; }

        /// <summary>Runs the callback.</summary>
        internal void Fire() => callback(state);

        /// <inheritdoc/>
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (owner._Lock)
            {
                Due = dueTime == Timeout.InfiniteTimeSpan
                    ? null
                    : owner._Now + dueTime.Ticks;
            }

            return true;
        }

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
