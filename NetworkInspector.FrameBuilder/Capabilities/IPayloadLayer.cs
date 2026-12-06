// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Capability: the layer is a payload carrier — it does not require
/// a specific next-protocol field to be patched on the outer layer.
/// </summary>
/// <remarks>
/// <para>
/// Used to mark application-level layers (SOME/IP, DNS, DHCP, TLS records,
/// HTTP, Signal Message, …) so the capability-typed payload <c>Then(...)</c>
/// overload can attach them onto an outer layer without requiring the outer
/// layer to publish a next-protocol field.
/// </para>
/// <para>
/// It is a semantic capability, not a position tag: the implementing layer declares it has no
/// next-protocol coupling to its outer layer.  It does not constrain
/// <em>where</em> the layer may live — only that it can be appended without
/// a protocol-field patch handshake.  Most payload layers are terminal; one that
/// also implements <see cref="IInteriorLayer"/> (PDU Transport) accepts further
/// payload layers inside it.
/// </para>
/// </remarks>
public interface IPayloadLayer : IProtocolLayer
{
}
