// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Native;

/// <summary>
/// Translates operating-system <c>libpcap</c> <c>DLT_*</c> codes into platform-independent PCAPNG
/// <see cref="LinkType"/>
/// (<c>LINKTYPE_*</c>) values. Stateless and thread-safe.
/// </summary>
/// <remarks>
/// Domain rule: <c>docs/domain/live-capture.md</c> § Link-layer codes (DLT_* vs LINKTYPE_*).
/// When <c>pcap_dlt_to_linktype</c> is available and returns a non-negative value, that authoritative mapping is used;
/// otherwise known OS-divergent constants (<c>DLT_RAW</c> 12 / OpenBSD 14) are normalized to <see cref="LinkType.Raw"/>
/// (101) and other non-negative codes pass through numerically so exporters preserve them losslessly.
/// </remarks>
/// <seealso cref="LinkType"/>
internal static class DltMap
{
    #region Constants

    /// <summary><c>DLT_RAW</c> on Linux, Windows (Npcap), macOS, and FreeBSD (maps to <c>LINKTYPE_RAW = 101</c>).
    /// Format fact.</summary>
    private const int _DltRawStandard = 12;

    /// <summary><c>DLT_RAW</c> on OpenBSD (maps to <c>LINKTYPE_RAW = 101</c>). Format fact.</summary>
    private const int _DltRawOpenBsd = 14;

    #endregion

    #region Translation

    /// <summary>Translates a native <c>DLT_*</c> code into a <see cref="LinkType"/>.</summary>
    /// <param name="dlt">Raw value returned by <c>pcap_datalink</c>.</param>
    /// <param name="nativeMappedLinkType">
    /// Value returned by <c>pcap_dlt_to_linktype(dlt)</c>, or <c>-1</c> when that symbol is unavailable or returned an
    /// error.
    /// </param>
    /// <returns>The platform-independent <see cref="LinkType"/> (falling back to <see cref="LinkType.Null"/> when
    /// negative).</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static LinkType ToLinkType(int dlt, int nativeMappedLinkType) =>
        ToLinkType(dlt, nativeMappedLinkType, OperatingSystem.IsMacOS());

    /// <summary>Translates a native <c>DLT_*</c> code into a <see cref="LinkType"/> for the specified OS.</summary>
    /// <param name="dlt">Raw value returned by <c>pcap_datalink</c>.</param>
    /// <param name="nativeMappedLinkType">Value returned by <c>pcap_dlt_to_linktype(dlt)</c>, or <c>-1</c>.</param>
    /// <param name="isMacOs">Whether the host OS is macOS, where DLT 14 is <c>DLT_PPP_BSDOS</c> rather than
    /// OpenBSD <c>DLT_RAW</c>.</param>
    /// <returns>The platform-independent <see cref="LinkType"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static LinkType ToLinkType(int dlt, int nativeMappedLinkType, bool isMacOs)
    {
        if (nativeMappedLinkType >= 0)
        {
            return (LinkType)nativeMappedLinkType;
        }

        if (dlt < 0)
        {
            return LinkType.Null;
        }

        if (dlt == _DltRawStandard || (!isMacOs && dlt == _DltRawOpenBsd))
        {
            return LinkType.Raw;
        }

        return (LinkType)dlt;
    }

    #endregion
}
