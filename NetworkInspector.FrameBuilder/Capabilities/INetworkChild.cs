// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Capability: the layer can sit directly inside an <see cref="IAcceptsNetworkChild"/> layer and
/// names itself there with <see cref="IpProtocol"/>.  Implemented by TCP, UDP, ICMP, ICMPv6, the
/// IPv6 extension headers, and IPv4 and IPv6 as tunnelled payloads.
/// </summary>
/// <remarks>
/// IPv4 reports 4 (RFC 2003) and IPv6 reports 41 (RFC 4213), so IP-in-IP needs no pinned
/// Protocol field.
/// </remarks>
/// <seealso cref="IAcceptsNetworkChild"/>
public interface INetworkChild : IProvidesNextProtocolValue
{
    /// <summary>
    /// IP protocol number the outer IP layer writes for this layer (e.g. 6 TCP, 17 UDP,
    /// 4 IPv4-in-IP, 41 IPv6-in-IP, 43 Routing).  Constant per instance.
    /// </summary>
    byte IpProtocol
    {
        get;
    }
}
