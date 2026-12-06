// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests;

/// <summary>
/// Boundary and validation tests for <see cref="DnsLayer"/> builder methods.
/// </summary>
internal sealed class DnsLayerValidationTests
{
    #region Type constants

    /// <summary>The public type constants carry their IANA values into the QTYPE field of a query.</summary>
    [Test]
    [Arguments(DnsLayer.DnsType.A, (ushort)1)]
    [Arguments(DnsLayer.DnsType.Aaaa, (ushort)28)]
    public async Task BuildQueryWritesThePublicTypeConstantAsQtype(ushort qtype, ushort expectedWire)
    {
        DnsLayer layer = DnsLayer.BuildQuery(1, "a.com", qtype);
        byte[] message = new byte[layer.HeaderSize];

        layer.WriteHeader(message);

        // The question ends with QTYPE and QCLASS (IN), two bytes each.
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(message.Length - 4, 2))).IsEqualTo(
            expectedWire);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(message.Length - 2, 2))).IsEqualTo(
            DnsLayer.ClassIn);
    }

    #endregion

    #region BuildResponseSingleRR — RDATA length

    /// <summary>RDATA of 65,536 bytes (one above the 16-bit RDLENGTH field) throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task BuildResponseSingleRRRdataExceedsUInt16Throws()
    {
        byte[] rdata = new byte[65536];
        await Assert.That(() => DnsLayer.BuildResponseSingleRR(1, "example.com", 1, rdata, 300))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>RDATA of exactly 65,535 bytes (the RDLENGTH maximum) builds a response layer.</summary>
    [Test]
    public async Task BuildResponseSingleRRMaxRdataSucceeds()
    {
        byte[] rdata = new byte[65535];
        DnsLayer layer = DnsLayer.BuildResponseSingleRR(1, "a.com", 16, rdata, 0);
        await Assert.That(layer.HeaderSize).IsGreaterThan(0);
    }

    #endregion

    #region ToTcpPayload — message length

    /// <summary>
    /// A 65,536-byte message cannot carry the 16-bit TCP length prefix (RFC 1035 §4.2.2), so
    /// <see cref="DnsLayer.ToTcpPayload"/> throws <see cref="InvalidOperationException"/>.
    /// </summary>
    [Test]
    public async Task ToTcpPayloadMessageExceedsUInt16Throws()
    {
        // Build a layer directly with an oversized pre-built message.
        byte[] oversized = new byte[65536];
        DnsLayer layer = new(oversized);
        await Assert.That(() => layer.ToTcpPayload()).Throws<InvalidOperationException>();
    }

    #endregion

    #region BuildTxtRdata — chunk length

    /// <summary>A TXT character-string of 256 bytes (one above its 8-bit length prefix) throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task BuildTxtRdataStringExceeds255BytesThrows()
    {
        string s = new('a', 256);
        await Assert.That(() => DnsLayer.BuildTxtRdata(s)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>A 255-byte TXT character-string encodes as its length byte plus the 255 bytes (256 in total).</summary>
    [Test]
    public async Task BuildTxtRdataMaxStringSucceeds()
    {
        string s = new('a', 255);
        byte[] rdata = DnsLayer.BuildTxtRdata(s);
        // 1-byte length prefix + 255 bytes = 256
        await Assert.That(rdata.Length).IsEqualTo(256);
    }

    #endregion

    #region EncodeNamePointer — offset range

    /// <summary>A compression pointer offset of 0x4000 (one above the 14-bit field) throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task EncodeNamePointerOffsetExceeds0x3FFFThrows() =>
        await Assert.That(() => DnsLayer.EncodeNamePointer(0x4000)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Offset 0x3FFF encodes as a pointer with both top bits set and all 14 offset bits set.</summary>
    [Test]
    public async Task EncodeNamePointerMaxOffsetSucceeds()
    {
        byte[] ptr = DnsLayer.EncodeNamePointer(0x3FFF);
        // Top 2 bits of byte 0 must be set; lower 14 bits are 0x3FFF.
        await Assert.That((ptr[0] & 0xC0)).IsEqualTo(0xC0);
        await Assert.That(ptr[1]).IsEqualTo((byte)0xFF);
    }

    #endregion

    #region EncodeName — non-ASCII rejection

    /// <summary>A name with a non-ASCII character (<c>ä</c>) throws <see cref="ArgumentException"/> instead of encoding
    /// raw UTF-8.</summary>
    [Test]
    public async Task EncodeNameNonAsciiCharacterThrows() =>
        await Assert.That(() => DnsLayer.EncodeName("exämple.com")).Throws<ArgumentException>();

    /// <summary><c>example.com</c> encodes as two length-prefixed labels plus the root byte (13 bytes).</summary>
    [Test]
    public async Task EncodeNamePureAsciiSucceeds()
    {
        byte[] encoded = DnsLayer.EncodeName("example.com");
        // \x07example\x03com\x00 = 13 bytes
        await Assert.That(encoded.Length).IsEqualTo(13);
    }

    #endregion

    #region EncodeName — RFC 1035 name rules

    /// <summary>The root name, a trailing root dot and an ordinary name keep their wire bytes.</summary>
    [Test]
    [Arguments("", "00")]
    [Arguments(".", "00")]
    [Arguments("a", "016100")]
    [Arguments("example.com.", "076578616D706C6503636F6D00")]
    [Arguments("example.com", "076578616D706C6503636F6D00")]
    public async Task EncodeNameWritesLengthPrefixedLabels(string name, string expectedHex)
    {
        byte[] encoded = DnsLayer.EncodeName(name);

        await Assert.That(Convert.ToHexString(encoded)).IsEqualTo(expectedHex);
    }

    /// <summary>A null name is rejected instead of silently encoding the root.</summary>
    [Test]
    public async Task EncodeNameRejectsNull()
    {
        ArgumentNullException? error = await Assert.That(static () => DnsLayer.EncodeName(null!))
            .Throws<ArgumentNullException>();

        await Assert.That(error?.ParamName).IsEqualTo("name");
    }

    /// <summary>An empty label would write a 0x00 length octet that ends the name in its middle (RFC 1035
    /// §3.1).</summary>
    [Test]
    [Arguments("a..b")]
    [Arguments(".a")]
    [Arguments("a..")]
    public async Task EncodeNameRejectsEmptyLabels(string name)
    {
        ArgumentException? error = await Assert.That(() => DnsLayer.EncodeName(name)).Throws<ArgumentException>();

        await Assert.That(error?.ParamName).IsEqualTo("name");
        await Assert.That(error?.Message).Contains("empty labels");
    }

    /// <summary>A label of 63 octets builds and one of 64 fails (RFC 1035 §2.3.4).</summary>
    [Test]
    public async Task EncodeNameLabelOf63BuildsAnd64Fails()
    {
        byte[] encoded = DnsLayer.EncodeName(new string('a', 63) + ".com");

        await Assert.That(encoded[0]).IsEqualTo((byte)63);
        await Assert.That(() => DnsLayer.EncodeName(new string('a', 64) + ".com")).Throws<ArgumentException>();
    }

    /// <summary>A name of 255 wire octets builds and one of 256 fails (RFC 1035 §2.3.4).</summary>
    [Test]
    public async Task EncodeNameOf255OctetsBuildsAnd256Fails()
    {
        string three = string.Join('.', new string('a', 63), new string('b', 63), new string('c', 63));
        string longest = three + "." + new string('d', 61);
        string tooLong = three + "." + new string('d', 62);

        byte[] encoded = DnsLayer.EncodeName(longest);
        ArgumentException? error = await Assert.That(() => DnsLayer.EncodeName(tooLong)).Throws<ArgumentException>();

        await Assert.That(encoded.Length).IsEqualTo(255);
        await Assert.That(encoded[^1]).IsEqualTo((byte)0);
        await Assert.That(error?.Message).Contains("needs 256 octets");
    }

    /// <summary>The name rules apply to every name parameter, named in the exception.</summary>
    [Test]
    public async Task NameRulesNameTheFactoryParameter()
    {
        ArgumentException? query = await Assert.That(static () => DnsLayer.BuildQuery(1, "a..b", 1))
            .Throws<ArgumentException>();
        ArgumentException? response = await Assert.That(static () => DnsLayer.BuildResponseSingleRR(1, null!, 1, [], 0))
            .Throws<ArgumentNullException>();
        ArgumentException? mx = await Assert.That(static () => DnsLayer.BuildMxRdata(1, "a..b"))
            .Throws<ArgumentException>();
        ArgumentException? srv = await Assert.That(static () => DnsLayer.BuildSrvRdata(1, 2, 3, null!))
            .Throws<ArgumentNullException>();

        await Assert.That(query?.ParamName).IsEqualTo("queryName");
        await Assert.That(response?.ParamName).IsEqualTo("queryName");
        await Assert.That(mx?.ParamName).IsEqualTo("exchange");
        await Assert.That(srv?.ParamName).IsEqualTo("target");
    }

    #endregion

    #region BuildTxtRdata — null and RDATA length

    /// <summary>A null list or a null string is rejected with the list named.</summary>
    [Test]
    public async Task BuildTxtRdataRejectsNull()
    {
        ArgumentNullException? list = await Assert.That(static () => DnsLayer.BuildTxtRdata(null!))
            .Throws<ArgumentNullException>();
        ArgumentNullException? item = await Assert.That(static () => DnsLayer.BuildTxtRdata("a", null!))
            .Throws<ArgumentNullException>();

        await Assert.That(list?.ParamName).IsEqualTo("strings");
        await Assert.That(item?.ParamName).IsEqualTo("strings");
    }

    /// <summary>RDATA of 65535 bytes builds; one byte more fails instead of wrapping RDLENGTH (RFC 1035
    /// §3.2.1).</summary>
    [Test]
    public async Task BuildTxtRdataOf65535BytesBuildsAnd65536Fails()
    {
        // 255 strings of 1 + 255 bytes = 65,280, plus 1 + 254 = 65,535.
        string[] largest = [.. Enumerable.Repeat(new string('a', 255), 255), new string('b', 254)];
        string[] tooLarge = [.. Enumerable.Repeat(new string('a', 255), 255), new string('b', 255)];

        byte[] rdata = DnsLayer.BuildTxtRdata(largest);
        ArgumentOutOfRangeException? error = await Assert.That(() => DnsLayer.BuildTxtRdata(tooLarge))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(rdata.Length).IsEqualTo(65_535);
        await Assert.That(rdata[^255]).IsEqualTo((byte)254);
        await Assert.That(error?.ParamName).IsEqualTo("strings");
    }

    /// <summary>
    /// U+007F, the largest ASCII character, encodes as one octet; U+0080, the first character above it, is
    /// refused with the list named instead of being replaced by '?', and the writer twin writes nothing.
    /// </summary>
    [Test]
    public async Task BuildTxtRdataKeepsLargestAsciiAndRejectsFirstNonAscii()
    {
        ArrayBufferWriter<byte> writer = new();

        byte[] largest = DnsLayer.BuildTxtRdata("a\u007F");
        ArgumentException? build = await Assert.That(static () => DnsLayer.BuildTxtRdata("ok", "a\u0080"))
            .ThrowsExactly<ArgumentException>();
        ArgumentException? write = await Assert.That(() => DnsLayer.WriteTxtRdata(writer, "ä"))
            .ThrowsExactly<ArgumentException>();

        await Assert.That(Convert.ToHexString(largest)).IsEqualTo("02617F");
        await Assert.That(build?.ParamName).IsEqualTo("strings");
        await Assert.That(build?.Message).Contains("U+0080 at index 1");
        await Assert.That(write?.ParamName).IsEqualTo("strings");
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>An empty string list encodes empty RDATA; two strings each keep their own length octet.</summary>
    [Test]
    public async Task BuildTxtRdataEncodesZeroOneAndTwoStrings()
    {
        await Assert.That(DnsLayer.BuildTxtRdata().Length).IsEqualTo(0);
        await Assert.That(Convert.ToHexString(DnsLayer.BuildTxtRdata("ab", ""))).IsEqualTo("02616200");
    }

    #endregion

    #region Writer twins

    /// <summary>Each DNS writer emits the bytes of its build twin.</summary>
    [Test]
    public async Task WritersMatchTheirBuildTwins()
    {
        byte[] rdata = [192, 0, 2, 1];
        DnsLayer query = DnsLayer.BuildQuery(0x1234, "example.com", DnsLayer.DnsType.Aaaa, 0x0100);
        DnsLayer response = DnsLayer.BuildResponseSingleRR(0x1234, "example.com", DnsLayer.DnsType.A, rdata, 300);
        byte[] queryBytes = new byte[query.HeaderSize];
        byte[] responseBytes = new byte[response.HeaderSize];
        query.WriteHeader(queryBytes);
        response.WriteHeader(responseBytes);

        await Assert.That(_Written(w => DnsLayer.WriteQuery(w, 0x1234, "example.com", DnsLayer.DnsType.Aaaa))).IsEqualTo(Convert
            .ToHexString(queryBytes));
        await Assert.That(_Written(w => DnsLayer.WriteResponseSingleRR(w, 0x1234, "example.com", DnsLayer.DnsType.A, rdata, 300)))
            .IsEqualTo(Convert.ToHexString(responseBytes));
        await Assert.That(_Written(static w => DnsLayer.WriteName(w, "a.b."))).IsEqualTo(Convert.ToHexString(DnsLayer
            .EncodeName("a.b.")));
        await Assert.That(_Written(static w => DnsLayer.WriteNamePointer(w, 0x3FFF))).IsEqualTo(Convert.ToHexString(
            DnsLayer.EncodeNamePointer(0x3FFF)));
        await Assert.That(_Written(static w => DnsLayer.WriteMxRdata(w, 10, "mx.example")))
            .IsEqualTo(Convert.ToHexString(DnsLayer.BuildMxRdata(10, "mx.example")));
        await Assert.That(_Written(static w => DnsLayer.WriteSrvRdata(w, 1, 2, 3, "t.example")))
            .IsEqualTo(Convert.ToHexString(DnsLayer.BuildSrvRdata(1, 2, 3, "t.example")));
        await Assert.That(_Written(static w => DnsLayer.WriteTxtRdata(w, "v=spf1", "-all")))
            .IsEqualTo(Convert.ToHexString(DnsLayer.BuildTxtRdata("v=spf1", "-all")));
    }

    /// <summary>A rejected writer call leaves the writer unchanged.</summary>
    [Test]
    public async Task RejectedWriterCallsWriteNothing()
    {
        ArrayBufferWriter<byte> writer = new();
        byte[] tooLong = new byte[65536];

        await Assert.That(() => DnsLayer.WriteName(writer, "a..b")).Throws<ArgumentException>();
        await Assert.That(() => DnsLayer.WriteNamePointer(writer, 0x4000)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => DnsLayer.WriteResponseSingleRR(writer, 1, "a", 1, tooLong, 0))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => DnsLayer.WriteTxtRdata(writer, new string('a', 256)))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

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
