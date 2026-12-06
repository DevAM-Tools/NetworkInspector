// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Stateful TCP layer driven by <see cref="TcpConnection{TCarrierOld,TCarrierTail}"/>.
/// Public because the connection's public session type names it; the constructor
/// is internal, so only <see cref="TcpConnection.Open{TOld,TTail}"/> creates
/// instances.  Distinct from
/// <see cref="TcpLayerWithAutoSequence"/>: this layer reads <em>every</em>
/// per-segment value (flags, window, ack, urgent) from dedicated
/// <see cref="SessionState"/> slots that the connection populates before
/// each NextPacket call.  Only the source/destination ports are baked
/// into the layer itself (constant per direction within a connection).
/// </summary>
/// <remarks>
/// <para>
/// State slots: <see cref="SessionState.TcpStreamNextSeq"/>,
/// <see cref="SessionState.TcpStreamAck"/>,
/// <see cref="SessionState.TcpStreamFlags"/>,
/// <see cref="SessionState.TcpStreamWindow"/>,
/// <see cref="SessionState.TcpStreamUrgent"/>,
/// <see cref="SessionState.HasTcpStream"/>.  These are intentionally
/// SEPARATE from the <c>TcpAck/TcpNextSeq</c> slots used by
/// <see cref="TcpLayerWithAutoSequence"/>: a stack must never mix both
/// stateful TCP layers.
/// </para>
/// <para>
/// SEQ self-management: <see cref="WriteHeader"/> snapshots
/// <see cref="SessionState.TcpStreamNextSeq"/> for the current frame and
/// then advances it by every byte after the TCP header
/// (<see cref="SessionState.CurrentInnerBytes"/>: inner headers plus payload), plus one each
/// for SYN and FIN when set in the flags byte.  Mutator-driven flag changes (e.g. caller
/// adds FIN to a data segment) therefore feed the bookkeeping
/// automatically.
/// </para>
/// <para>
/// Checksum: identical algorithm as <see cref="TcpLayerWithAutoSequence"/>
/// — pseudo-header over the active IPv4/IPv6 source/destination plus the
/// TCP segment, written into the standard offset-16 slot during
/// <see cref="FixPhase.InnerChecksum"/>.
/// </para>
/// <para>Thread safety: the struct is immutable; the per-frame state lives in <see cref="SessionState"/>.</para>
/// </remarks>
public readonly struct TcpStreamLayer :
    IFixPhaseParticipant, IStatefulLayer, IInteriorLayer, IProvidesProtocolType,
    INetworkChild, IRequiresPseudoHeader, IStreamCarrier
{
    #region Configuration and construction

    /// <summary>Offset of the 16-bit Checksum field from the start of the TCP header (RFC 9293 §3.1).</summary>
    private const int _ChecksumOffset = 16;

    /// <summary>Source port of this direction; written into every segment.</summary>
    private readonly ushort _SrcPort;

    /// <summary>Destination port of this direction; written into every segment.</summary>
    private readonly ushort _DstPort;

    /// <summary>Initial Send Sequence number that <see cref="InitializeState"/> seeds the NextSeq slot with.</summary>
    private readonly uint _InitialSequence;

    /// <summary>Acknowledgement number that <see cref="InitializeState"/> seeds the Ack slot with.</summary>
    private readonly uint _InitialAck;

    /// <summary>Advertised window that <see cref="InitializeState"/> seeds the Window slot with.</summary>
    private readonly ushort _InitialWindow;

    /// <summary>Creates the per-direction TCP layer used by <see cref="TcpConnection{TOld,TTail}"/>.</summary>
    /// <param name="srcPort">Source port (the local endpoint of this direction).</param>
    /// <param name="dstPort">Destination port (the peer endpoint of this direction).</param>
    /// <param name="initialSequence">Initial Send Sequence number; written into the SYN of this direction.</param>
    /// <param name="initialAck">Initial acknowledgment number (typically 0; updated by the connection after the peer's
    /// SYN).</param>
    /// <param name="initialWindow">Initial advertised window size; mutator may override per segment.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TcpStreamLayer(
        ushort srcPort,
        ushort dstPort,
        uint initialSequence,
        uint initialAck,
        ushort initialWindow)
    {
        _SrcPort = srcPort;
        _DstPort = dstPort;
        _InitialSequence = initialSequence;
        _InitialAck = initialAck;
        _InitialWindow = initialWindow;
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

    #region Session slots and header write

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void InitializeState(ref SessionState state)
    {
        state.TcpStreamNextSeq = _InitialSequence;
        state.TcpStreamAck = _InitialAck;
        state.TcpStreamFlags = TcpFlags.Ack;
        state.TcpStreamWindow = _InitialWindow;
        state.TcpStreamUrgent = 0;
        state.HasTcpStream = true;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst, ref SessionState state)
    {
        // Snapshot of the per-frame values that TcpConnection wrote into
        // the slots BEFORE invoking NextPacket.  After this WriteHeader
        // returns, TcpConnection re-reads TcpStreamNextSeq to know the
        // sequence the just-emitted frame consumed (for ACK accounting on
        // the peer side).
        uint seq = state.TcpStreamNextSeq;
        uint ack = state.TcpStreamAck;
        byte flags = state.TcpStreamFlags;
        ushort window = state.TcpStreamWindow;
        ushort urgent = state.TcpStreamUrgent;

        // Advance SEQ for the NEXT frame by every octet after the TCP header (inner headers plus
        // payload, RFC 9293 §3.4), plus one each for SYN and FIN.  The walk sets CurrentInnerBytes >= 0.
        uint advance = (uint)state.CurrentInnerBytes;
        if ((flags & TcpFlags.Syn) != 0)
        {
            advance++;
        }

        if ((flags & TcpFlags.Fin) != 0)
        {
            advance++;
        }
        unchecked
        {
            state.TcpStreamNextSeq = seq + advance;
        }

        TcpHeader hdr = TcpHeader.Create(
            _SrcPort, _DstPort, seq, ack,
            flags, window, dataOffsetWords: 5, urgent);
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

        // Invariant: an outer layer published a pseudo-header whose address length matches its IP
        // version.  A provider that publishes none reports the broken composition here instead of
        // letting the checksum routine throw inside MoveNext.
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
