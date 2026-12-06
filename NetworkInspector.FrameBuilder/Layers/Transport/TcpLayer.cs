// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder;

/// <summary>
/// TCP transport-layer header (20 bytes, no options) for the <see cref="FrameStack"/> API.
/// Fully stateless — the caller supplies the absolute sequence and acknowledgement numbers.
/// </summary>
/// <remarks>
/// <para>Capabilities:</para>
/// <list type="bullet">
///   <item><see cref="IProtocolLayer"/>.</item>
///   <item><see cref="INetworkChild"/> — value 6 (TCP) so an outer
///   IP layer auto-patches its Protocol/NextHeader field.</item>
///   <item><see cref="IRequiresPseudoHeader"/> — needs the network layer's
///   pseudo-header for checksum computation.</item>
/// </list>
/// <para>Post-fix phases:</para>
/// <list type="bullet">
///   <item><see cref="FixPhase.InnerChecksum"/> — recomputes the TCP checksum over
///   the IP pseudo-header + TCP header + payload.</item>
/// </list>
/// </remarks>
public readonly struct TcpLayer :
    IFixPhaseParticipant, IStatelessLayer, IInteriorLayer, IProvidesProtocolType,
    INetworkChild, IRequiresPseudoHeader, IStreamCarrier
{
    #region Configuration and state

    /// <summary>Offset of the Checksum field within the TCP header.</summary>
    private const int _ChecksumOffset = 16;

    /// <summary>Source port written big-endian into bytes 0–1.</summary>
    private readonly ushort _SrcPort;

    /// <summary>Destination port written big-endian into bytes 2–3.</summary>
    private readonly ushort _DstPort;

    /// <summary>Absolute sequence number written verbatim into bytes 4–7.</summary>
    private readonly uint _SeqNum;

    /// <summary>Acknowledgement number written verbatim into bytes 8–11.</summary>
    private readonly uint _AckNum;

    /// <summary>Control flags (<see cref="TcpFlags"/>) written into byte 13.</summary>
    private readonly byte _Flags;

    /// <summary>Receive window written big-endian into bytes 14–15.</summary>
    private readonly ushort _WindowSize;

    /// <summary>Urgent pointer written big-endian into bytes 18–19.</summary>
    private readonly ushort _UrgentPointer;

    /// <summary>Explicit checksum value when caller pinned one.</summary>
    private readonly ushort _ExplicitChecksum;

    /// <summary><c>true</c> when caller supplied a checksum verbatim; <c>false</c> means auto-compute.</summary>
    private readonly bool _ChecksumIsExplicit;

    #endregion

    #region Construction

    /// <summary>Creates a stateless TCP layer.  Sequence and ACK are caller-supplied.</summary>
    /// <param name="srcPort">Source port.</param>
    /// <param name="dstPort">Destination port.</param>
    /// <param name="seqNum">Absolute sequence number.</param>
    /// <param name="ackNum">Acknowledgement number (only meaningful when ACK flag set).</param>
    /// <param name="flags">TCP control flags (see <see cref="TcpFlags"/>).</param>
    /// <param name="windowSize">Window size; default 65535.</param>
    /// <param name="urgentPointer">Urgent pointer; default 0.</param>
    /// <param name="checksum">
    /// Checksum field; <see cref="Auto.Compute"/> (default) means auto-compute over
    /// the IP pseudo-header + TCP segment.  Use <see cref="Auto.Explicit"/>
    /// to pin (corruption / conformance tests).
    /// </param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TcpLayer(
        ushort srcPort,
        ushort dstPort,
        uint seqNum = 0,
        uint ackNum = 0,
        byte flags = TcpFlags.Syn,
        ushort windowSize = 65535,
        ushort urgentPointer = 0,
        Auto<ushort> checksum = default)
    {
        _SrcPort = srcPort;
        _DstPort = dstPort;
        _SeqNum = seqNum;
        _AckNum = ackNum;
        _Flags = flags;
        _WindowSize = windowSize;
        _UrgentPointer = urgentPointer;
        _ChecksumIsExplicit = checksum.TryGetExplicit(out ushort v);
        _ExplicitChecksum = v;
    }

    #endregion

    #region Header write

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

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        TcpHeader hdr = TcpHeader.Create(
            _SrcPort, _DstPort, _SeqNum, _AckNum,
            _Flags, _WindowSize, dataOffsetWords: 5, _UrgentPointer);
        _ = hdr.TryWrite(dst, out _);
    }

    #endregion

    #region Post-fix phases and checksum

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

    /// <summary>Computes the TCP checksum over the IP pseudo-header plus the TCP segment.</summary>
    /// <param name="frame">Complete frame; the checksum field is zeroed, then overwritten with the result.</param>
    /// <param name="myOffset">Offset of the TCP header in <paramref name="frame"/>.</param>
    /// <param name="myLength">Bytes of the TCP segment (header plus payload).</param>
    /// <param name="ctx">Context holding the published pseudo-header; the caller checked that one exists.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void _ComputeChecksum(Span<byte> frame, int myOffset, int myLength, in PostFixContext ctx)
    {
        // Zero the checksum field before computing.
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
