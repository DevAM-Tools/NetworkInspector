// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Blf.Format.Objects;

/// <summary>
/// Parses BLF LIN object payloads into DLT_LIN frame bytes (link type 212).
///
/// Output format is DLT_LIN (link type 212):
/// <code>
///   [0]     message format revision (1)
///   [1..4)  reserved
///   [4]     DLC nibble (bits 7-4) | message type (bits 3-2) | checksum type (bits 1-0)
///   [5]     protected identifier (6-bit frame ID plus parity bits P0/P1)
///   [6]     checksum
///   [7]     error flags
///   [8..]   data, padded to 4 or 8 bytes
/// </code>
/// Sleep and wakeup objects reconstruct the 12-byte DLT_LIN event (message type 3).
/// </summary>
/// <remarks>
/// <para>
/// Stateless and thread-safe; the only mutable object is the optional <see cref="FrameSlabAllocator"/> argument, which
/// is
/// not thread-safe and must be confined to the calling reader thread.
/// </para>
/// <para>
/// Every parser exists twice: the <c>out byte[]</c> overload (one array per frame; random access, tests) wraps the slab
/// overload with a null allocator, so both build identical bytes. The LIN frame size is bounded by the format (8 header
/// bytes plus at most 8 data bytes), and the DLC from the file is clamped to 8 before any copy.
/// </para>
/// </remarks>
internal static class LinParser
{
    #region Constants

    /// <summary>
    /// Minimum Type 11 payload size: channel(2) + id(1) + dlc(1) + data(8) = 12 bytes.
    /// </summary>
    private const int _LinMessageV1MinSize = 12;

    /// <summary>
    /// Offset of the Type 11 CRC field (u16 LE). Present when the payload is at least 18 bytes;
    /// the DLT_LIN checksum uses the low byte. Shorter payloads leave checksum 0.
    /// </summary>
    private const int _LinMessageV1CrcOffset = 16;

    /// <summary>
    /// Minimum Type 57 payload size needed to read checksum at offset 120.
    /// Full packed object is 132 bytes (136 on disk with 4-byte alignment padding).
    /// Channel is at offset 12, id at 37, dlc at 38, data at 112..120, checksum at 120.
    /// </summary>
    private const int _LinMessageV2MinSize = 121;

    /// <summary>
    /// Minimum LIN V1 error payload size: channel(2) + id(1) + dlc(1) + ... ≥ 4 bytes.
    /// </summary>
    private const int _LinErrorV1MinSize = 4;

    /// <summary>
    /// Minimum LIN V2 error payload size: same nested struct as Type 57, but only channel (offset 12) and id (offset
    /// 37)
    /// are required; the dlc at offset 38 is used when present.
    /// </summary>
    private const int _LinErrorV2MinSize = 38;

    /// <summary>
    /// Type 21 LIN wakeup v1: channel (u16 LE) + signal (u8) + external (u8) = 4 bytes.
    /// </summary>
    private const int _LinWakeupV1MinSize = 4;

    /// <summary>
    /// Type 62 LIN wakeup v2: 16-byte bus-event prefix (SOF u64, baudrate u32, channel u16, reserved)
    /// plus lengthInfo/signal/external/reserved = 20 bytes. Channel is at offset 12.
    /// </summary>
    private const int _LinWakeupV2MinSize = 20;

    /// <summary>
    /// Type 20 LIN sleep: channel (u16 LE) + reason (u8) + flags (u8) = 4 bytes.
    /// </summary>
    private const int _LinSleepMinSize = 4;

    /// <summary>Maximum LIN data length.</summary>
    private const int _MaxLinDataLength = 8;

    /// <summary>DLT_LIN header size before payload / event bytes.</summary>
    private const int _DltLinHeaderSize = 8;

    /// <summary>Message type 3 (event) encoded in bits 3-2 of byte 4: <c>3 &lt;&lt; 2</c>.</summary>
    private const byte _DltLinEventTypeByte = 3 << 2;

    // Reason codes of the Type 20 LIN_SLEEP object (and the wake-up reasons it can carry), as classified by
    // _SleepEventByte into the three DLT_LIN event codes: go-to-sleep, inactivity, wake-up.
    private const byte _SleepReasonGoToSleepFrame = 1;
    private const byte _SleepReasonBusIdleTimeout = 2;
    private const byte _SleepReasonSilentSleepmodeCmd = 3;
    private const byte _WakeReasonExternal = 9;
    private const byte _WakeReasonInternal = 10;
    private const byte _WakeReasonBusTraffic = 11;
    private const byte _SleepReasonStartState = 0;
    private const byte _NoSleepReasonBusTraffic = 18;

    #endregion

    #region Public API — Message frames

    /// <summary>
    /// Parses a BLF Type 11 (LIN_MESSAGE) payload into a DLT_LIN frame.
    ///
    /// Payload layout:
    /// <code>
    ///   [0..2)  channel (u16 LE)
    ///   [2]     id (6-bit frame ID, no parity)
    ///   [3]     dlc (0–8)
    ///   [4..12) data (8 bytes, zero-padded)
    ///   [12..16) fsmId, fsmState, headerTime, fullTime (optional)
    ///   [16..18) crc (u16 LE; checksum in the low byte when present)
    /// </code>
    ///
    /// When the payload is shorter than 18 bytes the DLT_LIN checksum byte is 0.
    /// </summary>
    /// <param name="payload">BLF object payload; at least 12 bytes.</param>
    /// <param name="frame">DLT_LIN bytes on success; empty on failure.</param>
    /// <param name="channel">Channel from the header (u16 LE at offset 0).</param>
    /// <returns><see langword="false"/> when the payload is shorter than 12 bytes.</returns>
    internal static bool TryParseLinMessageV1(
        ReadOnlySpan<byte> payload, out byte[] frame, out ushort channel)
        => FrameSlabAllocator.ToArray(TryParseLinMessageV1(payload, null, out ReadOnlyMemory<byte> memory, out channel),
            memory, out frame);

    /// <inheritdoc cref="TryParseLinMessageV1(ReadOnlySpan{byte}, out byte[], out ushort)"/>
    /// <param name="payload">BLF object payload.</param>
    /// <param name="slabs">Frame slab allocator of the sequential reader, or null for a new array.</param>
    /// <param name="frame">DLT_LIN bytes on success; empty on failure.</param>
    /// <param name="channel">Channel from the header.</param>
    internal static bool TryParseLinMessageV1(
        ReadOnlySpan<byte> payload, FrameSlabAllocator? slabs, out ReadOnlyMemory<byte> frame, out ushort channel)
    {
        frame = default;
        channel = 0;

        if (payload.Length < _LinMessageV1MinSize)
        {
            return false;
        }

        // The id is masked to its 6 bits and the DLC to a nibble; the DLC is then clamped to the LIN maximum of 8
        // because a
        // nibble can be up to 15 and the data area of the object holds only 8 bytes.
        channel = BinaryPrimitives.ReadUInt16LittleEndian(payload);
        byte rawId = (byte)(payload[2] & 0x3F);
        byte dlc = (byte)(payload[3] & 0x0F);
        int dataLen = Math.Min((int)dlc, _MaxLinDataLength);

        // DLT_LIN byte 5 carries the protected identifier as the bus transmits it: 6-bit id plus parity bits.
        // The CRC field is read only when the payload reaches it; a shorter payload yields checksum 0 instead of
        // failing.
        byte pid = LinProtectedId.Compute(rawId);
        byte checksum = payload.Length >= _LinMessageV1CrcOffset + 2
            ? payload[_LinMessageV1CrcOffset]
            : (byte)0;

        // Data is read from offset 4; the length check above (12 bytes) already guarantees the 8 data bytes are
        // present.
        frame = _BuildDltLinFrame(
            slabs,
            pid,
            dataLen,
            payload.Length >= 4 + dataLen ? payload.Slice(4, dataLen) : payload[4..],
            checksum,
            errors: 0);
        return true;
    }

    /// <summary>
    /// Parses a BLF Type 57 (LIN_MESSAGE2) payload into a DLT_LIN frame.
    ///
    /// 132-byte packed nested layout (relevant fields):
    /// <code>
    ///   [0..8)     start-of-frame timestamp (u64 LE)
    ///   [8..12)    event baudrate (u32 LE)
    ///   [12..14)   channel (u16 LE)
    ///   [14..16)   reserved
    ///   [16..32)   sync-break / sync-delimiter lengths (two u64 LE)
    ///   [32..36)   supplier id + message id (two u16 LE)
    ///   [36]       configured node address
    ///   [37]       6-bit frame ID
    ///   [38]       DLC
    ///   [39]       checksum model
    ///   [40..112)  nine u64 LE per-byte timestamps
    ///   [112..120) data (8 bytes)
    ///   [120..122) CRC (u16 LE; checksum in the low byte)
    ///   [122..]    direction / ETF / FSM fields (unused by reconstruction)
    /// </code>
    /// Checksum model 0 (classic) and 1 (enhanced) are written to bits 1-0 of DLT_LIN byte 4; any other model leaves
    /// them 0.
    /// </summary>
    /// <param name="payload">BLF object payload; at least 121 bytes (through the checksum).</param>
    /// <param name="frame">DLT_LIN bytes on success; empty on failure.</param>
    /// <param name="channel">Channel from the header (u16 LE at offset 12).</param>
    /// <returns><see langword="false"/> when the payload is shorter than 121 bytes.</returns>
    internal static bool TryParseLinMessageV2(
        ReadOnlySpan<byte> payload, out byte[] frame, out ushort channel)
        => FrameSlabAllocator.ToArray(TryParseLinMessageV2(payload, null, out ReadOnlyMemory<byte> memory, out channel),
            memory, out frame);

    /// <inheritdoc cref="TryParseLinMessageV2(ReadOnlySpan{byte}, out byte[], out ushort)"/>
    /// <param name="payload">BLF object payload.</param>
    /// <param name="slabs">Frame slab allocator of the sequential reader, or null for a new array.</param>
    /// <param name="frame">DLT_LIN bytes on success; empty on failure.</param>
    /// <param name="channel">Channel from the header.</param>
    internal static bool TryParseLinMessageV2(
        ReadOnlySpan<byte> payload, FrameSlabAllocator? slabs, out ReadOnlyMemory<byte> frame, out ushort channel)
    {
        frame = default;
        channel = 0;

        if (payload.Length < _LinMessageV2MinSize)
        {
            return false;
        }

        // Fields sit at fixed offsets inside the nested 132-byte struct; only the part up to the checksum (offset 120)
        // is
        // required, which is what the length check above covers. The DLC is clamped to 8 as for Type 11.
        channel = BinaryPrimitives.ReadUInt16LittleEndian(payload[12..]);
        byte rawId = (byte)(payload[37] & 0x3F);
        byte dlc = (byte)(payload[38] & 0x0F);
        int dataLen = Math.Min((int)dlc, _MaxLinDataLength);
        byte checksum = payload[120];
        byte checksumModel = payload[39];

        // DLT byte 5 holds the protected identifier (id plus parity). Checksum model 0 = classic, 1 = enhanced; it goes
        // into bits 1-0 of byte 4 (1 = classic, 2 = enhanced) so writers can restore it.
        byte pid = LinProtectedId.Compute(rawId);
        byte checksumTypeBits = checksumModel == 1
            ? (byte)2
            : checksumModel == 0
                ? (byte)1
                : (byte)0;

        // Data bytes are at 112..120; with the 121-byte minimum the slice always fits, the fallback is only defensive.
        ReadOnlySpan<byte> data = payload.Length >= 112 + dataLen
            ? payload.Slice(112, dataLen)
            : payload[112..];

        frame = _BuildDltLinFrame(slabs, pid, dataLen, data, checksum, errors: 0, checksumTypeBits);
        return true;
    }

    #endregion

    #region Public API — Error frames

    /// <summary>
    /// Parses a BLF LIN V1 error object (Types 12, 14, 15) into a DLT_LIN error frame.
    ///
    /// Payload layout (minimum 4 bytes):
    /// <code>
    ///   [0..2) channel (u16 LE)
    ///   [2]    id (6-bit frame ID, no parity)
    ///   [3]    dlc
    /// </code>
    /// </summary>
    /// <param name="payload">Raw payload bytes.</param>
    /// <param name="errorType">Error flag byte (<see cref="BlfConstants.LinErrorCrc"/>, etc.).</param>
    /// <param name="frame">Resulting DLT_LIN frame.</param>
    /// <param name="channel">BLF channel number.</param>
    internal static bool TryParseLinErrorV1(
        ReadOnlySpan<byte> payload, byte errorType, out byte[] frame, out ushort channel)
        => FrameSlabAllocator.ToArray(
            TryParseLinErrorV1(payload, errorType, null, out ReadOnlyMemory<byte> memory, out channel), memory,
                out frame);

    /// <inheritdoc cref="TryParseLinErrorV1(ReadOnlySpan{byte}, byte, out byte[], out ushort)"/>
    /// <param name="payload">Raw payload bytes.</param>
    /// <param name="errorType">Error flag byte.</param>
    /// <param name="slabs">Frame slab allocator of the sequential reader, or null for a new array.</param>
    /// <param name="frame">DLT_LIN error bytes on success; empty on failure.</param>
    /// <param name="channel">BLF channel number.</param>
    internal static bool TryParseLinErrorV1(
        ReadOnlySpan<byte> payload, byte errorType, FrameSlabAllocator? slabs, out ReadOnlyMemory<byte> frame,
            out ushort channel)
    {
        frame = default;
        channel = 0;

        if (payload.Length < _LinErrorV1MinSize)
        {
            return false;
        }

        channel = BinaryPrimitives.ReadUInt16LittleEndian(payload);
        byte rawId = (byte)(payload[2] & 0x3F);
        byte dlc = (byte)(payload[3] & 0x0F);

        // Byte 5 is the protected identifier (6-bit id plus parity), as for message frames.
        frame = _BuildDltLinErrorFrame(slabs, LinProtectedId.Compute(rawId), Math.Min((int)dlc, _MaxLinDataLength),
            errorType);
        return true;
    }

    /// <summary>
    /// Parses a BLF LIN V2 error object (Types 58, 60, 61) into a DLT_LIN error frame.
    ///
    /// Uses the same nested Type 57 layout. The minimum requirement is that the
    /// <c>id</c> field at offset 37 is accessible.
    /// </summary>
    /// <param name="payload">Raw payload bytes.</param>
    /// <param name="errorType">Error flag byte (<see cref="BlfConstants.LinErrorCrc"/>, etc.).</param>
    /// <param name="frame">Resulting DLT_LIN frame.</param>
    /// <param name="channel">BLF channel number.</param>
    internal static bool TryParseLinErrorV2(
        ReadOnlySpan<byte> payload, byte errorType, out byte[] frame, out ushort channel)
        => FrameSlabAllocator.ToArray(
            TryParseLinErrorV2(payload, errorType, null, out ReadOnlyMemory<byte> memory, out channel), memory,
                out frame);

    /// <inheritdoc cref="TryParseLinErrorV2(ReadOnlySpan{byte}, byte, out byte[], out ushort)"/>
    /// <param name="payload">Raw payload bytes.</param>
    /// <param name="errorType">Error flag byte.</param>
    /// <param name="slabs">Frame slab allocator of the sequential reader, or null for a new array.</param>
    /// <param name="frame">DLT_LIN error bytes on success; empty on failure.</param>
    /// <param name="channel">BLF channel number.</param>
    internal static bool TryParseLinErrorV2(
        ReadOnlySpan<byte> payload, byte errorType, FrameSlabAllocator? slabs, out ReadOnlyMemory<byte> frame,
            out ushort channel)
    {
        frame = default;
        channel = 0;

        if (payload.Length < _LinErrorV2MinSize)
        {
            return false;
        }

        channel = BinaryPrimitives.ReadUInt16LittleEndian(payload[12..]);
        byte rawId = (byte)(payload[37] & 0x3F);
        // The minimum size covers the id at offset 37 but not the dlc at 38, so the dlc is optional and defaults to 0.
        byte dlc = payload.Length > 38
            ? (byte)(payload[38] & 0x0F)
            : (byte)0;

        // Byte 5 is the protected identifier (6-bit id plus parity), as for message frames.
        frame = _BuildDltLinErrorFrame(slabs, LinProtectedId.Compute(rawId), Math.Min((int)dlc, _MaxLinDataLength),
            errorType);
        return true;
    }

    #endregion

    #region Public API — Sleep / wakeup events

    /// <summary>
    /// Parses a BLF Type 20 (LIN_SLEEP) payload into a 12-byte DLT_LIN event.
    /// Layout: channel (u16 LE) at 0, reason at 2, flags at 3. Reason mapping is in
    /// <see cref="_SleepEventByte"/>.
    /// </summary>
    internal static bool TryParseLinSleep(
        ReadOnlySpan<byte> payload, out byte[] frame, out ushort channel)
        => FrameSlabAllocator.ToArray(TryParseLinSleep(payload, null, out ReadOnlyMemory<byte> memory, out channel),
            memory, out frame);

    /// <inheritdoc cref="TryParseLinSleep(ReadOnlySpan{byte}, out byte[], out ushort)"/>
    /// <param name="payload">BLF object payload.</param>
    /// <param name="slabs">Frame slab allocator of the sequential reader, or null for a new array.</param>
    /// <param name="frame">DLT_LIN bytes on success; empty on failure.</param>
    /// <param name="channel">Channel from the header.</param>
    internal static bool TryParseLinSleep(
        ReadOnlySpan<byte> payload, FrameSlabAllocator? slabs, out ReadOnlyMemory<byte> frame, out ushort channel)
    {
        frame = default;
        channel = 0;

        if (payload.Length < _LinSleepMinSize)
        {
            return false;
        }

        channel = BinaryPrimitives.ReadUInt16LittleEndian(payload);
        byte reason = payload[2];
        byte flags = payload[3];
        frame = _BuildDltLinEvent(slabs, _SleepEventByte(reason, flags));
        return true;
    }

    /// <summary>
    /// Parses a BLF Type 21 (LIN_WAKEUP) payload into a 12-byte DLT_LIN wake-up event.
    /// </summary>
    internal static bool TryParseLinWakeup(
        ReadOnlySpan<byte> payload, out byte[] frame, out ushort channel)
        => FrameSlabAllocator.ToArray(TryParseLinWakeup(payload, null, out ReadOnlyMemory<byte> memory, out channel),
            memory, out frame);

    /// <inheritdoc cref="TryParseLinWakeup(ReadOnlySpan{byte}, out byte[], out ushort)"/>
    /// <param name="payload">BLF object payload.</param>
    /// <param name="slabs">Frame slab allocator of the sequential reader, or null for a new array.</param>
    /// <param name="frame">DLT_LIN bytes on success; empty on failure.</param>
    /// <param name="channel">Channel from the header.</param>
    internal static bool TryParseLinWakeup(
        ReadOnlySpan<byte> payload, FrameSlabAllocator? slabs, out ReadOnlyMemory<byte> frame, out ushort channel)
    {
        frame = default;
        channel = 0;

        if (payload.Length < _LinWakeupV1MinSize)
        {
            return false;
        }

        // A wakeup object has no reason to classify: it is always the DLT_LIN wake-up event (code 4).
        channel = BinaryPrimitives.ReadUInt16LittleEndian(payload);
        frame = _BuildDltLinEvent(slabs, 0x04);
        return true;
    }

    /// <summary>
    /// Parses a BLF Type 62 (LIN_WAKEUP2) payload into a 12-byte DLT_LIN wake-up event.
    /// Channel is the u16 LE field at offset 12 (same bus-event prefix as Type 57).
    /// </summary>
    internal static bool TryParseLinWakeup2(
        ReadOnlySpan<byte> payload, out byte[] frame, out ushort channel)
        => FrameSlabAllocator.ToArray(TryParseLinWakeup2(payload, null, out ReadOnlyMemory<byte> memory, out channel),
            memory, out frame);

    /// <inheritdoc cref="TryParseLinWakeup2(ReadOnlySpan{byte}, out byte[], out ushort)"/>
    /// <param name="payload">BLF object payload.</param>
    /// <param name="slabs">Frame slab allocator of the sequential reader, or null for a new array.</param>
    /// <param name="frame">DLT_LIN bytes on success; empty on failure.</param>
    /// <param name="channel">Channel from the header.</param>
    internal static bool TryParseLinWakeup2(
        ReadOnlySpan<byte> payload, FrameSlabAllocator? slabs, out ReadOnlyMemory<byte> frame, out ushort channel)
    {
        frame = default;
        channel = 0;

        if (payload.Length < _LinWakeupV2MinSize)
        {
            return false;
        }

        channel = BinaryPrimitives.ReadUInt16LittleEndian(payload[12..]);
        frame = _BuildDltLinEvent(slabs, 0x04);
        return true;
    }

    #endregion

    #region Public API — channel peek

    /// <summary>
    /// Reads only the channel field for a LIN object, using the same minimum sizes as the parsers. The index scan uses
    /// this instead of a full parse so indexing builds no frame bytes; the sizes must match the parsers' checks, and
    /// the
    /// channel sits at offset 0 for the V1 types but at offset 12 for the V2 types (nested bus-event prefix).
    /// </summary>
    /// <param name="objectType">BLF object type.</param>
    /// <param name="payload">BLF object payload.</param>
    /// <param name="channel">Channel on success; zero otherwise.</param>
    /// <returns><see langword="false"/> for a non-LIN object type or a payload shorter than the parser's
    /// minimum.</returns>
    internal static bool TryGetChannel(uint objectType, ReadOnlySpan<byte> payload, out ushort channel)
    {
        channel = 0;
        switch (objectType)
        {
            case BlfConstants.ObjTypeLinMessage:
                if (payload.Length < _LinMessageV1MinSize)
                {
                    return false;
                }

                channel = BinaryPrimitives.ReadUInt16LittleEndian(payload);
                return true;

            case BlfConstants.ObjTypeLinCrcError:
            case BlfConstants.ObjTypeLinRcvError:
            case BlfConstants.ObjTypeLinSndError:
                if (payload.Length < _LinErrorV1MinSize)
                {
                    return false;
                }

                channel = BinaryPrimitives.ReadUInt16LittleEndian(payload);
                return true;

            case BlfConstants.ObjTypeLinSleep:
                if (payload.Length < _LinSleepMinSize)
                {
                    return false;
                }

                channel = BinaryPrimitives.ReadUInt16LittleEndian(payload);
                return true;

            case BlfConstants.ObjTypeLinWakeup:
                if (payload.Length < _LinWakeupV1MinSize)
                {
                    return false;
                }

                channel = BinaryPrimitives.ReadUInt16LittleEndian(payload);
                return true;

            case BlfConstants.ObjTypeLinMessage2:
                if (payload.Length < _LinMessageV2MinSize)
                {
                    return false;
                }

                channel = BinaryPrimitives.ReadUInt16LittleEndian(payload[12..]);
                return true;

            case BlfConstants.ObjTypeLinCrcError2:
            case BlfConstants.ObjTypeLinRcvError2:
            case BlfConstants.ObjTypeLinSndError2:
                if (payload.Length < _LinErrorV2MinSize)
                {
                    return false;
                }

                channel = BinaryPrimitives.ReadUInt16LittleEndian(payload[12..]);
                return true;

            case BlfConstants.ObjTypeLinWakeup2:
                if (payload.Length < _LinWakeupV2MinSize)
                {
                    return false;
                }

                channel = BinaryPrimitives.ReadUInt16LittleEndian(payload[12..]);
                return true;

            default:
                return false;
        }
    }

    #endregion

    #region Private Helpers

    /// <summary>
    /// Builds a DLT_LIN frame: 8-byte header plus data padded to 4 or 8 bytes.
    /// <paramref name="checksumTypeBits"/> occupy bits 1-0 of byte 4 (1 = classic, 2 = enhanced).
    /// </summary>
    private static ReadOnlyMemory<byte> _BuildDltLinFrame(
        FrameSlabAllocator? slabs, byte pid, int dlc, ReadOnlySpan<byte> data, byte checksum, byte errors,
            byte checksumTypeBits = 0)
    {
        // The data area is padded to 4 or 8 bytes, so a frame with 0-4 data bytes is 12 bytes and one with 5-8 is 16.
        // RentZeroed supplies the zero padding and the reserved header bytes (1-3), which are never written.
        int clampedDlc = Math.Clamp(dlc, 0, _MaxLinDataLength);
        int dataPad = clampedDlc <= 4 ? 4 : 8;
        Memory<byte> buffer = FrameSlabAllocator.RentZeroed(slabs, _DltLinHeaderSize + dataPad);
        Span<byte> frame = buffer.Span;
        frame[0] = 1;
        frame[4] = (byte)((clampedDlc << 4) | (checksumTypeBits & 0x03));
        frame[5] = pid;
        frame[6] = checksum;
        frame[7] = errors;

        int copyLen = Math.Min(clampedDlc, data.Length);
        if (copyLen > 0)
        {
            data[..copyLen].CopyTo(frame[_DltLinHeaderSize..]);
        }

        return buffer;
    }

    /// <summary>
    /// Builds a 12-byte DLT_LIN error frame (8-byte header plus four reserved payload bytes;
    /// DLC is still encoded in byte 4). The error objects carry no data bytes, so the payload area stays zero and the
    /// checksum byte (6) stays 0; the error flag goes to byte 7.
    /// </summary>
    private static ReadOnlyMemory<byte> _BuildDltLinErrorFrame(FrameSlabAllocator? slabs, byte pid, int dlc,
        byte errors)
    {
        int clampedDlc = Math.Clamp(dlc, 0, _MaxLinDataLength);
        Memory<byte> buffer = FrameSlabAllocator.RentZeroed(slabs, 12);
        Span<byte> frame = buffer.Span;
        frame[0] = 1;
        frame[4] = (byte)(clampedDlc << 4);
        frame[5] = pid;
        frame[7] = errors;
        return buffer;
    }

    /// <summary>
    /// Builds the 12-byte DLT_LIN event used for sleep and wakeup objects: message type 3 in byte 4 and, when
    /// <paramref name="eventCode"/> is non-zero, an event id of the form <c>0xB0B000xx</c> in bytes 8-11 (big-endian,
    /// so
    /// bytes 8 and 9 are <c>0xB0</c> and byte 11 is the code). A zero code produces an event without an id.
    /// </summary>
    private static ReadOnlyMemory<byte> _BuildDltLinEvent(FrameSlabAllocator? slabs, byte eventCode)
    {
        Memory<byte> buffer = FrameSlabAllocator.RentZeroed(slabs, 12);
        Span<byte> frame = buffer.Span;
        frame[0] = 1;
        frame[4] = _DltLinEventTypeByte;
        if (eventCode != 0)
        {
            frame[8] = 0xB0;
            frame[9] = 0xB0;
            frame[11] = eventCode;
        }

        return buffer;
    }

    /// <summary>
    /// Maps LIN sleep/wakeup reason codes to DLT_LIN event bytes:
    /// 1 = go-to-sleep frame, 2 = inactivity, 4 = wakeup.
    /// Reasons 2 and 3 (bus idle timeout, silent sleep-mode command) are inactivity; 9, 10, and 11 are wakeup.
    /// Reason 0 / 18 with flags bit 0x02 is treated as wakeup, without that bit as inactivity.
    /// Any other reason returns 0 (an event without an id).
    /// </summary>
    private static byte _SleepEventByte(byte reason, byte flags)
    {
        switch (reason)
        {
            case _SleepReasonGoToSleepFrame:
                return 0x01;
            case _SleepReasonBusIdleTimeout:
            case _SleepReasonSilentSleepmodeCmd:
                return 0x02;
            case _WakeReasonExternal:
            case _WakeReasonInternal:
            case _WakeReasonBusTraffic:
                return 0x04;
            case _SleepReasonStartState:
            case _NoSleepReasonBusTraffic:
                if ((flags & 0x02) != 0)
                {
                    return 0x04;
                }

                return 0x02;
            default:
                return 0;
        }
    }

    #endregion
}
