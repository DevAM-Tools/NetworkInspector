// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Capability: the layer's next-protocol field is an IP protocol number
/// (<see cref="ProtocolNamespace.IpProtocol"/>), so only an <see cref="INetworkChild"/> or a
/// payload layer may sit directly inside it.  Implemented by the IPv4 and IPv6 layers and the
/// IPv6 extension headers.
/// </summary>
/// <remarks>
/// The <c>Then(...)</c> overloads pair this marker with <see cref="INetworkChild"/>, so
/// <c>FrameStack.Start(ipv4).Then(arp)</c> and <c>FrameStack.Start(ipv4).Then(vlan)</c> do not
/// compile: ARP and VLAN have only an EtherType.  Implementations return
/// <see cref="ProtocolNamespace.IpProtocol"/> from
/// <see cref="IConsumesNextProtocolValue.ConsumedNamespace"/>.
/// </remarks>
/// <seealso cref="INetworkChild"/>
/// <seealso cref="IAcceptsLinkChild"/>
public interface IAcceptsNetworkChild : IConsumesNextProtocolValue
{
}
