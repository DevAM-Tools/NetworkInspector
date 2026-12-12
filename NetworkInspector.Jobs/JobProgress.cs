// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs;

/// <summary>
/// Progress of one job: a status text, a fraction, or a count with an optional total. Written by the job's work; read
/// by any thread with <see cref="Read()"/>, which returns a consistent snapshot. Thread-safe for any number of writers
/// and readers.
/// </summary>
/// <remarks>
/// Perf: a report costs one uncontended compare-exchange and volatile writes and allocates nothing; a status text is
/// published as a reference, not copied. Rejected: a lock per report (a reader would make the job wait) and
/// Interlocked per field (a reader could combine a new count with an old total).
/// Invariant: writers are serialized by the 64-bit seqlock compare-exchange, so the sequence is even after every write
/// and never wraps in practice (64-bit counter); <see cref="_StartTimestamp"/> and <see cref="_EndTimestamp"/> are
/// published under the same seqlock so <see cref="Read()"/> captures count and timestamps atomically together.
/// </remarks>
/// <seealso cref="JobProgressSnapshot"/>
public sealed class JobProgress
{
    #region Configuration and state

    /// <summary>The clock that turns the start and end timestamps into elapsed time and rate.</summary>
    private readonly TimeProvider _Time;

    /// <summary>64-bit seqlock counter. Even: stable. Odd: a write is in progress. Accessed via
    /// <see cref="Interlocked"/> so 32-bit processes cannot tear the 64-bit word.</summary>
    private long _Sequence;

    /// <summary>The last status text; Volatile access only.</summary>
    private string? _Status;

    /// <summary>The last explicit fraction in [0, 1]; NaN while none was set. Volatile access only.</summary>
    private double _Fraction = double.NaN;

    /// <summary>Units done; accessed via 64-bit atomic helpers so 32-bit processes never tear.</summary>
    private long _Count;

    /// <summary>Units in total; -1 while unknown. Accessed via 64-bit atomic helpers.</summary>
    private long _Total = -1;

    /// <summary>TimeProvider timestamp of the start; valid once <see cref="_HasStarted"/> is non-zero. Written once
    /// under the seqlock.</summary>
    private long _StartTimestamp;

    /// <summary>TimeProvider timestamp of the end; valid once <see cref="_HasEnded"/> is non-zero. Written once under
    /// the seqlock.</summary>
    private long _EndTimestamp;

    /// <summary>Non-zero once <see cref="MarkStarted"/> has recorded <see cref="_StartTimestamp"/>, keeping every
    /// signed 64-bit timestamp (including <see cref="long.MinValue"/>) valid.</summary>
    private int _HasStarted;

    /// <summary>Non-zero once <see cref="MarkEnded"/> has recorded <see cref="_EndTimestamp"/>, freezing subsequent
    /// progress writes.</summary>
    private int _HasEnded;

    /// <summary>Creates the progress of one job; only the manager calls it.</summary>
    /// <param name="time">The manager's clock.</param>
    internal JobProgress(TimeProvider time)
    {
        _Time = time;
    }

    #endregion

    #region Reporting (the job's work)

    /// <summary>Publishes a status text; the reference is published, not copied. Ignored once the job has
    /// ended.</summary>
    /// <param name="text">The text; not <see langword="null"/>; may be empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public void SetStatus(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_IsEnded())
        {
            return;
        }

        long sequence = _BeginWrite();
        if (Volatile.Read(ref _HasEnded) == 0)
        {
            Volatile.Write(ref _Status, text);
        }

        _EndWrite(sequence);
    }

    /// <summary>Publishes a fraction; clamped to [0, 1]; non-finite values (<see cref="double.NaN"/>,
    /// <see cref="double.PositiveInfinity"/>, <see cref="double.NegativeInfinity"/>) and writes after the job ended
    /// are ignored (no change, no exception).</summary>
    /// <param name="fraction">The fraction done.</param>
    public void SetFraction(double fraction)
    {
        // Non-finite fractions carry no progress; ignoring NaN and ±Infinity preserves the last valid fraction.
        if (!double.IsFinite(fraction) || _IsEnded())
        {
            return;
        }

        double clamped = Math.Clamp(fraction, 0, 1);
        long sequence = _BeginWrite();
        if (Volatile.Read(ref _HasEnded) == 0)
        {
            Volatile.Write(ref _Fraction, clamped);
        }

        _EndWrite(sequence);
    }

    /// <summary>Publishes the count done and the total. Ignored once the job has ended.</summary>
    /// <param name="done">Units done; at least 0.</param>
    /// <param name="total">Units in total, or -1 when unknown; at least -1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="done"/> is negative or <paramref name="total"/>
    /// is below -1.</exception>
    public void SetCount(long done, long total = -1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(done);
        ArgumentOutOfRangeException.ThrowIfLessThan(total, -1);
        if (_IsEnded())
        {
            return;
        }

        long sequence = _BeginWrite();
        if (Volatile.Read(ref _HasEnded) == 0)
        {
            _WriteInt64(ref _Count, done);
            _WriteInt64(ref _Total, total);
        }

        _EndWrite(sequence);
    }

    /// <summary>Adds to the count done. Allocation-free; meant for a per-item loop. Ignored once the job has
    /// ended.</summary>
    /// <param name="delta">Units to add; at least 0.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="delta"/> is negative.</exception>
    /// <exception cref="OverflowException">The count would exceed <see cref="long.MaxValue"/>.</exception>
    public void AddCount(long delta)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(delta);
        if (_IsEnded())
        {
            return;
        }

        // The sum is read inside the claimed write, so concurrent writers never lose a count. Invariant: an overflow
        // throws inside the write, and finally still ends it so the sequence returns to even.
        long sequence = _BeginWrite();
        try
        {
            if (Volatile.Read(ref _HasEnded) == 0)
            {
                _WriteInt64(ref _Count, checked(_ReadInt64(ref _Count) + delta));
            }
        }
        finally
        {
            _EndWrite(sequence);
        }
    }

    /// <summary>Whether the job has already recorded its end timestamp.</summary>
    private bool _IsEnded() => Volatile.Read(ref _HasEnded) != 0;

    /// <summary>Starts a write: moves the 64-bit sequence from even to odd with one compare-exchange.</summary>
    /// <returns>The even sequence before the write.</returns>
    private long _BeginWrite()
    {
        SpinWait spinner = default;
        while (true)
        {
            long sequence = _ReadInt64(ref _Sequence);
            if ((sequence & 1L) == 0L
                && Interlocked.CompareExchange(ref _Sequence, sequence + 1L, sequence) == sequence)
            {
                return sequence;
            }

            spinner.SpinOnce();
        }
    }

    /// <summary>Ends a write: publishes the even 64-bit sequence.</summary>
    /// <param name="sequence">The value <see cref="_BeginWrite"/> returned.</param>
    private void _EndWrite(long sequence) => _WriteInt64(ref _Sequence, sequence + 2L);

    /// <summary>Reads a 64-bit integer without tearing on both 64-bit and 32-bit processes.</summary>
    private static long _ReadInt64(ref long location) => Environment.Is64BitProcess
        ? Volatile.Read(ref location)
        : Interlocked.Read(ref location);

    /// <summary>Writes a 64-bit integer without tearing on both 64-bit and 32-bit processes.</summary>
    private static void _WriteInt64(ref long location, long value)
    {
        if (Environment.Is64BitProcess)
        {
            Volatile.Write(ref location, value);
        }
        else
        {
            _ = Interlocked.Exchange(ref location, value);
        }
    }

    #endregion

    #region Reading (any thread)

    /// <summary>
    /// Reads a consistent snapshot: retries while a write is in progress or happened during the read. Never blocks the
    /// writer.
    /// </summary>
    /// <returns>The snapshot; <see cref="JobProgressSnapshot.RatePerSecond"/> is count per second since the start (0
    /// before).</returns>
    public JobProgressSnapshot Read() => Read(out _);

    /// <summary>
    /// Reads a consistent progress snapshot and monotonic execution duration captured from the same seqlock version.
    /// </summary>
    /// <param name="elapsed">Monotonic execution duration: <see cref="TimeSpan.Zero"/> before start or if clock steps
    /// backwards, live while running, and frozen once ended.</param>
    /// <returns>The progress snapshot.</returns>
    internal JobProgressSnapshot Read(out TimeSpan elapsed)
    {
        SpinWait spinner = default;
        while (true)
        {
            long before = _ReadInt64(ref _Sequence);
            if ((before & 1L) == 0L)
            {
                string? status = Volatile.Read(ref _Status);
                double fraction = Volatile.Read(ref _Fraction);
                long count = _ReadInt64(ref _Count);
                long total = _ReadInt64(ref _Total);
                long start = _ReadInt64(ref _StartTimestamp);
                long end = _ReadInt64(ref _EndTimestamp);
                bool hasStarted = Volatile.Read(ref _HasStarted) != 0;
                bool hasEnded = Volatile.Read(ref _HasEnded) != 0;

                // Invariant: all loads finish before the second sequence load; acquire alone does not keep them
                // before it. Capturing start/end and their presence flags inside the seqlock pairs count and elapsed
                // timestamps atomically.
                Interlocked.MemoryBarrier();
                if (_ReadInt64(ref _Sequence) == before)
                {
                    elapsed = _Elapsed(hasStarted, start, hasEnded, end);
                    return _Compose(status, fraction, count, total, elapsed);
                }
            }

            spinner.SpinOnce();
        }
    }

    /// <summary>Computes non-negative monotonic elapsed time from the captured timestamps and presence flags.</summary>
    private TimeSpan _Elapsed(bool hasStarted, long start, bool hasEnded, long end)
    {
        if (!hasStarted)
        {
            return TimeSpan.Zero;
        }

        long until = hasEnded
            ? end
            : _Time.GetTimestamp();
        TimeSpan duration = _Time.GetElapsedTime(start, until);
        return duration > TimeSpan.Zero
            ? duration
            : TimeSpan.Zero;
    }

    /// <summary>Builds the snapshot: the fraction from count and total when the total is known, else the explicit
    /// fraction.</summary>
    private static JobProgressSnapshot _Compose(
        string? status, double fraction, long count, long total, TimeSpan elapsed)
    {
        double? shown = total > 0
            ? Math.Clamp((double)count / total, 0, 1)
            : _ExplicitFraction(fraction);
        double seconds = elapsed.TotalSeconds;
        double rate = seconds > 0
            ? count / seconds
            : 0;
        return new JobProgressSnapshot(status, shown, count, total, rate);
    }

    /// <summary>The explicit fraction, or <see langword="null"/> while none was set.</summary>
    private static double? _ExplicitFraction(double fraction) => double.IsNaN(fraction)
        ? null
        : fraction;

    /// <summary>Records the start timestamp under the seqlock; called once when the job becomes Running.</summary>
    /// <param name="timestamp">A timestamp of the manager's <see cref="TimeProvider"/>.</param>
    internal void MarkStarted(long timestamp)
    {
        long sequence = _BeginWrite();
        _WriteInt64(ref _StartTimestamp, timestamp);
        Volatile.Write(ref _HasStarted, 1);
        _EndWrite(sequence);
    }

    /// <summary>Records the end timestamp under the seqlock; called once before the end state is published.</summary>
    /// <param name="timestamp">A timestamp of the manager's <see cref="TimeProvider"/>.</param>
    internal void MarkEnded(long timestamp)
    {
        long sequence = _BeginWrite();
        _WriteInt64(ref _EndTimestamp, timestamp);
        Volatile.Write(ref _HasEnded, 1);
        _EndWrite(sequence);
    }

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
