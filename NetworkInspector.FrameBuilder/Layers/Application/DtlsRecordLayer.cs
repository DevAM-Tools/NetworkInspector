// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// DTLS record layer for the <see cref="FrameStack"/> API.
/// Produces a complete DTLS record (13-byte header + body).
/// </summary>
/// <remarks>
/// <para>DTLS 1.2 record wire format (RFC 6347 §4.1):</para>
/// <code>
/// Byte  0:    Content type
/// Bytes 1-2:  Protocol version (big-endian)
/// Bytes 3-4:  Epoch (big-endian)
/// Bytes 5-10: Sequence number (48-bit big-endian)
/// Bytes 11-12: Length (big-endian, counts body bytes only)
/// Bytes 13+:  Body
/// </code>
/// <para>Use <see cref="BuildRecord"/> to create instances, or the static handshake helper
/// <see cref="BuildHandshakeMessage"/> to construct the body bytes before passing them
/// to <see cref="BuildRecord"/>.</para>
/// <para><b>Capabilities:</b></para>
/// <list type="bullet">
///   <item><see cref="IPayloadLayer"/> — pure payload carrier.</item>
///   <item><see cref="IPseudoHeaderIndependent"/> — not an IP transport; no pseudo-header concerns.</item>
/// </list>
/// <para><b>Thread safety:</b> immutable value type; safe for concurrent use after construction.</para>
/// </remarks>
public readonly struct DtlsRecordLayer : IFixPhaseParticipant, IStatelessLayer, IPayloadLayer, IPseudoHeaderIndependent
{
    #region Records

    /// <summary>The complete DTLS record (header and body) this layer writes verbatim; caller-supplied or
    /// factory-owned.</summary>
    private readonly ReadOnlyMemory<byte> _Record;

    /// <summary>Creates a <see cref="DtlsRecordLayer"/> from pre-built record bytes.</summary>
    /// <param name="record">Complete record bytes; referenced, not copied, so the caller must not change them while
    /// frames are built.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public DtlsRecordLayer(ReadOnlyMemory<byte> record)
    {
        _Record = record;
    }

    /// <summary>DTLS 1.0 version code (maps to TLS 1.1 wire value).</summary>
    public const ushort Dtls10 = 0xFEFF;

    /// <summary>DTLS 1.2 version code (maps to TLS 1.2 wire value).</summary>
    public const ushort Dtls12 = 0xFEFD;

    /// <summary>
    /// Builds a DTLS record (13-byte header + body).
    /// </summary>
    /// <param name="contentType">Content type (see <see cref="TlsContentType"/>).</param>
    /// <param name="version">DTLS version (e.g. <see cref="Dtls12"/>).</param>
    /// <param name="epoch">DTLS epoch counter.</param>
    /// <param name="sequenceNumber48">48-bit sequence number.</param>
    /// <param name="body">Record body bytes.</param>
    /// <returns>A layer that owns the one array holding the record.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="body"/> length exceeds 65535 bytes, or when
    /// <paramref name="sequenceNumber48"/> exceeds the 48-bit maximum (0xFFFFFFFFFFFF).
    /// </exception>
    public static DtlsRecordLayer BuildRecord(
        byte contentType,
        ushort version,
        ushort epoch,
        ulong sequenceNumber48,
        ReadOnlySpan<byte> body)
    {
        byte[] rec = new byte[_RecordLength(sequenceNumber48, body)];
        _WriteRecord(rec, contentType, version, epoch, sequenceNumber48, body);
        return new DtlsRecordLayer(rec);
    }

    /// <summary>Appends a DTLS record (13-byte header + body, RFC 6347 §4.1) to <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination; advanced by 13 + the body length. Unchanged when the call throws.</param>
    /// <param name="contentType">Content type (see <see cref="TlsContentType"/>).</param>
    /// <param name="version">DTLS version (e.g. <see cref="Dtls12"/>).</param>
    /// <param name="epoch">DTLS epoch counter.</param>
    /// <param name="sequenceNumber48">48-bit sequence number.</param>
    /// <param name="body">Record body bytes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="body"/> exceeds 65535 bytes, or <paramref name="sequenceNumber48"/> exceeds 48 bits.
    /// </exception>
    /// <remarks>Allocates nothing; writes the same bytes as <see cref="BuildRecord"/>.</remarks>
    public static void WriteRecord(
        IBufferWriter<byte> writer,
        byte contentType,
        ushort version,
        ushort epoch,
        ulong sequenceNumber48,
        ReadOnlySpan<byte> body)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _RecordLength(sequenceNumber48, body);
        _WriteRecord(writer.GetSpan(length), contentType, version, epoch, sequenceNumber48, body);
        writer.Advance(length);
    }

    /// <summary>Validates the body and the sequence number and returns the record length.</summary>
    /// <param name="sequenceNumber48">48-bit sequence number.</param>
    /// <param name="body">Record body bytes.</param>
    /// <returns>13 + the body length.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The body exceeds 65535 bytes or the sequence number 48
    /// bits.</exception>
    private static int _RecordLength(ulong sequenceNumber48, ReadOnlySpan<byte> body)
    {
        // RFC 6347 §4.1: uint16 length and uint48 sequence_number; larger values would wrap or be masked.
        if (body.Length > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(body), body.Length,
                "DTLS record body must not exceed 65535 bytes.");
        }

        if (sequenceNumber48 > 0x0000_FFFF_FFFF_FFFFul)
        {
            throw new ArgumentOutOfRangeException(nameof(sequenceNumber48), sequenceNumber48,
                "DTLS sequence number must fit in 48 bits (max 0xFFFFFFFFFFFF).");
        }

        return 13 + body.Length;
    }

    /// <summary>Writes a validated DTLS record into <paramref name="dst"/>.</summary>
    /// <param name="dst">At least <see cref="_RecordLength"/> bytes.</param>
    /// <param name="contentType">Content type.</param>
    /// <param name="version">DTLS version.</param>
    /// <param name="epoch">Epoch counter.</param>
    /// <param name="sequenceNumber48">Validated 48-bit sequence number.</param>
    /// <param name="body">Validated body.</param>
    private static void _WriteRecord(
        Span<byte> dst, byte contentType, ushort version, ushort epoch, ulong sequenceNumber48, ReadOnlySpan<byte> body)
    {
        dst[0] = contentType;
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(1, 2), version);
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(3, 2), epoch);
        // 6-byte sequence number, big-endian (bits 47..0).
        for (int i = 0; i < 6; i++)
        {
            dst[5 + i] = (byte)((sequenceNumber48 >> (8 * (5 - i))) & 0xFF);
        }

        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(11, 2), (ushort)body.Length);
        body.CopyTo(dst[13..]);
    }

    #endregion

    #region Handshake messages

    /// <summary>
    /// Builds a DTLS handshake message header (12 bytes: type + 3-byte body-length +
    /// 2-byte msg_seq + 3-byte fragment_offset + 3-byte fragment_length) prepended to body.
    /// Fragment offset is always 0; fragment length equals body length (unfragmented message).
    /// </summary>
    /// <param name="type">Handshake type (see <see cref="TlsHandshakeType"/>).</param>
    /// <param name="msgSeq">Handshake message sequence number.</param>
    /// <param name="body">Handshake message body.</param>
    /// <returns>The header and body in one array.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="body"/> length exceeds the 24-bit handshake length field (16777215 bytes).
    /// </exception>
    public static byte[] BuildHandshakeMessage(byte type, ushort msgSeq, ReadOnlySpan<byte> body)
    {
        byte[] msg = new byte[_HandshakeLength(body)];
        _WriteHandshake(msg, type, msgSeq, body);
        return msg;
    }

    /// <summary>Appends an unfragmented DTLS handshake message (RFC 6347 §4.2.2) to
    /// <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination; advanced by 12 + the body length. Unchanged when the call throws.</param>
    /// <param name="type">Handshake type (see <see cref="TlsHandshakeType"/>).</param>
    /// <param name="msgSeq">Handshake message sequence number.</param>
    /// <param name="body">Handshake message body.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="body"/> exceeds 16777215 bytes.</exception>
    /// <remarks>Allocates nothing; writes the same bytes as <see cref="BuildHandshakeMessage"/>.</remarks>
    public static void WriteHandshakeMessage(IBufferWriter<byte> writer, byte type, ushort msgSeq,
        ReadOnlySpan<byte> body)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _HandshakeLength(body);
        _WriteHandshake(writer.GetSpan(length), type, msgSeq, body);
        writer.Advance(length);
    }

    /// <summary>Validates a handshake body and returns the message length.</summary>
    /// <param name="body">Handshake message body.</param>
    /// <returns>12 + the body length.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="body"/> exceeds 16777215 bytes.</exception>
    private static int _HandshakeLength(ReadOnlySpan<byte> body)
    {
        // RFC 6347 §4.2.2: uint24 length and fragment_length.
        if (body.Length > 0x00FFFFFF)
        {
            throw new ArgumentOutOfRangeException(nameof(body), body.Length,
                "DTLS handshake message body must not exceed 16777215 bytes.");
        }

        return 12 + body.Length;
    }

    /// <summary>Writes a validated, unfragmented handshake message into <paramref name="dst"/>.</summary>
    /// <param name="dst">At least <see cref="_HandshakeLength"/> bytes.</param>
    /// <param name="type">Handshake type.</param>
    /// <param name="msgSeq">Message sequence number.</param>
    /// <param name="body">Validated body.</param>
    private static void _WriteHandshake(Span<byte> dst, byte type, ushort msgSeq, ReadOnlySpan<byte> body)
    {
        dst[0] = type;
        dst[1] = (byte)((body.Length >> 16) & 0xFF);
        dst[2] = (byte)((body.Length >> 8) & 0xFF);
        dst[3] = (byte)(body.Length & 0xFF);
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(4, 2), msgSeq);
        // fragment_offset = 0 (bytes 6-8)
        dst[6] = 0;
        dst[7] = 0;
        dst[8] = 0;
        // fragment_length = body length
        dst[9] = dst[1];
        dst[10] = dst[2];
        dst[11] = dst[3];
        body.CopyTo(dst[12..]);
    }

    #endregion

    #region Layer contract

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _Record.Length;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
        => _Record.Span.CopyTo(dst);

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
