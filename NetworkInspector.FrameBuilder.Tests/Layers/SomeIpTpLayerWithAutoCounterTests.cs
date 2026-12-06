// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

using AutoTpStack = FB.Stack<
    FB.SomeIpTpLayerWithAutoCounter, FB.StatelessStack<FB.UdpLayer, FB.StatelessStack<FB.IPv4Layer,
        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>>;

/// <summary>
/// Proves <see cref="SomeIpTpLayerWithAutoCounter"/>: the header of a typical and a fully specified construction with
/// the TP flag always set, the reserved Session ID 0 replaced by 1 at construction, at the wrap and in the state, the
/// TP offset word, and inside a session one Session ID per logical packet shared by all of its segments with chained
/// offsets and per-segment Length fields.
/// </summary>
/// <remarks>
/// The constructor has no rejecting guard; its one correcting guard (Session ID 0 becomes 1) is proven here. Runs in
/// the parallelism group of <see cref="StatefulFragmentationTests"/>, which groups the tests that segment through the
/// shared scratch buffer.
/// </remarks>
[NotInParallel(nameof(StatefulFragmentationTests))]
internal sealed class SomeIpTpLayerWithAutoCounterTests
{
    #region Fixtures

    /// <summary>Destination MAC of the carrier frames.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Source MAC of the carrier frames.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x66, 0x77, 0x88, 0x99, 0xAA, 0xBB]);

    /// <summary>Source address 10.0.0.1.</summary>
    private static readonly IPv4Address _SrcIp = IPv4Address.FromBytes([10, 0, 0, 1]);

    /// <summary>Destination address 10.0.0.2.</summary>
    private static readonly IPv4Address _DstIp = IPv4Address.FromBytes([10, 0, 0, 2]);

    /// <summary>Ethernet frame budget that splits a 3,000-byte payload into several SOME/IP-TP segments.</summary>
    private const int _MtuFrameBytes = 1500;

    /// <summary>Offset of the SOME/IP header in an Ethernet / IPv4 / UDP frame.</summary>
    private const int _SomeIpOffset = WireSizes.Ethernet + WireSizes.IPv4 + WireSizes.Udp;

    /// <summary>SOME/IP header plus the 4-byte TP word.</summary>
    private const int _TpHeaderBytes = WireSizes.SomeIp + 4;

    /// <summary>Initializes a fresh session state from <paramref name="layer"/> and writes one header with
    /// it.</summary>
    /// <param name="layer">Layer under test.</param>
    /// <returns>The 20 header bytes and the state after the write.</returns>
    private static (byte[] Header, SessionState State) _WriteFirst(SomeIpTpLayerWithAutoCounter layer)
    {
        SessionState state = default;
        layer.InitializeState(ref state);
        byte[] header = new byte[layer.HeaderSize];
        layer.WriteHeader(header, ref state);
        return (header, state);
    }

    /// <summary>Opens a session on Ethernet (MTU 1500) / IPv4 / UDP 30490 / the auto-counter TP layer.</summary>
    /// <param name="initialSessionId">Initial Session ID of the TP layer.</param>
    /// <returns>The open session; the caller disposes it.</returns>
    private static Session<AutoTpStack, NoTrailer, NoInterceptor> _OpenSession(ushort initialSessionId)
    {
        StatefulCreatedStack<AutoTpStack, NoTrailer, NoInterceptor> stack = StatefulFrameStack.CreateForSession(
            FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes))
                .Then(new IPv4Layer(_SrcIp, _DstIp))
                .Then(new UdpLayer(30490, 30490))
                .Then(new SomeIpTpLayerWithAutoCounter(serviceId: 0x1234, methodId: 0x0001,
                    initialSessionId: initialSessionId)));
        return stack.OpenSession();
    }

    /// <summary>Reads the Session ID of the SOME/IP header in a frame.</summary>
    /// <param name="frame">Ethernet / IPv4 / UDP / SOME/IP-TP frame.</param>
    /// <returns>The Session ID.</returns>
    private static ushort _ReadSessionId(byte[] frame)
        => BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(_SomeIpOffset + 10, 2));

    /// <summary>Reads the Length field of the SOME/IP header in a frame.</summary>
    /// <param name="frame">Ethernet / IPv4 / UDP / SOME/IP-TP frame.</param>
    /// <returns>Bytes from Client ID to the end of the segment.</returns>
    private static uint _ReadLength(byte[] frame)
        => BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(_SomeIpOffset + 4, 4));

    /// <summary>Reads the TP word of the SOME/IP-TP header in a frame.</summary>
    /// <param name="frame">Ethernet / IPv4 / UDP / SOME/IP-TP frame.</param>
    /// <returns>Offset in bytes in the upper 28 bits (a multiple of 16), More Segments flag in bit 0.</returns>
    private static uint _ReadTpWord(byte[] frame)
        => BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(_SomeIpOffset + WireSizes.SomeIp, 4));

    #endregion

    #region Header and counter

    /// <summary>
    /// A typical construction writes service, method, Length 0 (patched later), client 0, Session ID 1, versions 1,
    /// message type Request with the TP flag (0x20), return code 0 and a zero TP word, and advances the counter to 2.
    /// </summary>
    [Test]
    public async Task TypicalConstructionWritesRequestWithTpFlag()
    {
        (byte[] header, SessionState state) = _WriteFirst(new SomeIpTpLayerWithAutoCounter(serviceId: 0x1234,
            methodId: 0x0001));

        await Assert.That(header.Length).IsEqualTo(SomeIpTpLayerWithAutoCounter.HeaderBytes);
        await Assert.That(header.Length).IsEqualTo(20);
        await Assert.That(Convert.ToHexString(header)).IsEqualTo("12340001" + "00000000" + "00000001" + "01012000" + "00000000");
        await Assert.That(state.HasSomeIpAutoCounter).IsTrue();
        await Assert.That(state.SomeIpNextSessionId).IsEqualTo((ushort)2);
    }

    /// <summary>A fully specified Notification writes every field in place and ORs the TP flag into 0x02.</summary>
    [Test]
    public async Task FullConstructionWritesEveryField()
    {
        SomeIpTpLayerWithAutoCounter layer = new(
            serviceId: 0xABCD,
            methodId: 0x8001,
            initialSessionId: 0x0100,
            clientId: 0x0042,
            baseMessageType: SomeIpMessageType.Notification,
            returnCode: 0x01,
            interfaceVersion: 3,
            protocolVersion: 1);

        (byte[] header, _) = _WriteFirst(layer);

        await Assert.That(Convert.ToHexString(header)).IsEqualTo("ABCD8001" + "00000000" + "00420100" + "01032201" + "00000000");
    }

    /// <summary>The reserved Session ID 0 as initial value is replaced by 1.</summary>
    [Test]
    public async Task InitialSessionIdZeroBecomesOne()
    {
        (byte[] header, SessionState state) = _WriteFirst(new SomeIpTpLayerWithAutoCounter(1, 1, initialSessionId: 0));

        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(10, 2))).IsEqualTo((ushort)1);
        await Assert.That(state.SomeIpNextSessionId).IsEqualTo((ushort)2);
    }

    /// <summary>After 0xFFFF the counter skips the reserved 0 and continues at 1.</summary>
    [Test]
    public async Task CounterSkipsZeroOnWrap()
    {
        SomeIpTpLayerWithAutoCounter layer = new(1, 1, initialSessionId: ushort.MaxValue);
        (byte[] first, SessionState state) = _WriteFirst(layer);
        byte[] second = new byte[layer.HeaderSize];

        layer.WriteHeader(second, ref state);

        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(first.AsSpan(10, 2))).IsEqualTo(ushort.MaxValue);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(second.AsSpan(10, 2))).IsEqualTo((ushort)1);
        await Assert.That(state.SomeIpNextSessionId).IsEqualTo((ushort)2);
    }

    /// <summary>A state slot holding the reserved 0 writes Session ID 1 and advances to 2.</summary>
    [Test]
    public async Task ZeroInStateWritesOne()
    {
        SomeIpTpLayerWithAutoCounter layer = new(1, 1);
        SessionState state = default;
        layer.InitializeState(ref state);
        state.SomeIpNextSessionId = 0;
        byte[] header = new byte[layer.HeaderSize];

        layer.WriteHeader(header, ref state);

        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(10, 2))).IsEqualTo((ushort)1);
        await Assert.That(state.SomeIpNextSessionId).IsEqualTo((ushort)2);
    }

    /// <summary>The layer segments at the application level on 16-byte boundaries and always allows it.</summary>
    [Test]
    public async Task ReportsApplicationSegmentationOnSixteenByteBoundaries()
    {
        SomeIpTpLayerWithAutoCounter layer = new(1, 1);

        await Assert.That(layer.CanFragment).IsTrue();
        await Assert.That(layer.FragmentationKind).IsEqualTo(FragmentationKind.ApplicationSegmentation);
        await Assert.That(layer.FragmentAlignment).IsEqualTo(16);
    }

    /// <summary>
    /// The TP word holds the segment offset in its upper 28 bits (a multiple of 16) and the More Segments flag in bit
    /// 0:
    /// a single message, the first, a middle and the last segment.
    /// </summary>
    /// <param name="payloadOffset">Segment offset in bytes, a multiple of 16.</param>
    /// <param name="moreSegments">More Segments flag.</param>
    /// <param name="expectedHex">Expected TP word.</param>
    [Test]
    [Arguments(0, false, "00000000")]
    [Arguments(0, true, "00000001")]
    [Arguments(1392, true, "00000571")]
    [Arguments(2784, false, "00000AE0")]
    public async Task PatchFragmentHeaderWritesOffsetAndMoreFlag(int payloadOffset, bool moreSegments,
        string expectedHex)
    {
        SomeIpTpLayerWithAutoCounter layer = new(1, 1);
        (byte[] header, _) = _WriteFirst(layer);

        layer.PatchFragmentHeader(header, 0, header.Length, payloadOffset, moreSegments);

        await Assert.That(Convert.ToHexString(header.AsSpan(WireSizes.SomeIp, 4))).IsEqualTo(expectedHex);
    }

    #endregion

    #region Session composition

    /// <summary>
    /// Two small packets of a session are single messages: Session IDs 5 and 6, a zero TP word, and a Length of
    /// 8 header bytes, the TP word and the payload.
    /// </summary>
    [Test]
    public async Task SessionAdvancesSessionIdPerPacket()
    {
        using Session<AutoTpStack, NoTrailer, NoInterceptor> session = _OpenSession(initialSessionId: 5);

        (List<byte[]> first, BuildStatus firstStatus) = FrameTestHelpers.CollectPacketFrames(session, [1, 2, 3, 4],
            _MtuFrameBytes);
        (List<byte[]> second, _) = FrameTestHelpers.CollectPacketFrames(session, [5, 6], _MtuFrameBytes);

        await Assert.That(firstStatus).IsEqualTo(BuildStatus.Success);
        await Assert.That(first.Count).IsEqualTo(1);
        await Assert.That(first[0].Length).IsEqualTo(_SomeIpOffset + _TpHeaderBytes + 4);
        await Assert.That(_ReadSessionId(first[0])).IsEqualTo((ushort)5);
        await Assert.That(_ReadSessionId(second[0])).IsEqualTo((ushort)6);
        await Assert.That(_ReadTpWord(first[0])).IsEqualTo(0u);
        await Assert.That(_ReadLength(first[0])).IsEqualTo(8u + 4u + 4u);
        await Assert.That(_ReadLength(second[0])).IsEqualTo(8u + 4u + 2u);
        await Assert.That(first[0][_SomeIpOffset + 14]).IsEqualTo(SomeIpMessageType.RequestTp);
    }

    /// <summary>
    /// A 3,000-byte payload splits into segments that share Session ID 1; each segment's offset is the sum of the
    /// payload bytes before it, every segment but the last sets More Segments, each Length covers 8 header bytes, the
    /// TP word and that segment's payload, and the next packet carries Session ID 2.
    /// </summary>
    [Test]
    public async Task SegmentsOfOnePacketShareSessionIdAndChainOffsets()
    {
        using Session<AutoTpStack, NoTrailer, NoInterceptor> session = _OpenSession(initialSessionId: 1);

        (List<byte[]> segments, BuildStatus status) = FrameTestHelpers.CollectPacketFrames(session, new byte[3000],
            _MtuFrameBytes);
        (List<byte[]> next, _) = FrameTestHelpers.CollectPacketFrames(session, [1], _MtuFrameBytes);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(segments.Count).IsGreaterThan(1);
        int expectedOffset = 0;
        for (int i = 0; i < segments.Count; i++)
        {
            int segmentPayload = segments[i].Length - _SomeIpOffset - _TpHeaderBytes;
            uint tpWord = _ReadTpWord(segments[i]);
            uint expectedMore = i < segments.Count - 1
                ? 1u
                : 0u;

            await Assert.That(_ReadSessionId(segments[i])).IsEqualTo((ushort)1).Because(Invariant($"segment {i}"));
            await Assert.That(tpWord & ~0xFu).IsEqualTo((uint)expectedOffset).Because(Invariant($"segment {i} offset"));
            await Assert.That(tpWord & 1u).IsEqualTo(expectedMore).Because(Invariant($"segment {i} More Segments"));
            await Assert.That(_ReadLength(segments[i])).IsEqualTo((uint)(8 + 4 + segmentPayload)).Because(Invariant(
                $"segment {i} Length"));
            expectedOffset += segmentPayload;
        }

        await Assert.That(expectedOffset).IsEqualTo(3000);
        await Assert.That(_ReadSessionId(next[0])).IsEqualTo((ushort)2);
    }

    #endregion
}
