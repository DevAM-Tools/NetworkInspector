// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Linux Cooked Capture v1 (SLL) link-layer header for the <see cref="FrameStack"/> API.
/// Uses LINKTYPE_LINUX_SLL (DLT 113) as the capture link type.
/// </summary>
/// <remarks>
/// <para>Header wire format (16 bytes):</para>
/// <code>
/// Bytes  0- 1: Packet type (pkttype, 0=unicast-to-us, 4=outgoing, ...)
/// Bytes  2- 3: Link-layer address type (hatype, 1=Ethernet)
/// Bytes  4- 5: Link-layer address length (halen, 6 for Ethernet; may exceed 8 for longer addresses)
/// Bytes  6-13: Link-layer address (first 8 bytes, zero-padded on the right)
/// Bytes 14-15: EtherType / protocol
/// </code>
/// <para><b>Capabilities:</b></para>
/// <list type="bullet">
///   <item><see cref="IRootLayer"/> — root link-layer; no outer layer chains beneath it.</item>
///   <item><see cref="IInteriorLayer"/> — can carry inner protocol layers.</item>
///   <item><see cref="IPseudoHeaderIndependent"/> — not an IP transport; no pseudo-header concerns.</item>
///   <item><see cref="IAcceptsLinkChild"/> — auto-patches EtherType from the inner <see cref="ILinkChild"/>.</item>
/// </list>
/// <para><b>Thread safety:</b> immutable value type; safe for concurrent use.</para>
/// </remarks>
public readonly struct LinuxSllLayer :
    IFixPhaseParticipant, IStatelessLayer, IRootLayer, IInteriorLayer, IPseudoHeaderIndependent, IAcceptsLinkChild
{
    #region Configuration and state

    /// <summary>EtherType field offset within the SLL header.</summary>
    private const int _EtherTypeOffset = 14;

    /// <summary>Packet type (pkttype) written big-endian into bytes 0..1.</summary>
    private readonly ushort _PktType;

    /// <summary>Link-layer address type (hatype) written big-endian into bytes 2..3.</summary>
    private readonly ushort _HaType;

    /// <summary>Value of the <c>sll_halen</c> field: the explicit length, or the supplied address length
    /// (0..8).</summary>
    private readonly ushort _HaLen;

    // Perf: the 8-byte address is stored inline, so the layer owns no heap buffer.

    /// <summary>Address byte 0 (header byte 6); zero beyond the supplied address.</summary>
    private readonly byte _A0;

    /// <summary>Address byte 1 (header byte 7); zero beyond the supplied address.</summary>
    private readonly byte _A1;

    /// <summary>Address byte 2 (header byte 8); zero beyond the supplied address.</summary>
    private readonly byte _A2;

    /// <summary>Address byte 3 (header byte 9); zero beyond the supplied address.</summary>
    private readonly byte _A3;

    /// <summary>Address byte 4 (header byte 10); zero beyond the supplied address.</summary>
    private readonly byte _A4;

    /// <summary>Address byte 5 (header byte 11); zero beyond the supplied address.</summary>
    private readonly byte _A5;

    /// <summary>Address byte 6 (header byte 12); zero beyond the supplied address.</summary>
    private readonly byte _A6;

    /// <summary>Address byte 7 (header byte 13); zero beyond the supplied address.</summary>
    private readonly byte _A7;

    /// <summary>Explicit EtherType when the caller pinned one; meaningful only when <see cref="_EtherTypeIsExplicit"/>
    /// is <c>true</c>.</summary>
    private readonly ushort _ExplicitEtherType;

    /// <summary><c>true</c> when the caller pinned the EtherType; <c>false</c> means it is patched from the inner
    /// layer.</summary>
    private readonly bool _EtherTypeIsExplicit;

    #endregion

    #region Construction

    /// <summary>
    /// Creates an SLL layer with an empty address (halen 0), hatype 1 (Ethernet), pkttype 0 and an
    /// auto-filled EtherType.
    /// </summary>
    /// <remarks>
    /// Required because C# does not invoke a constructor with only optional parameters for
    /// <c>new LinuxSllLayer()</c>; the struct would otherwise be zero-initialized and emit hatype 0.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LinuxSllLayer()
        : this(ReadOnlySpan<byte>.Empty)
    {
    }

    /// <summary>Creates a Linux Cooked Capture v1 (SLL) layer.</summary>
    /// <param name="srcAddress">
    /// Source link-layer address bytes stored in <c>sll_addr</c> (0..8 bytes; zero-padded right).
    /// Use a 6-byte MAC for Ethernet.
    /// </param>
    /// <param name="haType">Link-layer address type (1 = Ethernet).</param>
    /// <param name="pktType">
    /// Packet type:
    /// 0 = Unicast to us; 1 = Broadcast; 2 = Multicast;
    /// 3 = Unicast to another host; 4 = Sent by us.
    /// </param>
    /// <param name="etherType">EtherType; default is auto-fill from inner layer.</param>
    /// <param name="hardwareAddressLength">
    /// Value of the <c>sll_halen</c> field; <see langword="null"/> (default) writes the length of
    /// <paramref name="srcAddress"/>.  Set it for link types whose address is longer than the 8 stored bytes
    /// (for example 20 for IP over InfiniBand, with the first 8 address bytes in <paramref name="srcAddress"/>).
    /// Written verbatim.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="srcAddress"/> is longer than 8 bytes.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LinuxSllLayer(
        ReadOnlySpan<byte> srcAddress,
        ushort haType = 1,
        ushort pktType = 0,
        Auto<ushort> etherType = default,
        ushort? hardwareAddressLength = null)
    {
        // sll_addr holds exactly 8 bytes; a longer address would lose bytes, so reject it instead of
        // truncating.  A longer link address is expressed through hardwareAddressLength.
        ArgumentOutOfRangeException.ThrowIfGreaterThan(srcAddress.Length, 8, nameof(srcAddress));

        _PktType = pktType;
        _HaType = haType;
        int len = srcAddress.Length;
        _HaLen = hardwareAddressLength ?? (ushort)len;
        _A0 = len > 0 ? srcAddress[0] : (byte)0;
        _A1 = len > 1 ? srcAddress[1] : (byte)0;
        _A2 = len > 2 ? srcAddress[2] : (byte)0;
        _A3 = len > 3 ? srcAddress[3] : (byte)0;
        _A4 = len > 4 ? srcAddress[4] : (byte)0;
        _A5 = len > 5 ? srcAddress[5] : (byte)0;
        _A6 = len > 6 ? srcAddress[6] : (byte)0;
        _A7 = len > 7 ? srcAddress[7] : (byte)0;
        _EtherTypeIsExplicit = etherType.TryGetExplicit(out ushort v);
        _ExplicitEtherType = v;
    }

    #endregion

    #region Header write and EtherType patch

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => 16;
    }

    /// <inheritdoc />
    public ProtocolNamespace ConsumedNamespace
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ProtocolNamespace.EtherType;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        BinaryPrimitives.WriteUInt16BigEndian(dst[0..2], _PktType);
        BinaryPrimitives.WriteUInt16BigEndian(dst[2..4], _HaType);
        BinaryPrimitives.WriteUInt16BigEndian(dst[4..6], _HaLen);
        dst[6] = _A0;
        dst[7] = _A1;
        dst[8] = _A2;
        dst[9] = _A3;
        dst[10] = _A4;
        dst[11] = _A5;
        dst[12] = _A6;
        dst[13] = _A7;
        BinaryPrimitives.WriteUInt16BigEndian(dst[14..16], _ExplicitEtherType);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PatchNextProtocol(scoped Span<byte> frame, int myOffset, ushort nextProtocol)
    {
        if (!_EtherTypeIsExplicit)
        {
            BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(myOffset + _EtherTypeOffset, 2), nextProtocol);
        }
    }

    #endregion

    #region Post-fix phases

    /// <summary>Returns the phases in which <see cref="ApplyPostFix"/> acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>Every phase in which <see cref="ApplyPostFix"/> writes a frame byte or a context member.</returns>
    /// <remarks>Sync: <see cref="ApplyPostFix"/> (a phase it starts acting in joins this set).</remarks>
    FixPhaseMask IFixPhaseParticipant.FixPhases() => FixPhaseMask.None;

    /// <inheritdoc />
    /// <remarks>Sync: <see cref="IFixPhaseParticipant.FixPhases"/> (lists every phase this method acts in).</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
    {
        // No post-fix processing needed.
    }

    #endregion
}
