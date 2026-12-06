// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder;

/// <summary>
/// IPv4 network-layer header with options (variable size 20–60 bytes) for the
/// <see cref="FrameStack"/> API.  The caller supplies pre-encoded option
/// bytes; this layer pads them to a 4-byte boundary and adjusts the IHL field.
/// </summary>
/// <remarks>
/// <para>Capabilities mirror <see cref="IPv4Layer"/> exactly — including
/// <see cref="IFragmentable"/>.</para>
/// <para>Post-fix:</para>
/// <list type="bullet">
///   <item><see cref="FixPhase.Length"/> — patches TotalLength.</item>
///   <item><see cref="FixPhase.PublishPseudoHeader"/> — publishes addresses; the
///   transport region begins after the variable-length header.</item>
///   <item><see cref="FixPhase.OuterChecksum"/> — recomputes the IPv4 header
///   checksum over the variable-length header.</item>
/// </list>
/// </remarks>
public readonly struct IPv4LayerWithOptions :
    IFixPhaseParticipant, IStatelessLayer, IRootLayer, IInteriorLayer, IPseudoHeaderIndependent,
    IProvidesProtocolType, ILinkChild, INetworkChild,
    IAcceptsNetworkChild, IProvidesPseudoHeader, IFragmentable
{
    #region Configuration and state

    /// <summary>Offset of the Protocol field within the IPv4 header.</summary>
    private const int _ProtocolFieldOffset = 9;

    /// <summary>Offset of the SrcAddr field within the IPv4 header.</summary>
    private const int _SrcAddrOffset = 12;

    /// <summary>Offset of the DstAddr field within the IPv4 header.</summary>
    private const int _DstAddrOffset = 16;

    /// <summary>Maximum total IPv4 header size (IHL=15).</summary>
    /// <remarks>FACT: the 4-bit IHL counts 32-bit words, so 15 × 4 = 60 bytes is the largest header (RFC 791
    /// §3.1).</remarks>
    private const int _MaxHeaderSize = 60;

    /// <summary>Offset of the Flags+FragmentOffset combined 16-bit field.</summary>
    private const int _FlagsFragOffsetOffset = 6;

    /// <summary>Mask of the MF (More Fragments) flag inside the combined field.</summary>
    private const ushort _MoreFragmentsMask = 0x2000;

    /// <summary>Mask of the FragmentOffset bits (in 8-octet units).</summary>
    private const ushort _FragmentOffsetMask = 0x1FFF;

    /// <summary>Source address written into the SrcAddr field and published to the transport pseudo-header.</summary>
    private readonly IPv4Address _SrcAddr;

    /// <summary>Destination address written into the DstAddr field and published to the transport
    /// pseudo-header.</summary>
    private readonly IPv4Address _DstAddr;

    /// <summary>Time-to-live written verbatim.</summary>
    private readonly byte _Ttl;

    /// <summary>Identification field written verbatim into every frame and fragment of this layer.</summary>
    private readonly ushort _Identification;

    /// <summary>Protocol number pinned by the caller; meaningful only when <see cref="_ProtocolIsExplicit"/> is
    /// <c>true</c>.</summary>
    private readonly byte _ExplicitProtocol;

    /// <summary><c>true</c> when the caller supplied an explicit Protocol via <see cref="Auto.Explicit"/>.</summary>
    private readonly bool _ProtocolIsExplicit;

    /// <summary>Caller-supplied option bytes (raw, will be padded with 0x00 EOOL).</summary>
    private readonly ReadOnlyMemory<byte> _Options;

    /// <summary>Padded option length in bytes (multiple of 4).</summary>
    private readonly byte _PaddedOptionsLength;

    /// <summary>
    /// Options written into every fragment after the first: only the options whose copy flag
    /// (bit 7 of the option type) is set, EOOL-padded to a 4-byte boundary (RFC 791 §3.1).
    /// Computed once at construction; <see langword="null"/> for <c>default</c>.
    /// </summary>
    private readonly byte[]? _NonFirstPaddedOptions;

    /// <summary>
    /// Length of <see cref="_NonFirstPaddedOptions"/> in bytes (multiple of 4, at most the full padded length).
    /// </summary>
    private readonly byte _NonFirstPaddedLength;

    /// <summary>
    /// Stored as <c>!DontFragment</c> ("fragmentation allowed") so
    /// <c>default(IPv4LayerWithOptions)</c> emits DF=1 (safe default).
    /// <c>true</c> means fragmentation is permitted.
    /// </summary>
    public bool CanFragment { get; }

    #endregion

    #region Construction

    /// <summary>Creates an IPv4 layer with options.</summary>
    /// <param name="srcAddr">Source address.</param>
    /// <param name="dstAddr">Destination address.</param>
    /// <param name="options">Pre-encoded option bytes; padded to a 4-byte boundary.</param>
    /// <param name="ttl">Time-to-live; default 64.</param>
    /// <param name="identification">Identification field; default 0.</param>
    /// <param name="protocol">
    /// Protocol field; <see cref="Auto.Compute"/> (default) auto-patches from inner layer.
    /// </param>
    /// <param name="dontFragment">
    /// Don't-Fragment (DF) flag.  Default <c>true</c>.  Set to <c>false</c> to
    /// allow fragmentation — required when the frame may exceed the path MTU.
    /// </param>
    /// <exception cref="ArgumentException">Thrown when options exceed 40 bytes (max IHL=15).</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IPv4LayerWithOptions(
        IPv4Address srcAddr,
        IPv4Address dstAddr,
        ReadOnlyMemory<byte> options,
        byte ttl = 64,
        ushort identification = 0,
        Auto<byte> protocol = default,
        bool dontFragment = true)
    {
        // Pad options length up to a 4-byte boundary; max header = 60 bytes (40 options).
        int padded = (options.Length + 3) & ~3;
        if (padded > _MaxHeaderSize - IPv4Header.Size)
        {
            throw new ArgumentException(
                Invariant($"IPv4 options exceed the maximum length of {_MaxHeaderSize - IPv4Header.Size} bytes."),
                nameof(options));
        }

        _SrcAddr = srcAddr;
        _DstAddr = dstAddr;
        _Options = options;
        _PaddedOptionsLength = (byte)padded;

        // Perf: the non-first option block is fixed per layer, so it is computed once here instead
        // of walking the option TLVs for every fragment.
        _NonFirstPaddedOptions = _ExtractCopiedOptions(options.Span, out int nonFirstLength);
        _NonFirstPaddedLength = checked((byte)nonFirstLength);
        _Ttl = ttl;
        _Identification = identification;
        _ProtocolIsExplicit = protocol.TryGetExplicit(out byte p);
        _ExplicitProtocol = p;
        // Store "fragmentation allowed" so the struct's default emits DF=1.
        CanFragment = !dontFragment;
    }

    #endregion

    #region Header write and protocol patch

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IPv4Header.Size + _PaddedOptionsLength;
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

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        int totalSize = IPv4Header.Size + _PaddedOptionsLength;
        byte ihl = (byte)(totalSize / 4);

        IPv4Header hdr = IPv4Header.Create(
            _SrcAddr, _DstAddr, _ExplicitProtocol,
            _Ttl, _Identification,
            dontFragment: !CanFragment,
            ihl: ihl);
        _ = hdr.TryWrite(dst, out _);

        // Copy raw option bytes, then zero-pad up to the padded length (EOOL = 0x00).
        if (_Options.Length > 0)
        {
            _Options.Span.CopyTo(dst[IPv4Header.Size..]);
        }
        if (_PaddedOptionsLength > _Options.Length)
        {
            dst.Slice(IPv4Header.Size + _Options.Length, _PaddedOptionsLength - _Options.Length).Clear();
        }
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PatchNextProtocol(scoped Span<byte> frame, int myOffset, ushort nextProtocol)
    {
        if (!_ProtocolIsExplicit)
        {
            frame[myOffset + _ProtocolFieldOffset] = (byte)nextProtocol;
        }
    }

    #endregion

    #region Post-fix phases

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
        int headerSize = IPv4Header.Size + _PaddedOptionsLength;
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
                frame.Slice(myOffset + _SrcAddrOffset, 4).CopyTo(ctx.PseudoSrcIp);
                frame.Slice(myOffset + _DstAddrOffset, 4).CopyTo(ctx.PseudoDstIp);
                ctx.PseudoIpLength = 4;
                ctx.PseudoIsIPv6 = false;
                ctx.PseudoProtocol = frame[myOffset + _ProtocolFieldOffset];
                ctx.TransportOffset = myOffset + headerSize;
                ctx.TransportEnd = myOffset + myLength;
                break;

            case FixPhase.OuterChecksum:
                // Zero the checksum field, then recompute over the variable-length header the frame
                // carries.  A fragment after the first carries the shorter copied-options header, so
                // the length comes from the IHL this layer wrote; the clamp keeps the slice inside
                // this layer's header even for a corrupted IHL.
                int ihlBytes = (frame[myOffset] & 0x0F) << 2;
                int checksumLength = Math.Clamp(ihlBytes, IPv4Header.Size, headerSize);
                frame[myOffset + 10] = 0;
                frame[myOffset + 11] = 0;
                ushort checksum = ChecksumUtils.IPv4Header(frame.Slice(myOffset, checksumLength));
                BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(myOffset + 10, 2), checksum);
                break;

            default:
                break;
        }
    }

    #endregion

    #region Fragmentation

    /// <inheritdoc />
    /// <remarks>
    /// The first fragment keeps every option; later fragments carry only the options with the
    /// copy flag set (RFC 791 §3.1), padded to a 4-byte boundary.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetFragmentHeaderSize(bool isFirstFragment)
        => isFirstFragment
            ? IPv4Header.Size + _PaddedOptionsLength
            : IPv4Header.Size + _NonFirstPaddedLength;

    /// <inheritdoc />
    /// <remarks>
    /// Patches the IPv4 Flags+FragmentOffset 16-bit field with the per-fragment
    /// MF flag and the FragmentOffset (in 8-octet units), and clears the DF bit
    /// so the fragmented frame is RFC-conformant.  In a fragment after the first
    /// (<paramref name="fragmentPayloadOffset"/> above 0) it also rewrites IHL and the
    /// option block to the copied options only (RFC 791 §3.1); the build engine placed the
    /// payload slice after that shorter header (<see cref="GetFragmentHeaderSize"/>).
    /// TotalLength and the header checksum are recomputed by the regular
    /// <see cref="FixPhase.Length"/> and <see cref="FixPhase.OuterChecksum"/> phases that the
    /// fragmenting loop re-runs over each fragment; the checksum reads the IHL written here.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PatchFragmentHeader(scoped Span<byte> frame, int myOffset, int myLength, int fragmentPayloadOffset,
        bool moreFragments)
    {
        _ = myLength; // Only TotalLength uses it; that field is repatched by FixPhase.Length.

        // Non-first fragment: version 4 plus the shorter IHL, then the copied options.  The bytes
        // after them already hold the fragment's payload slice.
        if (fragmentPayloadOffset > 0)
        {
            int laterHeaderSize = IPv4Header.Size + _NonFirstPaddedLength;
            frame[myOffset] = (byte)(0x40 | (laterHeaderSize >> 2));
            _NonFirstPaddedOptions.AsSpan(0, _NonFirstPaddedLength).CopyTo(frame[(myOffset + IPv4Header.Size)..]);
        }

        ushort fragField = (ushort)((fragmentPayloadOffset >> 3) & _FragmentOffsetMask);
        if (moreFragments)
        {
            fragField |= _MoreFragmentsMask;
        }
        // The DF bit is implicitly cleared because we rewrite the full 16-bit field;
        // any DF flag that may have been carried over from the cached header is dropped.
        BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(myOffset + _FlagsFragOffsetOffset, 2), fragField);
    }

    /// <summary>
    /// Walks the raw option TLVs and keeps the options that RFC 791 §3.1 copies into every
    /// fragment (copy flag, bit 7 of the type, set: Security 0x82, Loose/Strict Source Route
    /// 0x83/0x89, Router Alert 0x94), dropping first-fragment-only options (Record Route 0x07,
    /// Timestamp 0x44).
    /// </summary>
    /// <remarks>
    /// EOOL (0x00) ends the list; NOP (0x01) is dropped because the result is EOOL-padded to a
    /// 4-byte boundary at its end.  A malformed tail (a type without a length byte, a length
    /// below 2 or past the end) is copied verbatim, so a test that builds deliberately broken
    /// options sees the same broken bytes in every fragment.  Allocates the result once per
    /// layer construction; the per-fragment path only copies it.
    /// </remarks>
    /// <param name="rawOptions">Caller-supplied option bytes, at most 40.</param>
    /// <param name="paddedLength">Length of the returned block (multiple of 4).</param>
    /// <returns>The copied options padded with EOOL; empty when none is copied.</returns>
    private static byte[] _ExtractCopiedOptions(ReadOnlySpan<byte> rawOptions, out int paddedLength)
    {
        Span<byte> buffer = stackalloc byte[_MaxHeaderSize - IPv4Header.Size];
        int written = 0;
        int index = 0;
        while (index < rawOptions.Length)
        {
            byte optionType = rawOptions[index];
            if (optionType == 0x00)
            {
                // EOOL: end of the option list.
                break;
            }

            if (optionType == 0x01)
            {
                // NOP: alignment only; the compacted block is padded at its end instead.
                index++;
                continue;
            }

            int optionLength = index + 1 < rawOptions.Length
                ? rawOptions[index + 1]
                : 0;
            if (optionLength < 2 || index + optionLength > rawOptions.Length)
            {
                // Malformed tail: keep it verbatim (see remarks).  Fits: written + rest <= raw length <= 40.
                int rest = rawOptions.Length - index;
                rawOptions.Slice(index, rest).CopyTo(buffer[written..]);
                written += rest;
                break;
            }

            if ((optionType & 0x80) != 0)
            {
                rawOptions.Slice(index, optionLength).CopyTo(buffer[written..]);
                written += optionLength;
            }

            index += optionLength;
        }

        paddedLength = (written + 3) & ~3;
        if (paddedLength == 0)
        {
            return [];
        }

        // The array starts zeroed, so the padding bytes are EOOL.
        byte[] result = new byte[paddedLength];
        buffer[..written].CopyTo(result);
        return result;
    }

    #endregion
}
