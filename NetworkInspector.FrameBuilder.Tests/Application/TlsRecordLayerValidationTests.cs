// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests;

/// <summary>
/// Boundary and validation tests for <see cref="TlsRecordLayer"/> and
/// <see cref="DtlsRecordLayer"/> builder methods.
/// </summary>
internal sealed class TlsRecordLayerValidationTests
{
    #region TlsRecordLayer — BuildRecord

    /// <summary>A 65,535-byte body (the 16-bit record length maximum) builds a record of 5 header bytes plus the
    /// body.</summary>
    [Test]
    public async Task BuildRecordMaxBodyLengthSucceeds()
    {
        byte[] body = new byte[65535];
        TlsRecordLayer layer = TlsRecordLayer.BuildRecord(TlsContentType.ApplicationData, TlsRecordLayer.Tls12, body);
        await Assert.That(layer.HeaderSize).IsEqualTo(5 + 65535);
    }

    /// <summary>A 65,536-byte body (one above the 16-bit record length) throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task BuildRecordBodyExceedsUInt16Throws()
    {
        byte[] body = new byte[65536];
        await Assert.That(() => TlsRecordLayer.BuildRecord(TlsContentType.ApplicationData, TlsRecordLayer.Tls12, body))
            .Throws<ArgumentOutOfRangeException>();
    }

    #endregion

    #region TlsRecordLayer — BuildHandshakeMessage

    /// <summary>A body of 0xFFFFFF bytes (the 24-bit handshake length maximum) builds a message of 4 header bytes plus
    /// the body.</summary>
    [Test]
    public async Task BuildHandshakeMessageMaxBodyLengthSucceeds()
    {
        byte[] body = new byte[0x00FFFFFF];
        byte[] msg = TlsRecordLayer.BuildHandshakeMessage(0x01, body);
        await Assert.That(msg.Length).IsEqualTo(4 + 0x00FFFFFF);
    }

    /// <summary>A body of 0x1000000 bytes (one above the 24-bit handshake length) throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task BuildHandshakeMessageBodyExceeds24BitThrows()
    {
        byte[] body = new byte[0x01000000];
        await Assert.That(() => TlsRecordLayer.BuildHandshakeMessage(0x01, body)).Throws<ArgumentOutOfRangeException>();
    }

    #endregion

    #region TlsRecordLayer — BuildClientHelloBody cipher suites

    /// <summary>32,768 cipher suites (65,536 bytes, one above the 16-bit list length) throw
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task BuildClientHelloBodyTooManyCipherSuitesThrows()
    {
        byte[] random = new byte[32];
        ushort[] ciphers = new ushort[32768]; // 32768 × 2 = 65536 bytes > 65535
        await Assert.That(() => TlsRecordLayer.BuildClientHelloBody(
            TlsRecordLayer.Tls12, random, ReadOnlySpan<byte>.Empty,
            ciphers, [0], ReadOnlySpan<byte>.Empty)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>65,536 extension bytes in a ClientHello (one above the 16-bit extensions length) throw
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task BuildClientHelloBodyExtensionsTooLongThrows()
    {
        byte[] random = new byte[32];
        byte[] exts = new byte[65536];
        await Assert.That(() => TlsRecordLayer.BuildClientHelloBody(
            TlsRecordLayer.Tls12, random, ReadOnlySpan<byte>.Empty,
            [0x002F], [0], exts)).Throws<ArgumentOutOfRangeException>();
    }

    #endregion

    #region TlsRecordLayer — BuildServerHelloBody extensions

    /// <summary>65,536 extension bytes in a ServerHello (one above the 16-bit extensions length) throw
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task BuildServerHelloBodyExtensionsTooLongThrows()
    {
        byte[] random = new byte[32];
        byte[] exts = new byte[65536];
        await Assert.That(() => TlsRecordLayer.BuildServerHelloBody(
            TlsRecordLayer.Tls12, random, ReadOnlySpan<byte>.Empty,
            0x002F, 0, exts)).Throws<ArgumentOutOfRangeException>();
    }

    #endregion

    #region TlsRecordLayer — BuildExtension

    /// <summary>65,536 extension data bytes (one above the 16-bit extension length) throw
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task BuildExtensionDataTooLongThrows()
    {
        byte[] data = new byte[65536];
        await Assert.That(() => TlsRecordLayer.BuildExtension(0x0000, data)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>65,535 extension data bytes build an extension of 4 header bytes (type and length) plus the
    /// data.</summary>
    [Test]
    public async Task BuildExtensionMaxDataSucceeds()
    {
        byte[] data = new byte[65535];
        byte[] ext = TlsRecordLayer.BuildExtension(0x0010, data);
        await Assert.That(ext.Length).IsEqualTo(4 + 65535);
    }

    #endregion

    #region TlsRecordLayer — BuildAlpnExtensionBody

    /// <summary>A 256-character ALPN protocol name (one above its 8-bit length prefix) throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task BuildAlpnExtensionBodyProtocolNameTooLongThrows()
    {
        string longName = new('a', 256);
        await Assert.That(() => TlsRecordLayer.BuildAlpnExtensionBody(longName)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>A 255-character ALPN protocol name builds a 258-byte body: list length, name length and the
    /// name.</summary>
    [Test]
    public async Task BuildAlpnExtensionBodyMaxProtocolNameSucceeds()
    {
        string name255 = new('a', 255);
        byte[] body = TlsRecordLayer.BuildAlpnExtensionBody(name255);
        // 2-byte list length + 1-byte name length + 255-byte name = 258 bytes.
        await Assert.That(body.Length).IsEqualTo(258);
    }

    #endregion

    #region TlsRecordLayer — BuildSupportedVersionsExtensionBody

    /// <summary>128 versions (256 bytes, above the 8-bit list length) throw
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task BuildSupportedVersionsExtensionBodyTooManyVersionsThrows()
    {
        ushort[] versions = new ushort[128]; // 128 × 2 = 256 > 255
        await Assert.That(() => TlsRecordLayer.BuildSupportedVersionsExtensionBody(versions))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>127 versions (254 bytes, the largest even list the 8-bit length holds) build a body of 1 length byte
    /// plus 254.</summary>
    [Test]
    public async Task BuildSupportedVersionsExtensionBodyMaxVersionsSucceeds()
    {
        ushort[] versions = new ushort[127]; // 127 × 2 = 254 ≤ 255
        byte[] body = TlsRecordLayer.BuildSupportedVersionsExtensionBody(versions);
        await Assert.That(body.Length).IsEqualTo(1 + 254);
    }

    #endregion

    #region DtlsRecordLayer — BuildRecord

    /// <summary>A 65,535-byte body builds a DTLS record of 13 header bytes plus the body.</summary>
    [Test]
    public async Task DtlsBuildRecordMaxBodyLengthSucceeds()
    {
        byte[] body = new byte[65535];
        DtlsRecordLayer layer = DtlsRecordLayer.BuildRecord(
            TlsContentType.ApplicationData, DtlsRecordLayer.Dtls12, 0, 0, body);
        await Assert.That(layer.HeaderSize).IsEqualTo(13 + 65535);
    }

    /// <summary>A 65,536-byte DTLS body (one above the 16-bit record length) throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task DtlsBuildRecordBodyExceedsUInt16Throws()
    {
        byte[] body = new byte[65536];
        await Assert.That(() => DtlsRecordLayer.BuildRecord(
            TlsContentType.ApplicationData, DtlsRecordLayer.Dtls12, 0, 0, body)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>The largest 48-bit sequence number (0xFFFF_FFFF_FFFF) builds a one-byte-body record of 14
    /// bytes.</summary>
    [Test]
    public async Task DtlsBuildRecordMaxSequenceNumberSucceeds()
    {
        byte[] body = [0x01];
        DtlsRecordLayer layer = DtlsRecordLayer.BuildRecord(
            TlsContentType.ApplicationData, DtlsRecordLayer.Dtls12, 0, 0x0000_FFFF_FFFF_FFFFul, body);
        await Assert.That(layer.HeaderSize).IsEqualTo(14);
    }

    /// <summary>Sequence number 2^48 (one above the 48-bit field) throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task DtlsBuildRecordSequenceNumberExceeds48BitThrows()
    {
        byte[] body = [0x01];
        await Assert.That(() => DtlsRecordLayer.BuildRecord(
            TlsContentType.ApplicationData, DtlsRecordLayer.Dtls12, 0, 0x0001_0000_0000_0000ul, body))
                .Throws<ArgumentOutOfRangeException>();
    }

    #endregion

    #region DtlsRecordLayer — BuildHandshakeMessage

    /// <summary>A DTLS handshake body of 0x1000000 bytes (one above the 24-bit length) throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task DtlsBuildHandshakeMessageBodyExceeds24BitThrows()
    {
        byte[] body = new byte[0x01000000];
        await Assert.That(() => DtlsRecordLayer.BuildHandshakeMessage(0x01, 0, body))
            .Throws<ArgumentOutOfRangeException>();
    }

    #endregion

    #region Hello field bounds (RFC 8446 §4.1.2, §4.1.3)

    /// <summary>Builds a ClientHello body with the given vectors and empty extensions.</summary>
    /// <param name="sessionIdLength">Session ID length.</param>
    /// <param name="cipherCount">Number of cipher suites.</param>
    /// <param name="compressionCount">Number of compression methods.</param>
    /// <returns>The encoded body.</returns>
    private static byte[] _ClientHello(int sessionIdLength, int cipherCount, int compressionCount)
        => TlsRecordLayer.BuildClientHelloBody(
            TlsRecordLayer.Tls12, new byte[32], new byte[sessionIdLength], new ushort[cipherCount],
                new byte[compressionCount], []);

    /// <summary>The largest valid vectors build and their length prefixes carry the exact counts.</summary>
    [Test]
    public async Task ClientHelloAtItsVectorLimitsBuilds()
    {
        byte[] body = _ClientHello(32, 32_767, 255);

        await Assert.That(body[34]).IsEqualTo((byte)32);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(body.AsSpan(67, 2))).IsEqualTo((ushort)65_534);
        await Assert.That(body[67 + 2 + 65_534]).IsEqualTo((byte)255);
    }

    /// <summary>A vector one step outside its RFC range is rejected with its parameter named instead of
    /// wrapping.</summary>
    [Test]
    [Arguments(33, 1, 1, "sessionId")]
    [Arguments(0, 0, 1, "cipherSuites")]
    [Arguments(0, 1, 0, "compressionMethods")]
    [Arguments(0, 1, 256, "compressionMethods")]
    public async Task ClientHelloVectorOutsideItsRangeIsRejected(int sessionIdLength, int cipherCount,
        int compressionCount, string paramName)
    {
        ArgumentOutOfRangeException? error = await Assert.That(() => _ClientHello(sessionIdLength, cipherCount,
            compressionCount))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(error?.ParamName).IsEqualTo(paramName);
    }

    /// <summary>A ServerHello session ID echo is bounded like the ClientHello session ID.</summary>
    [Test]
    public async Task ServerHelloSessionIdOf32BuildsAnd33Fails()
    {
        byte[] body = TlsRecordLayer.BuildServerHelloBody(TlsRecordLayer.Tls12, new byte[32], new byte[32], 0x1301, 0,
            []);
        ArgumentOutOfRangeException? error = await Assert.That(
            static () => TlsRecordLayer.BuildServerHelloBody(TlsRecordLayer.Tls12, new byte[32], new byte[33], 0x1301,
                0, []))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(body[34]).IsEqualTo((byte)32);
        await Assert.That(error?.ParamName).IsEqualTo("sessionId");
    }

    #endregion

    #region SNI (RFC 6066 §3)

    /// <summary>A host name of 65530 characters builds a 65535-byte body; one more character fails.</summary>
    [Test]
    public async Task SniHostNameOf65530BuildsAnd65531Fails()
    {
        byte[] body = TlsRecordLayer.BuildSniExtensionBody(new string('a', 65_530));
        ArgumentOutOfRangeException? error = await Assert.That(static () => TlsRecordLayer.BuildSniExtensionBody(
            new string('a', 65_531)))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(body.Length).IsEqualTo(65_535);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(body)).IsEqualTo((ushort)65_533);
        await Assert.That(error?.ParamName).IsEqualTo("hostName");
    }

    /// <summary>A null, empty or non-ASCII host name is rejected instead of being written as an empty or '?'
    /// name.</summary>
    [Test]
    public async Task SniHostNameMustBeNonEmptyAscii()
    {
        ArgumentException? nullName = await Assert.That(static () => TlsRecordLayer.BuildSniExtensionBody(null!))
            .Throws<ArgumentNullException>();
        ArgumentException? empty = await Assert.That(static () => TlsRecordLayer.BuildSniExtensionBody(""))
            .Throws<ArgumentException>();
        ArgumentException? nonAscii = await Assert.That(static () => TlsRecordLayer.BuildSniExtensionBody("exämple.com"))
            .Throws<ArgumentException>();

        await Assert.That(nullName?.ParamName).IsEqualTo("hostName");
        await Assert.That(empty?.ParamName).IsEqualTo("hostName");
        await Assert.That(nonAscii?.Message).Contains("ASCII");
    }

    #endregion

    #region ALPN (RFC 7301 §3.1)

    /// <summary>A protocol list of 65533 bytes builds; one byte more fails instead of wrapping the list
    /// length.</summary>
    [Test]
    public async Task AlpnListOf65533BytesBuildsAnd65534Fails()
    {
        // 255 names of 1 + 255 bytes = 65,280, plus 1 + 252 = 65,533.
        string[] largest = [.. Enumerable.Repeat(new string('a', 255), 255), new string('b', 252)];
        string[] tooLarge = [.. Enumerable.Repeat(new string('a', 255), 255), new string('b', 253)];

        byte[] body = TlsRecordLayer.BuildAlpnExtensionBody(largest);
        ArgumentOutOfRangeException? error = await Assert.That(() => TlsRecordLayer.BuildAlpnExtensionBody(tooLarge))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(body.Length).IsEqualTo(65_535);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(body)).IsEqualTo((ushort)65_533);
        await Assert.That(error?.ParamName).IsEqualTo("protocols");
    }

    /// <summary>A null or empty list, a null or empty name and a non-ASCII name are rejected
    /// (ProtocolName&lt;1..2^8-1&gt;).</summary>
    [Test]
    public async Task AlpnRejectsNullEmptyAndNonAsciiNames()
    {
        await Assert.That(static () => TlsRecordLayer.BuildAlpnExtensionBody(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => TlsRecordLayer.BuildAlpnExtensionBody()).Throws<ArgumentException>();
        await Assert.That(static () => TlsRecordLayer.BuildAlpnExtensionBody("h2", null!))
            .Throws<ArgumentNullException>();
        await Assert.That(static () => TlsRecordLayer.BuildAlpnExtensionBody("")).Throws<ArgumentException>();
        await Assert.That(static () => TlsRecordLayer.BuildAlpnExtensionBody("hä")).Throws<ArgumentException>();
    }

    /// <summary>Two names keep their order and their own length octets.</summary>
    [Test]
    public async Task AlpnEncodesTwoNames()
    {
        byte[] body = TlsRecordLayer.BuildAlpnExtensionBody("h2", "http/1.1");

        await Assert.That(Convert.ToHexString(body)).IsEqualTo("000C02683208687474702F312E31");
    }

    #endregion

    #region supported_versions (RFC 8446 §4.2.1)

    /// <summary>A null or empty version list is rejected; one version builds.</summary>
    [Test]
    public async Task SupportedVersionsNeedsAtLeastOneVersion()
    {
        ArgumentOutOfRangeException? empty = await Assert.That(static () => TlsRecordLayer
            .BuildSupportedVersionsExtensionBody())
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => TlsRecordLayer.BuildSupportedVersionsExtensionBody(null!))
            .Throws<ArgumentNullException>();

        await Assert.That(empty?.ParamName).IsEqualTo("versions");
        await Assert.That(Convert.ToHexString(TlsRecordLayer.BuildSupportedVersionsExtensionBody(TlsRecordLayer.Tls13)))
            .IsEqualTo("020304");
    }

    #endregion

    #region Writer twins

    /// <summary>Each TLS and DTLS writer emits the bytes of its build twin; the extension writers add the extension
    /// header.</summary>
    [Test]
    public async Task WritersMatchTheirBuildTwins()
    {
        byte[] random = [.. Enumerable.Range(0, 32).Select(static i => (byte)i)];
        byte[] session = [1, 2, 3];
        ushort[] ciphers = [0x1301, 0x1302];
        byte[] extensions = TlsRecordLayer.BuildExtension(TlsExtensionType.ServerName, TlsRecordLayer
            .BuildSniExtensionBody("a.example"));
        TlsRecordLayer record = TlsRecordLayer.BuildRecord(TlsContentType.Handshake, TlsRecordLayer.Tls12, extensions);
        DtlsRecordLayer dtls = DtlsRecordLayer.BuildRecord(TlsContentType.Handshake, DtlsRecordLayer.Dtls12, 1,
            0x0102030405, extensions);

        await Assert.That(_Written(w => TlsRecordLayer.WriteRecord(w, TlsContentType.Handshake, TlsRecordLayer.Tls12,
            extensions)))
            .IsEqualTo(_Hex(record.HeaderSize, record.WriteHeader));
        await Assert.That(_Written(w => TlsRecordLayer.WriteHandshakeMessage(w, TlsHandshakeType.ClientHello,
            extensions)))
            .IsEqualTo(Convert.ToHexString(TlsRecordLayer.BuildHandshakeMessage(TlsHandshakeType.ClientHello,
                extensions)));
        await Assert.That(_Written(w => TlsRecordLayer.WriteClientHelloBody(w, TlsRecordLayer.Tls12, random, session,
            ciphers, [0], extensions)))
            .IsEqualTo(Convert.ToHexString(TlsRecordLayer.BuildClientHelloBody(TlsRecordLayer.Tls12, random, session,
                ciphers, [0], extensions)));
        await Assert.That(_Written(w => TlsRecordLayer.WriteServerHelloBody(w, TlsRecordLayer.Tls12, random, session,
            0x1301, 0, extensions)))
            .IsEqualTo(Convert.ToHexString(TlsRecordLayer.BuildServerHelloBody(TlsRecordLayer.Tls12, random, session,
                0x1301, 0, extensions)));
        await Assert.That(_Written(w => TlsRecordLayer.WriteExtension(w, TlsExtensionType.KeyShare, session)))
            .IsEqualTo(Convert.ToHexString(TlsRecordLayer.BuildExtension(TlsExtensionType.KeyShare, session)));
        await Assert.That(_Written(static w => TlsRecordLayer.WriteSniExtension(w, "a.example")))
            .IsEqualTo(Convert.ToHexString(TlsRecordLayer.BuildExtension(TlsExtensionType.ServerName, TlsRecordLayer
                .BuildSniExtensionBody("a.example"))));
        await Assert.That(_Written(static w => TlsRecordLayer.WriteAlpnExtension(w, "h2", "http/1.1")))
            .IsEqualTo(Convert.ToHexString(TlsRecordLayer.BuildExtension(TlsExtensionType.Alpn, TlsRecordLayer
                .BuildAlpnExtensionBody("h2", "http/1.1"))));
        await Assert.That(_Written(static w => TlsRecordLayer.WriteSupportedVersionsExtension(w, TlsRecordLayer.Tls13,
            TlsRecordLayer.Tls12)))
            .IsEqualTo(Convert.ToHexString(TlsRecordLayer.BuildExtension(
                TlsExtensionType.SupportedVersions, TlsRecordLayer.BuildSupportedVersionsExtensionBody(TlsRecordLayer
                    .Tls13, TlsRecordLayer.Tls12))));
        await Assert.That(_Written(w => DtlsRecordLayer.WriteRecord(w, TlsContentType.Handshake, DtlsRecordLayer.Dtls12,
            1, 0x0102030405, extensions)))
            .IsEqualTo(_Hex(dtls.HeaderSize, dtls.WriteHeader));
        await Assert.That(_Written(w => DtlsRecordLayer.WriteHandshakeMessage(w, TlsHandshakeType.ClientHello, 7,
            extensions)))
            .IsEqualTo(Convert.ToHexString(DtlsRecordLayer.BuildHandshakeMessage(TlsHandshakeType.ClientHello, 7,
                extensions)));
    }

    /// <summary>A rejected writer call names the bad argument and leaves the writer unchanged.</summary>
    [Test]
    public async Task RejectedWriterCallsWriteNothing()
    {
        ArrayBufferWriter<byte> writer = new();

        await Assert.That(() => TlsRecordLayer.WriteSniExtension(writer, "exämple")).Throws<ArgumentException>();
        await Assert.That(() => TlsRecordLayer.WriteAlpnExtension(writer)).Throws<ArgumentException>();
        await Assert.That(() => TlsRecordLayer.WriteSupportedVersionsExtension(writer))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => TlsRecordLayer.WriteClientHelloBody(writer, TlsRecordLayer.Tls12, new byte[32], [], [],
            [0], []))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => TlsRecordLayer.WriteServerHelloBody(writer, TlsRecordLayer.Tls12, new byte[31], [], 0,
            0, []))
            .Throws<ArgumentException>();
        await Assert.That(() => DtlsRecordLayer.WriteRecord(writer, 0, 0, 0, 0x0001_0000_0000_0000ul, []))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Copies a layer's header of <paramref name="size"/> bytes and returns it as hex.</summary>
    /// <param name="size">Header size of the layer.</param>
    /// <param name="write">The layer's <c>WriteHeader</c>.</param>
    /// <returns>The header as upper-case hex.</returns>
    private static string _Hex(int size, SpanAction write)
    {
        byte[] bytes = new byte[size];
        write(bytes);
        return Convert.ToHexString(bytes);
    }

    /// <summary>Writes into a span; the shape of a layer's <c>WriteHeader</c>.</summary>
    /// <param name="destination">Destination bytes.</param>
    private delegate void SpanAction(Span<byte> destination);

    /// <summary>Runs <paramref name="write"/> on a fresh writer and returns the written bytes as hex.</summary>
    /// <param name="write">Writer call under test.</param>
    /// <returns>The written bytes as upper-case hex.</returns>
    private static string _Written(Action<ArrayBufferWriter<byte>> write)
    {
        ArrayBufferWriter<byte> writer = new();
        write(writer);
        return Convert.ToHexString(writer.WrittenSpan);
    }

    #endregion
}
