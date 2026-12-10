// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Blf;

/// <summary>
/// Weigher for BLF container cache entries in KiB (rounded up, minimum 1 KiB).
/// Using KiB weights allows <see cref="TwoQueueCache{TKey, TValue}"/> to scale up to 64 GiB (67,108,864 KiB)
/// without overflowing <see cref="int"/>.
/// </summary>
/// <remarks>
/// Stateless; thread-safe. The cache itself is not thread-safe and is guarded by the owning source's lock.
/// </remarks>
internal sealed class ContainerWeigher : IWeigher<long, byte[]>
{
    #region Public API

    /// <summary>Singleton instance.</summary>
    internal static readonly ContainerWeigher Instance = new();

    /// <inheritdoc/>
    public int Weigh(long key, byte[] value) => Math.Max(1, (int)(((long)value.Length + 1023L) >> 10));

    /// <summary>
    /// Converts a byte budget <see cref="LimitValue"/> to KiB weight for <see cref="TwoQueueCache{TKey, TValue}"/>.
    /// </summary>
    internal static int BudgetToKiB(LimitValue limit)
    {
        if (limit.IsOff)
        {
            return int.MaxValue;
        }

        if (limit.Value <= 0)
        {
            return 0;
        }

        return (int)Math.Min(int.MaxValue, (limit.Value + 1023L) >> 10);
    }

    #endregion
}
