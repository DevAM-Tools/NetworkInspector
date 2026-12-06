// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Capability: the layer's checksum covers an IPv6 pseudo-header (ICMPv6, RFC 4443 §2.3), so it
/// requires an outer <see cref="IProvidesIPv6PseudoHeader"/> layer.
/// </summary>
/// <remarks>
/// The IPv6-only counterpart of <see cref="IRequiresPseudoHeader"/>.  It does not derive from
/// it: C# cannot rank two applicable <c>Then(...)</c> overloads by constraint, so a layer with
/// both markers would make <c>ipv6.Then(icmpV6)</c> ambiguous.  A layer implements exactly one
/// of <see cref="IPseudoHeaderIndependent"/>, <see cref="IRequiresPseudoHeader"/> and this
/// marker.
/// </remarks>
/// <seealso cref="IProvidesIPv6PseudoHeader"/>
public interface IRequiresIPv6Carrier : IProtocolLayer
{
}
