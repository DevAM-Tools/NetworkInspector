// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Profiling.Measurement;

/// <summary>Fixed-size latency histogram in stopwatch ticks. Sixteen subdivisions per power of two bound rounding to
/// 6.25%.</summary>
internal sealed class PacketLatency
{
    #region Timed observations

    /// <summary>Log2-bucketed histogram counters (64 powers of two × 16 linear sub-buckets).</summary>
    private readonly long[] _Bins = new long[64 * 16];

    /// <summary>Total number of recorded samples since construction or the last <see cref="Reset"/>.</summary>
    private long _Count;

    /// <summary>Counts one elapsed interval without allocating on the sampling thread.</summary>
    /// <param name="ticks">Elapsed stopwatch ticks for one operation.</param>
    internal void Record(long ticks)
    {
        int exponent = System.Numerics.BitOperations.Log2((ulong)Math.Max(1, ticks));
        int bin = (int)((ticks - (1L << exponent)) / (double)(1L << exponent) * 16);
        _Bins[(exponent * 16) + Math.Clamp(bin, 0, 15)]++;
        _Count++;
    }

    /// <summary>Discards warm-up samples.</summary>
    internal void Reset()
    {
        Array.Clear(_Bins);
        _Count = 0;
    }

    /// <summary>Returns the upper bin boundary in microseconds for a fraction in (0, 1].</summary>
    internal double Percentile(double fraction)
    {
        if (_Count == 0)
        {
            return double.NaN;
        }

        long target = (long)Math.Ceiling(_Count * fraction);
        for (int i = 0; i < _Bins.Length; i++)
        {
            target -= _Bins[i];
            if (target <= 0)
            {
                return Math.ScaleB(1 + (((i % 16) + 1) / 16d), i / 16) * 1_000_000 / Stopwatch.Frequency;
            }
        }

        return double.NaN;
    }

    #endregion
}
