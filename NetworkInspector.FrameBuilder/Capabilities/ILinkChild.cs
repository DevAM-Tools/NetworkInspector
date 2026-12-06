// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Capability: the layer can sit directly inside an <see cref="IAcceptsLinkChild"/> layer and
/// names itself there with <see cref="EtherType"/>.  Implemented by IPv4, IPv6, ARP and VLAN.
/// </summary>
/// <remarks>
/// IPv4 and IPv6 also implement <see cref="INetworkChild"/>: over a link layer the walk writes
/// their EtherType, inside an IP tunnel their IP protocol number.
/// </remarks>
/// <seealso cref="IAcceptsLinkChild"/>
public interface ILinkChild : IProvidesNextProtocolValue
{
    /// <summary>
    /// EtherType the outer link layer writes for this layer (e.g. 0x0800 IPv4, 0x86DD IPv6,
    /// 0x0806 ARP, 0x8100 VLAN).  Constant per instance.
    /// </summary>
    ushort EtherType
    {
        get;
    }
}
