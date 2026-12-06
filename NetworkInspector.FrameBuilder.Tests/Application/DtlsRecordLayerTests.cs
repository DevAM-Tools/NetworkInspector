// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Application;

using DtlsStack = FB.StatelessStack<
    FB.DtlsRecordLayer, FB.StatelessStack<FB.UdpLayer, FB.StatelessStack<FB.IPv4Layer,
        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>>;

/// <summary>
/// Proves the exact wire bytes of <see cref="DtlsRecordLayer"/> records against the RFC 6347 §4.1 record layout and
/// the §4.2.2 handshake layout: a DTLS 1.2 Handshake record with an unfragmented handshake message, the largest epoch
/// and 48-bit sequence number, the largest record body (65535 bytes), and the composition into Ethernet / IPv4 / UDP
/// to port 4433 with its length fields.
/// </summary>
/// <remarks>
/// The expected records are written out field by field from the RFC layout. Length and sequence-number rejections
/// are proven by <see cref="TlsRecordLayerValidationTests"/>.
/// </remarks>
internal sealed class DtlsRecordLayerTests
{
    #region Fixtures

    /// <summary>
    /// Unfragmented ClientHello handshake message with message sequence 0 and the 2-byte body AA BB: type 1, length 2,
    /// message_seq 0, fragment_offset 0, fragment_length 2, the body.
    /// </summary>
    private const string _HandshakeHex = "01" + "000002" + "0000" + "000000" + "000002" + "AABB";

    /// <summary>
    /// The handshake in a DTLS 1.2 record of epoch 0 and sequence number 1: content type 22, version 0xFEFD, epoch,
    /// 48-bit sequence number, length 14, the handshake.
    /// </summary>
    private const string _RecordHex = "16" + "FEFD" + "0000" + "000000000001" + "000E" + _HandshakeHex;

    /// <summary>Builds the record of <see cref="_RecordHex"/> through the public builders.</summary>
    /// <returns>The record layer.</returns>
    private static DtlsRecordLayer _HandshakeRecord()
        => DtlsRecordLayer.BuildRecord(
            TlsContentType.Handshake,
            DtlsRecordLayer.Dtls12,
            epoch: 0,
            sequenceNumber48: 1,
            DtlsRecordLayer.BuildHandshakeMessage(TlsHandshakeType.ClientHello, msgSeq: 0, [0xAA, 0xBB]));

    /// <summary>Writes the record of <paramref name="layer"/>.</summary>
    /// <param name="layer">Layer to write.</param>
    /// <returns>The record bytes.</returns>
    private static byte[] _Record(DtlsRecordLayer layer)
    {
        byte[] record = new byte[layer.HeaderSize];
        layer.WriteHeader(record);
        return record;
    }

    #endregion

    #region Records

    /// <summary>
    /// A Handshake record writes the 13-byte record header and the 12-byte handshake header whose fragment length
    /// equals the body length: 27 bytes.
    /// </summary>
    [Test]
    public async Task HandshakeRecordWritesRecordAndHandshakeHeaders()
    {
        byte[] record = _Record(_HandshakeRecord());

        await Assert.That(record.Length).IsEqualTo(27);
        await Assert.That(Convert.ToHexString(record)).IsEqualTo(_RecordHex);
    }

    /// <summary>
    /// The largest epoch 0xFFFF and sequence number 0xFFFFFFFFFFFF fill bytes 3 to 10, with DTLS 1.0 as version.
    /// </summary>
    [Test]
    public async Task LargestEpochAndSequenceNumberFillTheirFields()
    {
        byte[] record = _Record(DtlsRecordLayer.BuildRecord(
            TlsContentType.ApplicationData, DtlsRecordLayer.Dtls10, epoch: ushort.MaxValue,
                sequenceNumber48: 0xFFFF_FFFF_FFFFul, [0x01]));

        await Assert.That(Convert.ToHexString(record)).IsEqualTo("17" + "FEFF" + "FFFF" + "FFFFFFFFFFFF" + "0001" + "01");
    }

    /// <summary>The largest record body (65535 bytes) writes length 0xFFFF and the body unchanged.</summary>
    [Test]
    public async Task LargestRecordBodyWritesLength65535()
    {
        byte[] body = new byte[ushort.MaxValue];
        body.AsSpan().Fill(0x5A);

        byte[] record = _Record(DtlsRecordLayer.BuildRecord(TlsContentType.ApplicationData, DtlsRecordLayer.Dtls12, 1,
            2, body));

        await Assert.That(record.Length).IsEqualTo(13 + ushort.MaxValue);
        await Assert.That(Convert.ToHexString(record.AsSpan(0, 13))).IsEqualTo("17" + "FEFD" + "0001" + "000000000002" + "FFFF");
        await Assert.That(record.AsSpan(13).SequenceEqual(body)).IsTrue();
    }

    #endregion

    #region Composition

    /// <summary>
    /// Over Ethernet / IPv4 / UDP 50000 to 4433 the frame carries IPv4 Protocol 17, a Total Length and a UDP Length
    /// that count the 27-byte record, the ports, and the record unchanged after the UDP header.
    /// </summary>
    [Test]
    public async Task ComposesUnderUdpWithLengthFields()
    {
        CreatedStack<DtlsStack, NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(
                MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]), MacAddress.FromBytes([0x66, 0x77, 0x88,
                    0x99, 0xAA, 0xBB])))
            .Then(new IPv4Layer(IPv4Address.FromBytes([10, 0, 0, 1]), IPv4Address.FromBytes([10, 0, 0, 2])))
            .Then(new UdpLayer(50000, 4433))
            .Then(_HandshakeRecord())
            .CreateWithFixedValues();
        byte[] frame = new byte[stack.HeaderSize];

        (bool emitted, int written, BuildStatus status) = FrameTestHelpers.EmitOnce(in stack, [], frame);

        const int UdpOffset = WireSizes.Ethernet + WireSizes.IPv4;
        await Assert.That(emitted).IsTrue();
        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(written).IsEqualTo(UdpOffset + WireSizes.Udp + 27);
        await Assert.That(frame[WireSizes.Ethernet + 9]).IsEqualTo((byte)17);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(WireSizes.Ethernet + 2, 2)))
            .IsEqualTo((ushort)(WireSizes.IPv4 + WireSizes.Udp + 27));
        await Assert.That(Convert.ToHexString(frame.AsSpan(UdpOffset, 6))).IsEqualTo("C350" + "1151" + "0023");
        await Assert.That(Convert.ToHexString(frame.AsSpan(UdpOffset + WireSizes.Udp))).IsEqualTo(_RecordHex);
    }

    #endregion
}
