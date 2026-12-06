// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Application;

using TlsStack = FB.StatelessStack<
    FB.TlsRecordLayer, FB.StatelessStack<FB.TcpLayer, FB.StatelessStack<FB.IPv4Layer,
        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>>;

/// <summary>
/// Proves the exact wire bytes of <see cref="TlsRecordLayer"/> records against the RFC 8446 §5.1 record layout and
/// the §4 / §4.1.2 handshake and ClientHello layout: an Alert record, a ClientHello with two cipher suites and an SNI
/// extension (RFC 6066 §3) inside a Handshake record, the largest record body (65535 bytes), and the composition into
/// Ethernet / IPv4 / TCP to port 443 with its length field.
/// </summary>
/// <remarks>
/// The expected records are written out field by field from the RFC layout. Length and vector rejections are proven
/// by <see cref="TlsRecordLayerValidationTests"/>.
/// </remarks>
internal sealed class TlsRecordLayerTests
{
    #region Fixtures

    /// <summary>ClientHello random: the bytes 0x00 to 0x1F.</summary>
    private static readonly byte[] _Random = [.. Enumerable.Range(0, 32).Select(static i => (byte)i)];

    /// <summary><see cref="_Random"/> as hex.</summary>
    private static readonly string _RandomHex = Convert.ToHexString(_Random);

    /// <summary>
    /// SNI extension for "a.io": type 0, data length 9, server_name_list length 7, name type host_name (0), name
    /// length 4, the name.
    /// </summary>
    private const string _SniExtensionHex = "0000" + "0009" + "0007" + "00" + "0004" + "612E696F";

    /// <summary>
    /// ClientHello body: legacy_version 0x0303, the random, an empty session id, cipher suites 0x1301 and 0xC02F, the
    /// null compression method, and the 13-byte extension block holding <see cref="_SniExtensionHex"/>: 58 bytes.
    /// </summary>
    private static readonly string _ClientHelloBodyHex =
        "0303" + _RandomHex + "00" + "0004" + "1301" + "C02F" + "01" + "00" + "000D" + _SniExtensionHex;

    /// <summary>
    /// The ClientHello in a Handshake record with record version TLS 1.0: content type 22, version 0x0301, record
    /// length
    /// 62, handshake type 1, handshake length 58, the body.
    /// </summary>
    private static readonly string _ClientHelloRecordHex = "16" + "0301" + "003E" + "01" + "00003A" + _ClientHelloBodyHex;

    /// <summary>Builds the ClientHello record of <see cref="_ClientHelloRecordHex"/> through the public
    /// builders.</summary>
    /// <returns>The record layer.</returns>
    private static TlsRecordLayer _ClientHelloRecord()
    {
        byte[] extension = TlsRecordLayer.BuildExtension(TlsExtensionType.ServerName, TlsRecordLayer
            .BuildSniExtensionBody("a.io"));
        byte[] body = TlsRecordLayer.BuildClientHelloBody(TlsRecordLayer.Tls12, _Random, [], [0x1301, 0xC02F], [0],
            extension);
        byte[] handshake = TlsRecordLayer.BuildHandshakeMessage(TlsHandshakeType.ClientHello, body);
        return TlsRecordLayer.BuildRecord(TlsContentType.Handshake, TlsRecordLayer.Tls10, handshake);
    }

    /// <summary>Writes the record of <paramref name="layer"/>.</summary>
    /// <param name="layer">Layer to write.</param>
    /// <returns>The record bytes.</returns>
    private static byte[] _Record(TlsRecordLayer layer)
    {
        byte[] record = new byte[layer.HeaderSize];
        layer.WriteHeader(record);
        return record;
    }

    #endregion

    #region Records

    /// <summary>A fatal handshake_failure Alert writes content type 21, version 0x0303, length 2, level 2, description
    /// 40.</summary>
    [Test]
    public async Task AlertRecordWritesHeaderAndBody()
    {
        byte[] record = _Record(TlsRecordLayer.BuildRecord(TlsContentType.Alert, TlsRecordLayer.Tls12, TlsRecordLayer
            .BuildAlertBody(2, 40)));

        await Assert.That(Convert.ToHexString(record)).IsEqualTo("15" + "0303" + "0002" + "02" + "28");
    }

    /// <summary>
    /// A ClientHello with two cipher suites and an SNI extension writes the record header, the handshake header with
    /// its
    /// 24-bit length, and every ClientHello vector with its length prefix: 67 bytes.
    /// </summary>
    [Test]
    public async Task ClientHelloRecordWritesEveryVector()
    {
        byte[] record = _Record(_ClientHelloRecord());

        await Assert.That(record.Length).IsEqualTo(67);
        await Assert.That(Convert.ToHexString(record)).IsEqualTo(_ClientHelloRecordHex);
    }

    /// <summary>The largest record body (65535 bytes) writes length 0xFFFF and the body unchanged.</summary>
    [Test]
    public async Task LargestRecordBodyWritesLength65535()
    {
        byte[] body = new byte[ushort.MaxValue];
        body.AsSpan().Fill(0x5A);

        byte[] record = _Record(TlsRecordLayer.BuildRecord(TlsContentType.ApplicationData, TlsRecordLayer.Tls12, body));

        await Assert.That(record.Length).IsEqualTo(5 + ushort.MaxValue);
        await Assert.That(Convert.ToHexString(record.AsSpan(0, 5))).IsEqualTo("17" + "0303" + "FFFF");
        await Assert.That(record.AsSpan(5).SequenceEqual(body)).IsTrue();
    }

    #endregion

    #region Composition

    /// <summary>
    /// Over Ethernet / IPv4 / TCP 49152 to 443 the frame carries IPv4 Protocol 6, a Total Length that counts the TCP
    /// header and the 67-byte record, the ports, and the record unchanged after the 20-byte TCP header.
    /// </summary>
    [Test]
    public async Task ComposesUnderTcpWithLengthField()
    {
        CreatedStack<TlsStack, NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(
                MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]), MacAddress.FromBytes([0x66, 0x77, 0x88,
                    0x99, 0xAA, 0xBB])))
            .Then(new IPv4Layer(IPv4Address.FromBytes([10, 0, 0, 1]), IPv4Address.FromBytes([10, 0, 0, 2])))
            .Then(new TcpLayer(49152, 443))
            .Then(_ClientHelloRecord())
            .CreateWithFixedValues();
        byte[] frame = new byte[stack.HeaderSize];

        (bool emitted, int written, BuildStatus status) = FrameTestHelpers.EmitOnce(in stack, [], frame);

        const int TcpOffset = WireSizes.Ethernet + WireSizes.IPv4;
        await Assert.That(emitted).IsTrue();
        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(written).IsEqualTo(TcpOffset + WireSizes.Tcp + 67);
        await Assert.That(frame[WireSizes.Ethernet + 9]).IsEqualTo((byte)6);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(WireSizes.Ethernet + 2, 2)))
            .IsEqualTo((ushort)(WireSizes.IPv4 + WireSizes.Tcp + 67));
        await Assert.That(Convert.ToHexString(frame.AsSpan(TcpOffset, 4))).IsEqualTo("C000" + "01BB");
        await Assert.That(Convert.ToHexString(frame.AsSpan(TcpOffset + WireSizes.Tcp))).IsEqualTo(
            _ClientHelloRecordHex);
    }

    #endregion
}
