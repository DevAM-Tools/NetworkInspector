// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests;

/// <summary>
/// Fixed header sizes and SocketCAN frame sizes from the wire formats, in bytes, for offset arithmetic in the tests.
/// </summary>
/// <remarks>
/// The tests write these values out instead of reading the header-size constants of the library: those are internal,
/// and an expectation taken from the code under test could not catch a wrong constant there.
/// </remarks>
internal static class WireSizes
{
    /// <summary>Ethernet II header without FCS: destination MAC, source MAC, EtherType.</summary>
    internal const int Ethernet = 14;

    /// <summary>IPv4 header without options (RFC 791, IHL 5).</summary>
    internal const int IPv4 = 20;

    /// <summary>IPv6 fixed header (RFC 8200).</summary>
    internal const int IPv6 = 40;

    /// <summary>UDP header (RFC 768).</summary>
    internal const int Udp = 8;

    /// <summary>TCP header without options (RFC 9293, data offset 5).</summary>
    internal const int Tcp = 20;

    /// <summary>SOME/IP header from Message ID to Return Code.</summary>
    internal const int SomeIp = 16;

    /// <summary>Classic SocketCAN frame header (Linux <c>struct can_frame</c>): identifier word, DLC, pad, two reserved
    /// bytes.</summary>
    internal const int SocketCanHeader = 8;

    /// <summary>Data area of a classic SocketCAN frame.</summary>
    internal const int SocketCanMaxData = 8;

    /// <summary>Complete classic SocketCAN frame: header plus the full data area.</summary>
    internal const int SocketCanFrame = SocketCanHeader + SocketCanMaxData;

    /// <summary>SocketCAN FD frame header (Linux <c>struct canfd_frame</c>): identifier word, length, flags, two
    /// reserved bytes.</summary>
    internal const int SocketCanFdHeader = 8;

    /// <summary>Data area of a SocketCAN FD frame.</summary>
    internal const int SocketCanFdMaxData = 64;
}
