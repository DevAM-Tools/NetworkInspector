// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Helpers;

/// <summary>
/// What a transport populator needs to know about the IP header that encloses its message: whether the capture cut the
/// message, the IPv6 hop limit, and the checksum verdict when the checksum covers a pseudo header. Decided while
/// parsing,
/// from <see cref="EnclosingIp"/>, and handed to the lazy populator as <see cref="LazyContext.Shared"/>, so the
/// populator
/// never reads per-thread IP state and <c>Build</c> and <c>Skip</c> agree.
/// </summary>
/// <remarks>
/// Interned: one immutable instance per distinct value, created on first use, so handing it to a populator allocates
/// nothing
/// per packet after the slot is populated. Thread-safety: one-time initialization per slot by compare-exchange; threads
/// that
/// race build equal objects and all use the stored one.
/// Sync: <see cref="IPv4Protocol"/> (<c>_SetCachedAddresses</c>),
/// <see cref="IPv6Protocol"/> (<c>_SetCachedAddresses</c>),
/// <see cref="EnclosingIpLayer.IsCut"/>.
/// </remarks>
/// <seealso cref="EnclosingIp"/>
internal sealed class EnclosingIpFacts
{
    #region State and construction

    /// <summary>Number of <see cref="TransportChecksum"/> values; the interned tables have one block per
    /// value.</summary>
    private const int _ChecksumKinds = 4;

    /// <summary>
    /// No enclosing header of the expected family was found: not known to be cut, no hop limit, checksum not checked.
    /// </summary>
    internal static readonly EnclosingIpFacts Unknown = new(known: false, cut: false, hopLimit: 0, TransportChecksum
        .NotChecked);

    /// <summary>
    /// Interned instances for found headers: index = checksum × 512 + (cut ? 256 : 0) + hopLimit.
    /// Constant (type fact): 4 checksum verdicts × 2 cut states × 256 hop-limit values = 2,048 combinations.
    /// </summary>
    private static readonly EnclosingIpFacts?[] _Interned = new EnclosingIpFacts?[_ChecksumKinds * 512];

    /// <summary>Unknown headers per checksum verdict; index = verdict. Slot 0 is <see cref="Unknown"/>.</summary>
    private static readonly EnclosingIpFacts[] _UnknownByChecksum =
    [
        Unknown,
        new(known: false, cut: false, hopLimit: 0, TransportChecksum.Good),
        new(known: false, cut: false, hopLimit: 0, TransportChecksum.Bad),
        new(known: false, cut: false, hopLimit: 0, TransportChecksum.Unverified),
    ];

    /// <summary>Creates an immutable enclosing-header fact record.</summary>
    /// <param name="known">Whether an enclosing header of the expected IP family was found.</param>
    /// <param name="cut">Whether the enclosing header declares more upper-layer bytes than the message holds.</param>
    /// <param name="hopLimit">The IPv6 hop limit of the enclosing header, or 0 for IPv4 and unknown headers.</param>
    /// <param name="checksum">The checksum verdict decided at parse.</param>
    private EnclosingIpFacts(bool known, bool cut, byte hopLimit, TransportChecksum checksum)
    {
        Known = known;
        Cut = cut;
        HopLimit = hopLimit;
        Checksum = checksum;
    }

    /// <summary>Whether an enclosing header of the expected family was found.</summary>
    internal bool Known { get; }

    /// <summary>Whether the enclosing header declares more upper-layer bytes than the message holds.</summary>
    internal bool Cut { get; }

    /// <summary>The IPv6 hop limit of the enclosing header; 0 for IPv4 or when <see cref="Known"/> is
    /// <see langword="false"/>.</summary>
    internal byte HopLimit { get; }

    /// <summary>
    /// The checksum verdict decided at parse; <see cref="TransportChecksum.NotChecked"/> when the protocol does not
    /// verify
    /// a pseudo-header checksum at parse (verification off, or a checksum without pseudo header such as ICMP).
    /// </summary>
    internal TransportChecksum Checksum { get; }

    #endregion

    #region Interned lookup

    /// <summary>Returns the interned instance for a found enclosing IP header without a checksum verdict.</summary>
    /// <param name="cut">Whether the capture cut the message short.</param>
    /// <param name="hopLimit">The IPv6 hop limit, or 0 for IPv4.</param>
    /// <returns>The shared instance for <paramref name="cut"/> and <paramref name="hopLimit"/>; never
    /// <see langword="null"/>.</returns>
    /// <remarks>Cost: one volatile array read once the slot is initialized; allocates at most once per distinct
    /// pair.</remarks>
    internal static EnclosingIpFacts Get(bool cut, byte hopLimit) => Get(cut, hopLimit, TransportChecksum.NotChecked);

    /// <summary>Returns the interned instance for a found enclosing IP header.</summary>
    /// <param name="cut">Whether the capture cut the message short.</param>
    /// <param name="hopLimit">The IPv6 hop limit, or 0 for IPv4.</param>
    /// <param name="checksum">The checksum verdict decided at parse.</param>
    /// <returns>The shared instance; never <see langword="null"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="checksum"/> is not a defined verdict.</exception>
    /// <remarks>Cost: one volatile array read once the slot is initialized; allocates at most once per distinct
    /// value.</remarks>
    internal static EnclosingIpFacts Get(bool cut, byte hopLimit, TransportChecksum checksum)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((int)checksum, _ChecksumKinds);
        int cutOffset = cut
            ? 256
            : 0;
        int slot = ((int)checksum * 512) + cutOffset + hopLimit;
        EnclosingIpFacts? facts = Volatile.Read(ref _Interned[slot]);
        if (facts is not null)
        {
            return facts;
        }

        // Perf: one-time slot publication via compare-exchange avoids per-packet heap allocation on LazyContext.Shared;
        // racing threads construct equivalent immutable instances once and converge on the stored winner.
        EnclosingIpFacts created = new(known: true, cut, hopLimit, checksum);
        return Interlocked.CompareExchange(ref _Interned[slot], created, null)
            ?? created;
    }

    /// <summary>Returns the shared instance for an unknown enclosing header that carries
    /// <paramref name="checksum"/>.</summary>
    /// <param name="checksum">The checksum verdict decided at parse.</param>
    /// <returns>The shared instance; <see cref="Unknown"/> for <see cref="TransportChecksum.NotChecked"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="checksum"/> is not a defined verdict.</exception>
    internal static EnclosingIpFacts UnknownWith(TransportChecksum checksum)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((int)checksum, _ChecksumKinds);
        return _UnknownByChecksum[(int)checksum];
    }

    /// <summary>Returns the facts of <paramref name="layer"/> for a message of <paramref name="messageLength"/>
    /// bytes.</summary>
    /// <param name="found">Whether <paramref name="layer"/> was found.</param>
    /// <param name="layer">The enclosing layer from <see cref="EnclosingIp"/>.</param>
    /// <param name="messageLength">Bytes of the upper-layer message that are present.</param>
    /// <param name="checksum">The checksum verdict decided at parse.</param>
    /// <returns>
    /// Known facts when the layer was found with header facts (the cache path); otherwise the unknown instance with
    /// <paramref name="checksum"/>.
    /// </returns>
    internal static EnclosingIpFacts From(bool found, in EnclosingIpLayer layer, int messageLength,
        TransportChecksum checksum)
        => found && layer.HasHeaderFacts
            ? Get(layer.IsCut(messageLength), layer.HopLimit, checksum)
            : UnknownWith(checksum);

    #endregion
}

/// <summary>The checksum verdict a protocol decides at parse and hands to its populator.</summary>
/// <remarks>
/// Sync: the status texts <c>[Good]</c>, <c>[Bad]</c>, <c>[Unverified]</c> of TCP, UDP, ICMP and ICMPv6.
/// </remarks>
internal enum TransportChecksum : byte
{
    /// <summary>Not decided at parse: verification off, or the protocol verifies in its populator (ICMP).</summary>
    NotChecked = 0,

    /// <summary>The checksum is correct.</summary>
    Good = 1,

    /// <summary>The checksum is wrong.</summary>
    Bad = 2,

    /// <summary>Cannot be checked: no enclosing layer of the right family, or the capture cut the message.</summary>
    Unverified = 3,
}
