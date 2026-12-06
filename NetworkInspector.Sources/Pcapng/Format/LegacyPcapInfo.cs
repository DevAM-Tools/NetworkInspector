// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Pcapng.Format;

/// <summary>
/// Metadata extracted from a legacy PCAP global header.
/// Used to configure parsing of the subsequent packet records.
/// </summary>
internal sealed class LegacyPcapInfo
{
    #region Properties

    /// <summary>Whether the file uses swapped byte order.</summary>
    internal bool ByteSwapped
    {
        get;
    }

    /// <summary>Whether timestamps use nanosecond resolution (vs. microsecond).</summary>
    internal bool NanosecondTimestamps
    {
        get;
    }

    /// <summary>Raw link type code from the global header.</summary>
    internal ushort RawLinkType
    {
        get;
    }

    /// <summary>
    /// Link type from the global header. The enum is open: a DLT that is not a named member keeps its
    /// number and the frames pass through undissected.
    /// </summary>
    internal LinkType LinkType
    {
        get;
    }

    /// <summary>
    /// Snapshot length shown in the interface properties — maximum captured octets per packet. A header value of 0 is
    /// shown
    /// as <see cref="PcapConstants.DefaultSnapLength"/>, the default of <c>pcap.maxRecordSizeWithoutSnapLength</c>.
    /// Record
    /// validation does not use it: it starts from <see cref="DeclaredSnapLength"/> and applies the configured bound
    /// (<c>PcapngReadLimits.TryAcceptLegacyRecord</c>).
    /// </summary>
    internal uint SnapLength
    {
        get;
    }

    /// <summary>Snapshot length exactly as the global header declares it (0 = not declared).</summary>
    internal uint DeclaredSnapLength
    {
        get;
    }

    #endregion

    #region Constructors

    /// <summary>Creates a LegacyPcapInfo from the detection result and raw global header fields.</summary>
    internal LegacyPcapInfo(bool byteSwapped, bool nanosecondTimestamps, ushort rawLinkType, uint snapLength)
    {
        ByteSwapped = byteSwapped;
        NanosecondTimestamps = nanosecondTimestamps;
        RawLinkType = rawLinkType;
        LinkType = (LinkType)rawLinkType;
        DeclaredSnapLength = snapLength;
        SnapLength = snapLength == 0 ? PcapConstants.DefaultSnapLength : snapLength;
    }

    #endregion

    #region Internal API

    /// <summary>
    /// Converts legacy PCAP timestamp fields to nanoseconds since epoch.
    /// Cannot overflow: both inputs are 32-bit, so the result stays below 4.3 × 10^18, inside <see cref="long"/>, and
    /// no
    /// checked arithmetic is needed on this per-packet path. A fractional part that is out of its nominal range (a
    /// microsecond value of one million or more) is not rejected; it simply adds that many extra time units.
    /// </summary>
    /// <param name="seconds">Seconds since Unix epoch.</param>
    /// <param name="fractional">Microseconds or nanoseconds fraction.</param>
    /// <returns>Timestamp in nanoseconds since Unix epoch.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal long TimestampToNanos(uint seconds, uint fractional)
    {
        long nanos = (long)seconds * 1_000_000_000L;
        if (NanosecondTimestamps)
        {
            nanos += fractional;
        }
        else
        {
            // Microseconds → nanoseconds
            nanos += (long)fractional * 1_000L;
        }
        return nanos;
    }

    #endregion
}
