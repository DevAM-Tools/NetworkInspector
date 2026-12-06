// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Capability: the layer accepts an inner layer beneath it in the stack.
/// In other words, the layer is <em>not</em> a terminal payload carrier
/// (<see cref="IPayloadLayer"/>) and may legally appear as the outer
/// (<c>TOld</c>) operand of a <c>Then(...)</c> composition.
/// </summary>
/// <remarks>
/// <para>
/// This is the only structural compile-time gate on the outer operand of
/// <c>Then(...)</c>: it prevents stacking anything onto a terminal payload
/// layer (e.g. <c>FrameStack.Start(eth).Then(ip).Then(udp).Then(someIp).Then(udp)</c>
/// is rejected because <c>SomeIpLayer</c> is not <see cref="IInteriorLayer"/>).
/// </para>
/// <para>
/// Pure terminals that publish a protocol type to their outer layer
/// (ARP, ICMP echo) implement neither marker; terminal application payload
/// carriers (SOME/IP, DNS, TLS records) implement only <see cref="IPayloadLayer"/>.
/// A carrier-neutral application header that carries further application layers
/// (PDU Transport) implements both: it needs no next-protocol field on its outer
/// layer and accepts an inner payload layer.
/// </para>
/// </remarks>
public interface IInteriorLayer : IProtocolLayer
{
}
