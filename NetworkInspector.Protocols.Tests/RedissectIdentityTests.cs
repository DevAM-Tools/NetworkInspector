// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Tests;

/// <summary>
/// Verifies that re-parsing an already parsed packet reproduces the first parse field-by-field, and
/// that the watermark inside the stateful protocols separates first parses from re-parses correctly.
/// <para>
/// There is no parse-mode parameter:
/// <see cref="Packet.TryParse(PacketId, Stack, Frame, in ParseOptions, out Packet?, out ParseFailure)"/>
/// is used throughout. The first parse of a packet id drives the stateful trackers, and every
/// later parse of that id replays what the first one recorded.
/// </para>
/// </summary>
internal sealed class RedissectIdentityTests
{
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x66, 0x77, 0x88, 0x99, 0xAA, 0xBB]);

    [Test]
    public async Task Udp_ReparseAfterFirstParse_ProducesIdenticalPacket()
    {
        byte[] frameData = _BuildUdpFrame(srcPort: 12345, dstPort: 53);
        using Stack stack = _BuildStack();
        Frame frame = _CreateFrame(stack, frameData, 0);

        Packet first = _ParseExpected(stack, frame, 0);
        Packet reparse = _ParseExpected(stack, frame, 0);

        await PacketFieldComparer.AssertFieldIdentical(stack, first, reparse);
    }

    [Test]
    public async Task TryGetEffectLayerKey_UdpHeaderSlice_PacksEthernetIpv4Offset()
    {
        using SettingsManager settingsManager = new();
        StackBuilder builder = new(settingsManager, new FrameInterfaceRegistry());
        LayerKeySliceProtocol proto = new();
        ProtocolId protoId = builder.RegisterProtocol(proto);
        using Stack stack = builder.Build();
        byte[] frameData = _BuildUdpFrame();
        Frame frame = _CreateFrame(stack, frameData, 0);
        _ = _ParseExpected(stack, frame, 0, protoId);

        await Assert.That(proto.UdpKey).IsEqualTo(34UL);
        await Assert.That(proto.Ipv4Key).IsEqualTo(14UL);
        await Assert.That(proto.UdpKey).IsNotEqualTo(proto.Ipv4Key);
    }

    [Test]
    public async Task Udp_Sequence_ReparseAfterFirstParse_AllIdentical()
    {
        using Stack stack = _BuildStack();

        for (int i = 0; i < 32; i++)
        {
            byte[] frameData = _BuildUdpFrame(srcPort: (ushort)(1000 + i), dstPort: 53);
            Frame frame = _CreateFrame(stack, frameData, i);
            Packet first = _ParseExpected(stack, frame, i);
            Packet reparse = _ParseExpected(stack, frame, i);
            await PacketFieldComparer.AssertFieldIdentical(stack, first, reparse);
        }
    }

    [Test]
    public async Task Udp_ReparseIdAboveWatermark_TakesFirstParsePath()
    {
        using Stack stack = _BuildStack();
        Frame frame0 = _CreateFrame(stack, _BuildUdpFrame(srcPort: 1000), 0);
        Frame frame1 = _CreateFrame(stack, _BuildUdpFrame(srcPort: 1001), 1);

        Packet first = _ParseExpected(stack, frame0, 0);
        Packet second = _ParseExpected(stack, frame1, 1);

        // Id 1 is above the watermark left by id 0, so it must take the first-parse path and draw a
        // fresh stream index from the tracker instead of replaying anything.
        await Assert.That(_ReadStreamIndex(stack, second)).IsEqualTo(_ReadStreamIndex(stack, first) + 1);
    }

    [Test]
    public async Task Udp_JumpInPacketId_ReturnsParseIdGap()
    {
        using Stack stack = _BuildStack();
        _ = _ParseExpected(stack, _CreateFrame(stack, _BuildUdpFrame(srcPort: 1000), 0), 0);

        ParseOptions options = new();
        bool jumped = Packet.TryParse(
            2,
            stack,
            _CreateFrame(stack, _BuildUdpFrame(srcPort: 2000), 2),
            in options,
            out _,
            out ParseFailure failure);

        await Assert.That(jumped).IsFalse();
        await Assert.That(failure).IsEqualTo(ParseFailure.ParseIdGap);
    }

    [Test]
    public async Task Udp_RepeatedFirstParseOfSameId_ReparseStillMatches()
    {
        using Stack stack = _BuildStack();
        byte[] frameData = _BuildUdpFrame();
        Frame frame = _CreateFrame(stack, frameData, 0);

        _ = _ParseExpected(stack, frame, 0);
        Packet second = _ParseExpected(stack, frame, 0);
        Packet third = _ParseExpected(stack, frame, 0);

        await PacketFieldComparer.AssertFieldIdentical(stack, second, third);
    }

    [Test]
    public async Task Udp_RecycledFirstParse_ThenReparse_Matches()
    {
        using Stack stack = _BuildStack();
        Frame frame0 = _CreateFrame(stack, _BuildUdpFrame(srcPort: 1000), 0);
        Frame frame1 = _CreateFrame(stack, _BuildUdpFrame(srcPort: 1001), 1);

        Packet recycled = _ParseExpected(stack, frame0, 0);
        ParseOptions options = new();
        bool recycledOk = Packet.TryParse(recycled, 1, stack, frame1, in options, out ParseFailure failure);
        await Assert.That(recycledOk).IsTrue();
        await Assert.That(failure).IsEqualTo(ParseFailure.None);

        Packet reparse = _ParseExpected(stack, frame1, 1);
        await PacketFieldComparer.AssertFieldIdentical(stack, recycled, reparse);
    }

    [Test]
    public async Task Udp_ConcurrentReparse_MatchesFirstParse()
    {
        const int count = 64;
        using Stack stack = _BuildStack();
        Frame[] frames = new Frame[count];
        Packet[] references = new Packet[count];

        for (int i = 0; i < count; i++)
        {
            byte[] frameData = _BuildUdpFrame(srcPort: (ushort)(2000 + i), dstPort: 53);
            frames[i] = _CreateFrame(stack, frameData, i);
            references[i] = _ParseExpected(stack, frames[i], i);
        }

        await Parallel.ForAsync(0, count, async (i, _) =>
        {
            Packet reparse = _ParseExpected(stack, frames[i], i);
            await PacketFieldComparer.AssertFieldIdentical(stack, references[i], reparse);
        });
    }

    /// <summary>
    /// The interleaving proof: while one thread keeps parsing new packet ids for the first time,
    /// several reader threads re-parse every id that has already been announced. Re-parses must stay
    /// field-identical even though first parses of higher ids are running concurrently.
    /// <para>
    /// The producer captures a field snapshot of each reference packet before announcing it. Readers
    /// compare against that snapshot rather than against the shared packet, because materializing a
    /// packet mutates it in place and several readers must not do that to the same instance.
    /// </para>
    /// </summary>
    [Test]
    public async Task Udp_ConcurrentReparse_DuringOngoingFirstParse_Identical()
    {
        const int count = 256;
        const int readers = 4;
        using Stack stack = _BuildStack();
        Frame[] frames = new Frame[count];
        PacketFieldComparer.PacketFieldSnapshot[] references = new PacketFieldComparer.PacketFieldSnapshot[count];

        for (int i = 0; i < count; i++)
        {
            frames[i] = _CreateFrame(stack, _BuildUdpFrame(srcPort: (ushort)(3000 + i), dstPort: 53), i);
        }

        // -1 = nothing announced yet. Written only by the producer, read by every reader.
        int announced = -1;

        Task producer = Task.Run(() =>
        {
            for (int i = 0; i < count; i++)
            {
                Packet first = _ParseExpected(stack, frames[i], i);
                references[i] = PacketFieldComparer.CaptureFields(first);
                Volatile.Write(ref announced, i);
            }
        });

        Task[] readerTasks = new Task[readers];
        for (int r = 0; r < readers; r++)
        {
            readerTasks[r] = Task.Run(async () =>
            {
                for (int i = 0; i < count; i++)
                {
                    SpinWait spin = default;
                    while (Volatile.Read(ref announced) < i)
                    {
                        spin.SpinOnce();
                    }

                    Packet reparse = _ParseExpected(stack, frames[i], i);
                    await PacketFieldComparer.AssertMatchesSnapshot(stack, references[i], reparse);
                }
            });
        }

        await producer;
        await Task.WhenAll(readerTasks);
    }

    /// <summary>
    /// A UDP re-parse whose first parse recorded no stream effect for the layer shows the stream as unknown and keeps
    /// the
    /// layer and its payload: no <c>udp.stream</c>, the named <c>udp.error.stream_unknown</c>, DNS above it decoded,
    /// and no
    /// packet error. Packet 0 was first parsed as TCP, and packet 1 moved the UDP watermark past it, so the UDP parse
    /// of
    /// packet 0 is a replay without a record.
    /// </summary>
    [Test]
    public async Task UdpReparseWithoutRecordedEffectShowsTheStreamAsUnknownAndKeepsThePayload()
    {
        using Stack stack = _BuildStack();
        byte[] tcpFrame = _BuildTcpFrame(new IPv4Address(0x0A000001), new IPv4Address(0x0A000002), 40000, 80, 1, 0,
            TcpFlags.Syn);
        byte[] dnsQuery = _BuildDnsTcpPdu(0x1234)[2..];
        _ = _ParseExpected(stack, _CreateFrame(stack, tcpFrame, 0), 0);
        _ = _ParseExpected(stack, _CreateFrame(stack, _BuildUdpFrame(srcPort: 12345, dstPort: 9), 1), 1);

        Packet reparse = _ParseExpected(stack, _CreateFrame(stack, _BuildUdpFrame(12345, 53, dnsQuery), 0), 0);

        await ProtocolTestHelper.AssertFieldNotPresent(stack, reparse, "udp.stream").ConfigureAwait(false);
        await ProtocolTestHelper.AssertStringFieldContains(stack, reparse, "udp.error.stream_unknown", "Stream index unknown")
            .ConfigureAwait(false);
        await ProtocolTestHelper.AssertProtocolPresent(stack, reparse, "dns").ConfigureAwait(false);
        await ProtocolTestHelper.AssertFieldNotPresent(stack, reparse, "packet.error").ConfigureAwait(false);
    }

    /// <summary>
    /// The TCP counterpart of <see cref="UdpReparseWithoutRecordedEffectShowsTheStreamAsUnknownAndKeepsThePayload"/>:
    /// the
    /// same unknown-stream field instead of a guessed <c>tcp.stream</c> 0, no analysis fields (there is no connection
    /// state),
    /// and the payload still reaches DNS through the stateless port dispatch.
    /// </summary>
    [Test]
    public async Task TcpReparseWithoutRecordedEffectShowsTheStreamAsUnknownAndKeepsThePayload()
    {
        using Stack stack = _BuildStack();
        IPv4Address client = new(0x0A000001);
        IPv4Address server = new(0x0A000002);
        byte[] dnsSegment = _BuildTcpFrame(client, server, 40000, 53, 1, 1, TcpFlags.Psh | TcpFlags.Ack,
            _BuildDnsTcpPdu(0x1234));
        _ = _ParseExpected(stack, _CreateFrame(stack, _BuildUdpFrame(srcPort: 12345, dstPort: 9), 0), 0);
        _ = _ParseExpected(stack, _CreateFrame(stack, _BuildTcpFrame(client, server, 40001, 80, 1, 0, TcpFlags.Syn), 1),
            1);

        Packet reparse = _ParseExpected(stack, _CreateFrame(stack, dnsSegment, 0), 0);

        await ProtocolTestHelper.AssertFieldNotPresent(stack, reparse, "tcp.stream").ConfigureAwait(false);
        await ProtocolTestHelper.AssertStringFieldContains(stack, reparse, "tcp.error.stream_unknown", "Stream index unknown")
            .ConfigureAwait(false);
        await ProtocolTestHelper.AssertFieldNotPresent(stack, reparse, "tcp.analysis.connection_state").ConfigureAwait(false);
        await ProtocolTestHelper.AssertProtocolPresent(stack, reparse, "dns").ConfigureAwait(false);
        await ProtocolTestHelper.AssertFieldNotPresent(stack, reparse, "packet.error").ConfigureAwait(false);
    }

    /// <summary>
    /// TCP and UDP without an enclosing IP layer show the same thing: the named <c>{proto}.error.no_ip</c> and no
    /// stream
    /// index, never a guessed stream 0. The transport is parsed as the first protocol of a frame cut behind IPv4.
    /// </summary>
    /// <param name="transport">The transport protocol name: <c>tcp</c> or <c>udp</c>.</param>
    [Test]
    [Arguments("tcp")]
    [Arguments("udp")]
    public async Task TransportWithoutIpLayerShowsNoStreamIndexButTheNamedError(string transport)
    {
        using Stack stack = _BuildStack();
        byte[] full = transport == "tcp"
            ? _BuildTcpFrame(new IPv4Address(0x0A000001), new IPv4Address(0x0A000002), 40000, 80, 1, 0, TcpFlags.Syn)
            : _BuildUdpFrame(srcPort: 12345, dstPort: 9);
        const int EthernetAndIpv4HeaderLength = 14 + 20;
        byte[] transportOnly = full[EthernetAndIpv4HeaderLength..];

        Packet packet = _ParseExpected(stack, _CreateFrame(stack, transportOnly, 0), 0, stack.GetProtocolId(transport));

        await ProtocolTestHelper.AssertFieldNotPresent(stack, packet, transport + ".stream").ConfigureAwait(false);
        await ProtocolTestHelper.AssertStringFieldContains(stack, packet, transport + ".error.no_ip", "No enclosing IPv4/IPv6 layer")
            .ConfigureAwait(false);
        await ProtocolTestHelper.AssertFieldNotPresent(stack, packet, transport + ".error.stream_unknown").ConfigureAwait(false);
    }

    [Test]
    public async Task Tcp_FractionalTimings_ReparseKeepsDoublePrecision()
    {
        using Stack stack = _BuildStack();

        IPv4Address client = new(0x0A000001);
        IPv4Address server = new(0x0A000002);
        const ushort clientPort = 52001;
        const ushort serverPort = 80;
        byte[][] frames =
        [
            _BuildTcpFrame(client, server, clientPort, serverPort, 1000, 0, TcpFlags.Syn),
            _BuildTcpFrame(server, client, serverPort, clientPort, 2000, 1001, TcpFlags.SynAck),
            _BuildTcpFrame(client, server, clientPort, serverPort, 1001, 2001, TcpFlags.Ack),
        ];

        // 15.001234 ms steps: the seconds are not representable as float, so a float-narrowed replay would differ.
        Timestamp _At(int index) => Timestamp.FromNanos(index * 15_001_234L);
        Packet[] firstParsed = new Packet[frames.Length];
        for (int i = 0; i < frames.Length; i++)
        {
            firstParsed[i] = _ParseExpected(stack, _CreateFrameAt(stack, frames[i], i, _At(i)), i);
        }

        for (int i = 0; i < frames.Length; i++)
        {
            Packet reparse = _ParseExpected(stack, _CreateFrameAt(stack, frames[i], i, _At(i)), i);
            await PacketFieldComparer.AssertFieldIdentical(stack, firstParsed[i], reparse);
        }
    }

    [Test]
    public async Task Tcp_HandshakeThenData_ReparseIdentical()
    {
        using Stack stack = _BuildStack();

        IPv4Address client = new(0x0A000001);
        IPv4Address server = new(0x0A000002);
        const ushort clientPort = 52000;
        const ushort serverPort = 80;
        uint cIsn = 1000;
        uint sIsn = 2000;

        byte[][] frames =
        [
            _BuildTcpFrame(client, server, clientPort, serverPort, cIsn, 0, TcpFlags.Syn),
            _BuildTcpFrame(server, client, serverPort, clientPort, sIsn, cIsn + 1, TcpFlags.SynAck),
            _BuildTcpFrame(client, server, clientPort, serverPort, cIsn + 1, sIsn + 1, TcpFlags.Ack),
            _BuildTcpFrame(
                client, server, clientPort, serverPort, cIsn + 1, sIsn + 1,
                TcpFlags.Psh | TcpFlags.Ack,
                [0x47, 0x45, 0x54, 0x20, 0x2F, 0x20, 0x48, 0x54, 0x54, 0x50, 0x2F, 0x31, 0x31, 0x0D, 0x0A, 0x0D, 0x0A]),
        ];

        Packet[] firstParsed = new Packet[frames.Length];
        for (int i = 0; i < frames.Length; i++)
        {
            Frame frame = _CreateFrame(stack, frames[i], i);
            firstParsed[i] = _ParseExpected(stack, frame, i);
        }

        for (int i = 0; i < frames.Length; i++)
        {
            Frame frame = _CreateFrame(stack, frames[i], i);
            Packet reparse = _ParseExpected(stack, frame, i);
            await PacketFieldComparer.AssertFieldIdentical(stack, firstParsed[i], reparse);
        }
    }

    [Test]
    public async Task Tcp_ReassembledDns_ReparseIdentical()
    {
        using Stack stack = _BuildStack();

        IPv4Address client = new(0x0A000001);
        IPv4Address server = new(0x0A000002);
        const ushort clientPort = 52000;
        const ushort serverPort = 53;
        uint cIsn = 7000;
        uint sIsn = 8000;

        byte[] pdu = _BuildDnsTcpPdu(0xDEAD);
        byte[][] frames =
        [
            _BuildTcpFrame(client, server, clientPort, serverPort, cIsn, 0, TcpFlags.Syn),
            _BuildTcpFrame(server, client, serverPort, clientPort, sIsn, cIsn + 1, TcpFlags.SynAck),
            _BuildTcpFrame(client, server, clientPort, serverPort, cIsn + 1, sIsn + 1, TcpFlags.Ack),
            _BuildTcpFrame(
                client, server, clientPort, serverPort, cIsn + 1, sIsn + 1,
                TcpFlags.Psh | TcpFlags.Ack,
                pdu.AsSpan(0, 8).ToArray()),
            _BuildTcpFrame(
                client, server, clientPort, serverPort, cIsn + 1 + 8, sIsn + 1,
                TcpFlags.Psh | TcpFlags.Ack,
                pdu.AsSpan(8).ToArray()),
        ];

        Packet[] firstParsed = new Packet[frames.Length];
        for (int i = 0; i < frames.Length; i++)
        {
            Frame frame = _CreateFrame(stack, frames[i], i);
            firstParsed[i] = _ParseExpected(stack, frame, i);
        }

        Packet completing = firstParsed[^1];
        await ProtocolTestHelper.AssertU64Field(stack, completing, "dns.id", 0xDEAD);

        for (int i = 0; i < frames.Length; i++)
        {
            Frame frame = _CreateFrame(stack, frames[i], i);
            Packet reparse = _ParseExpected(stack, frame, i);
            await PacketFieldComparer.AssertFieldIdentical(stack, firstParsed[i], reparse);
        }
    }

    /// <summary>
    /// Parses a frame the test expects to succeed. A false return means the fixture is broken.
    /// </summary>
    private static Packet _ParseExpected(Stack stack, Frame frame, int packetId, ProtocolId? firstProtocol = null)
    {
        ParseOptions options = new(firstProtocol: firstProtocol);
        PacketId id = packetId;
        if (!Packet.TryParse(id, stack, frame, in options, out Packet? packet, out ParseFailure failure)
            || packet is null)
        {
            throw new InvalidOperationException(failure.ToString());
        }

        return packet;
    }

    /// <summary>Reads the <c>udp.stream</c> index of a parsed packet.</summary>
    private static ulong _ReadStreamIndex(Stack stack, Packet packet)
    {
        FieldId streamFieldId = stack.GetFieldId("udp.stream")!.Value;
        if (!packet.TryGetFieldValue(streamFieldId, out FieldValue value, materialize: true)
            || !value.Data.TryGetAsU64(out ulong streamIndex))
        {
            return ulong.MaxValue;
        }

        return streamIndex;
    }

    private static byte[] _BuildDnsTcpPdu(ushort txId)
    {
        byte[] pdu = new byte[2 + 21];
        Span<byte> s = pdu;
        BinaryPrimitives.WriteUInt16BigEndian(s, 21);
        BinaryPrimitives.WriteUInt16BigEndian(s[2..], txId);
        s[4] = 0x01;
        s[5] = 0x00;
        BinaryPrimitives.WriteUInt16BigEndian(s[6..], 1);
        s[14] = 1;
        s[15] = (byte)'a';
        s[16] = 1;
        s[17] = (byte)'b';
        s[18] = 0;
        BinaryPrimitives.WriteUInt16BigEndian(s[19..], 1);
        BinaryPrimitives.WriteUInt16BigEndian(s[21..], 1);
        return pdu;
    }

    private static byte[] _BuildTcpFrame(
        IPv4Address srcIp, IPv4Address dstIp,
        ushort srcPort, ushort dstPort,
        uint seqNum, uint ackNum,
        byte flags,
        byte[]? payload = null)
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(srcIp, dstIp);
        TcpLayer tcp = new(srcPort, dstPort, seqNum: seqNum, ackNum: ackNum, flags: flags);
        return FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues()
            .EmitFrame(payload ?? []);
    }

    /// <summary>Builds an Ethernet + IPv4 + UDP frame.</summary>
    /// <param name="srcPort">UDP source port.</param>
    /// <param name="dstPort">UDP destination port.</param>
    /// <param name="payload">The datagram payload; eight fixed bytes when <see langword="null"/>.</param>
    private static byte[] _BuildUdpFrame(ushort srcPort = 12345, ushort dstPort = 53, byte[]? payload = null)
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xAC100164), new IPv4Address(0xAC100101));
        UdpLayer udp = new(srcPort, dstPort);
        byte[] bytes = payload ?? [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08];
        return FrameStack.Start(eth).Then(ip).Then(udp).CreateWithFixedValues().EmitFrame(bytes);
    }

    private static Stack _BuildStack()
    {
        StackBuilder builder = new(new SettingsManager(), new FrameInterfaceRegistry());
        ProtocolRegistration.RegisterStandardProtocols(builder);
        return builder.Build();
    }

    private static Frame _CreateFrame(Stack stack, byte[] frameData, int index) =>
        _CreateFrameAt(stack, frameData, index, Timestamp.FromSecs(index));

    private static Frame _CreateFrameAt(Stack stack, byte[] frameData, int index, Timestamp timestamp) =>
        Frame.Create(
            index,
            timestamp,
            frameData,
            LinkType.Ethernet,
            FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;

    /// <summary>
    /// Keys UDP and IPv4 header slices during Parse so packing is exercised on the public MutField API.
    /// </summary>
    private sealed class LayerKeySliceProtocol : IProtocol
    {
        public string Name => "layerkey.slice";
        public string UiName => "Layer Key Slice";
        public ulong UdpKey { get; private set; }
        public ulong Ipv4Key { get; private set; }

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            _ = parentField.TryGetEffectLayerKey(data.Slice(34, 8), out ulong udpKey);
            _ = parentField.TryGetEffectLayerKey(data.Slice(14, 20), out ulong ipv4Key);
            UdpKey = udpKey;
            Ipv4Key = ipv4Key;
            return data.Length;
        }
    }
}
