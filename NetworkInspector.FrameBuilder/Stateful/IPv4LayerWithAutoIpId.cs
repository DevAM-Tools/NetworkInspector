// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Stateful IPv4 layer that auto-increments the IP Identification field on
/// every frame.  Behaves identically to <see cref="IPv4Layer"/> in every
/// other respect.
/// </summary>
/// <remarks>
/// <para>
/// State slot: <see cref="SessionState.IPv4NextId"/>.  Initialised to the
/// caller-supplied seed (default <c>0</c>); incremented by 1 per frame, with
/// natural wrap-around at <see cref="ushort.MaxValue"/>.
/// </para>
/// <para>
/// Only usable inside a <see cref="Session{TStack,TTrailer,TInterceptor}"/>.  Direct
/// stateless emission is rejected at compile time by the
/// <see cref="CreatedStack{TStack,TTrailer,TInterceptor}"/>'s
/// <c>IStatelessStack</c> constraint.
/// </para>
/// </remarks>
public readonly struct IPv4LayerWithAutoIpId :
    IFixPhaseParticipant, IStatefulLayer, IRootLayer, IInteriorLayer, IPseudoHeaderIndependent, IProvidesProtocolType,
    ILinkChild, INetworkChild, IAcceptsNetworkChild, IProvidesPseudoHeader,
    IFragmentable
{
    #region Wire layout

    /// <summary>Offset of the 8-bit Protocol field from the start of the IPv4 header (RFC 791).</summary>
    private const int _ProtocolFieldOffset = 9;

    /// <summary>Offset of the 4-byte Source Address from the start of the IPv4 header (RFC 791).</summary>
    private const int _SrcAddrOffset = 12;

    /// <summary>Offset of the 4-byte Destination Address from the start of the IPv4 header (RFC 791).</summary>
    private const int _DstAddrOffset = 16;

    /// <summary>Offset of the Flags+FragmentOffset combined 16-bit field.</summary>
    private const int _FlagsFragOffsetOffset = 6;

    /// <summary>Mask of the MF (More Fragments) flag inside the combined field.</summary>
    private const ushort _MoreFragmentsMask = 0x2000;

    /// <summary>Mask of the FragmentOffset bits (in 8-octet units).</summary>
    private const ushort _FragmentOffsetMask = 0x1FFF;

    #endregion

    #region Configuration and construction

    /// <summary>Source address written into every header of the session.</summary>
    private readonly IPv4Address _SrcAddr;

    /// <summary>Destination address written into every header of the session.</summary>
    private readonly IPv4Address _DstAddr;

    /// <summary>Time-to-Live written into every header of the session.</summary>
    private readonly byte _Ttl;

    /// <summary>Initial Identification value to seed the session counter with.</summary>
    private readonly ushort _SeedIdentification;

    /// <summary>Explicit Protocol value when pinned; <c>0</c> means "patch from inner".</summary>
    private readonly byte _ExplicitProtocol;

    /// <summary>
    /// <c>true</c> when the DF (Don't Fragment) flag is clear, so the engine may split an oversized packet into
    /// fragments at this layer; <c>false</c> (the default) makes an oversized packet fail with
    /// <see cref="BuildStatus.FragmentationRequired"/>.
    /// </summary>
    /// <remarks>
    /// Stored negated (DF set ⇔ <c>false</c>) so <c>default(IPv4LayerWithAutoIpId)</c> refuses fragmentation like the
    /// constructor default does; mirrors <see cref="IPv4Layer.CanFragment"/>.
    /// </remarks>
    public bool CanFragment { get; }

    /// <summary>Creates a stateful auto-IPID IPv4 layer.</summary>
    /// <param name="srcAddr">Source address.</param>
    /// <param name="dstAddr">Destination address.</param>
    /// <param name="ttl">Time-to-Live; default 64.</param>
    /// <param name="initialIdentification">
    /// Seed for the per-session IP Identification counter.  Default 0.  The
    /// counter is incremented by 1 per emitted frame.
    /// </param>
    /// <param name="protocol">
    /// IP Protocol field; <see cref="Auto.Compute"/> (default) means auto-patch
    /// from the inner transport layer.
    /// </param>
    /// <param name="dontFragment">DF flag; default <c>true</c>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IPv4LayerWithAutoIpId(
        IPv4Address srcAddr,
        IPv4Address dstAddr,
        byte ttl = 64,
        ushort initialIdentification = 0,
        Auto<byte> protocol = default,
        bool dontFragment = true)
    {
        _SrcAddr = srcAddr;
        _DstAddr = dstAddr;
        _Ttl = ttl;
        _SeedIdentification = initialIdentification;
        _ExplicitProtocol = protocol.TryGetExplicit(out byte p) ? p : (byte)0;
        CanFragment = !dontFragment;
    }

    #endregion

    #region Layer contract

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IPv4Header.Size;
    }

    /// <inheritdoc />
    public ushort ProtocolType
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => EtherTypes.IPv4;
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
        get => EtherTypes.IPv4;
    }

    /// <inheritdoc />
    public byte IpProtocol
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IpProtocols.IPv4;
    }

    #endregion

    #region Identification counter and header write

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void InitializeState(ref SessionState state)
    {
        state.IPv4NextId = _SeedIdentification;
        state.HasIPv4AutoId = true;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst, ref SessionState state)
    {
        ushort id = state.IPv4NextId;
        // Wrap-around is the natural ushort behaviour.
        unchecked
        {
            state.IPv4NextId = (ushort)(id + 1);
        }

        IPv4Header hdr = IPv4Header.Create(
            _SrcAddr, _DstAddr, _ExplicitProtocol, _Ttl, id,
            dontFragment: !CanFragment);
        _ = hdr.TryWrite(dst, out _);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PatchNextProtocol(scoped Span<byte> frame, int myOffset, ushort nextProtocol)
    {
        if (_ExplicitProtocol == 0)
        {
            frame[myOffset + _ProtocolFieldOffset] = (byte)nextProtocol;
        }
    }

    #endregion

    #region Post-fix: length, pseudo-header, checksum

    /// <summary>Returns the phases in which <see cref="ApplyPostFix"/> acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>Every phase in which <see cref="ApplyPostFix"/> writes a frame byte or a context member.</returns>
    /// <remarks>Sync: <see cref="ApplyPostFix"/> (a phase it starts acting in joins this set).</remarks>
    FixPhaseMask IFixPhaseParticipant.FixPhases() => FixPhaseMask.Length | FixPhaseMask.PublishPseudoHeader
        | FixPhaseMask.OuterChecksum;

    /// <inheritdoc />
    /// <remarks>Sync: <see cref="IFixPhaseParticipant.FixPhases"/> (lists every phase this method acts in).</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
    {
        switch (phase)
        {
            case FixPhase.Length:
                // RFC 791: TotalLength is 16 bits; report instead of wrapping (post-fix must not throw).
                if (myLength > ushort.MaxValue)
                {
                    ctx.Status = BuildStatus.InvalidLayerState;
                    break;
                }
                BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(myOffset + 2, 2), (ushort)myLength);
                break;

            case FixPhase.PublishPseudoHeader:
                _PublishPseudoHeader(frame, myOffset, myLength, ref ctx);
                break;

            case FixPhase.OuterChecksum:
                frame[myOffset + 10] = 0;
                frame[myOffset + 11] = 0;
                ushort checksum = ChecksumUtils.IPv4Header(frame.Slice(myOffset, IPv4Header.Size));
                BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(myOffset + 10, 2), checksum);
                break;

            default:
                break;
        }
    }

    /// <summary>
    /// Publishes this header's addresses, Protocol byte and transport span into <paramref name="ctx"/> so the inner
    /// transport layer can compute its checksum over the IPv4 pseudo-header in <see cref="FixPhase.InnerChecksum"/>.
    /// </summary>
    /// <param name="frame">Complete frame buffer; the Protocol field is already patched by the write walk.</param>
    /// <param name="myOffset">Offset where this IPv4 header starts.</param>
    /// <param name="myLength">This header plus everything after it (IPv4 Total Length), in bytes.</param>
    /// <param name="ctx">Post-fix context that receives the pseudo-header fields.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void _PublishPseudoHeader(scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
    {
        frame.Slice(myOffset + _SrcAddrOffset, 4).CopyTo(ctx.PseudoSrcIp);
        frame.Slice(myOffset + _DstAddrOffset, 4).CopyTo(ctx.PseudoDstIp);
        ctx.PseudoIpLength = 4;
        ctx.PseudoIsIPv6 = false;
        ctx.PseudoProtocol = frame[myOffset + _ProtocolFieldOffset];
        ctx.TransportOffset = myOffset + IPv4Header.Size;
        ctx.TransportEnd = myOffset + myLength;
    }

    #endregion

    #region Fragmentation

    /// <inheritdoc />
    /// <remarks>
    /// Fragmentation capability is determined by the DF flag.  Mirrors
    /// <see cref="IPv4Layer.CanFragment"/>.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PatchFragmentHeader(scoped Span<byte> frame, int myOffset, int myLength, int fragmentPayloadOffset,
        bool moreFragments)
    {
        // myLength is patched separately by FixPhase.Length; nothing to do here.
        ushort fragField = (ushort)((fragmentPayloadOffset >> 3) & _FragmentOffsetMask);
        if (moreFragments)
        {
            fragField |= _MoreFragmentsMask;
        }
        BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(myOffset + _FlagsFragOffsetOffset, 2), fragField);
    }

    #endregion
}

