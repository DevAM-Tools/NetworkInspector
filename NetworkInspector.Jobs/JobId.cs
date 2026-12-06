// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs;

/// <summary>
/// The id of a job within one <see cref="JobManager"/>: 1 for the first job, then counting up; never reused within the
/// manager.
/// </summary>
/// <param name="Value">The number; at least 1 for an id the manager issued.</param>
public readonly record struct JobId(long Value) : IComparable<JobId>
{
    /// <summary>Orders ids by their number, which is the start order.</summary>
    /// <param name="other">The id to compare with.</param>
    /// <returns>Negative, zero, or positive as for <see cref="long.CompareTo(long)"/>.</returns>
    public int CompareTo(JobId other) => Value.CompareTo(other.Value);

    /// <summary>Whether <paramref name="left"/> was issued before <paramref name="right"/>.</summary>
    /// <param name="left">The first id.</param>
    /// <param name="right">The second id.</param>
    /// <returns><see langword="true"/> when the number of <paramref name="left"/> is smaller.</returns>
    public static bool operator <(JobId left, JobId right) => left.Value < right.Value;

    /// <summary>Whether <paramref name="left"/> was issued before <paramref name="right"/> or is the same id.</summary>
    /// <param name="left">The first id.</param>
    /// <param name="right">The second id.</param>
    /// <returns><see langword="true"/> when the number of <paramref name="left"/> is smaller or equal.</returns>
    public static bool operator <=(JobId left, JobId right) => left.Value <= right.Value;

    /// <summary>Whether <paramref name="left"/> was issued after <paramref name="right"/>.</summary>
    /// <param name="left">The first id.</param>
    /// <param name="right">The second id.</param>
    /// <returns><see langword="true"/> when the number of <paramref name="left"/> is larger.</returns>
    public static bool operator >(JobId left, JobId right) => left.Value > right.Value;

    /// <summary>Whether <paramref name="left"/> was issued after <paramref name="right"/> or is the same id.</summary>
    /// <param name="left">The first id.</param>
    /// <param name="right">The second id.</param>
    /// <returns><see langword="true"/> when the number of <paramref name="left"/> is larger or equal.</returns>
    public static bool operator >=(JobId left, JobId right) => left.Value >= right.Value;

    /// <summary>The number in invariant digits, as messages show it (<c>Job 7 (Import) …</c>).</summary>
    /// <returns>The decimal digits of <see cref="Value"/>.</returns>
    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
