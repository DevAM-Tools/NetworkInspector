// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs.Tests.Helpers;

/// <summary>
/// A clock that moves only when a test moves it: the wall time and the timestamp advance together through
/// <see cref="Advance"/>.
/// Thread-safe: both values are read and written with Interlocked, so a job thread may read the clock while the test
/// advances it.
/// </summary>
/// <remarks>Timers are not overridden: a test that needs a timer (a wait of <see cref="JobManager.StopAllAsync"/>) uses
/// <see cref="TimeProvider.System"/>.</remarks>
internal sealed class ManualTimeProvider : TimeProvider
{
    /// <summary>The wall time in UTC ticks; Interlocked access only.</summary>
    private long _UtcTicks = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks;

    /// <summary>The timestamp in ticks of <see cref="TimestampFrequency"/>; Interlocked access only.</summary>
    private long _Timestamp = 1_000_000;

    /// <summary>The wall time now.</summary>
    /// <returns>The current fake UTC time.</returns>
    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _UtcTicks), TimeSpan.Zero);

    /// <summary>The timestamp now, in ticks of 100 ns.</summary>
    /// <returns>The current fake timestamp.</returns>
    public override long GetTimestamp() => Interlocked.Read(ref _Timestamp);

    /// <summary>Ticks per second of <see cref="GetTimestamp"/>: 10,000,000 (100 ns per tick).</summary>
    public override long TimestampFrequency => 10_000_000;

    /// <summary>Moves the wall time and the timestamp forward together.</summary>
    /// <param name="delta">How far; at least zero.</param>
    public void Advance(TimeSpan delta)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(delta, TimeSpan.Zero);
        _ = Interlocked.Add(ref _UtcTicks, delta.Ticks);
        _ = Interlocked.Add(ref _Timestamp, delta.Ticks);
    }
}
