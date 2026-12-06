// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Stateful TCP layer that auto-advances its sequence number per frame by the
/// bytes it carries, inner layer headers plus payload (with the conventional +1 increment for SYN and FIN
/// frames).  ACK number is sticky: it stays at whatever value
/// <see cref="Session{TStack,TTrailer,TInterceptor}.UpdateAck"/> last set on the owning session.
/// </summary>
/// <remarks>
/// <para>
/// State slot: <see cref="SessionState.TcpNextSeq"/> and
/// <see cref="SessionState.TcpAck"/>.  Sequence is initialised to the
/// caller-supplied <c>initialSequence</c>; ACK to <c>initialAck</c>.
/// </para>
/// <para>
/// Only usable inside a <see cref="Session{TStack,TTrailer,TInterceptor}"/>.  Direct
/// stateless emission is rejected at compile time.
/// </para>
/// </remarks>
public readonly struct TcpLayerWithAutoSequence :
    IFixPhaseParticipant, IStatefulLayer, IInteriorLayer, IProvidesProtocolType,
    INetworkChild, IRequiresPseudoHeader, IStreamCarrier
{
    #region Configuration and construction

    /// <summary>Offset of the 16-bit Checksum field from the start of the TCP header (RFC 9293 §3.1).</summary>
    private const int _ChecksumOffset = 16;

    /// <summary>Source port written into every segment of the session.</summary>
    private readonly ushort _SrcPort;

    /// <summary>Destination port written into every segment of the session.</summary>
    private readonly ushort _DstPort;

    /// <summary>Sequence number that <see cref="InitializeState"/> seeds the session's TcpNextSeq slot with.</summary>
    private readonly uint _InitialSequence;

    /// <summary>Acknowledgement number that <see cref="InitializeState"/> seeds the session's TcpAck slot
    /// with.</summary>
    private readonly uint _InitialAck;

    /// <summary>TCP control flags written into every segment; SYN and FIN each add one to the sequence
    /// advance.</summary>
    private readonly byte _Flags;

    /// <summary>Advertised window written into every segment.</summary>
    private readonly ushort _WindowSize;

    /// <summary>Urgent pointer written into every segment.</summary>
    private readonly ushort _UrgentPointer;

    /// <summary>Pinned checksum written verbatim when <see cref="_ChecksumIsExplicit"/> is <c>true</c>; otherwise
    /// unused.</summary>
    private readonly ushort _ExplicitChecksum;

    /// <summary><c>true</c> when the caller pinned the checksum; the post-fix then skips the computation.</summary>
    private readonly bool _ChecksumIsExplicit;

    /// <summary>Creates a stateful auto-sequence TCP layer.</summary>
    /// <param name="srcPort">Source port.</param>
    /// <param name="dstPort">Destination port.</param>
    /// <param name="initialSequence">
    /// Initial sequence number; advanced per frame by the bytes after the TCP header.
    /// </param>
    /// <param name="initialAck">Initial ACK number; sticky until updated.</param>
    /// <param name="flags">TCP control flags (see <see cref="TcpFlags"/>); SYN / FIN add +1 to the seq advance.</param>
    /// <param name="windowSize">Window size; default 65535.</param>
    /// <param name="urgentPointer">Urgent pointer; default 0.</param>
    /// <param name="checksum">Auto-compute (default) or pinned via <see cref="Auto.Explicit"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TcpLayerWithAutoSequence(
        ushort srcPort,
        ushort dstPort,
        uint initialSequence = 0,
        uint initialAck = 0,
        byte flags = TcpFlags.Ack,
        ushort windowSize = 65535,
        ushort urgentPointer = 0,
        Auto<ushort> checksum = default)
    {
        _SrcPort = srcPort;
        _DstPort = dstPort;
        _InitialSequence = initialSequence;
        _InitialAck = initialAck;
        _Flags = flags;
        _WindowSize = windowSize;
        _UrgentPointer = urgentPointer;
        _ChecksumIsExplicit = checksum.TryGetExplicit(out ushort v);
        _ExplicitChecksum = v;
    }

    #endregion

    #region Layer contract

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => TcpHeader.Size;
    }

    /// <inheritdoc />
    public ushort ProtocolType
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IpProtocols.Tcp;
    }

    /// <inheritdoc />
    public byte IpProtocol
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IpProtocols.Tcp;
    }

    #endregion

    #region Sequence counter and header write

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void InitializeState(ref SessionState state)
    {
        state.TcpNextSeq = _InitialSequence;
        state.TcpAck = _InitialAck;
        state.HasTcpAutoSeq = true;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst, ref SessionState state)
    {
        // Snapshot of the seq/ack to write into THIS frame.
        uint seq = state.TcpNextSeq;
        uint ack = state.TcpAck;

        // RFC 9293 §3.4: the sequence space covers every data octet of the segment, which is
        // everything after the TCP header (inner application headers such as a TLS record plus
        // the payload), not only the caller's trailing payload.  SYN and FIN each consume one
        // sequence number, including when both are set.  The walk sets CurrentInnerBytes >= 0.
        uint advance = (uint)state.CurrentInnerBytes;
        if ((_Flags & TcpFlags.Syn) != 0)
        {
            advance++;
        }

        if ((_Flags & TcpFlags.Fin) != 0)
        {
            advance++;
        }
        unchecked
        {
            state.TcpNextSeq = seq + advance;
        }

        TcpHeader hdr = TcpHeader.Create(
            _SrcPort, _DstPort, seq, ack,
            _Flags, _WindowSize, dataOffsetWords: 5, _UrgentPointer);
        _ = hdr.TryWrite(dst, out _);
    }

    #endregion

    #region Checksum

    /// <summary>Returns the phases in which <see cref="ApplyPostFix"/> acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>Every phase in which <see cref="ApplyPostFix"/> writes a frame byte or a context member.</returns>
    /// <remarks>Sync: <see cref="ApplyPostFix"/> (a phase it starts acting in joins this set).</remarks>
    FixPhaseMask IFixPhaseParticipant.FixPhases() => FixPhaseMask.InnerChecksum;

    /// <inheritdoc />
    /// <remarks>Sync: <see cref="IFixPhaseParticipant.FixPhases"/> (lists every phase this method acts in).</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
    {
        if (phase != FixPhase.InnerChecksum)
        {
            return;
        }

        if (_ChecksumIsExplicit)
        {
            BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(myOffset + _ChecksumOffset, 2), _ExplicitChecksum);
            return;
        }

        // Invariant: an outer layer published a pseudo-header whose address length matches its IP
        // version (the Then(...) constraints require a provider).  A provider that publishes none
        // reports the broken composition here; the checksum routine would otherwise throw inside
        // MoveNext, which must stay throw-free.
        if (!ctx.HasPseudoHeader)
        {
            ctx.Status = BuildStatus.InvalidLayerState;
            return;
        }

        _ComputeChecksum(frame, myOffset, myLength, in ctx);
    }

    /// <summary>
    /// Zeroes the Checksum field, then writes the TCP checksum over the pseudo-header published in
    /// <paramref name="ctx"/> (IPv4 or IPv6) and the whole segment.
    /// </summary>
    /// <param name="frame">Complete frame buffer.</param>
    /// <param name="myOffset">Offset where this TCP header starts.</param>
    /// <param name="myLength">TCP header plus everything after it, in bytes.</param>
    /// <param name="ctx">Post-fix context holding a published pseudo-header.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void _ComputeChecksum(Span<byte> frame, int myOffset, int myLength, in PostFixContext ctx)
    {
        frame[myOffset + _ChecksumOffset] = 0;
        frame[myOffset + _ChecksumOffset + 1] = 0;

        ReadOnlySpan<byte> segment = frame.Slice(myOffset, myLength);
        ReadOnlySpan<byte> srcIp = ctx.PseudoSrcIp[..ctx.PseudoIpLength];
        ReadOnlySpan<byte> dstIp = ctx.PseudoDstIp[..ctx.PseudoIpLength];

        ushort checksum = ctx.PseudoIsIPv6
            ? ChecksumUtils.PseudoHeaderIPv6(srcIp, dstIp, IpProtocols.Tcp, segment)
            : ChecksumUtils.PseudoHeaderIPv4(srcIp, dstIp, IpProtocols.Tcp, segment);

        BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(myOffset + _ChecksumOffset, 2), checksum);
    }

    #endregion
}

