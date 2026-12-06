// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Capability: the layer's next-protocol field is an EtherType
/// (<see cref="ProtocolNamespace.EtherType"/>), so only an <see cref="ILinkChild"/> or a
/// payload layer may sit directly inside it.  Implemented by Ethernet, VLAN, LLC/SNAP and the
/// Linux cooked-capture layers.
/// </summary>
/// <remarks>
/// The <c>Then(...)</c> overloads pair this marker with <see cref="ILinkChild"/>, so
/// <c>FrameStack.Start(eth).Then(icmpV4Echo)</c> does not compile: an ICMP message has no
/// EtherType.  Implementations return <see cref="ProtocolNamespace.EtherType"/> from
/// <see cref="IConsumesNextProtocolValue.ConsumedNamespace"/>.
/// </remarks>
/// <seealso cref="ILinkChild"/>
/// <seealso cref="IAcceptsNetworkChild"/>
public interface IAcceptsLinkChild : IConsumesNextProtocolValue
{
}
