// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder;

/// <summary>
/// IPv6 Routing extension header (RFC 8200 §4.4, IP protocol 43).
/// Supports a minimal 8-byte form as well as Type 2 (home-address, Mobile IPv6)
/// and generic (variable type-specific data) routing headers.
/// </summary>
/// <remarks>
/// <para>Header layout: NextHeader(1) + HdrExtLen(1) + RoutingType(1) + SegmentsLeft(1)
/// + TypeSpecificData(variable).  The fixed part is 4 bytes; the type-specific data starts at
/// byte 4 and the whole header is a multiple of 8 bytes (RFC 8200 §4.4).  The Reserved word of
/// Type 0 and Type 2 and the LastEntry/Flags/Tag word of Type 4 (RFC 8754 §2) are the first 4
/// bytes of the type-specific data.</para>
/// <para>Pseudo-header: when SegmentsLeft is above zero, the upper-layer checksum uses the final
/// destination carried in this header instead of the IPv6 Destination Address (RFC 8200 §8.1,
/// RFC 6275 §6.4, RFC 8754 §4.3.1.2).  The layer publishes it in
/// <see cref="FixPhase.PublishPseudoHeader"/> for Type 0, Type 2 and Type 4.</para>
/// </remarks>
public readonly struct IPv6RoutingLayer :
    IFixPhaseParticipant, IStatelessLayer, IInteriorLayer, IPseudoHeaderIndependent, IIPv6ExtensionLayer,
    IProvidesProtocolType, INetworkChild,
    IAcceptsNetworkChild, IProvidesIPv6PseudoHeader
{
    #region Configuration and state

    /// <summary>Largest type-specific data block in bytes that the constructor accepts.</summary>
    /// <remarks>
    /// FACT: HdrExtLen is 8 bits, so the header is at most (255 + 1) * 8 = 2048 bytes, which leaves 2044 bytes
    /// after the 4-byte fixed part (RFC 8200 §4.4).
    /// </remarks>
    public const int MaxTypeSpecificDataBytes = 2044;

    /// <summary>Size of the fixed part (NextHeader, HdrExtLen, RoutingType, SegmentsLeft) in bytes.</summary>
    private const int _FixedSize = 4;

    /// <summary>Size of an IPv6 address carried in the type-specific data, in bytes.</summary>
    private const int _AddressSize = 16;

    /// <summary>Offset of the first address of Type 0, Type 2 and Type 4 headers (after the 4-byte word).</summary>
    private const int _FirstAddressOffset = 8;

    /// <summary>Routing Type 0 (RFC 2460 §4.4, deprecated by RFC 5095): address list, the last is final.</summary>
    private const byte _RoutingType0 = 0;

    /// <summary>Routing Type 2 (RFC 6275 §6.4): one Home Address, the final destination.</summary>
    private const byte _RoutingType2 = 2;

    /// <summary>Routing Type 4, Segment Routing Header (RFC 8754 §2): SegmentList[0] is the final segment.</summary>
    private const byte _RoutingType4 = 4;

    /// <summary>Header size of a Type 2 header: 4 fixed + 4 reserved + 16 home address bytes.</summary>
    private const int _Type2HeaderSize = 24;

    /// <summary>
    /// NextHeader value pinned by the caller; meaningful only when <see cref="_NextHeaderIsExplicit"/>.
    /// </summary>
    private readonly byte _ExplicitNextHeader;

    /// <summary><c>true</c> when the caller pinned the NextHeader byte; the auto-patch then leaves it.</summary>
    private readonly bool _NextHeaderIsExplicit;

    /// <summary>Routing Type byte (byte 2 of the header).</summary>
    private readonly byte _RoutingType;

    /// <summary>Segments Left byte (byte 3); above zero means this header names the final destination.</summary>
    private readonly byte _SegmentsLeft;

    /// <summary>
    /// Type-specific data written from byte 4; empty for the minimal form, which writes 4 zero bytes there.
    /// Invariant: <c>4 + length</c> is a multiple of 8 whenever the data is not empty.
    /// </summary>
    private readonly ReadOnlyMemory<byte> _TypeSpecificData;

    #endregion

    #region Construction

    /// <summary>Creates a minimal 8-byte Routing header with no type-specific data.</summary>
    /// <param name="nextHeader">
    /// NextHeader field; <see cref="Auto.Compute"/> (default) means auto-patch from inner.
    /// </param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IPv6RoutingLayer(Auto<byte> nextHeader = default)
    {
        _NextHeaderIsExplicit = nextHeader.TryGetExplicit(out byte nh);
        _ExplicitNextHeader = nh;
        _RoutingType = 0;
        _SegmentsLeft = 0;
        _TypeSpecificData = ReadOnlyMemory<byte>.Empty;
    }

    /// <summary>Creates a Type 2 (Mobile IPv6) Routing header with a 16-byte home address.</summary>
    /// <param name="homeAddress">16-byte IPv6 home address; copied, so the caller may reuse the buffer.</param>
    /// <param name="nextHeader">
    /// NextHeader field; <see cref="Auto.Compute"/> (default) means auto-patch from inner.
    /// </param>
    /// <exception cref="ArgumentException">Thrown when homeAddress is not 16 bytes.</exception>
    /// <remarks>
    /// Writes RoutingType 2, SegmentsLeft 1, 4 reserved zero bytes and the home address at bytes 8..23
    /// (RFC 6275 §6.4).  <see cref="CreateType2"/> is the typed equivalent.
    /// </remarks>
    public IPv6RoutingLayer(ReadOnlyMemory<byte> homeAddress, Auto<byte> nextHeader = default)
        : this(_RoutingType2, 1, _Type2Data(homeAddress.Span), nextHeader)
    {
    }

    /// <summary>Creates a generic Routing header with caller-specified type and data.</summary>
    /// <param name="routingType">Routing type byte.</param>
    /// <param name="segmentsLeft">Segments left field.</param>
    /// <param name="typeSpecificData">
    /// Type-specific data, written from byte 4 of the header (directly after SegmentsLeft), at most
    /// <see cref="MaxTypeSpecificDataBytes"/> bytes; <c>4 + length</c> must be a multiple of 8.  For
    /// Type 0 and Type 2 it starts with the 4-byte Reserved word, for Type 4 (Segment Routing Header)
    /// with LastEntry, Flags and Tag.  Referenced, not copied.
    /// </param>
    /// <param name="nextHeader">
    /// NextHeader field; <see cref="Auto.Compute"/> (default) means auto-patch from inner.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="typeSpecificData"/> is longer than <see cref="MaxTypeSpecificDataBytes"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <c>4 + <paramref name="typeSpecificData"/>.Length</c> is not a multiple of 8 (RFC 8200 §4.4).
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IPv6RoutingLayer(
        byte routingType,
        byte segmentsLeft,
        ReadOnlyMemory<byte> typeSpecificData,
        Auto<byte> nextHeader = default)
    {
        int dataLen = typeSpecificData.Length;
        if (dataLen > MaxTypeSpecificDataBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(typeSpecificData),
                dataLen,
                Invariant($"Type-specific data exceeds {MaxTypeSpecificDataBytes} bytes."));
        }

        // RFC 8200 §4.4: HdrExtLen counts 8-octet units, so the 4 fixed bytes plus the data must fill
        // whole units.  Padding silently would shift a caller's layout, so a misfit is a caller bug.
        if (((_FixedSize + dataLen) & 7) != 0)
        {
            throw new ArgumentException(
                "4 + typeSpecificData.Length must be an integer multiple of 8 octets (RFC 8200 §4.4).",
                nameof(typeSpecificData));
        }

        _NextHeaderIsExplicit = nextHeader.TryGetExplicit(out byte nh);
        _ExplicitNextHeader = nh;
        _RoutingType = routingType;
        _SegmentsLeft = segmentsLeft;
        _TypeSpecificData = typeSpecificData;
    }

    /// <summary>
    /// Creates a Type 2 (Mobile IPv6) Routing header carrying <paramref name="homeAddress"/>
    /// (RFC 6275 §6.4): 24 bytes, HdrExtLen 2, bytes 4..7 reserved zero, the home address at 8..23.
    /// </summary>
    /// <param name="homeAddress">Home address of the mobile node; the final destination of the packet.</param>
    /// <param name="segmentsLeft">Segments Left; RFC 6275 requires 1, other values build malformed headers.</param>
    /// <param name="nextHeader">
    /// NextHeader field; <see cref="Auto.Compute"/> (default) means auto-patch from inner.
    /// </param>
    /// <returns>The Type 2 layer.  Allocates the 20-byte type-specific data once.</returns>
    /// <example>
    /// <code>
    /// IPv6RoutingLayer rt = IPv6RoutingLayer.CreateType2(homeAddress);
    /// FrameStack.Start(eth).Then(ip6).Then(rt).Then(udp);
    /// </code>
    /// </example>
    public static IPv6RoutingLayer CreateType2(
        IPv6Address homeAddress,
        byte segmentsLeft = 1,
        Auto<byte> nextHeader = default)
    {
        byte[] data = new byte[_Type2HeaderSize - _FixedSize];
        _ = homeAddress.TryWrite(data.AsSpan(_FirstAddressOffset - _FixedSize, _AddressSize), out _);
        return new IPv6RoutingLayer(_RoutingType2, segmentsLeft, data, nextHeader);
    }

    /// <summary>
    /// Builds the 20-byte Type 2 type-specific data: 4 reserved zero bytes, then the home address.
    /// </summary>
    /// <param name="homeAddress">The 16-byte home address.</param>
    /// <returns>A new 20-byte array.</returns>
    /// <exception cref="ArgumentException"><paramref name="homeAddress"/> is not 16 bytes.</exception>
    private static byte[] _Type2Data(ReadOnlySpan<byte> homeAddress)
    {
        if (homeAddress.Length != _AddressSize)
        {
            throw new ArgumentException("Home address must be 16 bytes.", nameof(homeAddress));
        }

        byte[] data = new byte[_Type2HeaderSize - _FixedSize];
        homeAddress.CopyTo(data.AsSpan(_FirstAddressOffset - _FixedSize));
        return data;
    }

    #endregion

    #region Header write and next-header patch

    /// <inheritdoc />
    /// <remarks>
    /// <c>4 + data length</c>; the minimal form (no data, also <c>default</c>) is 8 bytes with
    /// 4 zero bytes after the fixed part.
    /// </remarks>
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            // Computed so a zero-initialized struct (new()) still gives a valid 8-byte header.
            int dataLen = _TypeSpecificData.Length;
            return dataLen == 0
                ? 8
                : _FixedSize + dataLen;
        }
    }

    /// <inheritdoc />
    public ushort ProtocolType
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IpProtocols.IPv6Routing;
    }

    /// <inheritdoc />
    public ProtocolNamespace ConsumedNamespace
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ProtocolNamespace.IpProtocol;
    }

    /// <inheritdoc />
    public byte IpProtocol
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ExtensionProtocol;
    }

    /// <inheritdoc />
    public byte ExtensionProtocol
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IpProtocols.IPv6Routing;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        // Byte 0: NextHeader (patched later via PatchNextProtocol)
        dst[0] = _ExplicitNextHeader;
        // Byte 1: HdrExtLen = (totalLen / 8) - 1; fits a byte because the data is capped
        // at MaxTypeSpecificDataBytes (the Type 2 form is fixed at 24 bytes).
        dst[1] = (byte)((HeaderSize / 8) - 1);
        // Byte 2: Routing Type
        dst[2] = _RoutingType;
        // Byte 3: Segments Left
        dst[3] = _SegmentsLeft;

        // Type-specific data from byte 4 (RFC 8200 §4.4).  The minimal form writes 4 zero bytes
        // there, so the header is one whole 8-octet unit.
        if (_TypeSpecificData.IsEmpty)
        {
            dst.Slice(_FixedSize, 4).Clear();
        }
        else
        {
            _TypeSpecificData.Span.CopyTo(dst.Slice(_FixedSize, _TypeSpecificData.Length));
        }
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PatchNextProtocol(scoped Span<byte> frame, int myOffset, ushort nextProtocol)
        => IPv6ExtensionLayerHelpers.PatchNextProtocol(frame, myOffset, nextProtocol, _NextHeaderIsExplicit);

    #endregion

    #region Post-fix phases and final destination

    /// <summary>Returns the phases in which <see cref="ApplyPostFix"/> acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>Every phase in which <see cref="ApplyPostFix"/> writes a frame byte or a context member.</returns>
    /// <remarks>Sync: <see cref="ApplyPostFix"/> (a phase it starts acting in joins this set).</remarks>
    FixPhaseMask IFixPhaseParticipant.FixPhases() => FixPhaseMask.PublishPseudoHeader;

    /// <inheritdoc />
    /// <remarks>
    /// In <see cref="FixPhase.PublishPseudoHeader"/> the layer forwards its NextHeader as the
    /// pseudo-header protocol and, when SegmentsLeft is above zero, replaces the pseudo-header
    /// destination with the final destination it carries (see <see cref="_TryGetFinalDestinationOffset"/>).
    /// Sync: <see cref="IFixPhaseParticipant.FixPhases"/> (lists every phase this method acts in).
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
    {
        int headerSize = HeaderSize;
        IPv6ExtensionLayerHelpers.ApplyPostFix(phase, frame, myOffset, myLength, ref ctx, headerSize);
        if (phase != FixPhase.PublishPseudoHeader || _SegmentsLeft == 0 || !ctx.PseudoIsIPv6)
        {
            return;
        }

        // RFC 8200 §8.1 / RFC 6275 §6.4 / RFC 8754 §4.3.1.2: while segments are left, the
        // upper-layer checksum covers the final destination named in this header, not the
        // intermediate hop in the IPv6 Destination Address.  The outer IPv6 layer published
        // its own addresses first (outer→inner walk); this copy overrides the destination.
        // A routing type whose final destination is not known keeps the IPv6 destination.
        if (_TryGetFinalDestinationOffset(headerSize, out int finalOffset))
        {
            frame.Slice(myOffset + finalOffset, _AddressSize).CopyTo(ctx.PseudoDstIp);
        }
    }

    /// <summary>
    /// Locates the final destination address inside this header for the routing types whose
    /// layout defines one: Type 0 (the last address), Type 2 (the home address) and Type 4
    /// (SegmentList[0]).
    /// </summary>
    /// <param name="headerSize">This header's size in bytes (<see cref="HeaderSize"/>).</param>
    /// <param name="finalOffset">Offset of the 16-byte address from the header start when found.</param>
    /// <returns><c>false</c> for other routing types or a header too short to hold an address.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool _TryGetFinalDestinationOffset(int headerSize, out int finalOffset)
    {
        int minimalSize = _FirstAddressOffset + _AddressSize;
        switch (_RoutingType)
        {
            case _RoutingType0
                when headerSize >= minimalSize && ((headerSize - _FirstAddressOffset) % _AddressSize) == 0:
                finalOffset = headerSize - _AddressSize;
                return true;

            case _RoutingType2 when headerSize == _Type2HeaderSize:
            case _RoutingType4 when headerSize >= minimalSize:
                finalOffset = _FirstAddressOffset;
                return true;

            default:
                finalOffset = 0;
                return false;
        }
    }

    #endregion
}

