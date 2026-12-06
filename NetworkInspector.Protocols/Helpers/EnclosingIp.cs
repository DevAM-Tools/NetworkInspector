// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Helpers;

/// <summary>
/// Finds the IPv4 or IPv6 layer that encloses the protocol being parsed, the one way TCP, UDP, ICMP, ICMPv6 and SOME/IP
/// read it. Parse only: never call it from a lazy populator or a deferred text.
/// </summary>
/// <remarks>
/// <para>
/// <b>Rule:</b> <see cref="ActiveIpLayer.IsIpv6"/> names the family of the innermost IP layer that is still on the call
/// stack, and the per-thread cache of that family (<see cref="IPv4Protocol"/>, <see cref="IPv6Protocol"/>) holds its
/// header, owner-checked by the <see cref="Packet"/> object. Both are written by the IP parser before it dispatches and
/// restored in its <c>finally</c>, so in a tunnel the reader sees the innermost layer, also when a non-IP protocol sits
/// between IP and the reader. The rejected rule, "the dispatching protocol is IP" (<c>CallerProtocolId</c>), gives the
/// same answer only when IP calls the reader directly and picks the outer IPv4 layer of an IPv6-in-IPv4 tunnel
/// otherwise.
/// </para>
/// <para>
/// <b>Why Parse only:</b> the per-thread state describes whatever this thread parses right now. A lazy populator can
/// run
/// after <c>Seal</c>, on another thread or while the thread parses another packet, so it must receive what it needs
/// through <see cref="LazyContext.Shared"/> or its input (for checksums: <see cref="EnclosingIpFacts"/>).
/// </para>
/// <para>
/// <b>Fallback:</b> without a cache entry (a stack whose IP parser does not publish one) the addresses come from the
/// <c>ip</c>/<c>ipv6</c> fields of the field tree, walking back from the last child of the dispatching field. That walk
/// needs a tree, so a parse without one reports "not found"; the declared length and hop limit are unknown then.
/// </para>
/// Thread safety: stateless; reads only the calling thread's slots and the field tree of the packet it is given.
/// </remarks>
/// <seealso cref="EnclosingIpLayer"/>
/// <seealso cref="EnclosingIpFacts"/>
internal static class EnclosingIp
{
    #region Lookup

    /// <summary>Reads the enclosing IP layer from the per-thread cache of the innermost active IP parse.</summary>
    /// <param name="packet">The packet this thread is parsing.</param>
    /// <param name="layer">The layer when found; <see langword="default"/> otherwise.</param>
    /// <returns>
    /// <see langword="true"/> when an IP layer of <paramref name="packet"/> is on this thread's call stack and has
    /// published its header.
    /// </returns>
    /// <remarks>Cost: two or three thread-static reads; no allocation.</remarks>
    internal static bool TryGetActive(Packet packet, out EnclosingIpLayer layer)
    {
        // The family decides the cache; the other family's cache may hold an outer layer of a tunnel and is never read.
        if (ActiveIpLayer.IsIpv6)
        {
            if (IPv6Protocol.TryGetCachedAddresses(packet, out IPv6Address src6, out IPv6Address dst6))
            {
                _ = IPv6Protocol.TryGetCachedHopLimit(packet, out byte hopLimit);
                _ = IPv6Protocol.TryGetCachedUpperLayerLength(packet, out int upperLayerLength);
                layer = EnclosingIpLayer.FromIpv6(src6, dst6, upperLayerLength, hopLimit, hasHeaderFacts: true);
                return true;
            }
        }
        else if (IPv4Protocol.TryGetCachedAddresses(packet, out IPv4Address src4, out IPv4Address dst4))
        {
            _ = IPv4Protocol.TryGetCachedDeclaredPayload(packet, out int declaredPayload);
            layer = EnclosingIpLayer.FromIpv4(src4, dst4, declaredPayload, hasHeaderFacts: true);
            return true;
        }

        layer = default;
        return false;
    }

    /// <summary>
    /// Reads the enclosing IP layer from the per-thread cache, or from the field tree when the cache has no entry for
    /// this
    /// packet.
    /// </summary>
    /// <param name="parentField">The field the protocol was dispatched on; its children hold the enclosing IP
    /// container.</param>
    /// <param name="ids">The IP field ids the stack resolved for the tree fallback.</param>
    /// <param name="layer">The layer when found; <see langword="default"/> otherwise.</param>
    /// <returns><see langword="true"/> when an enclosing IPv4 or IPv6 layer was found.</returns>
    /// <remarks>
    /// Cost: the cache path as <see cref="TryGetActive"/>; the fallback walks the previous siblings without
    /// materializing
    /// any lazy container.
    /// </remarks>
    internal static bool TryGet(in MutField parentField, in IpTreeFieldIds ids, out EnclosingIpLayer layer)
    {
        if (TryGetActive(parentField.Packet, out layer))
        {
            return true;
        }

        // Fallback: the innermost IP container before this protocol. materialize: false, because the addresses are
        // eager
        // children of the IP container and a lookup must not expand a sibling's lazy fields.
        if (!parentField.HasFieldTree
            || !parentField.TryGetLastChild(out MutField last, materialize: false)
            || !IpAddressExtractor.TryFindPreviousIpAddresses(
                in last,
                ids.IpContainer, ids.Ipv6Container,
                ids.IpSource, ids.IpDestination, ids.Ipv6Source, ids.Ipv6Destination,
                out (IPv4Address Src, IPv4Address Dst)? ipv4,
                out (IPv6Address Src, IPv6Address Dst)? ipv6))
        {
            layer = default;
            return false;
        }

        // The tree holds the addresses eagerly but not the declared length or hop limit (those are lazy IP fields).
        layer = ipv4.HasValue
            ? EnclosingIpLayer.FromIpv4(ipv4.Value.Src, ipv4.Value.Dst, declaredPayload: -1, hasHeaderFacts: false)
            : EnclosingIpLayer.FromIpv6(
                ipv6!.Value.Src, ipv6.Value.Dst, upperLayerLength: -1, hopLimit: 0,
                    hasHeaderFacts: false); // ! true return
        return true;
    }

    #endregion

    #region Checksum verification

    /// <summary>
    /// Verifies a transport checksum that covers a pseudo header of <paramref name="layer"/> and
    /// <paramref name="covered"/> (TCP, UDP, ICMPv6).
    /// </summary>
    /// <param name="layer">The enclosing IP layer that supplies the pseudo-header addresses.</param>
    /// <param name="covered">The bytes the checksum covers, transmitted checksum included.</param>
    /// <param name="protocolNumber">The next-header / protocol number of the pseudo header (6, 17, 58).</param>
    /// <param name="pseudoLength">The upper-layer length of the pseudo header in bytes.</param>
    /// <returns><see cref="TransportChecksum.Good"/> when the sum is zero; <see cref="TransportChecksum.Bad"/>
    /// otherwise.</returns>
    /// <remarks>
    /// The caller decides <see cref="TransportChecksum.Unverified"/> first (no layer, a message the capture cut, a
    /// wrong
    /// family). Cost: one pass over <paramref name="covered"/>; no allocation.
    /// </remarks>
    internal static TransportChecksum Verify(
        in EnclosingIpLayer layer, ReadOnlySpan<byte> covered, byte protocolNumber, uint pseudoLength)
    {
        ulong pseudoSum = layer.PseudoHeaderSum(protocolNumber, pseudoLength);
        return InternetChecksum.ComputeWithPseudoHeader(covered, pseudoSum) == 0
            ? TransportChecksum.Good
            : TransportChecksum.Bad;
    }

    #endregion
}

/// <summary>
/// The IPv4 or IPv6 header that encloses a protocol: addresses, the upper-layer length it declares and the IPv6 hop
/// limit.
/// Produced by <see cref="EnclosingIp"/> during Parse.
/// </summary>
/// <seealso cref="EnclosingIp"/>
internal readonly struct EnclosingIpLayer
{
    #region State and construction

    /// <summary>Creates a layer; use <see cref="FromIpv4"/> or <see cref="FromIpv6"/>.</summary>
    /// <param name="isIpv6">Whether the layer is IPv6.</param>
    /// <param name="ipv4Source">IPv4 source; default for IPv6.</param>
    /// <param name="ipv4Destination">IPv4 destination; default for IPv6.</param>
    /// <param name="ipv6Source">IPv6 source; default for IPv4.</param>
    /// <param name="ipv6Destination">IPv6 destination; default for IPv4.</param>
    /// <param name="declaredLength">Upper-layer bytes the header declares; negative when unknown.</param>
    /// <param name="hopLimit">IPv6 hop limit; 0 for IPv4 or when unknown.</param>
    /// <param name="hasHeaderFacts">Whether declared length and hop limit were read from the header.</param>
    private EnclosingIpLayer(
        bool isIpv6,
        IPv4Address ipv4Source,
        IPv4Address ipv4Destination,
        IPv6Address ipv6Source,
        IPv6Address ipv6Destination,
        int declaredLength,
        byte hopLimit,
        bool hasHeaderFacts)
    {
        IsIpv6 = isIpv6;
        Ipv4Source = ipv4Source;
        Ipv4Destination = ipv4Destination;
        Ipv6Source = ipv6Source;
        Ipv6Destination = ipv6Destination;
        DeclaredLength = declaredLength;
        HopLimit = hopLimit;
        HasHeaderFacts = hasHeaderFacts;
    }

    /// <summary>Creates an IPv4 layer.</summary>
    /// <param name="source">Source address.</param>
    /// <param name="destination">Destination address.</param>
    /// <param name="declaredPayload">Total length minus header length; non-positive or negative when unknown.</param>
    /// <param name="hasHeaderFacts">Whether <paramref name="declaredPayload"/> was read from the header.</param>
    /// <returns>The layer.</returns>
    internal static EnclosingIpLayer FromIpv4(
        IPv4Address source, IPv4Address destination, int declaredPayload, bool hasHeaderFacts)
        => new(false, source, destination, default, default, declaredPayload, 0, hasHeaderFacts);

    /// <summary>Creates an IPv6 layer.</summary>
    /// <param name="source">Source address.</param>
    /// <param name="destination">Destination address.</param>
    /// <param name="upperLayerLength">Payload length minus walked extension headers; <c>-1</c> when unknown
    /// (jumbogram).</param>
    /// <param name="hopLimit">Hop limit; 0 when unknown.</param>
    /// <param name="hasHeaderFacts">Whether length and hop limit were read from the header.</param>
    /// <returns>The layer.</returns>
    internal static EnclosingIpLayer FromIpv6(
        IPv6Address source, IPv6Address destination, int upperLayerLength, byte hopLimit, bool hasHeaderFacts)
        => new(true, default, default, source, destination, upperLayerLength, hopLimit, hasHeaderFacts);

    #endregion

    #region Header facts

    /// <summary>Whether the layer is IPv6 (otherwise IPv4).</summary>
    internal bool IsIpv6 { get; }

    /// <summary>IPv4 source address; default for an IPv6 layer.</summary>
    internal IPv4Address Ipv4Source { get; }

    /// <summary>IPv4 destination address; default for an IPv6 layer.</summary>
    internal IPv4Address Ipv4Destination { get; }

    /// <summary>IPv6 source address; default for an IPv4 layer.</summary>
    internal IPv6Address Ipv6Source { get; }

    /// <summary>IPv6 destination address; default for an IPv4 layer.</summary>
    internal IPv6Address Ipv6Destination { get; }

    /// <summary>
    /// Upper-layer bytes the header declares (IPv4: total length minus header length; IPv6: payload length minus the
    /// walked
    /// extension headers); zero or negative when the header declares none or the length is unknown.
    /// </summary>
    internal int DeclaredLength { get; }

    /// <summary>IPv6 hop limit; 0 for IPv4 or when <see cref="HasHeaderFacts"/> is <see langword="false"/>.</summary>
    internal byte HopLimit { get; }

    /// <summary>
    /// Whether <see cref="DeclaredLength"/> and <see cref="HopLimit"/> come from the header (the cache path). The tree
    /// fallback knows the addresses only.
    /// </summary>
    internal bool HasHeaderFacts { get; }

    /// <summary>Whether the header declares more upper-layer bytes than the message holds: the capture cut
    /// it.</summary>
    /// <param name="messageLength">Bytes of the upper-layer message that are present.</param>
    /// <returns><see langword="true"/> when the message is known to be cut; <see langword="false"/> when
    /// unknown.</returns>
    internal bool IsCut(int messageLength) => DeclaredLength > messageLength;

    /// <summary>The ones' complement sum of the pseudo header (RFC 9293 section 3.1, RFC 8200 section 8.1).</summary>
    /// <param name="protocolNumber">Protocol / next-header number.</param>
    /// <param name="upperLayerLength">Upper-layer length in bytes; IPv4 carries the low 16 bits.</param>
    /// <returns>The unfolded pseudo-header sum for <see cref="InternetChecksum.ComputeWithPseudoHeader"/>.</returns>
    internal ulong PseudoHeaderSum(byte protocolNumber, uint upperLayerLength)
        => IsIpv6
            ? InternetChecksum.ComputeIPv6PseudoHeaderSum(
                Ipv6Source.High, Ipv6Source.Low, Ipv6Destination.High, Ipv6Destination.Low,
                protocolNumber, upperLayerLength)
            : InternetChecksum.ComputeIPv4PseudoHeaderSum(
                Ipv4Source.RawValue, Ipv4Destination.RawValue, protocolNumber, unchecked((ushort)upperLayerLength));

    #endregion
}

/// <summary>
/// The six field ids the tree fallback of <see cref="EnclosingIp.TryGet"/> needs, resolved once per stack.
/// </summary>
/// <param name="IpContainer">Field id of <c>ip</c>; invalid when the stack has no IPv4.</param>
/// <param name="Ipv6Container">Field id of <c>ipv6</c>; invalid when the stack has no IPv6.</param>
/// <param name="IpSource">Field id of <c>ip.src</c>.</param>
/// <param name="IpDestination">Field id of <c>ip.dst</c>.</param>
/// <param name="Ipv6Source">Field id of <c>ipv6.src</c>.</param>
/// <param name="Ipv6Destination">Field id of <c>ipv6.dst</c>.</param>
internal readonly record struct IpTreeFieldIds(
    FieldId IpContainer,
    FieldId Ipv6Container,
    FieldId IpSource,
    FieldId IpDestination,
    FieldId Ipv6Source,
    FieldId Ipv6Destination)
{
    /// <summary>Resolves the ids from the stack; a missing field stays invalid and never matches.</summary>
    /// <param name="stack">The stack the protocol starts on.</param>
    /// <returns>The resolved ids.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stack"/> is <see langword="null"/>.</exception>
    internal static IpTreeFieldIds Resolve(Stack stack)
    {
        ArgumentNullException.ThrowIfNull(stack);
        return new(
            stack.GetFieldId("ip") ?? FieldId.Invalid,
            stack.GetFieldId("ipv6") ?? FieldId.Invalid,
            stack.GetFieldId("ip.src") ?? FieldId.Invalid,
            stack.GetFieldId("ip.dst") ?? FieldId.Invalid,
            stack.GetFieldId("ipv6.src") ?? FieldId.Invalid,
            stack.GetFieldId("ipv6.dst") ?? FieldId.Invalid);
    }
}
