// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Linux SocketCAN FD frame layer (72 bytes fixed) for the
/// <see cref="FrameStack"/> API.  Wire format per <c>struct canfd_frame</c>:
/// CanId(4 BE) + Len(1) + Flags(1) + Res0(1) + Res1(1) + Data(64).
/// </summary>
/// <remarks>
/// <para>Capabilities:</para>
/// <list type="bullet">
///   <item><see cref="IRootLayer"/> — terminal frame.</item>
/// </list>
/// <para>Data is part of the layer (constructor arg); the <c>payload</c>
/// argument to <c>Build</c> must be empty.</para>
/// <para>Thread safety: immutable struct, safe for concurrent use.</para>
/// </remarks>
public readonly struct SocketCanFdLayer : IFixPhaseParticipant, IStatelessLayer, IRootLayer
{
    #region Configuration and state

    /// <summary>Fixed CAN-FD frame size in bytes (4 + 1 + 1 + 1 + 1 + 64).</summary>
    /// <remarks>FACT: <c>struct canfd_frame</c> always occupies 72 bytes, whatever its data length.</remarks>
    public const int FrameSize = 72;

    /// <summary>Maximum payload size for CAN-FD.</summary>
    /// <remarks>FACT: ISO 11898-1 CAN FD and <c>struct canfd_frame</c> carry at most 64 data bytes.</remarks>
    public const int MaxFdData = 64;

    /// <summary>BRS (Bit Rate Switch) flag in the <c>flags</c> byte.</summary>
    public const byte BrsFlag = 0x01;

    /// <summary>ESI (Error State Indicator) flag in the <c>flags</c> byte.</summary>
    public const byte EsiFlag = 0x02;

    /// <summary>FDF (CAN-FD Frame) flag in the <c>flags</c> byte.</summary>
    public const byte FdfFlag = 0x04;

    /// <summary>CAN identifier with the EFF flag (bit 31) set for an extended identifier; written big-endian.</summary>
    private readonly uint _CanIdWithFlags;

    /// <summary>Real data length in bytes, 0..<see cref="MaxFdData"/>, written into byte 4.</summary>
    private readonly byte _Length;

    /// <summary>Flags byte: <see cref="FdfFlag"/> plus the optional <see cref="BrsFlag"/> and
    /// <see cref="EsiFlag"/>.</summary>
    private readonly byte _Flags;

    // Perf: data stored as 8 ulong values for compact in-struct storage of up to 64 bytes; no heap buffer.

    /// <summary>Data bytes 0..7, little-endian packed; bytes beyond <see cref="_Length"/> are zero.</summary>
    private readonly ulong _Data0;

    /// <summary>Data bytes 8..15, little-endian packed; bytes beyond <see cref="_Length"/> are zero.</summary>
    private readonly ulong _Data1;

    /// <summary>Data bytes 16..23, little-endian packed; bytes beyond <see cref="_Length"/> are zero.</summary>
    private readonly ulong _Data2;

    /// <summary>Data bytes 24..31, little-endian packed; bytes beyond <see cref="_Length"/> are zero.</summary>
    private readonly ulong _Data3;

    /// <summary>Data bytes 32..39, little-endian packed; bytes beyond <see cref="_Length"/> are zero.</summary>
    private readonly ulong _Data4;

    /// <summary>Data bytes 40..47, little-endian packed; bytes beyond <see cref="_Length"/> are zero.</summary>
    private readonly ulong _Data5;

    /// <summary>Data bytes 48..55, little-endian packed; bytes beyond <see cref="_Length"/> are zero.</summary>
    private readonly ulong _Data6;

    /// <summary>Data bytes 56..63, little-endian packed; bytes beyond <see cref="_Length"/> are zero.</summary>
    private readonly ulong _Data7;

    #endregion

    #region Construction

    /// <summary>Creates a SocketCAN-FD frame layer.</summary>
    /// <param name="canId">CAN identifier: 0..0x7FF (standard) or 0..0x1FFFFFFF (<paramref name="extended"/>).</param>
    /// <param name="data">Frame data (0..64 bytes).</param>
    /// <param name="extended">Use 29-bit extended identifier (EFF).</param>
    /// <param name="brs">BRS flag (bit rate switch for the data phase).</param>
    /// <param name="errorStateIndicator">ESI flag (error state indicator).</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="canId"/> does not fit 11 or 29 bits, or <paramref name="data"/> is longer than 64 bytes.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SocketCanFdLayer(
        uint canId,
        ReadOnlySpan<byte> data = default,
        bool extended = false,
        bool brs = false,
        bool errorStateIndicator = false)
    {
        // Linux SocketCAN: 11-bit standard or 29-bit extended identifier; bits 29..31 are
        // the ERR/RTR/EFF flags and must not leak in through the id.
        uint maxId = extended ? 0x1FFF_FFFFu : 0x7FFu;
        if (canId > maxId)
        {
            throw new ArgumentOutOfRangeException(nameof(canId), canId,
                extended ? "Extended CAN identifier is 29 bits (0..0x1FFFFFFF)." : "Standard CAN identifier is 11 bits (0..0x7FF).");
        }

        // canfd_frame carries at most 64 data bytes; reject more instead of dropping the excess.
        ArgumentOutOfRangeException.ThrowIfGreaterThan(data.Length, MaxFdData, nameof(data));

        uint id = canId;
        if (extended)
        {
            id |= SocketCanHeader.EffFlag;
        }
        _CanIdWithFlags = id;

        int len = data.Length;
        // SocketCAN's canfd_frame stores the actual payload byte count (0..64)
        // in byte 4 — there is no DLC encoding on the wire (the kernel and the
        // reference dissector both treat byte 4 as a plain length).
        _Length = (byte)len;

        byte flags = FdfFlag; // CAN-FD frames always have the FDF bit set
        if (brs)
        {
            flags |= BrsFlag;
        }
        if (errorStateIndicator)
        {
            flags |= EsiFlag;
        }
        _Flags = flags;

        // Pack data into 8 ulongs using explicit little-endian reads so that the
        // byte order is reproducible on any host endianness when paired with the
        // WriteUInt64LittleEndian calls in WriteHeader.
        // Security: a stackalloc buffer is not guaranteed to be zeroed ([SkipLocalsInit] on the
        // method, type or module drops the zeroing), and every one of its 64 bytes reaches the wire.
        // Threat: leftover stack memory (pointers, earlier frame data) disclosed in the padding
        // (CWE-908).  Mitigation: clear the unused tail explicitly.  Rejected: relying on the
        // runtime's locals-init, which one attribute silently removes.  Residual risk: none.
        Span<byte> tmp = stackalloc byte[MaxFdData];
        data.CopyTo(tmp);
        tmp[len..].Clear();
        _Data0 = BinaryPrimitives.ReadUInt64LittleEndian(tmp[..8]);
        _Data1 = BinaryPrimitives.ReadUInt64LittleEndian(tmp.Slice(8, 8));
        _Data2 = BinaryPrimitives.ReadUInt64LittleEndian(tmp.Slice(16, 8));
        _Data3 = BinaryPrimitives.ReadUInt64LittleEndian(tmp.Slice(24, 8));
        _Data4 = BinaryPrimitives.ReadUInt64LittleEndian(tmp.Slice(32, 8));
        _Data5 = BinaryPrimitives.ReadUInt64LittleEndian(tmp.Slice(40, 8));
        _Data6 = BinaryPrimitives.ReadUInt64LittleEndian(tmp.Slice(48, 8));
        _Data7 = BinaryPrimitives.ReadUInt64LittleEndian(tmp.Slice(56, 8));
    }

    #endregion

    #region Header write

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => FrameSize;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        // 4-byte big-endian CAN ID.
        BinaryPrimitives.WriteUInt32BigEndian(dst[..4], _CanIdWithFlags);
        dst[4] = _Length;
        // FDF is mandatory on every CAN FD frame; OR-ing it in here keeps default(SocketCanFdLayer) a
        // valid FD frame, since its zero-initialized _Flags lacks the bit the constructor sets.
        dst[5] = (byte)(_Flags | FdfFlag);
        dst[6] = 0;
        dst[7] = 0;
        // 64-byte data area: explicit little-endian writes pair with the
        // ReadUInt64LittleEndian calls in the constructor for a host-endian-
        // independent byte-preserving round-trip.
        Span<byte> data = dst.Slice(8, MaxFdData);
        BinaryPrimitives.WriteUInt64LittleEndian(data[..8], _Data0);
        BinaryPrimitives.WriteUInt64LittleEndian(data.Slice(8, 8), _Data1);
        BinaryPrimitives.WriteUInt64LittleEndian(data.Slice(16, 8), _Data2);
        BinaryPrimitives.WriteUInt64LittleEndian(data.Slice(24, 8), _Data3);
        BinaryPrimitives.WriteUInt64LittleEndian(data.Slice(32, 8), _Data4);
        BinaryPrimitives.WriteUInt64LittleEndian(data.Slice(40, 8), _Data5);
        BinaryPrimitives.WriteUInt64LittleEndian(data.Slice(48, 8), _Data6);
        BinaryPrimitives.WriteUInt64LittleEndian(data.Slice(56, 8), _Data7);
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
        // CAN-FD frames are self-contained and need no post-fix.
    }

    #endregion
}
