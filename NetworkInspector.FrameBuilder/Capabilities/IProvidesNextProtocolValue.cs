// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Capability: the layer offers a value to be written into an outer
/// <see cref="IConsumesNextProtocolValue"/> slot (Ethernet EtherType,
/// IPv4 Protocol, IPv6 NextHeader, VLAN inner EtherType, …).
/// </summary>
/// <remarks>
/// <para>
/// The value flow is inner → outer: this inner layer publishes a value;
/// the outer’s <see cref="IConsumesNextProtocolValue.PatchNextProtocol"/>
/// writes it into the outer’s field, unless the outer’s field was pinned
/// to an explicit value (in which case the explicit value wins and this
/// publication is silently ignored).
/// </para>
/// <para>
/// The namespace-typed children <see cref="ILinkChild"/> and <see cref="INetworkChild"/>
/// derive from this marker and carry the values; the <c>Then(...)</c> overloads constrain on
/// them.
/// </para>
/// </remarks>
public interface IProvidesNextProtocolValue : IProvidesProtocolType
{
}
