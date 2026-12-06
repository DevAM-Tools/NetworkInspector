// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Value namespace of a next-protocol field: which number space an outer layer's
/// "next protocol" slot holds, so the write walk patches the inner layer's value from the
/// matching namespace.
/// </summary>
/// <remarks>
/// An IPv4 or IPv6 layer has a value in both namespaces (EtherType 0x0800 / 0x86DD over a
/// link layer, IP protocol 4 / 41 inside an IP tunnel, RFC 2003 / RFC 4213).  The outer
/// layer's namespace decides which one is written.
/// </remarks>
/// <seealso cref="IConsumesNextProtocolValue"/>
public enum ProtocolNamespace : byte
{
    /// <summary>No next-protocol field.</summary>
    None = 0,

    /// <summary>
    /// IEEE 802.3 EtherType / 802.1Q inner EtherType (16 bits): Ethernet, VLAN, LLC/SNAP,
    /// Linux cooked capture.  Values include 0x0800 (IPv4), 0x0806 (ARP), 0x86DD (IPv6),
    /// 0x8100 (802.1Q).
    /// </summary>
    EtherType = 1,

    /// <summary>
    /// IP protocol number (8 bits): IPv4 Protocol, IPv6 Next Header, IPv6 extension Next Header.
    /// Values include 1 (ICMP), 4 (IPv4-in-IP), 6 (TCP), 17 (UDP), 41 (IPv6-in-IP), 58 (ICMPv6).
    /// </summary>
    IpProtocol = 2,
}
