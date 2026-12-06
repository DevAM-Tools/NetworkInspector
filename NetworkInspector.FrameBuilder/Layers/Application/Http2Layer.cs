// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// HTTP/2 frame (RFC 7540 §4.1) for the <see cref="FrameStack"/> API.
/// Produces a complete 9-byte frame header plus the supplied body.
/// </summary>
/// <remarks>
/// <para>HTTP/2 frame wire format (RFC 7540 §4.1):</para>
/// <code>
/// Bytes 0-2: Length (24-bit big-endian, counts body bytes only)
/// Byte  3:   Type
/// Byte  4:   Flags
/// Bytes 5-8: R(1 bit, 0) + Stream Identifier (31 bits)
/// Bytes 9+:  Frame body
/// </code>
/// <para>Use the static factory method <see cref="BuildFrame"/> to create instances.</para>
/// <para>
/// Each static <c>Build…</c> helper has a <c>Write…</c> twin that appends the same bytes to an
/// <see cref="IBufferWriter{T}"/> and allocates nothing; the <c>Build…</c> helper allocates only the one array it
/// returns or wraps. Every helper validates all of its input before it reserves or advances writer space.
/// </para>
/// <para><b>Capabilities:</b></para>
/// <list type="bullet">
///   <item><see cref="IPayloadLayer"/> — pure payload carrier.</item>
///   <item><see cref="IPseudoHeaderIndependent"/> — not an IP transport; no pseudo-header concerns.</item>
/// </list>
/// <para><b>Thread safety:</b> immutable value type; safe for concurrent use after construction.</para>
/// </remarks>
public readonly struct Http2Layer : IFixPhaseParticipant, IStatelessLayer, IPayloadLayer, IPseudoHeaderIndependent
{
    #region Frame bytes

    /// <summary>Caller-supplied or factory-owned frame bytes (header and body).</summary>
    private readonly ReadOnlyMemory<byte> _Frame;

    /// <summary>Creates an <see cref="Http2Layer"/> directly from pre-built HTTP/2 frame bytes.</summary>
    /// <param name="frame">Complete HTTP/2 frame (header + body).</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Http2Layer(ReadOnlyMemory<byte> frame)
    {
        _Frame = frame;
    }

    #endregion

    #region Frame encoding

    /// <summary>
    /// Largest frame payload the 24-bit Length field holds (RFC 7540 §4.1). FACT: a protocol fact, not a limit: the
    /// peer's
    /// SETTINGS_MAX_FRAME_SIZE is the caller's concern, so a test can also build frames above the 16384 default.
    /// </summary>
    private const int _MaxFramePayloadLength = 0xFFFFFF;

    /// <summary>Largest stream identifier (31 bits, RFC 7540 §5.1.1); bit 31 is the reserved R bit.</summary>
    /// <remarks>FACT: the width of the Stream Identifier field; also bounds the WINDOW_UPDATE increment (RFC 7540
    /// §6.9).</remarks>
    private const uint _MaxStreamId = 0x7FFFFFFFu;

    /// <summary>Builds an HTTP/2 frame with the given header fields and body.</summary>
    /// <param name="type">Frame type (see <see cref="Http2FrameType"/>).</param>
    /// <param name="flags">Frame flags (see <see cref="Http2FrameFlags"/>).</param>
    /// <param name="streamId">Stream identifier (0 to 2^31-1; the R bit is always 0).</param>
    /// <param name="body">Frame body bytes.</param>
    /// <returns>A layer that owns the one array holding the frame.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="body"/> exceeds 2^24-1 bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="streamId"/> exceeds 2^31-1.</exception>
    public static Http2Layer BuildFrame(byte type, byte flags, uint streamId, ReadOnlySpan<byte> body)
    {
        byte[] frame = new byte[_FrameLength(streamId, body)];
        _WriteFrame(frame, type, flags, streamId, body);
        return new Http2Layer(frame);
    }

    /// <summary>Appends an HTTP/2 frame (the bytes of <see cref="BuildFrame"/>) to <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination; advanced by 9 + the body length. Unchanged when the call throws.</param>
    /// <param name="type">Frame type (see <see cref="Http2FrameType"/>).</param>
    /// <param name="flags">Frame flags (see <see cref="Http2FrameFlags"/>).</param>
    /// <param name="streamId">Stream identifier (0 to 2^31-1).</param>
    /// <param name="body">Frame body bytes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="body"/> exceeds 2^24-1 bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="streamId"/> exceeds 2^31-1.</exception>
    /// <example>
    /// <code>
    /// ArrayBufferWriter&lt;byte&gt; body = new();
    /// Http2Layer.WriteWindowUpdateBody(body, 0x10000);
    /// Http2Layer.WriteFrame(output, Http2FrameType.WindowUpdate, 0, 1, body.WrittenSpan);
    /// </code>
    /// </example>
    public static void WriteFrame(IBufferWriter<byte> writer, byte type, byte flags, uint streamId,
        ReadOnlySpan<byte> body)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _FrameLength(streamId, body);
        _WriteFrame(writer.GetSpan(length), type, flags, streamId, body);
        writer.Advance(length);
    }

    /// <summary>Validates the stream id and the body and returns the frame length.</summary>
    /// <param name="streamId">Stream identifier.</param>
    /// <param name="body">Frame body.</param>
    /// <returns>9 + the body length.</returns>
    /// <exception cref="ArgumentException"><paramref name="body"/> exceeds 2^24-1 bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="streamId"/> exceeds 2^31-1.</exception>
    private static int _FrameLength(uint streamId, ReadOnlySpan<byte> body)
    {
        if (body.Length > _MaxFramePayloadLength)
        {
            throw new ArgumentException("Body too large for an HTTP/2 frame (max 2^24-1 bytes).", nameof(body));
        }

        _CheckStreamId(streamId, nameof(streamId));
        return 9 + body.Length;
    }

    /// <summary>Writes a validated frame header and body into <paramref name="dst"/>.</summary>
    /// <param name="dst">At least <see cref="_FrameLength"/> bytes.</param>
    /// <param name="type">Frame type.</param>
    /// <param name="flags">Frame flags.</param>
    /// <param name="streamId">Validated stream identifier; its R bit is 0.</param>
    /// <param name="body">Validated body.</param>
    private static void _WriteFrame(Span<byte> dst, byte type, byte flags, uint streamId, ReadOnlySpan<byte> body)
    {
        dst[0] = (byte)((body.Length >> 16) & 0xFF);
        dst[1] = (byte)((body.Length >> 8) & 0xFF);
        dst[2] = (byte)(body.Length & 0xFF);
        dst[3] = type;
        dst[4] = flags;
        BinaryPrimitives.WriteUInt32BigEndian(dst.Slice(5, 4), streamId);
        body.CopyTo(dst[9..]);
    }

    /// <summary>Rejects a stream identifier that sets the reserved R bit.</summary>
    /// <param name="streamId">Stream identifier.</param>
    /// <param name="paramName">Parameter name reported in the exception.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="streamId"/> exceeds 2^31-1.</exception>
    private static void _CheckStreamId(uint streamId, string paramName)
    {
        // RFC 7540 §5.1.1: 31-bit identifiers. Masking bit 31 would silently address another stream.
        if (streamId > _MaxStreamId)
        {
            throw new ArgumentOutOfRangeException(paramName, streamId, "HTTP/2 stream identifier must not exceed 2^31-1.");
        }
    }

    /// <summary>Reserves exactly <paramref name="length"/> bytes of <paramref name="writer"/>.</summary>
    /// <param name="writer">Non-null destination.</param>
    /// <param name="length">Number of bytes the caller writes before <see cref="IBufferWriter{T}.Advance"/>.</param>
    /// <returns>A span of exactly <paramref name="length"/> bytes.</returns>
    private static Span<byte> _Reserve(IBufferWriter<byte> writer, int length) => writer.GetSpan(length)[..length];

    #endregion

    #region Frame bodies

    /// <summary>Builds a SETTINGS frame body from identifier/value pairs (each 6 bytes per RFC 7540 §6.5).</summary>
    /// <param name="settings">Identifier/value pairs; empty for an empty SETTINGS (or ACK) body.</param>
    /// <returns>The body in one array.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The body would exceed the 2^24-1 frame payload.</exception>
    public static byte[] BuildSettingsBody(params (ushort id, uint value)[] settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        byte[] body = new byte[_SettingsLength(settings)];
        _WriteSettings(body, settings);
        return body;
    }

    /// <summary>Appends a SETTINGS frame body (the bytes of <see cref="BuildSettingsBody"/>) to
    /// <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination; advanced by 6 bytes per setting. Unchanged when the call throws.</param>
    /// <param name="settings">Identifier/value pairs.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The body would exceed the 2^24-1 frame payload.</exception>
    public static void WriteSettingsBody(IBufferWriter<byte> writer, params ReadOnlySpan<(ushort id,
        uint value)> settings)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _SettingsLength(settings);
        _WriteSettings(writer.GetSpan(length), settings);
        writer.Advance(length);
    }

    /// <summary>Validates the setting count and returns the body length.</summary>
    /// <param name="settings">Identifier/value pairs.</param>
    /// <returns>6 bytes per setting.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The body would exceed the 2^24-1 frame payload.</exception>
    private static int _SettingsLength(ReadOnlySpan<(ushort id, uint value)> settings)
    {
        // Compare the count, not the product: the product of a huge count would overflow int.
        if (settings.Length > _MaxFramePayloadLength / 6)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), settings.Length,
                "SETTINGS body must fit the 2^24-1 frame payload (at most 2796202 settings).");
        }

        return settings.Length * 6;
    }

    /// <summary>Writes validated settings.</summary>
    /// <param name="dst">At least 6 bytes per setting.</param>
    /// <param name="settings">Validated identifier/value pairs.</param>
    private static void _WriteSettings(Span<byte> dst, ReadOnlySpan<(ushort id, uint value)> settings)
    {
        for (int i = 0; i < settings.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(6 * i, 2), settings[i].id);
            BinaryPrimitives.WriteUInt32BigEndian(dst.Slice((6 * i) + 2, 4), settings[i].value);
        }
    }

    /// <summary>Builds a PING frame body (always 8 opaque bytes per RFC 7540 §6.7).</summary>
    /// <param name="opaque">Opaque data, written big-endian.</param>
    /// <returns>The 8-byte body.</returns>
    public static byte[] BuildPingBody(ulong opaque)
    {
        byte[] body = new byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(body, opaque);
        return body;
    }

    /// <summary>Appends a PING frame body (the bytes of <see cref="BuildPingBody"/>) to
    /// <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination; advanced by 8.</param>
    /// <param name="opaque">Opaque data, written big-endian.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public static void WritePingBody(IBufferWriter<byte> writer, ulong opaque)
    {
        ArgumentNullException.ThrowIfNull(writer);
        BinaryPrimitives.WriteUInt64BigEndian(_Reserve(writer, 8), opaque);
        writer.Advance(8);
    }

    /// <summary>Builds a WINDOW_UPDATE frame body (R bit + 31-bit increment per RFC 7540 §6.9).</summary>
    /// <param name="increment">Window size increment, 1 to 2^31-1.</param>
    /// <returns>The 4-byte body.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="increment"/> is 0 or exceeds 2^31-1.</exception>
    public static byte[] BuildWindowUpdateBody(uint increment)
    {
        _CheckWindowIncrement(increment);
        byte[] body = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(body, increment);
        return body;
    }

    /// <summary>Appends a WINDOW_UPDATE frame body (the bytes of <see cref="BuildWindowUpdateBody"/>).</summary>
    /// <param name="writer">Destination; advanced by 4. Unchanged when the call throws.</param>
    /// <param name="increment">Window size increment, 1 to 2^31-1.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="increment"/> is 0 or exceeds 2^31-1.</exception>
    public static void WriteWindowUpdateBody(IBufferWriter<byte> writer, uint increment)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _CheckWindowIncrement(increment);
        BinaryPrimitives.WriteUInt32BigEndian(_Reserve(writer, 4), increment);
        writer.Advance(4);
    }

    /// <summary>Rejects a window increment outside 1 to 2^31-1.</summary>
    /// <param name="increment">Window size increment.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="increment"/> is 0 or exceeds 2^31-1.</exception>
    private static void _CheckWindowIncrement(uint increment)
    {
        // RFC 7540 §6.9: an increment of 0 is a protocol error and the increment is 31 bits with a reserved R bit.
        if (increment is 0 or > _MaxStreamId)
        {
            throw new ArgumentOutOfRangeException(nameof(increment), increment,
                "HTTP/2 WINDOW_UPDATE increment must be 1 to 2^31-1.");
        }
    }

    /// <summary>Builds a RST_STREAM frame body (4-byte error code per RFC 7540 §6.4).</summary>
    /// <param name="errorCode">Error code (RFC 7540 §7).</param>
    /// <returns>The 4-byte body.</returns>
    public static byte[] BuildRstStreamBody(uint errorCode)
    {
        byte[] body = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(body, errorCode);
        return body;
    }

    /// <summary>Appends a RST_STREAM frame body (the bytes of <see cref="BuildRstStreamBody"/>).</summary>
    /// <param name="writer">Destination; advanced by 4.</param>
    /// <param name="errorCode">Error code (RFC 7540 §7).</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public static void WriteRstStreamBody(IBufferWriter<byte> writer, uint errorCode)
    {
        ArgumentNullException.ThrowIfNull(writer);
        BinaryPrimitives.WriteUInt32BigEndian(_Reserve(writer, 4), errorCode);
        writer.Advance(4);
    }

    /// <summary>
    /// Builds a GOAWAY frame body (last-stream-id + error-code + optional debug data per RFC 7540 §6.8).
    /// </summary>
    /// <param name="lastStreamId">Highest processed stream identifier, 0 to 2^31-1.</param>
    /// <param name="errorCode">Error code (RFC 7540 §7).</param>
    /// <param name="debugData">Opaque debug data; empty by default.</param>
    /// <returns>The body in one array.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="lastStreamId"/> exceeds 2^31-1.</exception>
    public static byte[] BuildGoawayBody(uint lastStreamId, uint errorCode, ReadOnlySpan<byte> debugData = default)
    {
        _CheckStreamId(lastStreamId, nameof(lastStreamId));
        byte[] body = new byte[8 + debugData.Length];
        _WriteGoaway(body, lastStreamId, errorCode, debugData);
        return body;
    }

    /// <summary>Appends a GOAWAY frame body (the bytes of <see cref="BuildGoawayBody"/>) to
    /// <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination; advanced by 8 + the debug data length. Unchanged when the call throws.</param>
    /// <param name="lastStreamId">Highest processed stream identifier, 0 to 2^31-1.</param>
    /// <param name="errorCode">Error code (RFC 7540 §7).</param>
    /// <param name="debugData">Opaque debug data; empty by default.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="lastStreamId"/> exceeds 2^31-1.</exception>
    public static void WriteGoawayBody(IBufferWriter<byte> writer, uint lastStreamId, uint errorCode,
        ReadOnlySpan<byte> debugData = default)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _CheckStreamId(lastStreamId, nameof(lastStreamId));
        int length = 8 + debugData.Length;
        _WriteGoaway(writer.GetSpan(length), lastStreamId, errorCode, debugData);
        writer.Advance(length);
    }

    /// <summary>Writes a validated GOAWAY body.</summary>
    /// <param name="dst">At least 8 + the debug data length bytes.</param>
    /// <param name="lastStreamId">Validated last stream identifier.</param>
    /// <param name="errorCode">Error code.</param>
    /// <param name="debugData">Debug data.</param>
    private static void _WriteGoaway(Span<byte> dst, uint lastStreamId, uint errorCode, ReadOnlySpan<byte> debugData)
    {
        BinaryPrimitives.WriteUInt32BigEndian(dst[..4], lastStreamId);
        BinaryPrimitives.WriteUInt32BigEndian(dst.Slice(4, 4), errorCode);
        debugData.CopyTo(dst[8..]);
    }

    #endregion

    #region HPACK

    /// <summary>Last entry of the HPACK static table (RFC 7541 Appendix A).</summary>
    /// <remarks>FACT: the static table has 61 entries; higher indexes address the dynamic table.</remarks>
    private const byte _StaticTableLastIndex = 61;

    /// <summary>
    /// Builds an HPACK-encoded single Indexed Header Field entry referencing the static table (RFC 7541 §6.1).
    /// </summary>
    /// <param name="staticTableIndex">Static table index (1..61).</param>
    /// <returns>The one-byte field representation.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="staticTableIndex"/> is 0 or exceeds
    /// 61.</exception>
    public static byte[] BuildHpackIndexed(byte staticTableIndex)
    {
        _CheckStaticIndex(staticTableIndex);
        return [(byte)(0x80 | staticTableIndex)];
    }

    /// <summary>Appends an Indexed Header Field entry (the byte of <see cref="BuildHpackIndexed"/>).</summary>
    /// <param name="writer">Destination; advanced by 1. Unchanged when the call throws.</param>
    /// <param name="staticTableIndex">Static table index (1..61).</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="staticTableIndex"/> is 0 or exceeds
    /// 61.</exception>
    public static void WriteHpackIndexed(IBufferWriter<byte> writer, byte staticTableIndex)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _CheckStaticIndex(staticTableIndex);
        _Reserve(writer, 1)[0] = (byte)(0x80 | staticTableIndex);
        writer.Advance(1);
    }

    /// <summary>Rejects an index outside the static table.</summary>
    /// <param name="staticTableIndex">Static table index.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="staticTableIndex"/> is 0 or exceeds
    /// 61.</exception>
    private static void _CheckStaticIndex(byte staticTableIndex)
    {
        // RFC 7541 §6.1: index 0 is a decoding error; RFC 7541 Appendix A: the static table holds entries 1 to 61.
        // A larger index would address the dynamic table, which this builder does not model.
        if (staticTableIndex is 0 or > _StaticTableLastIndex)
        {
            throw new ArgumentOutOfRangeException(nameof(staticTableIndex), staticTableIndex,
                "HPACK static table index must be 1 to 61.");
        }
    }

    #endregion

    #region Layer contract

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _Frame.Length;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
        => _Frame.Span.CopyTo(dst);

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

#region Frame type and flag codes

/// <summary>HTTP/2 frame type identifiers (RFC 7540 §11.2).</summary>
/// <remarks><b>Thread safety:</b> static constants; safe for concurrent use.</remarks>
public static class Http2FrameType
{
    /// <summary>DATA frame (0x0).</summary>
    public const byte Data = 0x0;

    /// <summary>HEADERS frame (0x1).</summary>
    public const byte Headers = 0x1;

    /// <summary>PRIORITY frame (0x2).</summary>
    public const byte Priority = 0x2;

    /// <summary>RST_STREAM frame (0x3).</summary>
    public const byte RstStream = 0x3;

    /// <summary>SETTINGS frame (0x4).</summary>
    public const byte Settings = 0x4;

    /// <summary>PUSH_PROMISE frame (0x5).</summary>
    public const byte PushPromise = 0x5;

    /// <summary>PING frame (0x6).</summary>
    public const byte Ping = 0x6;

    /// <summary>GOAWAY frame (0x7).</summary>
    public const byte Goaway = 0x7;

    /// <summary>WINDOW_UPDATE frame (0x8).</summary>
    public const byte WindowUpdate = 0x8;

    /// <summary>CONTINUATION frame (0x9).</summary>
    public const byte Continuation = 0x9;
}

/// <summary>Common HTTP/2 frame flag bit values (RFC 7540 §6).</summary>
/// <remarks><b>Thread safety:</b> static constants; safe for concurrent use.</remarks>
public static class Http2FrameFlags
{
    /// <summary>END_STREAM / ACK (0x01).</summary>
    public const byte EndStreamOrAck = 0x01;

    /// <summary>END_HEADERS (0x04).</summary>
    public const byte EndHeaders = 0x04;

    /// <summary>PADDED (0x08).</summary>
    public const byte Padded = 0x08;

    /// <summary>PRIORITY (0x20).</summary>
    public const byte Priority = 0x20;
}

#endregion
