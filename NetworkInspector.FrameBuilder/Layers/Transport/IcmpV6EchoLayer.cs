// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder;

/// <summary>
/// ICMPv6 echo request/reply layer (8-byte header) for the <see cref="FrameStack"/> API.
/// </summary>
/// <remarks>
/// <para>Capabilities:</para>
/// <list type="bullet">
///   <item><see cref="IProtocolLayer"/>.</item>
///   <item><see cref="IProvidesProtocolType"/> — value 58 (ICMPv6) so the IPv6 layer
///   auto-patches its NextHeader field.</item>
///   <item><see cref="INetworkChild"/> — provides IP protocol 58 to the outer layer's next-protocol field.</item>
///   <item><see cref="IRequiresIPv6Carrier"/> — ICMPv6 requires the IPv6 pseudo-header
///   for checksum computation per RFC 4443 §2.3.</item>
/// </list>
/// </remarks>
public readonly struct IcmpV6EchoLayer : IFixPhaseParticipant, IStatelessLayer, IProvidesProtocolType, INetworkChild,
    IRequiresIPv6Carrier
{
    #region Configuration and state

    /// <summary>ICMPv6 type: Echo Request.</summary>
    public const byte TypeEchoRequest = 128;

    /// <summary>ICMPv6 type: Echo Reply.</summary>
    public const byte TypeEchoReply = 129;

    /// <summary>Offset of the Checksum field within the ICMPv6 header.</summary>
    private const int _ChecksumOffset = 2;

    /// <summary>ICMPv6 type written into byte 0: <see cref="TypeEchoRequest"/> or
    /// <see cref="TypeEchoReply"/>.</summary>
    private readonly byte _Type;

    /// <summary>ICMPv6 code written verbatim into byte 1.</summary>
    private readonly byte _Code;

    /// <summary>Echo identifier written big-endian into bytes 4–5.</summary>
    private readonly ushort _Identifier;

    /// <summary>Echo sequence number written big-endian into bytes 6–7.</summary>
    private readonly ushort _SequenceNumber;

    /// <summary>Explicit checksum value when caller pinned one.</summary>
    private readonly ushort _ExplicitChecksum;

    /// <summary><c>true</c> when caller supplied a checksum verbatim.</summary>
    private readonly bool _ChecksumIsExplicit;

    #endregion

    #region Construction

    /// <summary>
    /// Creates an ICMPv6 Echo Request with identifier 1, sequence number 1, code 0 and auto checksum.
    /// </summary>
    /// <remarks>
    /// Required because C# does not invoke a constructor with only optional parameters for
    /// <c>new IcmpV6EchoLayer()</c>; the struct would otherwise be zero-initialized and emit the
    /// unassigned type 0.  <c>default(IcmpV6EchoLayer)</c> still is all-zero.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IcmpV6EchoLayer()
        : this(identifier: 1)
    {
    }

    /// <summary>Creates an ICMPv6 echo layer.</summary>
    /// <param name="identifier">Echo identifier.</param>
    /// <param name="sequenceNumber">Echo sequence number; default 1.</param>
    /// <param name="isReply">
    /// <c>false</c> (default) emits <see cref="TypeEchoRequest"/>, <c>true</c> emits
    /// <see cref="TypeEchoReply"/>.  Other ICMPv6 types belong to <see cref="IcmpV6Layer"/>.
    /// </param>
    /// <param name="code">ICMP code; default 0.</param>
    /// <param name="checksum">
    /// Checksum field; <see cref="Auto.Compute"/> (default) means auto-compute over
    /// the IPv6 pseudo-header + ICMP message.
    /// </param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IcmpV6EchoLayer(
        ushort identifier,
        ushort sequenceNumber = 1,
        bool isReply = false,
        byte code = 0,
        Auto<ushort> checksum = default)
    {
        // Echo has exactly two types, so one flag selects it.
        _Type = isReply ? TypeEchoReply : TypeEchoRequest;
        _Code = code;
        _Identifier = identifier;
        _SequenceNumber = sequenceNumber;
        _ChecksumIsExplicit = checksum.TryGetExplicit(out ushort v);
        _ExplicitChecksum = v;
    }

    #endregion

    #region Header write

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IcmpV6Header.Size;
    }

    /// <inheritdoc />
    public ushort ProtocolType
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IpProtocols.IcmpV6;
    }

    /// <inheritdoc />
    public byte IpProtocol
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IpProtocols.IcmpV6;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        IcmpV6Header hdr = new()
        {
            Type = _Type,
            Code = _Code,
            Checksum = (ushort)0,
            Identifier = _Identifier,
            SequenceNumber = _SequenceNumber,
        };
        _ = hdr.TryWrite(dst, out _);
    }

    #endregion

    #region Post-fix phases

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

        // RFC 4443 §2.3: the checksum always covers the IPv6 pseudo-header.  The Then(...)
        // constraints require an IPv6 carrier; an IPv6 extension header placed on IPv4 still
        // passes them, so the published pseudo-header is checked here instead of computing over
        // IPv4 addresses or throwing inside MoveNext.
        if (!ctx.HasIPv6PseudoHeader)
        {
            ctx.Status = BuildStatus.InvalidLayerState;
            return;
        }

        // Zero the checksum field, then compute over IPv6 pseudo-header + ICMPv6 message.
        frame[myOffset + _ChecksumOffset] = 0;
        frame[myOffset + _ChecksumOffset + 1] = 0;

        ReadOnlySpan<byte> segment = frame.Slice(myOffset, myLength);
        ReadOnlySpan<byte> srcIp = ctx.PseudoSrcIp[..ctx.PseudoIpLength];
        ReadOnlySpan<byte> dstIp = ctx.PseudoDstIp[..ctx.PseudoIpLength];

        ushort checksum = ChecksumUtils.PseudoHeaderIPv6(srcIp, dstIp, IpProtocols.IcmpV6, segment);
        BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(myOffset + _ChecksumOffset, 2), checksum);
    }

    #endregion
}
