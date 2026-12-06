// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// TLS record layer for the <see cref="FrameStack"/> API.
/// Produces a complete TLS record (5-byte header + body).
/// </summary>
/// <remarks>
/// <para>TLS record wire format (RFC 5246 §6.2 / RFC 8446 §5.1):</para>
/// <code>
/// Byte  0:   Content type
/// Bytes 1-2: Protocol version (big-endian)
/// Bytes 3-4: Length (big-endian, counts body bytes only)
/// Bytes 5+:  Body
/// </code>
/// <para>Use <see cref="BuildRecord"/> to create instances, or the static handshake helpers
/// (<see cref="BuildHandshakeMessage"/>, <see cref="BuildClientHelloBody"/>, etc.)
/// to construct the body bytes before passing them to <see cref="BuildRecord"/>.</para>
/// <para>
/// Each <c>Build…</c> helper has a <c>Write…</c> twin that appends the same bytes to an
/// <see cref="IBufferWriter{T}"/> and allocates nothing; the <c>Build…</c> helper validates, sizes and fills exactly
/// one
/// returned array. Compose a message without allocations by writing the inner parts into a reused writer and passing
/// its written span to the next <c>Write…</c> call. Every helper validates all of its input before it reserves or
/// advances writer space, so a rejected call leaves the writer unchanged.
/// </para>
/// <para><b>Capabilities:</b></para>
/// <list type="bullet">
///   <item><see cref="IPayloadLayer"/> — pure payload carrier.</item>
///   <item><see cref="IPseudoHeaderIndependent"/> — not an IP transport; no pseudo-header concerns.</item>
/// </list>
/// <para><b>Thread safety:</b> immutable value type; safe for concurrent use after construction. The static helpers
/// keep no state; a writer passed to them must not be shared across threads without caller synchronization.</para>
/// </remarks>
public readonly struct TlsRecordLayer : IFixPhaseParticipant, IStatelessLayer, IPayloadLayer, IPseudoHeaderIndependent
{
    #region Record

    /// <summary>Caller-supplied or builder-owned record bytes (header and body).</summary>
    private readonly ReadOnlyMemory<byte> _Record;

    /// <summary>Creates a <see cref="TlsRecordLayer"/> from pre-built record bytes.</summary>
    /// <param name="record">Complete TLS record; referenced, not copied.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TlsRecordLayer(ReadOnlyMemory<byte> record)
    {
        _Record = record;
    }

    /// <summary>TLS 1.0 version code.</summary>
    public const ushort Tls10 = 0x0301;

    /// <summary>TLS 1.2 version code.</summary>
    public const ushort Tls12 = 0x0303;

    /// <summary>TLS 1.3 version code.</summary>
    public const ushort Tls13 = 0x0304;

    /// <summary>
    /// Builds a TLS record (5-byte header + body).
    /// </summary>
    /// <param name="contentType">Record content type (see <see cref="TlsContentType"/>).</param>
    /// <param name="version">TLS version (e.g. <see cref="Tls12"/>).</param>
    /// <param name="body">Record body bytes.</param>
    /// <returns>A layer that owns the one array holding the record.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="body"/> length exceeds the 16-bit TLS record length field (65535 bytes).
    /// </exception>
    public static TlsRecordLayer BuildRecord(byte contentType, ushort version, ReadOnlySpan<byte> body)
    {
        byte[] rec = new byte[_RecordLength(body)];
        _WriteRecord(rec, contentType, version, body);
        return new TlsRecordLayer(rec);
    }

    /// <summary>Appends a TLS record (5-byte header + body) to <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination; advanced by the record length.</param>
    /// <param name="contentType">Record content type (see <see cref="TlsContentType"/>).</param>
    /// <param name="version">TLS version (e.g. <see cref="Tls12"/>).</param>
    /// <param name="body">Record body bytes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="body"/> exceeds 65535 bytes.</exception>
    /// <example>
    /// <code>
    /// ArrayBufferWriter&lt;byte&gt; hello = new();
    /// TlsRecordLayer.WriteHandshakeMessage(hello, TlsHandshakeType.ClientHello, clientHelloBody);
    /// TlsRecordLayer.WriteRecord(output, TlsContentType.Handshake, TlsRecordLayer.Tls12, hello.WrittenSpan);
    /// </code>
    /// </example>
    public static void WriteRecord(IBufferWriter<byte> writer, byte contentType, ushort version,
        ReadOnlySpan<byte> body)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _RecordLength(body);
        _WriteRecord(writer.GetSpan(length), contentType, version, body);
        writer.Advance(length);
    }

    /// <summary>Validates a record body and returns the record length.</summary>
    /// <param name="body">Record body bytes.</param>
    /// <returns>5 + the body length.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="body"/> exceeds 65535 bytes.</exception>
    private static int _RecordLength(ReadOnlySpan<byte> body)
    {
        // RFC 8446 §5.1: the 16-bit length field counts the body; a larger body would wrap it.
        if (body.Length > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(body), body.Length,
                "TLS record body must not exceed 65535 bytes.");
        }

        return 5 + body.Length;
    }

    /// <summary>Writes a validated record into <paramref name="dst"/>.</summary>
    /// <param name="dst">At least <see cref="_RecordLength"/> bytes.</param>
    /// <param name="contentType">Record content type.</param>
    /// <param name="version">TLS version.</param>
    /// <param name="body">Body that <see cref="_RecordLength"/> accepted.</param>
    private static void _WriteRecord(Span<byte> dst, byte contentType, ushort version, ReadOnlySpan<byte> body)
    {
        dst[0] = contentType;
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(1, 2), version);
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(3, 2), (ushort)body.Length);
        body.CopyTo(dst[5..]);
    }

    #endregion

    #region Handshake message

    /// <summary>
    /// Wraps a handshake message body in a 4-byte handshake header (type + 3-byte length).
    /// </summary>
    /// <param name="type">Handshake type (see <see cref="TlsHandshakeType"/>).</param>
    /// <param name="body">Handshake message body.</param>
    /// <returns>The header and body in one array.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="body"/> length exceeds the 24-bit handshake length field (16777215 bytes).
    /// </exception>
    public static byte[] BuildHandshakeMessage(byte type, ReadOnlySpan<byte> body)
    {
        byte[] msg = new byte[_HandshakeLength(body)];
        _WriteHandshake(msg, type, body);
        return msg;
    }

    /// <summary>Appends a handshake header (type + 3-byte length) and <paramref name="body"/> to
    /// <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination; advanced by 4 + the body length.</param>
    /// <param name="type">Handshake type (see <see cref="TlsHandshakeType"/>).</param>
    /// <param name="body">Handshake message body.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="body"/> exceeds 16777215 bytes.</exception>
    public static void WriteHandshakeMessage(IBufferWriter<byte> writer, byte type, ReadOnlySpan<byte> body)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _HandshakeLength(body);
        _WriteHandshake(writer.GetSpan(length), type, body);
        writer.Advance(length);
    }

    /// <summary>Validates a handshake body and returns the message length.</summary>
    /// <param name="body">Handshake message body.</param>
    /// <returns>4 + the body length.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="body"/> exceeds 16777215 bytes.</exception>
    private static int _HandshakeLength(ReadOnlySpan<byte> body)
    {
        // RFC 8446 §4: uint24 length.
        if (body.Length > 0x00FFFFFF)
        {
            throw new ArgumentOutOfRangeException(nameof(body), body.Length,
                "TLS handshake message body must not exceed 16777215 bytes.");
        }

        return 4 + body.Length;
    }

    /// <summary>Writes a validated handshake message into <paramref name="dst"/>.</summary>
    /// <param name="dst">At least <see cref="_HandshakeLength"/> bytes.</param>
    /// <param name="type">Handshake type.</param>
    /// <param name="body">Body that <see cref="_HandshakeLength"/> accepted.</param>
    private static void _WriteHandshake(Span<byte> dst, byte type, ReadOnlySpan<byte> body)
    {
        dst[0] = type;
        dst[1] = (byte)((body.Length >> 16) & 0xFF);
        dst[2] = (byte)((body.Length >> 8) & 0xFF);
        dst[3] = (byte)(body.Length & 0xFF);
        body.CopyTo(dst[4..]);
    }

    #endregion

    #region ClientHello

    /// <summary>
    /// Builds a minimal TLS ClientHello body (RFC 5246 §7.4.1.2 / RFC 8446 §4.1.2).
    /// </summary>
    /// <param name="legacyVersion">Value of the RFC 8446 <c>legacy_version</c> field (typically TLS 1.2 =
    /// 0x0303).</param>
    /// <param name="random32">32-byte random field.</param>
    /// <param name="sessionId">Session ID (0..32 bytes).</param>
    /// <param name="cipherSuites">Cipher suite values to advertise (1..32767 entries).</param>
    /// <param name="compressionMethods">Compression methods (1..255 entries, normally [0] = null).</param>
    /// <param name="extensionsConcatenated">Concatenated, pre-encoded extension bytes (at most 65535).</param>
    /// <returns>The body in one array.</returns>
    /// <exception cref="ArgumentException"><paramref name="random32"/> is not 32 bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A length or count is outside the RFC 8446 §4.1.2
    /// range.</exception>
    public static byte[] BuildClientHelloBody(
        ushort legacyVersion,
        ReadOnlySpan<byte> random32,
        ReadOnlySpan<byte> sessionId,
        ReadOnlySpan<ushort> cipherSuites,
        ReadOnlySpan<byte> compressionMethods,
        ReadOnlySpan<byte> extensionsConcatenated)
    {
        byte[] body = new byte[_ClientHelloLength(random32, sessionId, cipherSuites, compressionMethods,
            extensionsConcatenated)];
        _WriteClientHello(body, legacyVersion, random32, sessionId, cipherSuites, compressionMethods,
            extensionsConcatenated);
        return body;
    }

    /// <summary>Appends a ClientHello body (RFC 8446 §4.1.2) to <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination; advanced by the body length.</param>
    /// <param name="legacyVersion">Value of the RFC 8446 <c>legacy_version</c> field (typically TLS 1.2 =
    /// 0x0303).</param>
    /// <param name="random32">32-byte random field.</param>
    /// <param name="sessionId">Session ID (0..32 bytes).</param>
    /// <param name="cipherSuites">Cipher suite values to advertise (1..32767 entries).</param>
    /// <param name="compressionMethods">Compression methods (1..255 entries, normally [0] = null).</param>
    /// <param name="extensionsConcatenated">Concatenated, pre-encoded extension bytes (at most 65535).</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="random32"/> is not 32 bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A length or count is outside the RFC 8446 §4.1.2
    /// range.</exception>
    public static void WriteClientHelloBody(
        IBufferWriter<byte> writer,
        ushort legacyVersion,
        ReadOnlySpan<byte> random32,
        ReadOnlySpan<byte> sessionId,
        ReadOnlySpan<ushort> cipherSuites,
        ReadOnlySpan<byte> compressionMethods,
        ReadOnlySpan<byte> extensionsConcatenated)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _ClientHelloLength(random32, sessionId, cipherSuites, compressionMethods, extensionsConcatenated);
        _WriteClientHello(
            writer.GetSpan(length), legacyVersion, random32, sessionId, cipherSuites, compressionMethods,
                extensionsConcatenated);
        writer.Advance(length);
    }

    /// <summary>Validates every ClientHello field against RFC 8446 §4.1.2 and returns the body length.</summary>
    /// <param name="random32">32-byte random field.</param>
    /// <param name="sessionId">Session ID.</param>
    /// <param name="cipherSuites">Cipher suites.</param>
    /// <param name="compressionMethods">Compression methods.</param>
    /// <param name="extensionsConcatenated">Extension block.</param>
    /// <returns>The ClientHello body length; at most about 131 KiB, so it never overflows.</returns>
    /// <exception cref="ArgumentException"><paramref name="random32"/> is not 32 bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A length or count is outside its RFC range.</exception>
    private static int _ClientHelloLength(
        ReadOnlySpan<byte> random32,
        ReadOnlySpan<byte> sessionId,
        ReadOnlySpan<ushort> cipherSuites,
        ReadOnlySpan<byte> compressionMethods,
        ReadOnlySpan<byte> extensionsConcatenated)
    {
        if (random32.Length != 32)
        {
            throw new ArgumentException("Random must be 32 bytes.", nameof(random32));
        }

        _CheckSessionId(sessionId);

        // RFC 8446 §4.1.2: cipher_suites<2..2^16-2> holds 1 to 32767 two-byte entries.
        if (cipherSuites.Length is < 1 or > 32767)
        {
            throw new ArgumentOutOfRangeException(nameof(cipherSuites), cipherSuites.Length,
                "Cipher suite list must hold 1 to 32767 entries (2 to 65534 bytes).");
        }

        // RFC 8446 §4.1.2: legacy_compression_methods<1..2^8-1>; a 1-byte length would wrap 256 to 0.
        if (compressionMethods.Length is < 1 or > byte.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(compressionMethods), compressionMethods.Length,
                "Compression method list must hold 1 to 255 entries.");
        }

        _CheckExtensionsBlock(extensionsConcatenated);
        return 2 + 32
            + 1 + sessionId.Length
            + 2 + (cipherSuites.Length * 2)
            + 1 + compressionMethods.Length
            + 2 + extensionsConcatenated.Length;
    }

    /// <summary>Writes a validated ClientHello body into <paramref name="dst"/>.</summary>
    /// <param name="dst">At least <see cref="_ClientHelloLength"/> bytes.</param>
    /// <param name="legacyVersion">Value of the RFC 8446 <c>legacy_version</c> field.</param>
    /// <param name="random32">32-byte random field.</param>
    /// <param name="sessionId">Validated session ID.</param>
    /// <param name="cipherSuites">Validated cipher suites.</param>
    /// <param name="compressionMethods">Validated compression methods.</param>
    /// <param name="extensionsConcatenated">Validated extension block.</param>
    private static void _WriteClientHello(
        Span<byte> dst,
        ushort legacyVersion,
        ReadOnlySpan<byte> random32,
        ReadOnlySpan<byte> sessionId,
        ReadOnlySpan<ushort> cipherSuites,
        ReadOnlySpan<byte> compressionMethods,
        ReadOnlySpan<byte> extensionsConcatenated)
    {
        // Version, random and session id: the same prefix as a ServerHello.
        int o = _WriteHelloPrefix(dst, legacyVersion, random32, sessionId);

        // Cipher suite vector: 2-byte byte length, then one big-endian code per suite.
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(o, 2), (ushort)(cipherSuites.Length * 2));
        o += 2;
        for (int i = 0; i < cipherSuites.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(o, 2), cipherSuites[i]);
            o += 2;
        }

        // Compression method vector and the extension block.
        dst[o++] = (byte)compressionMethods.Length;
        compressionMethods.CopyTo(dst.Slice(o, compressionMethods.Length));
        o += compressionMethods.Length;
        _WriteExtensionsBlock(dst[o..], extensionsConcatenated);
    }

    #endregion

    #region ServerHello

    /// <summary>
    /// Builds a minimal TLS ServerHello body (RFC 5246 §7.4.1.3).
    /// </summary>
    /// <param name="legacyVersion">Value of the RFC 8446 <c>legacy_version</c> field.</param>
    /// <param name="random32">32-byte random field.</param>
    /// <param name="sessionId">Session ID (0..32 bytes).</param>
    /// <param name="cipherSuite">Selected cipher suite code.</param>
    /// <param name="compressionMethod">Selected compression method (normally 0).</param>
    /// <param name="extensionsConcatenated">Concatenated, pre-encoded extension bytes (at most 65535).</param>
    /// <returns>The body in one array.</returns>
    /// <exception cref="ArgumentException"><paramref name="random32"/> is not 32 bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The session ID or the extension block is too long.</exception>
    public static byte[] BuildServerHelloBody(
        ushort legacyVersion,
        ReadOnlySpan<byte> random32,
        ReadOnlySpan<byte> sessionId,
        ushort cipherSuite,
        byte compressionMethod,
        ReadOnlySpan<byte> extensionsConcatenated)
    {
        byte[] body = new byte[_ServerHelloLength(random32, sessionId, extensionsConcatenated)];
        _WriteServerHello(body, legacyVersion, random32, sessionId, cipherSuite, compressionMethod,
            extensionsConcatenated);
        return body;
    }

    /// <summary>Appends a ServerHello body (RFC 8446 §4.1.3) to <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination; advanced by the body length.</param>
    /// <param name="legacyVersion">Value of the RFC 8446 <c>legacy_version</c> field.</param>
    /// <param name="random32">32-byte random field.</param>
    /// <param name="sessionId">Session ID (0..32 bytes).</param>
    /// <param name="cipherSuite">Selected cipher suite code.</param>
    /// <param name="compressionMethod">Selected compression method (normally 0).</param>
    /// <param name="extensionsConcatenated">Concatenated, pre-encoded extension bytes (at most 65535).</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="random32"/> is not 32 bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The session ID or the extension block is too long.</exception>
    public static void WriteServerHelloBody(
        IBufferWriter<byte> writer,
        ushort legacyVersion,
        ReadOnlySpan<byte> random32,
        ReadOnlySpan<byte> sessionId,
        ushort cipherSuite,
        byte compressionMethod,
        ReadOnlySpan<byte> extensionsConcatenated)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _ServerHelloLength(random32, sessionId, extensionsConcatenated);
        _WriteServerHello(
            writer.GetSpan(length), legacyVersion, random32, sessionId, cipherSuite, compressionMethod,
                extensionsConcatenated);
        writer.Advance(length);
    }

    /// <summary>Validates the ServerHello fields and returns the body length.</summary>
    /// <param name="random32">32-byte random field.</param>
    /// <param name="sessionId">Session ID.</param>
    /// <param name="extensionsConcatenated">Extension block.</param>
    /// <returns>The ServerHello body length.</returns>
    /// <exception cref="ArgumentException"><paramref name="random32"/> is not 32 bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The session ID or the extension block is too long.</exception>
    private static int _ServerHelloLength(
        ReadOnlySpan<byte> random32, ReadOnlySpan<byte> sessionId, ReadOnlySpan<byte> extensionsConcatenated)
    {
        if (random32.Length != 32)
        {
            throw new ArgumentException("Random must be 32 bytes.", nameof(random32));
        }

        _CheckSessionId(sessionId);
        _CheckExtensionsBlock(extensionsConcatenated);
        return 2 + 32 + 1 + sessionId.Length + 2 + 1 + 2 + extensionsConcatenated.Length;
    }

    /// <summary>Writes a validated ServerHello body into <paramref name="dst"/>.</summary>
    /// <param name="dst">At least <see cref="_ServerHelloLength"/> bytes.</param>
    /// <param name="legacyVersion">Value of the RFC 8446 <c>legacy_version</c> field.</param>
    /// <param name="random32">32-byte random field.</param>
    /// <param name="sessionId">Validated session ID.</param>
    /// <param name="cipherSuite">Selected cipher suite code.</param>
    /// <param name="compressionMethod">Selected compression method.</param>
    /// <param name="extensionsConcatenated">Validated extension block.</param>
    private static void _WriteServerHello(
        Span<byte> dst,
        ushort legacyVersion,
        ReadOnlySpan<byte> random32,
        ReadOnlySpan<byte> sessionId,
        ushort cipherSuite,
        byte compressionMethod,
        ReadOnlySpan<byte> extensionsConcatenated)
    {
        int o = _WriteHelloPrefix(dst, legacyVersion, random32, sessionId);
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(o, 2), cipherSuite);
        o += 2;
        dst[o++] = compressionMethod;
        _WriteExtensionsBlock(dst[o..], extensionsConcatenated);
    }

    #endregion

    #region Hello fields

    /// <summary>Rejects a session ID longer than the RFC 8446 §4.1.2 / §4.1.3 maximum of 32 bytes.</summary>
    /// <param name="sessionId">RFC 8446 <c>legacy_session_id</c> or its echo.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sessionId"/> exceeds 32 bytes.</exception>
    private static void _CheckSessionId(ReadOnlySpan<byte> sessionId)
    {
        // legacy_session_id<0..32>: a longer id would also break the 1-byte length prefix above 255.
        if (sessionId.Length > 32)
        {
            throw new ArgumentOutOfRangeException(nameof(sessionId), sessionId.Length,
                "TLS session ID must not exceed 32 bytes.");
        }
    }

    /// <summary>Rejects an extension block that its 16-bit length prefix cannot hold.</summary>
    /// <param name="extensionsConcatenated">Concatenated extensions.</param>
    /// <exception cref="ArgumentOutOfRangeException">The block exceeds 65535 bytes.</exception>
    private static void _CheckExtensionsBlock(ReadOnlySpan<byte> extensionsConcatenated)
    {
        if (extensionsConcatenated.Length > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(extensionsConcatenated), extensionsConcatenated.Length,
                "Extensions block must not exceed 65535 bytes.");
        }
    }

    /// <summary>Writes the version, the random and the length-prefixed session ID of a hello message.</summary>
    /// <param name="dst">Body destination.</param>
    /// <param name="legacyVersion">Value of the RFC 8446 <c>legacy_version</c> field.</param>
    /// <param name="random32">32-byte random field.</param>
    /// <param name="sessionId">Validated session ID.</param>
    /// <returns>The offset after the session ID.</returns>
    private static int _WriteHelloPrefix(
        Span<byte> dst, ushort legacyVersion, ReadOnlySpan<byte> random32, ReadOnlySpan<byte> sessionId)
    {
        BinaryPrimitives.WriteUInt16BigEndian(dst[..2], legacyVersion);
        random32.CopyTo(dst.Slice(2, 32));
        dst[34] = (byte)sessionId.Length;
        sessionId.CopyTo(dst.Slice(35, sessionId.Length));
        return 35 + sessionId.Length;
    }

    /// <summary>Writes the 2-byte length and the bytes of a validated extension block.</summary>
    /// <param name="dst">Destination starting at the length field.</param>
    /// <param name="extensionsConcatenated">Validated extension block.</param>
    private static void _WriteExtensionsBlock(Span<byte> dst, ReadOnlySpan<byte> extensionsConcatenated)
    {
        BinaryPrimitives.WriteUInt16BigEndian(dst[..2], (ushort)extensionsConcatenated.Length);
        extensionsConcatenated.CopyTo(dst[2..]);
    }

    #endregion

    #region Extensions

    /// <summary>Builds a TLS extension with a 4-byte type+length prefix.</summary>
    /// <param name="type">Extension type (see <see cref="TlsExtensionType"/>).</param>
    /// <param name="data">Extension data.</param>
    /// <returns>The prefix and data in one array.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="data"/> length exceeds 65535
    /// bytes.</exception>
    public static byte[] BuildExtension(ushort type, ReadOnlySpan<byte> data)
    {
        byte[] ext = new byte[_ExtensionLength(data)];
        _WriteExtension(ext, type, data);
        return ext;
    }

    /// <summary>Appends a TLS extension (type, 2-byte length, data) to <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination; advanced by 4 + the data length.</param>
    /// <param name="type">Extension type (see <see cref="TlsExtensionType"/>).</param>
    /// <param name="data">Extension data.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="data"/> exceeds 65535 bytes.</exception>
    public static void WriteExtension(IBufferWriter<byte> writer, ushort type, ReadOnlySpan<byte> data)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _ExtensionLength(data);
        _WriteExtension(writer.GetSpan(length), type, data);
        writer.Advance(length);
    }

    /// <summary>Validates extension data and returns the extension length.</summary>
    /// <param name="data">Extension data.</param>
    /// <returns>4 + the data length.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="data"/> exceeds 65535 bytes.</exception>
    private static int _ExtensionLength(ReadOnlySpan<byte> data)
    {
        // RFC 8446 §4.2: extension_data<0..2^16-1>.
        if (data.Length > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(data), data.Length,
                "TLS extension data must not exceed 65535 bytes.");
        }

        return 4 + data.Length;
    }

    /// <summary>Writes the type, the length and the validated data of one extension.</summary>
    /// <param name="dst">At least 4 + the data length bytes.</param>
    /// <param name="type">Extension type.</param>
    /// <param name="data">Data that <see cref="_ExtensionLength"/> accepted.</param>
    private static void _WriteExtension(Span<byte> dst, ushort type, ReadOnlySpan<byte> data)
    {
        _WriteExtensionHeader(dst, type, data.Length);
        data.CopyTo(dst[4..]);
    }

    /// <summary>Writes the 4-byte type and length prefix of an extension whose data length is known.</summary>
    /// <param name="dst">Destination of at least 4 bytes.</param>
    /// <param name="type">Extension type.</param>
    /// <param name="dataLength">Validated data length (0 to 65535).</param>
    private static void _WriteExtensionHeader(Span<byte> dst, ushort type, int dataLength)
    {
        BinaryPrimitives.WriteUInt16BigEndian(dst[..2], type);
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(2, 2), (ushort)dataLength);
    }

    #endregion

    #region Server name (SNI)

    /// <summary>Builds the body of an SNI extension (RFC 6066 §3) for one host name.</summary>
    /// <param name="hostName">Non-empty ASCII host name of at most 65530 characters.</param>
    /// <returns>The server_name_list in one array.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hostName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="hostName"/> is empty or contains a non-ASCII
    /// character.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="hostName"/> is longer than 65530 characters, so the extension data would exceed 65535 bytes.
    /// </exception>
    public static byte[] BuildSniExtensionBody(string hostName)
    {
        byte[] body = new byte[_SniBodyLength(hostName)];
        _WriteSniBody(body, hostName);
        return body;
    }

    /// <summary>Appends a complete server_name extension (type 0, RFC 6066 §3) for one host name.</summary>
    /// <param name="writer">Destination; advanced by 9 + the host name length.</param>
    /// <param name="hostName">Non-empty ASCII host name of at most 65530 characters.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="hostName"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="hostName"/> is empty or contains a non-ASCII
    /// character.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="hostName"/> is longer than 65530
    /// characters.</exception>
    /// <remarks>Writes the same bytes as <see cref="BuildExtension"/> of <see cref="BuildSniExtensionBody"/>.</remarks>
    public static void WriteSniExtension(IBufferWriter<byte> writer, string hostName)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int extBodyLen = _SniBodyLength(hostName);
        Span<byte> dst = writer.GetSpan(4 + extBodyLen);
        _WriteExtensionHeader(dst, TlsExtensionType.ServerName, extBodyLen);
        _WriteSniBody(dst[4..], hostName);
        writer.Advance(4 + extBodyLen);
    }

    /// <summary>Validates an SNI host name and returns the server_name_list length.</summary>
    /// <param name="hostName">Host name to check.</param>
    /// <returns>5 + the host name length.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hostName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="hostName"/> is empty or not ASCII.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="hostName"/> exceeds 65530 characters.</exception>
    private static int _SniBodyLength(string hostName)
    {
        // RFC 6066 §3: HostName<1..2^16-1> is ASCII. ASCII encoding would replace any other character with '?'.
        ArgumentException.ThrowIfNullOrEmpty(hostName);
        if (!Ascii.IsValid(hostName))
        {
            throw new ArgumentException("SNI host name must contain valid ASCII characters only.", nameof(hostName));
        }

        // The extension data (list length 2, type 1, name length 2, name) must fit its 16-bit length field.
        int nameLen = hostName.Length;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(nameLen, ushort.MaxValue - 5, nameof(hostName));
        return 5 + nameLen;
    }

    /// <summary>Writes the server_name_list for one validated ASCII host name.</summary>
    /// <param name="dst">At least 5 + the host name length bytes.</param>
    /// <param name="hostName">Host name that <see cref="_SniBodyLength"/> accepted.</param>
    private static void _WriteSniBody(Span<byte> dst, string hostName)
    {
        int nameLen = hostName.Length;
        BinaryPrimitives.WriteUInt16BigEndian(dst[..2], (ushort)(3 + nameLen));
        dst[2] = 0; // host_name(0)
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(3, 2), (ushort)nameLen);
        Encoding.ASCII.GetBytes(hostName, dst.Slice(5, nameLen));
    }

    #endregion

    #region ALPN

    /// <summary>Builds the body of an ALPN extension (RFC 7301 §3.1) for the given protocol list.</summary>
    /// <param name="protocols">One or more non-empty ASCII protocol names of at most 255 characters each.</param>
    /// <returns>The protocol_name_list in one array.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="protocols"/> or one of its names is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The list is empty, or a name is empty or contains a non-ASCII
    /// character.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when any protocol name exceeds 255 bytes (ALPN 1-byte length prefix), or the list exceeds 65533 bytes.
    /// </exception>
    public static byte[] BuildAlpnExtensionBody(params string[] protocols)
    {
        ArgumentNullException.ThrowIfNull(protocols);
        byte[] body = new byte[_AlpnBodyLength(protocols)];
        _WriteAlpnBody(body, protocols);
        return body;
    }

    /// <summary>Appends a complete application_layer_protocol_negotiation extension (type 16, RFC 7301 §3.1).</summary>
    /// <param name="writer">Destination; advanced by 6 + the encoded names.</param>
    /// <param name="protocols">One or more non-empty ASCII protocol names of at most 255 characters each.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or a name is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The list is empty, or a name is empty or contains a non-ASCII
    /// character.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A name exceeds 255 bytes, or the list exceeds 65533
    /// bytes.</exception>
    /// <remarks>Writes the same bytes as <see cref="BuildExtension"/> of
    /// <see cref="BuildAlpnExtensionBody"/>.</remarks>
    public static void WriteAlpnExtension(IBufferWriter<byte> writer, params ReadOnlySpan<string> protocols)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int bodyLen = _AlpnBodyLength(protocols);
        Span<byte> dst = writer.GetSpan(4 + bodyLen);
        _WriteExtensionHeader(dst, TlsExtensionType.Alpn, bodyLen);
        _WriteAlpnBody(dst[4..], protocols);
        writer.Advance(4 + bodyLen);
    }

    /// <summary>Validates an ALPN protocol list and returns the extension data length.</summary>
    /// <param name="protocols">Protocol names.</param>
    /// <returns>2 + the sum of (1 + name length).</returns>
    /// <exception cref="ArgumentNullException">A name is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The list is empty, or a name is empty or not ASCII.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A name exceeds 255 bytes, or the list exceeds 65533
    /// bytes.</exception>
    private static int _AlpnBodyLength(ReadOnlySpan<string> protocols)
    {
        // RFC 7301 §3.1: ProtocolName protocol_name_list<2..2^16-1> and opaque ProtocolName<1..2^8-1>.
        if (protocols.IsEmpty)
        {
            throw new ArgumentException("ALPN protocol list must hold at least one protocol name.", nameof(protocols));
        }

        int inner = 0;
        foreach (string p in protocols)
        {
            ArgumentException.ThrowIfNullOrEmpty(p, nameof(protocols));
            if (!Ascii.IsValid(p))
            {
                throw new ArgumentException("ALPN protocol name must contain valid ASCII characters only.", nameof(protocols));
            }

            if (p.Length > byte.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(protocols), p.Length,
                    "ALPN protocol name must not exceed 255 bytes.");
            }

            inner = checked(inner + 1 + p.Length);
        }

        // The list plus its own 2-byte length is the extension data, which its 16-bit length field must hold.
        if (inner > ushort.MaxValue - 2)
        {
            throw new ArgumentOutOfRangeException(nameof(protocols), inner,
                "ALPN protocol name list must not exceed 65533 bytes.");
        }

        return 2 + inner;
    }

    /// <summary>Writes the protocol_name_list for validated ASCII names.</summary>
    /// <param name="dst">At least <see cref="_AlpnBodyLength"/> bytes.</param>
    /// <param name="protocols">Names that <see cref="_AlpnBodyLength"/> accepted.</param>
    private static void _WriteAlpnBody(Span<byte> dst, ReadOnlySpan<string> protocols)
    {
        int o = 2;
        foreach (string p in protocols)
        {
            dst[o++] = (byte)p.Length;
            Encoding.ASCII.GetBytes(p, dst.Slice(o, p.Length));
            o += p.Length;
        }

        BinaryPrimitives.WriteUInt16BigEndian(dst[..2], (ushort)(o - 2));
    }

    #endregion

    #region Supported versions

    /// <summary>Builds a supported_versions extension body for ClientHello (RFC 8446 §4.2.1).</summary>
    /// <param name="versions">One to 127 version codes.</param>
    /// <returns>The 1-byte length and the versions in one array.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="versions"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the list is empty or too long to fit in the 1-byte length prefix (max 127 versions).
    /// </exception>
    public static byte[] BuildSupportedVersionsExtensionBody(params ushort[] versions)
    {
        ArgumentNullException.ThrowIfNull(versions);
        byte[] body = new byte[_SupportedVersionsBodyLength(versions)];
        _WriteSupportedVersionsBody(body, versions);
        return body;
    }

    /// <summary>Appends a complete supported_versions extension (type 43, RFC 8446 §4.2.1) for ClientHello.</summary>
    /// <param name="writer">Destination; advanced by 5 + 2 bytes per version.</param>
    /// <param name="versions">One to 127 version codes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The list is empty or holds more than 127 versions.</exception>
    /// <remarks>Writes the same bytes as <see cref="BuildExtension"/> of
    /// <see cref="BuildSupportedVersionsExtensionBody"/>.</remarks>
    public static void WriteSupportedVersionsExtension(IBufferWriter<byte> writer, params ReadOnlySpan<ushort> versions)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int bodyLen = _SupportedVersionsBodyLength(versions);
        Span<byte> dst = writer.GetSpan(4 + bodyLen);
        _WriteExtensionHeader(dst, TlsExtensionType.SupportedVersions, bodyLen);
        _WriteSupportedVersionsBody(dst[4..], versions);
        writer.Advance(4 + bodyLen);
    }

    /// <summary>Validates a ClientHello version list and returns the extension data length.</summary>
    /// <param name="versions">Version codes.</param>
    /// <returns>1 + 2 bytes per version.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The list is empty or holds more than 127 versions.</exception>
    private static int _SupportedVersionsBodyLength(ReadOnlySpan<ushort> versions)
    {
        // RFC 8446 §4.2.1: ProtocolVersion versions<2..254> holds 1 to 127 two-byte entries.
        if (versions.Length is < 1 or > 127)
        {
            throw new ArgumentOutOfRangeException(nameof(versions), versions.Length,
                "supported_versions list must hold 1 to 127 entries (2 to 254 bytes).");
        }

        return 1 + (versions.Length * 2);
    }

    /// <summary>Writes the 1-byte length and the validated version codes.</summary>
    /// <param name="dst">At least <see cref="_SupportedVersionsBodyLength"/> bytes.</param>
    /// <param name="versions">Versions that <see cref="_SupportedVersionsBodyLength"/> accepted.</param>
    private static void _WriteSupportedVersionsBody(Span<byte> dst, ReadOnlySpan<ushort> versions)
    {
        dst[0] = (byte)(versions.Length * 2);
        for (int i = 0; i < versions.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(1 + (2 * i), 2), versions[i]);
        }
    }

    #endregion

    #region Alert

    /// <summary>Builds a TLS Alert body (level + description per RFC 5246 §7.2).</summary>
    /// <param name="level">Alert level (1 = warning, 2 = fatal).</param>
    /// <param name="description">Alert description code.</param>
    /// <returns>The two alert bytes.</returns>
    public static byte[] BuildAlertBody(byte level, byte description) => [level, description];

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

#region Content, handshake and extension type codes

/// <summary>TLS/DTLS record content types (RFC 5246 §6.2 / RFC 8446 §5.1).</summary>
/// <remarks><b>Thread safety:</b> static constants; safe for concurrent use.</remarks>
public static class TlsContentType
{
    /// <summary>ChangeCipherSpec (20).</summary>
    public const byte ChangeCipherSpec = 20;

    /// <summary>Alert (21).</summary>
    public const byte Alert = 21;

    /// <summary>Handshake (22).</summary>
    public const byte Handshake = 22;

    /// <summary>ApplicationData (23).</summary>
    public const byte ApplicationData = 23;
}

/// <summary>TLS/DTLS handshake message types (RFC 5246 §7.4 / RFC 8446 §4).</summary>
/// <remarks><b>Thread safety:</b> static constants; safe for concurrent use.</remarks>
public static class TlsHandshakeType
{
    /// <summary>ClientHello (1).</summary>
    public const byte ClientHello = 1;

    /// <summary>ServerHello (2).</summary>
    public const byte ServerHello = 2;

    /// <summary>Certificate (11).</summary>
    public const byte Certificate = 11;

    /// <summary>ServerKeyExchange (12).</summary>
    public const byte ServerKeyExchange = 12;

    /// <summary>ServerHelloDone (14).</summary>
    public const byte ServerHelloDone = 14;

    /// <summary>Finished (20).</summary>
    public const byte Finished = 20;
}

/// <summary>Common TLS extension type identifiers (IANA TLS extension registry).</summary>
/// <remarks><b>Thread safety:</b> static constants; safe for concurrent use.</remarks>
public static class TlsExtensionType
{
    /// <summary>server_name (0).</summary>
    public const ushort ServerName = 0;

    /// <summary>supported_groups (10).</summary>
    public const ushort SupportedGroups = 10;

    /// <summary>signature_algorithms (13).</summary>
    public const ushort SignatureAlgorithms = 13;

    /// <summary>application_layer_protocol_negotiation (16).</summary>
    public const ushort Alpn = 16;

    /// <summary>supported_versions (43).</summary>
    public const ushort SupportedVersions = 43;

    /// <summary>key_share (51).</summary>
    public const ushort KeyShare = 51;
}

#endregion
