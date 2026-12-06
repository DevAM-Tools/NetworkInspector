// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder;

/// <summary>
/// IPv6 network-layer header (40 bytes) for the <see cref="FrameStack"/> API.
/// </summary>
/// <remarks>
/// <para>Capabilities:</para>
/// <list type="bullet">
///   <item><see cref="IProtocolLayer"/>.</item>
///   <item><see cref="ILinkChild"/> — EtherType 0x86DD so an
///   outer Ethernet/VLAN auto-patches its EtherType.</item>
///   <item><see cref="INetworkChild"/> — IP protocol 41 so an outer IP layer of a
///   6in4 / IPv6-in-IPv6 tunnel (RFC 4213, RFC 2473) auto-patches its Protocol field.</item>
///   <item><see cref="IAcceptsNetworkChild"/> — patches our NextHeader byte
///   from the next-inner layer's <see cref="INetworkChild.IpProtocol"/>.</item>
///   <item><see cref="IProvidesIPv6PseudoHeader"/> — publishes addresses for transport-checksum.</item>
/// </list>
/// <para>Post-fix phases:</para>
/// <list type="bullet">
///   <item><see cref="FixPhase.Length"/> — patches PayloadLength (excludes the 40-byte header).</item>
///   <item><see cref="FixPhase.PublishPseudoHeader"/> — publishes 16-byte src/dst plus
///   transport extents.</item>
/// </list>
/// </remarks>
public readonly struct IPv6Layer :
    IFixPhaseParticipant, IStatelessLayer, IRootLayer, IInteriorLayer, IPseudoHeaderIndependent,
    IProvidesProtocolType, ILinkChild, INetworkChild,
    IAcceptsNetworkChild, IProvidesIPv6PseudoHeader
{
    #region Configuration and state

    /// <summary>Offset of the NextHeader field within the IPv6 header.</summary>
    private const int _NextHeaderOffset = 6;

    /// <summary>Offset of the SrcAddr field within the IPv6 header.</summary>
    private const int _SrcAddrOffset = 8;

    /// <summary>Offset of the DstAddr field within the IPv6 header.</summary>
    private const int _DstAddrOffset = 24;

    /// <summary>Source address written into the header and published to the transport pseudo-header.</summary>
    private readonly IPv6Address _SrcAddr;

    /// <summary>Destination address written into the header and published to the transport pseudo-header.</summary>
    private readonly IPv6Address _DstAddr;

    /// <summary>Hop limit written verbatim.</summary>
    private readonly byte _HopLimit;

    /// <summary>Explicit NextHeader value when caller pinned one; meaningful only when
    /// <see cref="_NextHeaderIsExplicit"/> is <c>true</c>.</summary>
    private readonly byte _ExplicitNextHeader;

    /// <summary>
    /// <c>true</c> when the caller supplied an explicit NextHeader via
    /// <see cref="Auto.Explicit"/>; <c>false</c> means auto-patch from
    /// the inner layer's protocol type.  This bool flag distinguishes an
    /// explicit <c>0</c> (HopByHop) from "auto".
    /// </summary>
    private readonly bool _NextHeaderIsExplicit;

    #endregion

    #region Construction

    /// <summary>Creates an IPv6 layer.  PayloadLength is always patched in post-fix.</summary>
    /// <param name="srcAddr">Source address.</param>
    /// <param name="dstAddr">Destination address.</param>
    /// <param name="hopLimit">Hop limit; default 64.</param>
    /// <param name="nextHeader">
    /// NextHeader field; <see cref="Auto.Compute"/> (default) means auto-patch from inner layer.
    /// </param>
    /// <remarks>
    /// IPv6 carries no MTU of its own in this library: the smallest
    /// <see cref="IProvidesMtu.LinkMtu"/> along the cons-list (for example
    /// <see cref="EthernetLayer"/> <c>maxFrameSize</c>) limits the frame, and an
    /// <see cref="IPv6FragmentExtensionLayer"/> enables splitting.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IPv6Layer(IPv6Address srcAddr, IPv6Address dstAddr, byte hopLimit = 64, Auto<byte> nextHeader = default)
    {
        _SrcAddr = srcAddr;
        _DstAddr = dstAddr;
        _HopLimit = hopLimit;
        _NextHeaderIsExplicit = nextHeader.TryGetExplicit(out byte nh);
        _ExplicitNextHeader = nh;
    }

    #endregion

    #region Header write and next-header patch

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IPv6Header.Size;
    }

    /// <inheritdoc />
    public ushort ProtocolType
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => EtherTypes.IPv6;
    }

    /// <inheritdoc />
    public ProtocolNamespace ConsumedNamespace
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ProtocolNamespace.IpProtocol;
    }

    /// <inheritdoc />
    public ushort EtherType
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => EtherTypes.IPv6;
    }

    /// <inheritdoc />
    public byte IpProtocol
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IpProtocols.IPv6;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        IPv6Header hdr = IPv6Header.Create(_SrcAddr, _DstAddr, _ExplicitNextHeader, _HopLimit);
        _ = hdr.TryWrite(dst, out _);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PatchNextProtocol(scoped Span<byte> frame, int myOffset, ushort nextProtocol)
    {
        if (!_NextHeaderIsExplicit)
        {
            frame[myOffset + _NextHeaderOffset] = (byte)nextProtocol;
        }
    }

    #endregion

    #region Post-fix phases

    /// <summary>Returns the phases in which <see cref="ApplyPostFix"/> acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>Every phase in which <see cref="ApplyPostFix"/> writes a frame byte or a context member.</returns>
    /// <remarks>Sync: <see cref="ApplyPostFix"/> (a phase it starts acting in joins this set).</remarks>
    FixPhaseMask IFixPhaseParticipant.FixPhases() => FixPhaseMask.Length | FixPhaseMask.PublishPseudoHeader;

    /// <inheritdoc />
    /// <remarks>Sync: <see cref="IFixPhaseParticipant.FixPhases"/> (lists every phase this method acts in).</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
    {
        switch (phase)
        {
            case FixPhase.Length:
                // RFC 8200 §3: PayloadLength (total minus the 40-byte header) is 16 bits;
                // jumbograms are not supported.  Report instead of wrapping (post-fix must not throw).
                int payloadLength = myLength - IPv6Header.Size;
                if (payloadLength > ushort.MaxValue)
                {
                    ctx.Status = BuildStatus.InvalidLayerState;
                    break;
                }
                BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(myOffset + 4, 2), (ushort)payloadLength);
                break;

            case FixPhase.PublishPseudoHeader:
                _PublishPseudoHeader(frame, myOffset, myLength, ref ctx);
                break;

            default:
                break;
        }
    }

    /// <summary>Publishes IPv6 addressing and transport extents to the shared <see cref="PostFixContext"/>.</summary>
    /// <param name="frame">Complete frame; the addresses and NextHeader are read from this layer's header.</param>
    /// <param name="myOffset">Offset of this layer's header in <paramref name="frame"/>.</param>
    /// <param name="myLength">Bytes from this header to the end of the frame data; bounds the transport region.</param>
    /// <param name="ctx">Context that receives the pseudo-header fields and transport extents.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void _PublishPseudoHeader(scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
    {
        frame.Slice(myOffset + _SrcAddrOffset, 16).CopyTo(ctx.PseudoSrcIp);
        frame.Slice(myOffset + _DstAddrOffset, 16).CopyTo(ctx.PseudoDstIp);
        ctx.PseudoIpLength = 16;
        ctx.PseudoIsIPv6 = true;
        ctx.PseudoProtocol = frame[myOffset + _NextHeaderOffset];
        ctx.TransportOffset = myOffset + IPv6Header.Size;
        ctx.TransportEnd = myOffset + myLength;
    }

    #endregion
}
