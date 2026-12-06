// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Linux Cooked Capture v2 (SLL2) link-layer header for the <see cref="FrameStack"/> API.
/// Uses LINKTYPE_LINUX_SLL2 (DLT 276) as the capture link type.
/// </summary>
/// <remarks>
/// <para>Header wire format (20 bytes):</para>
/// <code>
/// Bytes  0- 1: EtherType / protocol
/// Bytes  2- 3: Reserved (must be zero)
/// Bytes  4- 7: Interface index
/// Bytes  8- 9: Link-layer address type (hatype, 1=Ethernet)
/// Byte  10:    Packet type (pkttype)
/// Byte  11:    Link-layer address length (halen, 6 for Ethernet; may exceed 8 for longer addresses)
/// Bytes 12-19: Link-layer address (first 8 bytes, zero-padded on the right)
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
public readonly struct LinuxSll2Layer :
    IFixPhaseParticipant, IStatelessLayer, IRootLayer, IInteriorLayer, IPseudoHeaderIndependent, IAcceptsLinkChild
{
    #region Configuration and state

    /// <summary>EtherType field offset within the SLL2 header.</summary>
    private const int _EtherTypeOffset = 0;

    /// <summary>Interface index written big-endian into bytes 4..7.</summary>
    private readonly uint _IfIndex;

    /// <summary>Link-layer address type (hatype) written big-endian into bytes 8..9.</summary>
    private readonly ushort _HaType;

    /// <summary>Packet type (pkttype) written into byte 10.</summary>
    private readonly byte _PktType;

    // Perf: the 8-byte address is stored inline, so the layer owns no heap buffer.

    /// <summary>Address byte 0 (header byte 12); zero beyond the supplied address.</summary>
    private readonly byte _A0;

    /// <summary>Address byte 1 (header byte 13); zero beyond the supplied address.</summary>
    private readonly byte _A1;

    /// <summary>Address byte 2 (header byte 14); zero beyond the supplied address.</summary>
    private readonly byte _A2;

    /// <summary>Address byte 3 (header byte 15); zero beyond the supplied address.</summary>
    private readonly byte _A3;

    /// <summary>Address byte 4 (header byte 16); zero beyond the supplied address.</summary>
    private readonly byte _A4;

    /// <summary>Address byte 5 (header byte 17); zero beyond the supplied address.</summary>
    private readonly byte _A5;

    /// <summary>Address byte 6 (header byte 18); zero beyond the supplied address.</summary>
    private readonly byte _A6;

    /// <summary>Address byte 7 (header byte 19); zero beyond the supplied address.</summary>
    private readonly byte _A7;

    /// <summary>Value of the <c>sll2_halen</c> byte: the explicit length, or the supplied address length
    /// (0..8).</summary>
    private readonly byte _HaLen;

    /// <summary>Explicit EtherType when the caller pinned one; meaningful only when <see cref="_EtherTypeIsExplicit"/>
    /// is <c>true</c>.</summary>
    private readonly ushort _ExplicitEtherType;

    /// <summary><c>true</c> when the caller pinned the EtherType; <c>false</c> means it is patched from the inner
    /// layer.</summary>
    private readonly bool _EtherTypeIsExplicit;

    #endregion

    #region Construction

    /// <summary>
    /// Creates an SLL2 layer with an empty address (halen 0), interface index 1, hatype 1 (Ethernet),
    /// pkttype 0 and an auto-filled EtherType.
    /// </summary>
    /// <remarks>
    /// Required because C# does not invoke a constructor with only optional parameters for
    /// <c>new LinuxSll2Layer()</c>; the struct would otherwise be zero-initialized and emit interface
    /// index 0 and hatype 0.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LinuxSll2Layer()
        : this(ReadOnlySpan<byte>.Empty)
    {
    }

    /// <summary>Creates a Linux Cooked Capture v2 (SLL2) layer.</summary>
    /// <param name="srcAddress">
    /// Source link-layer address bytes stored in <c>sll2_addr</c> (0..8 bytes; zero-padded right).
    /// Use a 6-byte MAC for Ethernet.
    /// </param>
    /// <param name="ifIndex">Interface index on the capturing machine.</param>
    /// <param name="haType">Link-layer address type (1 = Ethernet).</param>
    /// <param name="pktType">
    /// Packet type:
    /// 0 = Unicast to us; 1 = Broadcast; 2 = Multicast;
    /// 3 = Unicast to another host; 4 = Sent by us.
    /// </param>
    /// <param name="etherType">EtherType; default is auto-fill from inner layer.</param>
    /// <param name="hardwareAddressLength">
    /// Value of the one-byte <c>sll2_halen</c> field (0..255); <see langword="null"/> (default) writes the
    /// length of <paramref name="srcAddress"/>.  Set it for link types whose address is longer than the 8
    /// stored bytes (for example 20 for IP over InfiniBand, with the first 8 address bytes in
    /// <paramref name="srcAddress"/>).  Written verbatim.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="srcAddress"/> is longer than 8 bytes, or <paramref name="hardwareAddressLength"/> is
    /// greater than 255.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LinuxSll2Layer(
        ReadOnlySpan<byte> srcAddress,
        uint ifIndex = 1,
        ushort haType = 1,
        byte pktType = 0,
        Auto<ushort> etherType = default,
        ushort? hardwareAddressLength = null)
    {
        // sll2_addr holds exactly 8 bytes and sll2_halen is one byte; reject what the header cannot
        // carry instead of truncating it.  A longer link address is expressed through hardwareAddressLength.
        ArgumentOutOfRangeException.ThrowIfGreaterThan(srcAddress.Length, 8, nameof(srcAddress));
        if (hardwareAddressLength is ushort explicitLength)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(
                explicitLength, byte.MaxValue, nameof(hardwareAddressLength));
        }

        _IfIndex = ifIndex;
        _HaType = haType;
        _PktType = pktType;
        int len = srcAddress.Length;
        // Both sources are validated above (0..8 or 0..255), so the narrowing cannot fail.
        _HaLen = checked((byte)(hardwareAddressLength ?? (ushort)len));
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
        get => 20;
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
        BinaryPrimitives.WriteUInt16BigEndian(dst[0..2], _ExplicitEtherType);
        dst[2] = 0; // reserved
        dst[3] = 0; // reserved
        BinaryPrimitives.WriteUInt32BigEndian(dst[4..8], _IfIndex);
        BinaryPrimitives.WriteUInt16BigEndian(dst[8..10], _HaType);
        dst[10] = _PktType;
        dst[11] = _HaLen;
        dst[12] = _A0;
        dst[13] = _A1;
        dst[14] = _A2;
        dst[15] = _A3;
        dst[16] = _A4;
        dst[17] = _A5;
        dst[18] = _A6;
        dst[19] = _A7;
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
