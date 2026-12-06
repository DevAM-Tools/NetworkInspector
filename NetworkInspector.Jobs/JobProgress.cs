// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs;

/// <summary>
/// Progress of one job: a status text, a fraction, or a count with an optional total. Written by the job's work; read
/// by any
/// thread with <see cref="Read"/>, which returns a consistent snapshot. Thread-safe for any number of writers and
/// readers.
/// </summary>
/// <remarks>
/// Perf: a report costs one uncontended compare-exchange and up to three volatile writes and allocates nothing; a
/// status text
/// is published as a reference, not copied. Rejected: a lock per report (a reader would make the job wait) and
/// Interlocked per
/// field (a reader could combine a new count with an old total).
/// Invariant: several writers are serialized by the compare-exchange that claims a write, so the sequence is even after
/// every
/// write and no count is lost; a reader never spins on a write that cannot finish.
/// </remarks>
/// <seealso cref="JobProgressSnapshot"/>
public sealed class JobProgress
{
    #region Configuration and state

    /// <summary>Marks an unset start or end timestamp; a TimeProvider timestamp is never this value.</summary>
    private const long _Unset = long.MinValue;

    /// <summary>The clock that turns the start and end timestamps into a rate.</summary>
    private readonly TimeProvider _Time;

    /// <summary>Even: stable. Odd: a write is in progress. Claimed by a writer with a compare-exchange from an even
    /// value, ended
    /// with a volatile write; read by readers with Volatile.Read.</summary>
    private int _Sequence;

    /// <summary>The last status text; Volatile access only.</summary>
    private string? _Status;

    /// <summary>The last explicit fraction in [0, 1]; NaN while none was set. Volatile access only.</summary>
    private double _Fraction = double.NaN;

    /// <summary>Units done; Volatile access only.</summary>
    private long _Count;

    /// <summary>Units in total; -1 while unknown. Volatile access only.</summary>
    private long _Total = -1;

    /// <summary>TimeProvider timestamp of the start; <see cref="_Unset"/> before. Written once by the
    /// manager.</summary>
    private long _StartTimestamp = _Unset;

    /// <summary>TimeProvider timestamp of the end; <see cref="_Unset"/> before. Written once by the manager.</summary>
    private long _EndTimestamp = _Unset;

    /// <summary>Creates the progress of one job; only the manager calls it.</summary>
    /// <param name="time">The manager's clock.</param>
    internal JobProgress(TimeProvider time)
    {
        _Time = time;
    }

    #endregion

    #region Reporting (the job's work)

    /// <summary>Publishes a status text; the reference is published, not copied.</summary>
    /// <param name="text">The text; not <see langword="null"/>; may be empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public void SetStatus(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        int sequence = _BeginWrite();
        Volatile.Write(ref _Status, text);
        _EndWrite(sequence);
    }

    /// <summary>Publishes a fraction; clamped to [0, 1]; <see cref="double.NaN"/> is ignored (no change, no exception).</summary>
    /// <param name="fraction">The fraction done.</param>
    public void SetFraction(double fraction)
    {
        // NaN carries no progress; ignoring it keeps a computed fraction of 0/0 from erasing the last good value.
        if (double.IsNaN(fraction))
        {
            return;
        }

        double clamped = Math.Clamp(fraction, 0, 1);
        int sequence = _BeginWrite();
        Volatile.Write(ref _Fraction, clamped);
        _EndWrite(sequence);
    }

    /// <summary>Publishes the count done and the total.</summary>
    /// <param name="done">Units done; at least 0.</param>
    /// <param name="total">Units in total, or -1 when unknown; at least -1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="done"/> is negative or <paramref name="total"/> is below -1.</exception>
    public void SetCount(long done, long total = -1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(done);
        ArgumentOutOfRangeException.ThrowIfLessThan(total, -1);

        int sequence = _BeginWrite();
        Volatile.Write(ref _Count, done);
        Volatile.Write(ref _Total, total);
        _EndWrite(sequence);
    }

    /// <summary>Adds to the count done. Allocation-free; meant for a per-item loop.</summary>
    /// <param name="delta">Units to add; at least 0.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="delta"/> is negative.</exception>
    /// <exception cref="OverflowException">The count would exceed <see cref="long.MaxValue"/>.</exception>
    public void AddCount(long delta)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(delta);

        // The sum is read inside the claimed write, so two writers that add at once never lose a count. Invariant: an overflow
        // throws inside the write, and the finally block still ends it, so the sequence turns even and readers go on.
        int sequence = _BeginWrite();
        try
        {
            Volatile.Write(ref _Count, checked(Volatile.Read(ref _Count) + delta));
        }
        finally
        {
            _EndWrite(sequence);
        }
    }

    /// <summary>Starts a write: moves the sequence from even to odd with one compare-exchange. A concurrent writer finds an odd
    /// value and spins until the first one ended, so the sequence never stays odd.</summary>
    /// <returns>The even sequence before the write.</returns>
    /// <remarks>Invariant: store-store order. The compare-exchange is a full fence, so no field store of this write becomes
    /// visible before the odd sequence (a release write alone does not keep later stores behind it on ARM64).</remarks>
    private int _BeginWrite()
    {
        SpinWait spinner = default;
        while (true)
        {
            int sequence = Volatile.Read(ref _Sequence);
            if ((sequence & 1) == 0 && Interlocked.CompareExchange(ref _Sequence, sequence + 1, sequence) == sequence)
            {
                return sequence;
            }

            spinner.SpinOnce();
        }
    }

    /// <summary>Ends a write: the even sequence publishes the fields (release).</summary>
    /// <param name="sequence">The value <see cref="_BeginWrite"/> returned.</param>
    private void _EndWrite(int sequence) => Volatile.Write(ref _Sequence, sequence + 2);

    #endregion

    #region Reading (any thread)

    /// <summary>
    /// Reads a consistent snapshot: retries while a write is in progress or happened during the read. Never blocks the writer.
    /// </summary>
    /// <returns>The snapshot; <see cref="JobProgressSnapshot.RatePerSecond"/> is count per second since the start (0 before).</returns>
    /// <remarks>Cost: four volatile loads and one fence per attempt; no allocation (the snapshot is a struct).</remarks>
    public JobProgressSnapshot Read()
    {
        SpinWait spinner = default;
        while (true)
        {
            int before = Volatile.Read(ref _Sequence);
            if ((before & 1) == 0)
            {
                string? status = Volatile.Read(ref _Status);
                double fraction = Volatile.Read(ref _Fraction);
                long count = Volatile.Read(ref _Count);
                long total = Volatile.Read(ref _Total);

                // Invariant: the four loads finish before the second sequence load; acquire alone does not keep them before it.
                Interlocked.MemoryBarrier();
                if (Volatile.Read(ref _Sequence) == before)
                {
                    return _Compose(status, fraction, count, total);
                }
            }

            spinner.SpinOnce();
        }
    }

    /// <summary>Builds the snapshot: the fraction from count and total when the total is known, else the explicit fraction.</summary>
    /// <param name="status">The status text read.</param>
    /// <param name="fraction">The explicit fraction read; NaN while none was set.</param>
    /// <param name="count">The count read.</param>
    /// <param name="total">The total read; -1 when unknown.</param>
    /// <returns>The snapshot with the shown fraction and the rate.</returns>
    private JobProgressSnapshot _Compose(string? status, double fraction, long count, long total)
    {
        double? shown = total > 0
            ? Math.Clamp((double)count / total, 0, 1)
            : _ExplicitFraction(fraction);
        return new JobProgressSnapshot(status, shown, count, total, _Rate(count));
    }

    /// <summary>The explicit fraction, or <see langword="null"/> while none was set.</summary>
    /// <param name="fraction">The explicit fraction read; NaN while none was set.</param>
    /// <returns>The fraction, or <see langword="null"/> for NaN.</returns>
    private static double? _ExplicitFraction(double fraction) => double.IsNaN(fraction)
        ? null
        : fraction;

    /// <summary>Count per second from the start to the end (or to now while running); 0 before the start or at zero time.</summary>
    /// <param name="count">The count read.</param>
    /// <returns>Units per second.</returns>
    private double _Rate(long count)
    {
        long start = Volatile.Read(ref _StartTimestamp);
        if (start == _Unset)
        {
            return 0;
        }

        long end = Volatile.Read(ref _EndTimestamp);
        long until = end == _Unset
            ? _Time.GetTimestamp()
            : end;
        double seconds = _Time.GetElapsedTime(start, until).TotalSeconds;
        return seconds > 0
            ? count / seconds
            : 0;
    }

    /// <summary>Records the start timestamp; the manager calls it once when the job becomes Running.</summary>
    /// <param name="timestamp">A timestamp of the manager's <see cref="TimeProvider"/>.</param>
    internal void MarkStarted(long timestamp) => Volatile.Write(ref _StartTimestamp, timestamp);

    /// <summary>Records the end timestamp; the manager calls it once before the end state is published.</summary>
    /// <param name="timestamp">A timestamp of the manager's <see cref="TimeProvider"/>.</param>
    internal void MarkEnded(long timestamp) => Volatile.Write(ref _EndTimestamp, timestamp);

    #endregion
}

/// <summary>One consistent reading of a job's progress.</summary>
/// <param name="Status">The last status text, or <see langword="null"/>.</param>
/// <param name="Fraction">Count over total when the total is above 0, else the last explicit fraction, else
/// <see langword="null"/>.</param>
/// <param name="Count">Units done.</param>
/// <param name="Total">Units in total; -1 when unknown.</param>
/// <param name="RatePerSecond">Count per second since the start; 0 before the start.</param>
public readonly record struct JobProgressSnapshot(string? Status, double? Fraction, long Count, long Total,
    double RatePerSecond);
