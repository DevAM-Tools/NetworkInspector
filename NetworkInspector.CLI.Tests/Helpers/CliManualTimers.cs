// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Tests;

/// <summary>
/// Deterministic in-memory <see cref="TimeProvider"/> whose timers fire only when <see cref="Advance"/> moves the
/// clock.
/// </summary>
/// <remarks>Thread-safe: a short <see cref="Lock"/> guards clock ticks and timer entries; callbacks execute outside the
/// lock.</remarks>
internal sealed class CliManualTimers : TimeProvider
{
    #region State and clock

    private readonly Lock _Gate = new();
    private readonly List<ManualTimer> _Timers = [];
    private long _NowTicks;

    /// <inheritdoc/>
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc/>
    public override long GetTimestamp()
    {
        lock (_Gate)
        {
            return _NowTicks;
        }
    }

    /// <inheritdoc/>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ManualTimer timer = new(this, callback, state);
        lock (_Gate)
        {
            _Timers.Add(timer);
        }

        _ = timer.Change(dueTime, period);
        return timer;
    }

    /// <summary>Advances the clock by <paramref name="delta"/> and invokes every timer callback that falls due in
    /// order.</summary>
    /// <param name="delta">Elapsed duration to simulate.</param>
    internal void Advance(TimeSpan delta)
    {
        long target;
        lock (_Gate)
        {
            target = _NowTicks + delta.Ticks;
        }

        while (true)
        {
            ManualTimer? dueTimer = null;
            lock (_Gate)
            {
                for (int i = 0; i < _Timers.Count; i++)
                {
                    ManualTimer candidate = _Timers[i];
                    if (candidate.DueTicks is { } due && due <= target
                        && (dueTimer is null || due < dueTimer.DueTicks))
                    {
                        dueTimer = candidate;
                    }
                }

                if (dueTimer is null)
                {
                    _NowTicks = target;
                    return;
                }

                _NowTicks = Math.Max(_NowTicks, dueTimer.DueTicks!
                    .Value); // Invariant: selected timer had non-null DueTicks.
                dueTimer.DueTicks = null;
            }

            dueTimer.Fire();
        }
    }

    #endregion

    #region Timer implementation

    private sealed class ManualTimer(CliManualTimers owner, TimerCallback callback, object? state) : ITimer
    {
        internal long? DueTicks { get; set; }

        internal void Fire() => callback(state);

        /// <inheritdoc/>
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (owner._Gate)
            {
                DueTicks = dueTime == Timeout.InfiniteTimeSpan
                    ? null
                    : owner._NowTicks + dueTime.Ticks;
            }

            return true;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            lock (owner._Gate)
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

    #endregion
}
