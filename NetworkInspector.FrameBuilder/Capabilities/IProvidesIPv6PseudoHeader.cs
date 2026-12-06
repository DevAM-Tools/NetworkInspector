// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Capability: the layer publishes an IPv6 pseudo-header (RFC 8200 §8.1), its own or the one of
/// the IPv6 layer outside it.  Implemented by <see cref="IPv6Layer"/> and the IPv6 extension
/// headers, which pass the outer IPv6 pseudo-header on.
/// </summary>
/// <remarks>
/// <see cref="IRequiresIPv6Carrier"/> layers (ICMPv6, whose checksum always uses the IPv6
/// pseudo-header, RFC 4443 §2.3) compose only onto this marker, so
/// <c>FrameStack.Start(ipv4).Then(icmpV6Echo)</c> does not compile.  An extension header placed
/// on IPv4 still carries the marker; the ICMPv6 checksum then reports
/// <see cref="BuildStatus.InvalidLayerState"/> instead of computing over IPv4 addresses.
/// </remarks>
/// <seealso cref="IRequiresIPv6Carrier"/>
public interface IProvidesIPv6PseudoHeader : IProvidesPseudoHeader
{
}
