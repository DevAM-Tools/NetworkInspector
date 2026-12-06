// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Linux SocketCAN XL frame layer for the <see cref="FrameStack"/> API.
/// Wire format for LINKTYPE_CAN_SOCKETCAN (DLT 227):
/// Prio/VCID(4 BE) + Flags(1) + Sdt(1) + Len(2 LE) + Af(4 LE) + Data(2048, zero-padded).
/// Total fixed frame size = 12 + 2048 = 2060 bytes.
/// The priority/VCID word is stored in big-endian byte order in pcap captures,
/// while all other multi-byte CAN-XL fields (Len, Af) are little-endian.
/// </summary>
/// <remarks>
/// <para>Capabilities:</para>
/// <list type="bullet">
///   <item><see cref="IRootLayer"/> — terminal frame.</item>
/// </list>
/// <para>The frame always writes a fixed 2048-byte data area (zero-padded beyond the
/// actual data length) to match the in-kernel <c>struct canxl_frame</c> layout.</para>
/// <para>The layer keeps a reference to the <c>data</c> memory; it must stay unchanged
/// until the last frame built from this layer has been emitted (same rule as
/// <see cref="PduTransportMultiLayer"/> and every other layer that accepts
/// <see cref="ReadOnlyMemory{T}"/>).</para>
/// <para>Thread safety: immutable struct, safe for concurrent use.</para>
/// </remarks>
public readonly struct SocketCanXlLayer : IFixPhaseParticipant, IStatelessLayer, IRootLayer
{
    #region Configuration and state

    /// <summary>Fixed CAN-XL header bytes (4 + 1 + 1 + 2 + 4), excluding the data area.</summary>
    public const int HeaderBytes = 12;

    /// <summary>Maximum data length per the CAN-XL specification.</summary>
    /// <remarks>FACT: ISO 11898-1 CAN XL and <c>struct canxl_frame</c> carry at most 2048 data bytes.</remarks>
    public const int MaxXlData = 2048;

    /// <summary>Total fixed frame size in bytes (header + max data).</summary>
    public const int FrameSize = HeaderBytes + MaxXlData;

    /// <summary>XLF flag in the <c>flags</c> byte (CAN-XL frame indicator).</summary>
    public const byte XlfFlag = 0x80;

    /// <summary>SEC flag in the <c>flags</c> byte (Simple Extended Content).</summary>
    public const byte SecFlag = 0x01;

    /// <summary>Priority/VCID word written big-endian into bytes 0..3, verbatim from the caller.</summary>
    private readonly uint _Prio;

    /// <summary>Flags byte: <see cref="XlfFlag"/> plus the optional <see cref="SecFlag"/>.</summary>
    private readonly byte _Flags;

    /// <summary>Service Data Unit Type byte written into byte 5.</summary>
    private readonly byte _Sdt;

    /// <summary>Acceptance field written little-endian into bytes 8..11.</summary>
    private readonly uint _Af;

    /// <summary>Caller-owned payload view (1..<see cref="MaxXlData"/> bytes); referenced, not copied.</summary>
    private readonly ReadOnlyMemory<byte> _Data;

    /// <summary>
    /// Data length written to the Len field (1..<see cref="MaxXlData"/>; 0 only in <c>default(SocketCanXlLayer)</c>).
    /// </summary>
    private readonly ushort _DataLen;

    #endregion

    #region Construction

    /// <summary>Creates a SocketCAN-XL frame layer.</summary>
    /// <param name="priority">Priority/VCID composite field (32-bit, big-endian on wire for
    /// LINKTYPE_CAN_SOCKETCAN).</param>
    /// <param name="data">
    /// Frame data (1..2048 bytes; a CAN XL frame carries at least one data byte, ISO 11898-1). Referenced,
    /// not copied.
    /// </param>
    /// <param name="sdt">Service Data Unit Type byte; default 0.</param>
    /// <param name="af">Acceptance field (32-bit); default 0.</param>
    /// <param name="sec">SEC flag (Simple Extended Content); default false.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="data"/> is empty or longer than 2048 bytes.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SocketCanXlLayer(
        uint priority,
        ReadOnlyMemory<byte> data,
        byte sdt = 0,
        uint af = 0,
        bool sec = false)
    {
        // The CAN XL data field holds 1..2048 bytes; reject what the frame cannot carry instead of
        // dropping the excess or emitting a zero-length frame.
        ArgumentOutOfRangeException.ThrowIfLessThan(data.Length, 1, nameof(data));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(data.Length, MaxXlData, nameof(data));

        _Prio = priority;
        _Sdt = sdt;
        _Af = af;
        _DataLen = checked((ushort)data.Length);
        _Data = data;

        byte flags = XlfFlag; // XLF always set
        if (sec)
        {
            flags |= SecFlag;
        }
        _Flags = flags;
    }

    #endregion

    #region Header write

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => FrameSize; // always fixed 2060
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        // Prio/VCID: 4 bytes big-endian; the LINKTYPE_CAN_SOCKETCAN specification stores this word big-endian
        // "for historical reasons", unlike the little-endian Len and AF fields below.
        BinaryPrimitives.WriteUInt32BigEndian(dst[..4], _Prio);
        // XLF is mandatory on every CAN XL frame; OR-ing it in here keeps default(SocketCanXlLayer) a
        // valid XL frame, since its zero-initialized _Flags lacks the bit the constructor sets.
        dst[4] = (byte)(_Flags | XlfFlag);
        dst[5] = _Sdt;
        // Len: 2 bytes little-endian, actual data length
        BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(6, 2), _DataLen);
        // AF: 4 bytes little-endian
        BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(8, 4), _Af);
        // Data area: copy actual data, then explicitly zero the tail. We must NOT rely on
        // the destination being pre-zeroed: FrameSequence/StatefulFrameSequence allocate
        // pooled buffers that may carry residual bytes from a previous frame. Leaving the
        // tail unzeroed would emit caller-buffer or scratch contents on the wire.
        ReadOnlySpan<byte> src = _Data.Span[.._DataLen];
        Span<byte> dataArea = dst.Slice(HeaderBytes, MaxXlData);
        src.CopyTo(dataArea);
        dataArea[_DataLen..].Clear();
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
        // CAN-XL frames are self-contained and need no post-fix.
    }

    #endregion
}
