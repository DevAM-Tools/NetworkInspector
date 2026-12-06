// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

#region Composition rules
// ------------------------------------------------------------------
// Capability-typed `Then(...)` composition surface.
//
// The 15 overloads below cover every legal layer stacking.  Two structural
// dimensions combine:
//
//   Stack-shape transition (3):
//     A. StatelessStack + stateless  TNew  ⇒ StatelessStack
//     B. StatelessStack + stateful   TNew  ⇒ Stack (mixed; only StatefulFrameStack
//                                            finalisers apply from here on)
//     C. Stack          + any        TNew  ⇒ Stack
//
//   Layer pairing (5 mutually-exclusive shapes per transition):
//     "Link"    — TNew : ILinkChild; TOld : IAcceptsLinkChild.  IPv4/IPv6/ARP/VLAN
//                 under an EtherType field (Ethernet, VLAN, LLC/SNAP, SLL).
//     "Network" — TNew : INetworkChild, IPseudoHeaderIndependent;
//                 TOld : IAcceptsNetworkChild.  ICMPv4, IPv6 extension headers and
//                 IP-in-IP under an IP protocol field.
//     "Strict"  — TNew : INetworkChild, IRequiresPseudoHeader;
//                 TOld : IAcceptsNetworkChild, IProvidesPseudoHeader.  TCP/UDP on a
//                 network layer that publishes a pseudo-header.
//     "IPv6"    — TNew : INetworkChild, IRequiresIPv6Carrier;
//                 TOld : IAcceptsNetworkChild, IProvidesIPv6PseudoHeader.  ICMPv6 on
//                 IPv6 or an IPv6 extension header (RFC 4443 §2.3).
//     "Payload" — TNew : IPayloadLayer.  Carrier-neutral application layers that
//                 need no next-protocol field on the outer layer.
//
// The next-protocol namespaces are enforced here: a child must name itself in
// the namespace of the outer layer's field, so Eth→ICMP, IPv4→ARP, IPv4→VLAN
// and IPv4→ICMPv6 do not compile.  At build time the write walk patches the
// outer field from the child's value in that namespace
// (StackHelpers.PatchNextProtocol), so IPv4-in-IPv4 writes protocol 4 and
// Ethernet→IPv4 writes EtherType 0x0800.  A child is at most one of ILinkChild
// / INetworkChild per outer namespace and never also IPayloadLayer, and no layer
// carries more than one of IPseudoHeaderIndependent / IRequiresPseudoHeader /
// IRequiresIPv6Carrier, so at most one overload applies to any (TOld, TNew).
//
// In every overload the outer (TOld) must implement IInteriorLayer; this
// prevents stacking anything onto a terminal payload layer such as SOME/IP.
//
// Implementation note: each overload lives in its OWN static class.  C#
// disallows two methods in the same type sharing a parameter signature
// even when their generic constraints differ (CS0111).  Splitting them
// across distinct extension classes lets the compiler resolve the unique
// applicable overload at the call site through the standard extension-method
// lookup (candidates whose constraints fail drop out of overload resolution).
// ------------------------------------------------------------------
#endregion

#region A. StatelessStack -> StatelessStack (stateless TNew)

/// <summary>
/// Link <c>Then(...)</c>: appends a stateless link child under an EtherType field onto a stateless cons-list.
/// </summary>
public static class StatelessThenStatelessLinkExtensions
{
    /// <summary>Appends a stateless link child under an EtherType field onto a stateless cons-list.</summary>
    /// <remarks>
    /// IPv4, IPv6, ARP or VLAN inside Ethernet, VLAN, LLC/SNAP or SLL.  The write walk patches the
    /// outer EtherType with <see cref="ILinkChild.EtherType"/>.
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TTail">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static StatelessStack<TNew, StatelessStack<TOld, TTail>> Then<TNew, TOld, TTail>(
        this in StatelessStack<TOld, TTail> prev,
        in TNew next)
        where TNew : struct, IStatelessLayer, ILinkChild, IPseudoHeaderIndependent
        where TOld : struct, IStatelessLayer, IInteriorLayer, IAcceptsLinkChild
        where TTail : struct, IStackNode, IStatelessStack
        => new(in next, in prev);
}

/// <summary>
/// Network <c>Then(...)</c>: appends a stateless network child under an IP protocol field onto a stateless cons-list.
/// </summary>
public static class StatelessThenStatelessExtensions
{
    /// <summary>Appends a stateless network child under an IP protocol field onto a stateless cons-list.</summary>
    /// <remarks>
    /// ICMPv4, an IPv6 extension header or a tunnelled IP layer.  The write walk patches the outer IP
    /// protocol field with <see cref="INetworkChild.IpProtocol"/>: an inner IPv4 gets 4 and an inner
    /// IPv6 41 (RFC 2003, RFC 4213).
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TTail">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static StatelessStack<TNew, StatelessStack<TOld, TTail>> Then<TNew, TOld, TTail>(
        this in StatelessStack<TOld, TTail> prev,
        in TNew next)
        where TNew : struct, IStatelessLayer, INetworkChild, IPseudoHeaderIndependent
        where TOld : struct, IStatelessLayer, IInteriorLayer, IAcceptsNetworkChild
        where TTail : struct, IStackNode, IStatelessStack
        => new(in next, in prev);
}

/// <summary>
/// Strict <c>Then(...)</c>: appends a stateless transport that needs a pseudo-header onto a stateless cons-list.
/// </summary>
public static class StatelessThenStatelessPseudoHeaderExtensions
{
    /// <summary>Appends a stateless transport that needs a pseudo-header onto a stateless cons-list.</summary>
    /// <remarks>
    /// TCP or UDP on a network layer that publishes a pseudo-header; the transport checksum covers it.
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TTail">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static StatelessStack<TNew, StatelessStack<TOld, TTail>> Then<TNew, TOld, TTail>(
        this in StatelessStack<TOld, TTail> prev,
        in TNew next)
        where TNew : struct, IStatelessLayer, INetworkChild, IRequiresPseudoHeader
        where TOld : struct, IStatelessLayer, IInteriorLayer, IAcceptsNetworkChild, IProvidesPseudoHeader
        where TTail : struct, IStackNode, IStatelessStack
        => new(in next, in prev);
}

/// <summary>
/// IPv6 <c>Then(...)</c>: appends a stateless ICMPv6 layer that needs an IPv6 pseudo-header onto a stateless cons-list.
/// </summary>
public static class StatelessThenStatelessIPv6PseudoHeaderExtensions
{
    /// <summary>
    /// Appends a stateless ICMPv6 layer that needs an IPv6 pseudo-header onto a stateless cons-list.
    /// </summary>
    /// <remarks>
    /// ICMPv6 checksums always cover the IPv6 pseudo-header (RFC 4443 §2.3), so an IPv4 outer layer
    /// does not compile.
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TTail">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static StatelessStack<TNew, StatelessStack<TOld, TTail>> Then<TNew, TOld, TTail>(
        this in StatelessStack<TOld, TTail> prev,
        in TNew next)
        where TNew : struct, IStatelessLayer, INetworkChild, IRequiresIPv6Carrier
        where TOld : struct, IStatelessLayer, IInteriorLayer, IAcceptsNetworkChild, IProvidesIPv6PseudoHeader
        where TTail : struct, IStackNode, IStatelessStack
        => new(in next, in prev);
}

/// <summary>
/// Payload <c>Then(...)</c>: appends a stateless carrier-neutral payload layer onto a stateless cons-list.
/// </summary>
public static class StatelessThenStatelessPayloadExtensions
{
    /// <summary>Appends a stateless carrier-neutral payload layer onto a stateless cons-list.</summary>
    /// <remarks>
    /// An application layer that needs no next-protocol field: no field of the outer layer is patched.
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TTail">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static StatelessStack<TNew, StatelessStack<TOld, TTail>> Then<TNew, TOld, TTail>(
        this in StatelessStack<TOld, TTail> prev,
        in TNew next)
        where TNew : struct, IStatelessLayer, IPayloadLayer, IPseudoHeaderIndependent
        where TOld : struct, IStatelessLayer, IInteriorLayer
        where TTail : struct, IStackNode, IStatelessStack
        => new(in next, in prev);
}

#endregion

#region B. StatelessStack -> Stack (stateful TNew, switches to mixed shape)

/// <summary>
/// Link <c>Then(...)</c>: appends a stateful link child under an EtherType field onto a stateless cons-list (switches
/// to the mixed shape).
/// </summary>
public static class StatelessThenStatefulLinkExtensions
{
    /// <summary>
    /// Appends a stateful link child under an EtherType field onto a stateless cons-list (switches to the mixed shape).
    /// </summary>
    /// <remarks>
    /// IPv4, IPv6, ARP or VLAN inside Ethernet, VLAN, LLC/SNAP or SLL.  The write walk patches the
    /// outer EtherType with <see cref="ILinkChild.EtherType"/>.
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TTail">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Stack<TNew, StatelessStack<TOld, TTail>> Then<TNew, TOld, TTail>(
        this in StatelessStack<TOld, TTail> prev,
        in TNew next)
        where TNew : struct, IStatefulLayer, ILinkChild, IPseudoHeaderIndependent
        where TOld : struct, IStatelessLayer, IInteriorLayer, IAcceptsLinkChild
        where TTail : struct, IStackNode, IStatelessStack
        => new(in next, in prev);
}

/// <summary>
/// Network <c>Then(...)</c>: appends a stateful network child under an IP protocol field onto a stateless cons-list
/// (switches to the mixed shape).
/// </summary>
public static class StatelessThenStatefulExtensions
{
    /// <summary>
    /// Appends a stateful network child under an IP protocol field onto a stateless cons-list (switches to the mixed
    /// shape).
    /// </summary>
    /// <remarks>
    /// ICMPv4, an IPv6 extension header or a tunnelled IP layer.  The write walk patches the outer IP
    /// protocol field with <see cref="INetworkChild.IpProtocol"/>: an inner IPv4 gets 4 and an inner
    /// IPv6 41 (RFC 2003, RFC 4213).
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TTail">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Stack<TNew, StatelessStack<TOld, TTail>> Then<TNew, TOld, TTail>(
        this in StatelessStack<TOld, TTail> prev,
        in TNew next)
        where TNew : struct, IStatefulLayer, INetworkChild, IPseudoHeaderIndependent
        where TOld : struct, IStatelessLayer, IInteriorLayer, IAcceptsNetworkChild
        where TTail : struct, IStackNode, IStatelessStack
        => new(in next, in prev);
}

/// <summary>
/// Strict <c>Then(...)</c>: appends a stateful transport that needs a pseudo-header onto a stateless cons-list
/// (switches to the mixed shape).
/// </summary>
public static class StatelessThenStatefulPseudoHeaderExtensions
{
    /// <summary>
    /// Appends a stateful transport that needs a pseudo-header onto a stateless cons-list (switches to the mixed
    /// shape).
    /// </summary>
    /// <remarks>
    /// TCP or UDP on a network layer that publishes a pseudo-header; the transport checksum covers it.
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TTail">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Stack<TNew, StatelessStack<TOld, TTail>> Then<TNew, TOld, TTail>(
        this in StatelessStack<TOld, TTail> prev,
        in TNew next)
        where TNew : struct, IStatefulLayer, INetworkChild, IRequiresPseudoHeader
        where TOld : struct, IStatelessLayer, IInteriorLayer, IAcceptsNetworkChild, IProvidesPseudoHeader
        where TTail : struct, IStackNode, IStatelessStack
        => new(in next, in prev);
}

/// <summary>
/// IPv6 <c>Then(...)</c>: appends a stateful ICMPv6 layer that needs an IPv6 pseudo-header onto a stateless cons-list
/// (switches to the mixed shape).
/// </summary>
public static class StatelessThenStatefulIPv6PseudoHeaderExtensions
{
    /// <summary>
    /// Appends a stateful ICMPv6 layer that needs an IPv6 pseudo-header onto a stateless cons-list (switches to the
    /// mixed shape).
    /// </summary>
    /// <remarks>
    /// ICMPv6 checksums always cover the IPv6 pseudo-header (RFC 4443 §2.3), so an IPv4 outer layer
    /// does not compile.
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TTail">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Stack<TNew, StatelessStack<TOld, TTail>> Then<TNew, TOld, TTail>(
        this in StatelessStack<TOld, TTail> prev,
        in TNew next)
        where TNew : struct, IStatefulLayer, INetworkChild, IRequiresIPv6Carrier
        where TOld : struct, IStatelessLayer, IInteriorLayer, IAcceptsNetworkChild, IProvidesIPv6PseudoHeader
        where TTail : struct, IStackNode, IStatelessStack
        => new(in next, in prev);
}

/// <summary>
/// Payload <c>Then(...)</c>: appends a stateful carrier-neutral payload layer onto a stateless cons-list (switches to
/// the mixed shape).
/// </summary>
public static class StatelessThenStatefulPayloadExtensions
{
    /// <summary>
    /// Appends a stateful carrier-neutral payload layer onto a stateless cons-list (switches to the mixed shape).
    /// </summary>
    /// <remarks>
    /// An application layer that needs no next-protocol field: no field of the outer layer is patched.
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TTail">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Stack<TNew, StatelessStack<TOld, TTail>> Then<TNew, TOld, TTail>(
        this in StatelessStack<TOld, TTail> prev,
        in TNew next)
        where TNew : struct, IStatefulLayer, IPayloadLayer, IPseudoHeaderIndependent
        where TOld : struct, IStatelessLayer, IInteriorLayer
        where TTail : struct, IStackNode, IStatelessStack
        => new(in next, in prev);
}

#endregion

#region C. Stack -> Stack (mixed shape continues)

/// <summary>Link <c>Then(...)</c>: appends any link child under an EtherType field onto a mixed cons-list.</summary>
public static class StackThenAnyLinkExtensions
{
    /// <summary>Appends any link child under an EtherType field onto a mixed cons-list.</summary>
    /// <remarks>
    /// IPv4, IPv6, ARP or VLAN inside Ethernet, VLAN, LLC/SNAP or SLL.  The write walk patches the
    /// outer EtherType with <see cref="ILinkChild.EtherType"/>.
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TInner">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Stack<TNew, Stack<TOld, TInner>> Then<TNew, TOld, TInner>(
        this in Stack<TOld, TInner> prev,
        in TNew next)
        where TNew : struct, IProtocolLayer, ILinkChild, IPseudoHeaderIndependent
        where TOld : struct, IProtocolLayer, IInteriorLayer, IAcceptsLinkChild
        where TInner : struct, IStackNode
        => new(in next, in prev);
}

/// <summary>
/// Network <c>Then(...)</c>: appends any network child under an IP protocol field onto a mixed cons-list.
/// </summary>
public static class StackThenAnyExtensions
{
    /// <summary>Appends any network child under an IP protocol field onto a mixed cons-list.</summary>
    /// <remarks>
    /// ICMPv4, an IPv6 extension header or a tunnelled IP layer.  The write walk patches the outer IP
    /// protocol field with <see cref="INetworkChild.IpProtocol"/>: an inner IPv4 gets 4 and an inner
    /// IPv6 41 (RFC 2003, RFC 4213).
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TInner">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Stack<TNew, Stack<TOld, TInner>> Then<TNew, TOld, TInner>(
        this in Stack<TOld, TInner> prev,
        in TNew next)
        where TNew : struct, IProtocolLayer, INetworkChild, IPseudoHeaderIndependent
        where TOld : struct, IProtocolLayer, IInteriorLayer, IAcceptsNetworkChild
        where TInner : struct, IStackNode
        => new(in next, in prev);
}

/// <summary>
/// Strict <c>Then(...)</c>: appends any transport that needs a pseudo-header onto a mixed cons-list.
/// </summary>
public static class StackThenAnyPseudoHeaderExtensions
{
    /// <summary>Appends any transport that needs a pseudo-header onto a mixed cons-list.</summary>
    /// <remarks>
    /// TCP or UDP on a network layer that publishes a pseudo-header; the transport checksum covers it.
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TInner">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Stack<TNew, Stack<TOld, TInner>> Then<TNew, TOld, TInner>(
        this in Stack<TOld, TInner> prev,
        in TNew next)
        where TNew : struct, IProtocolLayer, INetworkChild, IRequiresPseudoHeader
        where TOld : struct, IProtocolLayer, IInteriorLayer, IAcceptsNetworkChild, IProvidesPseudoHeader
        where TInner : struct, IStackNode
        => new(in next, in prev);
}

/// <summary>
/// IPv6 <c>Then(...)</c>: appends any ICMPv6 layer that needs an IPv6 pseudo-header onto a mixed cons-list.
/// </summary>
public static class StackThenAnyIPv6PseudoHeaderExtensions
{
    /// <summary>Appends any ICMPv6 layer that needs an IPv6 pseudo-header onto a mixed cons-list.</summary>
    /// <remarks>
    /// ICMPv6 checksums always cover the IPv6 pseudo-header (RFC 4443 §2.3), so an IPv4 outer layer
    /// does not compile.
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TInner">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Stack<TNew, Stack<TOld, TInner>> Then<TNew, TOld, TInner>(
        this in Stack<TOld, TInner> prev,
        in TNew next)
        where TNew : struct, IProtocolLayer, INetworkChild, IRequiresIPv6Carrier
        where TOld : struct, IProtocolLayer, IInteriorLayer, IAcceptsNetworkChild, IProvidesIPv6PseudoHeader
        where TInner : struct, IStackNode
        => new(in next, in prev);
}

/// <summary>Payload <c>Then(...)</c>: appends any carrier-neutral payload layer onto a mixed cons-list.</summary>
public static class StackThenAnyPayloadExtensions
{
    /// <summary>Appends any carrier-neutral payload layer onto a mixed cons-list.</summary>
    /// <remarks>
    /// An application layer that needs no next-protocol field: no field of the outer layer is patched.
    /// </remarks>
    /// <typeparam name="TNew">The layer to append (innermost so far).</typeparam>
    /// <typeparam name="TOld">The current innermost layer, outer to <typeparamref name="TNew"/>.</typeparam>
    /// <typeparam name="TInner">The layers outer to <typeparamref name="TOld"/>.</typeparam>
    /// <param name="prev">The cons-list built so far.</param>
    /// <param name="next">The layer to append.</param>
    /// <returns>The cons-list with <paramref name="next"/> as its innermost layer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Stack<TNew, Stack<TOld, TInner>> Then<TNew, TOld, TInner>(
        this in Stack<TOld, TInner> prev,
        in TNew next)
        where TNew : struct, IProtocolLayer, IPayloadLayer, IPseudoHeaderIndependent
        where TOld : struct, IProtocolLayer, IInteriorLayer
        where TInner : struct, IStackNode
        => new(in next, in prev);
}

#endregion

#region Trailer attachment (orthogonal)

/// <summary>
/// Extensions to attach an <see cref="ITrailerLayer"/> trailer to a stateless
/// cons-list.  Trailers are orthogonal to header order (an FCS covers the whole
/// frame, whatever the stack), so they attach after composition instead of being
/// a <c>Then(...)</c> step.
/// </summary>
public static class StatelessStackTrailerExtensions
{
    /// <summary>
    /// Attaches the given trailer to this stateless cons-list and returns an
    /// intermediate <see cref="TrailerStack{TStack,TTrailer}"/> on which
    /// <c>CreateWithFixedValues()</c> can be called.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TrailerStack<StatelessStack<THead, TTail>, TTrailer> WithTrailer<THead, TTail, TTrailer>(
        this StatelessStack<THead, TTail> stack,
        in TTrailer trailer)
        where THead : struct, IStatelessLayer
        where TTail : struct, IStackNode, IStatelessStack
        where TTrailer : struct, ITrailerLayer
        => new(in stack, in trailer);
}

#endregion
