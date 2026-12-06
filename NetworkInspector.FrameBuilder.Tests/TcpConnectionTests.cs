// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder.Tests;

/// <summary>
/// Tests for the bidirectional
/// <see cref="TcpConnection{TOld,TTail}"/> façade composed of two
/// <see cref="TcpStreamLayer"/>-driven sessions, the
/// <see cref="FrameSink"/>-based on-the-fly emission, and the optional
/// <see cref="TcpSegmentMutator"/>.
/// </summary>
/// <remarks>
/// All tests build their carriers (Eth + IPv4) freely with the existing
/// <see cref="FrameStack"/> API and pass them into
/// <see cref="TcpConnection.Open{TOld,TTail}"/>.  No PCAPs, no fixtures.
/// </remarks>
[NotInParallel(nameof(TcpConnectionTests))]
internal sealed class TcpConnectionTests
{
    #region Connection fixture and wire readers

    /// <summary>Ethernet II header size in bytes.</summary>
    private const int _EthHeaderSize = 14;

    /// <summary>IPv4 header size in bytes without options.</summary>
    private const int _IPv4HeaderSize = 20;

    /// <summary>TCP header size in bytes without options; segments of this connection carry no options after the
    /// SYNs.</summary>
    private const int _TcpHeaderSize = 20;

    /// <summary>Offset of the TCP header in an Ethernet/IPv4 frame without IPv4 options.</summary>
    private const int _TcpHeaderOffset = _EthHeaderSize + _IPv4HeaderSize;

    /// <summary>Locally administered MAC of the client endpoint.</summary>
    private static readonly MacAddress _ClientMac = MacAddress.FromBytes([0x02, 0, 0, 0, 0, 0x01]);

    /// <summary>Locally administered MAC of the server endpoint.</summary>
    private static readonly MacAddress _ServerMac = MacAddress.FromBytes([0x02, 0, 0, 0, 0, 0x02]);

    /// <summary>Client IPv4 address 10.0.0.1.</summary>
    private static readonly IPv4Address _ClientIp = new(0x0A000001);

    /// <summary>Server IPv4 address 10.0.0.2.</summary>
    private static readonly IPv4Address _ServerIp = new(0x0A000002);

    /// <summary>Build the client→server carrier (client MAC/IP as source).</summary>
    private static StatelessStack<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> _BuildClientCarrier()
    {
        EthernetLayer eth = new(_ServerMac, _ClientMac);
        IPv4Layer ip = new(_ClientIp, _ServerIp);
        return FrameStack.Start(eth).Then(ip);
    }

    /// <summary>Build the server→client carrier (server MAC/IP as source).</summary>
    private static StatelessStack<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> _BuildServerCarrier()
    {
        EthernetLayer eth = new(_ClientMac, _ServerMac);
        IPv4Layer ip = new(_ServerIp, _ClientIp);
        return FrameStack.Start(eth).Then(ip);
    }

    /// <summary>Reads the TCP source port from a frame whose TCP header is at fixed offset 34.</summary>
    private static ushort _ReadTcpSrcPort(ReadOnlySpan<byte> frame)
        => BinaryPrimitives.ReadUInt16BigEndian(frame.Slice(_TcpHeaderOffset, 2));

    /// <summary>Reads the TCP sequence number of a frame whose TCP header is at offset 34.</summary>
    /// <param name="frame">Ethernet/IPv4/TCP frame.</param>
    /// <returns>The big-endian sequence number.</returns>
    private static uint _ReadTcpSeq(ReadOnlySpan<byte> frame)
        => BinaryPrimitives.ReadUInt32BigEndian(frame.Slice(_TcpHeaderOffset + 4, 4));

    /// <summary>Reads the TCP acknowledgment number of a frame whose TCP header is at offset 34.</summary>
    /// <param name="frame">Ethernet/IPv4/TCP frame.</param>
    /// <returns>The big-endian acknowledgment number.</returns>
    private static uint _ReadTcpAck(ReadOnlySpan<byte> frame)
        => BinaryPrimitives.ReadUInt32BigEndian(frame.Slice(_TcpHeaderOffset + 8, 4));

    /// <summary>Reads the TCP flags byte (CWR … FIN) of a frame whose TCP header is at offset 34.</summary>
    /// <param name="frame">Ethernet/IPv4/TCP frame.</param>
    /// <returns>Byte 13 of the TCP header; compare with <see cref="TcpFlags"/> constants.</returns>
    private static byte _ReadTcpFlags(ReadOnlySpan<byte> frame)
        => frame[_TcpHeaderOffset + 13];

    /// <summary>Reads the TCP window of a frame whose TCP header is at offset 34.</summary>
    /// <param name="frame">Ethernet/IPv4/TCP frame.</param>
    /// <returns>The big-endian window field, unscaled.</returns>
    private static ushort _ReadTcpWindow(ReadOnlySpan<byte> frame)
        => BinaryPrimitives.ReadUInt16BigEndian(frame.Slice(_TcpHeaderOffset + 14, 2));

    /// <summary>Reads the TCP checksum of a frame whose TCP header is at offset 34.</summary>
    /// <param name="frame">Ethernet/IPv4/TCP frame.</param>
    /// <returns>The big-endian checksum field as written.</returns>
    private static ushort _ReadTcpChecksum(ReadOnlySpan<byte> frame)
        => BinaryPrimitives.ReadUInt16BigEndian(frame.Slice(_TcpHeaderOffset + 16, 2));

    /// <summary>Returns the TCP payload of a frame whose 20-byte TCP header is at offset 34.</summary>
    /// <param name="frame">Ethernet/IPv4/TCP frame without TCP options.</param>
    /// <returns>Every byte after the TCP header; empty for a bare control segment.</returns>
    private static ReadOnlySpan<byte> _TcpPayload(ReadOnlySpan<byte> frame)
        => frame[(_TcpHeaderOffset + _TcpHeaderSize)..];

    /// <summary>Snapshots one wire frame into a heap-allocated byte[] inside a sink.</summary>
    private static (FrameSink Sink, List<byte[]> Frames) _NewFrameCollector()
    {
        List<byte[]> frames = [];
        FrameSink sink = frame => frames.Add(frame.ToArray());
        return (sink, frames);
    }

    /// <summary>Opens a connection between the client (port 49152) and server (port 80) carriers.</summary>
    /// <param name="options">Connection options; <c>null</c> uses ISNs 1000/9000, MSS 1460 and window 65535.</param>
    /// <returns>A new connection the caller disposes.</returns>
    private static TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> _OpenDefault(
        TcpConnectionOptions? options = null)
        => TcpConnection.Open(
            _BuildClientCarrier(),
            _BuildServerCarrier(),
            clientPort: 49152,
            serverPort: 80,
            options: options ?? new TcpConnectionOptions(ClientIsn: 1000, ServerIsn: 9000, Mss: 1460,
                WindowSize: 65535));

    #endregion

    #region Default options

    /// <summary>
    /// Opens a connection with <paramref name="options"/> and returns its MSS, the SYN and SYN-ACK sequence
    /// numbers and the SYN window.
    /// </summary>
    /// <param name="options">Options passed to <see cref="TcpConnection.Open{TOld,TTail}"/> verbatim.</param>
    /// <returns>The effective MSS, client ISN, server ISN and advertised window.</returns>
    private static (ushort Mss, uint ClientIsn, uint ServerIsn, ushort Window) _HandshakeWith(
        TcpConnectionOptions? options)
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = TcpConnection.Open(
            _BuildClientCarrier(), _BuildServerCarrier(), clientPort: 49152, serverPort: 80, options: options);
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        return (conn.Mss, _ReadTcpSeq(frames[0]), _ReadTcpSeq(frames[1]), _ReadTcpWindow(frames[0]));
    }

    /// <summary>Omitted, null and default options all open with the documented defaults instead of throwing.</summary>
    [Test]
    public async Task OpenWithNullOrDefaultOptionsUsesDocumentedDefaults()
    {
        (ushort Mss, uint ClientIsn, uint ServerIsn, ushort Window) expected = (1460, 1000u, 9000u, 65535);

        await Assert.That(_HandshakeWith(null)).IsEqualTo(expected);
        await Assert.That(_HandshakeWith(default(TcpConnectionOptions))).IsEqualTo(expected);
        await Assert.That(_HandshakeWith(new TcpConnectionOptions())).IsEqualTo(expected);
    }

    #endregion

    #region Handshake

    /// <summary>The handshake emits exactly three frames flagged SYN, SYN+ACK and ACK.</summary>
    [Test]
    public async Task EmitHandshakeProduces3FramesWithCorrectFlags()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();

        conn.EmitHandshake(sink);

        await Assert.That(frames.Count).IsEqualTo(3);
        await Assert.That(_ReadTcpFlags(frames[0])).IsEqualTo<byte>(TcpFlags.Syn);
        await Assert.That(_ReadTcpFlags(frames[1])).IsEqualTo<byte>(TcpFlags.SynAck);
        await Assert.That(_ReadTcpFlags(frames[2])).IsEqualTo<byte>(TcpFlags.Ack);
    }

    /// <summary>
    /// With ISNs 1000/9000 the handshake carries SEQ/ACK 1000/0, 9000/1001 and 1001/9001: each SYN consumes one
    /// sequence number.
    /// </summary>
    [Test]
    public async Task EmitHandshakeSeqAndAckMatchRFC793()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault(
            new TcpConnectionOptions(ClientIsn: 1000, ServerIsn: 9000));
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();

        conn.EmitHandshake(sink);

        // SYN: SEQ=1000, ACK=0
        await Assert.That(_ReadTcpSeq(frames[0])).IsEqualTo(1000u);
        await Assert.That(_ReadTcpAck(frames[0])).IsEqualTo(0u);
        // SYN+ACK: SEQ=9000, ACK=1001
        await Assert.That(_ReadTcpSeq(frames[1])).IsEqualTo(9000u);
        await Assert.That(_ReadTcpAck(frames[1])).IsEqualTo(1001u);
        // ACK: SEQ=1001, ACK=9001
        await Assert.That(_ReadTcpSeq(frames[2])).IsEqualTo(1001u);
        await Assert.That(_ReadTcpAck(frames[2])).IsEqualTo(9001u);
    }

    /// <summary>A second handshake on the same connection throws <see cref="InvalidOperationException"/>.</summary>
    [Test]
    public async Task EmitHandshakeTwiceThrows()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        FrameSink sink = _ => { };
        conn.EmitHandshake(sink);
        await Assert.That(() => conn.EmitHandshake(sink)).Throws<InvalidOperationException>();
    }

    /// <summary>Client-sent frames carry source port 49152 and server-sent frames source port 80.</summary>
    [Test]
    public async Task SourcePortsReflectDirection()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);

        await Assert.That(_ReadTcpSrcPort(frames[0])).IsEqualTo<ushort>(49152);   // client
        await Assert.That(_ReadTcpSrcPort(frames[1])).IsEqualTo<ushort>(80);      // server
        await Assert.That(_ReadTcpSrcPort(frames[2])).IsEqualTo<ushort>(49152);   // client
    }

    #endregion

    #region Stream writes

    /// <summary>A 5-byte client write after the handshake emits one PSH+ACK segment with SEQ 1001, ACK 9001 and those
    /// bytes.</summary>
    [Test]
    public async Task WriteFromClientSmallPayloadProducesSinglePshAckSegment()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        byte[] payload = "hello"u8.ToArray();
        conn.WriteFromClient(payload, sink);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(_ReadTcpFlags(frames[0])).IsEqualTo<byte>(TcpFlags.PshAck);
        await Assert.That(_TcpPayload(frames[0]).SequenceEqual(payload)).IsTrue();
        await Assert.That(_ReadTcpSeq(frames[0])).IsEqualTo(1001u);
        await Assert.That(_ReadTcpAck(frames[0])).IsEqualTo(9001u);
    }

    /// <summary>
    /// A 250-byte write with MSS 100 emits segments of 100, 100 and 50 bytes at SEQ 1001, 1101 and 1201; only the
    /// last carries PSH, and the payloads reassemble to the original bytes.
    /// </summary>
    [Test]
    public async Task WriteFromClientLargerThanMssSplitsIntoMultipleSegments()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault(
            new TcpConnectionOptions(ClientIsn: 1000, ServerIsn: 9000, Mss: 100));
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        byte[] payload = new byte[250];
        for (int i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)i;
        }
        conn.WriteFromClient(payload, sink);

        await Assert.That(frames.Count).IsEqualTo(3);
        await Assert.That(_TcpPayload(frames[0]).Length).IsEqualTo(100);
        await Assert.That(_TcpPayload(frames[1]).Length).IsEqualTo(100);
        await Assert.That(_TcpPayload(frames[2]).Length).IsEqualTo(50);

        // SEQ progression: 1001, 1101, 1201
        await Assert.That(_ReadTcpSeq(frames[0])).IsEqualTo(1001u);
        await Assert.That(_ReadTcpSeq(frames[1])).IsEqualTo(1101u);
        await Assert.That(_ReadTcpSeq(frames[2])).IsEqualTo(1201u);

        // Only the last segment has PSH set.
        await Assert.That(_ReadTcpFlags(frames[0])).IsEqualTo<byte>(TcpFlags.Ack);
        await Assert.That(_ReadTcpFlags(frames[1])).IsEqualTo<byte>(TcpFlags.Ack);
        await Assert.That(_ReadTcpFlags(frames[2])).IsEqualTo<byte>(TcpFlags.PshAck);

        // Reassembled bytes match the original payload exactly.
        byte[] reassembled = [.. _TcpPayload(frames[0]).ToArray(), .. _TcpPayload(frames[1]).ToArray(), .. _TcpPayload(
            frames[2]).ToArray()];
        await Assert.That(reassembled.AsSpan().SequenceEqual(payload)).IsTrue();
    }

    /// <summary>An empty write with <c>push: true</c> emits one PSH+ACK segment without payload.</summary>
    [Test]
    public async Task WriteFromClientEmptyWithPushEmitsSinglePshAck()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        conn.WriteFromClient(ReadOnlySpan<byte>.Empty, sink, push: true);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(_ReadTcpFlags(frames[0])).IsEqualTo<byte>(TcpFlags.PshAck);
        await Assert.That(_TcpPayload(frames[0]).Length).IsEqualTo(0);
    }

    /// <summary>An empty write with <c>push: false</c> emits no segment.</summary>
    [Test]
    public async Task WriteFromClientEmptyWithoutPushEmitsNothing()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        conn.WriteFromClient(ReadOnlySpan<byte>.Empty, sink, push: false);

        await Assert.That(frames.Count).IsEqualTo(0);
    }

    /// <summary>After a 5-byte client write, the server's next segment acknowledges 1006 (1001 + 5).</summary>
    [Test]
    public async Task BidirectionalWritesUpdateEachOtherAck()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        conn.WriteFromClient("hello"u8, sink);   // 5 bytes
        conn.WriteFromServer("HELLO!"u8, sink);  // 6 bytes

        await Assert.That(frames.Count).IsEqualTo(2);
        // Client segment SEQ=1001, ACK=9001
        await Assert.That(_ReadTcpSeq(frames[0])).IsEqualTo(1001u);
        await Assert.That(_ReadTcpAck(frames[0])).IsEqualTo(9001u);
        // Server segment SEQ=9001, ACK=1006 (1001 + 5 client bytes)
        await Assert.That(_ReadTcpSeq(frames[1])).IsEqualTo(9001u);
        await Assert.That(_ReadTcpAck(frames[1])).IsEqualTo(1006u);
    }

    /// <summary>A per-call MSS of 25 splits a 60-byte write into 25, 25 and 10 bytes despite the connection MSS
    /// 1460.</summary>
    [Test]
    public async Task PerCallMssOverrideForcesSmallerSegments()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        conn.WriteFromClient(new byte[60], sink, mss: 25);

        // 60 / 25 = 3 segments (25 + 25 + 10)
        await Assert.That(frames.Count).IsEqualTo(3);
        await Assert.That(_TcpPayload(frames[0]).Length).IsEqualTo(25);
        await Assert.That(_TcpPayload(frames[1]).Length).IsEqualTo(25);
        await Assert.That(_TcpPayload(frames[2]).Length).IsEqualTo(10);
    }

    #endregion

    #region IStreamProducer overload

    /// <summary>Stream producer that writes a 2-byte big-endian length prefix followed by the payload.</summary>
    /// <param name="payload">Body bytes; at most 65,535 bytes so the prefix holds the length.</param>
    private readonly struct LengthPrefixedProducer(byte[] payload) : IStreamProducer
    {
        /// <summary>Writes the length prefix, then the payload, into <paramref name="writer"/>.</summary>
        /// <param name="writer">Destination; advanced by 2 + payload length bytes.</param>
        public void WriteStream(IBufferWriter<byte> writer)
        {
            Span<byte> hdr = writer.GetSpan(2);
            BinaryPrimitives.WriteUInt16BigEndian(hdr, (ushort)payload.Length);
            writer.Advance(2);
            Span<byte> body = writer.GetSpan(payload.Length);
            payload.CopyTo(body);
            writer.Advance(payload.Length);
        }
    }

    /// <summary>
    /// A producer write of 152 bytes (2-byte prefix + 150 body) with MSS 100 emits segments of 100 and 52 bytes that
    /// reassemble to the prefix and the body.
    /// </summary>
    [Test]
    public async Task WriteFromClientStreamProducerWrapsBytesInTcpSegments()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault(
            new TcpConnectionOptions(ClientIsn: 1000, ServerIsn: 9000, Mss: 100));
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        byte[] body = new byte[150];
        for (int i = 0; i < body.Length; i++)
        {
            body[i] = (byte)(i + 1);
        }
        LengthPrefixedProducer producer = new(body);
        conn.WriteFromClient(producer, sink);

        // Producer wire-form is 2-byte length + 150 body bytes = 152 bytes total.
        // MSS=100 → two segments (100 + 52).
        await Assert.That(frames.Count).IsEqualTo(2);
        await Assert.That(_TcpPayload(frames[0]).Length).IsEqualTo(100);
        await Assert.That(_TcpPayload(frames[1]).Length).IsEqualTo(52);

        byte[] reassembled = [.. _TcpPayload(frames[0]).ToArray(), .. _TcpPayload(frames[1]).ToArray()];
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(reassembled)).IsEqualTo<ushort>(150);
        await Assert.That(reassembled.AsSpan(2).SequenceEqual(body)).IsTrue();
    }

    /// <summary>
    /// A sink that answers the first client segment with a server producer write (reentrant, same thread, same
    /// connection) and copies its own frame only after that inner write returned: both messages arrive intact. The
    /// outer write keeps its producer buffer and its frame staging while the inner write runs on its own buffers.
    /// </summary>
    [Test]
    public async Task ReentrantProducerWriteFromSinkKeepsBothMessagesIntact()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault(
            new TcpConnectionOptions(ClientIsn: 1000, ServerIsn: 9000, Mss: 100));
        byte[] clientBody = new byte[250];
        byte[] serverBody = new byte[180];
        for (int i = 0; i < clientBody.Length; i++)
        {
            clientBody[i] = (byte)(i + 1);
        }

        for (int i = 0; i < serverBody.Length; i++)
        {
            serverBody[i] = (byte)(0xFF - i);
        }

        LengthPrefixedProducer clientProducer = new(clientBody);
        LengthPrefixedProducer serverProducer = new(serverBody);
        List<byte[]> clientFrames = [];
        List<byte[]> serverFrames = [];
        bool answered = false;
        FrameSink sink = null!; // Invariant: assigned on the next line before any call; the lambda refers to itself.
        sink = frame =>
        {
            bool fromClient = _ReadTcpSrcPort(frame) == conn.ClientPort;
            if (fromClient && !answered)
            {
                answered = true;
                conn.WriteFromServer(serverProducer, sink);
            }

            (fromClient ? clientFrames : serverFrames).Add(frame.ToArray());
        };

        conn.WriteFromClient(clientProducer, sink);

        byte[] clientStream = [.. clientFrames.SelectMany(static f => _TcpPayload(f).ToArray())];
        byte[] serverStream = [.. serverFrames.SelectMany(static f => _TcpPayload(f).ToArray())];
        await Assert.That(clientFrames.Count).IsEqualTo(3);
        await Assert.That(serverFrames.Count).IsEqualTo(2);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(clientStream)).IsEqualTo((ushort)clientBody.Length);
        await Assert.That(clientStream.AsSpan(2).SequenceEqual(clientBody)).IsTrue();
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(serverStream)).IsEqualTo((ushort)serverBody.Length);
        await Assert.That(serverStream.AsSpan(2).SequenceEqual(serverBody)).IsTrue();
        await Assert.That(_ReadTcpSeq(clientFrames[1])).IsEqualTo(1100u);
    }

    /// <summary>
    /// After a reentrant write, the next producer write on the thread reuses a kept buffer and still emits the right
    /// bytes: the buffer an inner write created and returned first does not leak bytes into the next message.
    /// </summary>
    [Test]
    public async Task ProducerWriteAfterReentrantWriteEmitsOnlyItsOwnMessage()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        LengthPrefixedProducer longMessage = new(new byte[400]);
        LengthPrefixedProducer shortMessage = new([7, 8]);
        bool answered = false;
        FrameSink noop = static _ => { };
        FrameSink sink = frame =>
        {
            if (!answered)
            {
                answered = true;
                conn.WriteFromServer(longMessage, noop);
            }
        };
        conn.WriteFromClient(shortMessage, sink);
        (FrameSink collect, List<byte[]> frames) = _NewFrameCollector();

        conn.WriteFromClient(shortMessage, collect);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(_TcpPayload(frames[0]).ToArray()).IsEquivalentTo(new byte[] { 0, 2, 7, 8 });
    }

    #endregion

    #region Segment mutator

    /// <summary>A new connection has no global mutator, and its segments keep the default flags (SYN,
    /// PSH+ACK).</summary>
    [Test]
    public async Task MutatorNullDefaultIsNoOpAndPreservesDefaultFlags()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        await Assert.That(conn.OnSegment).IsNull();

        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        conn.WriteFromClient("ping"u8, sink);

        await Assert.That(_ReadTcpFlags(frames[0])).IsEqualTo<byte>(TcpFlags.Syn);
        await Assert.That(_ReadTcpFlags(frames[3])).IsEqualTo<byte>(TcpFlags.PshAck);
    }

    /// <summary>A per-call mutator that ORs in CWR puts the CWR flag on the emitted segment.</summary>
    [Test]
    public async Task PerCallMutatorSetsEcnCwrFlag()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        TcpSegmentMutator mutator = (ref TcpSegmentDescriptor seg, in TcpSegmentContext _)
            => seg.Flags |= TcpFlags.Cwr;
        conn.WriteFromClient("x"u8, sink, mutator: mutator);

        await Assert.That((_ReadTcpFlags(frames[0]) & TcpFlags.Cwr) != 0).IsTrue();
    }

    /// <summary>
    /// The global mutator runs once per segment (8 for handshake, one data write and FIN close) and receives the
    /// segment's direction and lifecycle phase.
    /// </summary>
    [Test]
    public async Task GlobalMutatorSeesEverySegmentWithCorrectDirectionAndPhase()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();

        List<(TcpDirection Dir, TcpLifecycle Phase, int Idx, int Count)> log = [];
        conn.OnSegment = (ref TcpSegmentDescriptor _, in TcpSegmentContext ctx)
            => log.Add((ctx.Direction, ctx.Phase, ctx.SegmentIndex, ctx.SegmentCount));

        conn.EmitHandshake(sink);
        conn.WriteFromClient(new byte[10], sink);
        conn.EmitFinClose(sink);

        // Handshake (3) + Data (1) + FinClose (4) = 8 mutator invocations.
        await Assert.That(log.Count).IsEqualTo(8);

        // Spot-check phases.
        await Assert.That(log[0].Dir).IsEqualTo(TcpDirection.ClientToServer);
        await Assert.That(log[0].Phase).IsEqualTo(TcpLifecycle.Handshake);
        await Assert.That(log[3].Phase).IsEqualTo(TcpLifecycle.Data);
        await Assert.That(log[4].Phase).IsEqualTo(TcpLifecycle.Fin);
        await Assert.That(log[4].Dir).IsEqualTo(TcpDirection.ClientToServer);
    }

    /// <summary>A mutator that sets the sequence number to 5000 makes the emitted segment carry SEQ 5000.</summary>
    [Test]
    public async Task MutatorOverrideSequenceReflectsInWireAndAckBookkeeping()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        conn.WriteFromClient("a"u8, sink, mutator:
            (ref TcpSegmentDescriptor seg, in TcpSegmentContext _)
                => seg.Sequence = 5000);

        await Assert.That(_ReadTcpSeq(frames[0])).IsEqualTo(5000u);
    }

    /// <summary>
    /// Verifies that when a mutator adds the FIN flag to a data-carrying segment
    /// the connection auto-advances the peer's expected ACK by
    /// <c>payload.Length + 1</c> (payload bytes + the FIN sequence-number credit),
    /// so the peer's next ACK is not one behind.
    /// </summary>
    [Test]
    public async Task MutatorFinOnDataSegmentAdvancesPeerAckByPayloadPlusOne()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault(
            new TcpConnectionOptions(ClientIsn: 0, ServerIsn: 0, Mss: 1460, WindowSize: 65535));
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();

        conn.EmitHandshake(sink);
        frames.Clear();

        // Mutator adds FIN to every data segment (unusual but legal via the API).
        TcpSegmentMutator addFin = (ref TcpSegmentDescriptor seg, in TcpSegmentContext ctx) =>
        {
            if (ctx.Phase == TcpLifecycle.Data)
            {
                seg.Flags |= TcpFlags.Fin;
            }
        };

        // After handshake: ClientNextSeq = 1 (SYN consumed seq 0 → NextSeq advanced to 1).
        byte[] payload = [0x01, 0x02, 0x03, 0x04, 0x05]; // 5 bytes
        conn.WriteFromClient(payload, sink, mutator: addFin);

        await Assert.That(frames.Count).IsEqualTo(1);

        // Emitted frame must have PSH+ACK+FIN.
        byte emittedFlags = _ReadTcpFlags(frames[0]);
        await Assert.That((emittedFlags & TcpFlags.Psh) != 0).IsTrue();
        await Assert.That((emittedFlags & TcpFlags.Ack) != 0).IsTrue();
        await Assert.That((emittedFlags & TcpFlags.Fin) != 0).IsTrue();
        await Assert.That(_TcpPayload(frames[0]).Length).IsEqualTo(5);

        // ClientNextSeq must have advanced by payload (5) + FIN (1) = 6.
        // Before write: client NextSeq = 1 (post-handshake).  After: 1 + 6 = 7.
        await Assert.That(conn.ClientNextSeq).IsEqualTo(7u);

        // The server's ACK for the next server→client frame must reflect the full
        // sequence space consumed: 5 payload bytes + 1 FIN = 6 → server ACK = 1 + 6 = 7.
        frames.Clear();
        conn.WriteFromServer([0xAA], sink); // 1-byte server→client segment
        await Assert.That(_ReadTcpAck(frames[0])).IsEqualTo(7u);
    }

    #endregion

    #region Teardown, reset and window update

    /// <summary>
    /// The FIN close emits FIN+ACK, ACK, FIN+ACK, ACK; the server acknowledges 1002 and the client 9002 because each
    /// FIN consumes one sequence number.
    /// </summary>
    [Test]
    public async Task EmitFinCloseProduces4CorrectFrames()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        conn.EmitFinClose(sink);

        await Assert.That(frames.Count).IsEqualTo(4);
        await Assert.That(_ReadTcpFlags(frames[0])).IsEqualTo<byte>(TcpFlags.FinAck);   // client FIN
        await Assert.That(_ReadTcpFlags(frames[1])).IsEqualTo<byte>(TcpFlags.Ack);       // server ACK
        await Assert.That(_ReadTcpFlags(frames[2])).IsEqualTo<byte>(TcpFlags.FinAck);   // server FIN
        await Assert.That(_ReadTcpFlags(frames[3])).IsEqualTo<byte>(TcpFlags.Ack);       // client ACK

        // After client FIN (SEQ=1001, consumes 1) → server ACK should be 1002.
        await Assert.That(_ReadTcpAck(frames[1])).IsEqualTo(1002u);
        // Server FIN SEQ=9001 → client final ACK = 9002.
        await Assert.That(_ReadTcpAck(frames[3])).IsEqualTo(9002u);
    }

    /// <summary>A client reset emits exactly one frame with the RST flag set.</summary>
    [Test]
    public async Task EmitRstFromClientEmitsSingleRstAckFrame()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        conn.EmitRstFromClient(sink);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That((_ReadTcpFlags(frames[0]) & TcpFlags.Rst) != 0).IsTrue();
    }

    /// <summary>
    /// A server window update emits one bare ACK advertising 4096; the next server segment advertises the
    /// connection's window 65535 again.
    /// </summary>
    [Test]
    public async Task EmitWindowUpdateFromServerEmitsBareAckWithNewWindow()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        conn.EmitWindowUpdateFromServer(newWindow: 4096, sink);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(_ReadTcpFlags(frames[0])).IsEqualTo<byte>(TcpFlags.Ack);
        await Assert.That(_ReadTcpWindow(frames[0])).IsEqualTo<ushort>(4096);
        await Assert.That(_TcpPayload(frames[0]).Length).IsEqualTo(0);

        // Subsequent server emission reverts to default window.
        frames.Clear();
        conn.WriteFromServer("y"u8, sink);
        await Assert.That(_ReadTcpWindow(frames[0])).IsEqualTo<ushort>(65535);
    }

    #endregion

    #region Window and state rollback

    /// <summary>Thrown by a test sink to simulate a failing consumer.</summary>
    private sealed class SinkFailedException : Exception
    {
        /// <summary>Creates the exception with a fixed message.</summary>
        public SinkFailedException()
            : base("sink failed")
        {
        }
    }

    /// <summary>
    /// A mutator that advertises a zero window on the first segment of a write changes that segment only: the second
    /// segment of the same write and the next write advertise the connection's window again.
    /// </summary>
    [Test]
    public async Task MutatorWindowChangeAppliesToOneSegmentOnly()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault(
            new TcpConnectionOptions(Mss: 10, WindowSize: 4000));
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        TcpSegmentMutator zeroFirst = (ref TcpSegmentDescriptor seg, in TcpSegmentContext ctx) =>
        {
            if (ctx.SegmentIndex == 0)
            {
                seg.WindowSize = 0;
            }
        };

        conn.WriteFromClient(new byte[15], sink, mutator: zeroFirst);
        conn.WriteFromClient(new byte[5], sink);

        await Assert.That(frames.Count).IsEqualTo(3);
        await Assert.That(_ReadTcpWindow(frames[0])).IsEqualTo((ushort)0);
        await Assert.That(_ReadTcpWindow(frames[1])).IsEqualTo((ushort)4000);
        await Assert.That(_ReadTcpWindow(frames[2])).IsEqualTo((ushort)4000);
    }

    /// <summary>
    /// A sink that throws on a data segment propagates its exception and leaves the direction as if the segment had
    /// not been emitted: the next write reuses its sequence number, the peer's ACK did not move and the window and
    /// flags a mutator set for the failed segment are gone.
    /// </summary>
    [Test]
    public async Task ThrowingSinkRestoresSegmentState()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault(
            new TcpConnectionOptions(ClientIsn: 100, ServerIsn: 900, WindowSize: 4000));
        FrameSink throwing = static _ => throw new SinkFailedException();
        TcpSegmentMutator odd = (ref TcpSegmentDescriptor seg, in TcpSegmentContext _) =>
        {
            seg.WindowSize = 7;
            seg.Flags |= TcpFlags.Urg;
            seg.UrgentPointer = 3;
        };
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();

        await Assert.That(() => conn.WriteFromClient("abc"u8.ToArray(), throwing, mutator: odd))
            .Throws<SinkFailedException>();
        conn.WriteFromClient("abc"u8, sink);
        conn.WriteFromServer("x"u8, sink);

        await Assert.That(conn.ClientNextSeq).IsEqualTo(103u);
        await Assert.That(_ReadTcpSeq(frames[0])).IsEqualTo(100u);
        await Assert.That(_ReadTcpWindow(frames[0])).IsEqualTo((ushort)4000);
        await Assert.That(_ReadTcpFlags(frames[0])).IsEqualTo(TcpFlags.PshAck);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(frames[0].AsSpan(_TcpHeaderOffset + 18, 2)))
            .IsEqualTo((ushort)0);
        await Assert.That(_ReadTcpAck(frames[1])).IsEqualTo(103u);
    }

    /// <summary>
    /// A sink that throws during a window update restores the previous window: the next segment of that direction
    /// advertises the connection's window, not the update value.
    /// </summary>
    [Test]
    public async Task ThrowingSinkDuringWindowUpdateRestoresWindow()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault(
            new TcpConnectionOptions(WindowSize: 4000));
        FrameSink throwing = static _ => throw new SinkFailedException();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();

        await Assert.That(() => conn.EmitWindowUpdateFromServer(123, throwing)).Throws<SinkFailedException>();
        conn.EmitAckFromServer(sink);

        await Assert.That(_ReadTcpWindow(frames[0])).IsEqualTo((ushort)4000);
    }

    /// <summary>
    /// A multi-segment write whose sink throws on the second segment keeps the first segment delivered and its
    /// sequence space consumed; the failed second segment is rolled back, so the next write starts right after the
    /// first segment.
    /// </summary>
    [Test]
    public async Task ThrowingSinkMidWriteKeepsEarlierSegments()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault(
            new TcpConnectionOptions(ClientIsn: 0, Mss: 10));
        List<byte[]> delivered = [];
        FrameSink failSecond = frame =>
        {
            if (delivered.Count == 1)
            {
                throw new SinkFailedException();
            }

            delivered.Add(frame.ToArray());
        };

        await Assert.That(() => conn.WriteFromClient(new byte[25], failSecond)).Throws<SinkFailedException>();

        await Assert.That(delivered.Count).IsEqualTo(1);
        await Assert.That(conn.ClientNextSeq).IsEqualTo(10u);
    }

    #endregion

    #region Fragmenting carriers, build failures and MSS bounds

    /// <summary>
    /// Verifies that <see cref="TcpConnection{TOld,TTail}.WriteFromClient"/> drains ALL
    /// frames produced by a single-call multi-frame sequence, not just the first one.
    /// A low-MTU Ethernet carrier with <c>dontFragment:false</c> IPv4 forces IPv4 to
    /// fragment one TCP segment into multiple wire frames; every fragment must reach the sink.
    /// </summary>
    [Test]
    public async Task WriteFromClientFragmentingCarrierEmitsAllFragments()
    {
        // maxFrameSize=68: max IP payload = 68 - 14(Eth) - 20(IP) = 34 bytes.
        // With 8-byte alignment: 32 bytes per non-last IP fragment.
        // TCP segment: 20(TCP hdr) + 40(MSS) = 60 bytes IP payload → 2 fragments.
        const ushort SmallMtu = 68;
        EthernetLayer clientEth = new(_ServerMac, _ClientMac, maxFrameSize: SmallMtu);
        IPv4Layer clientIp = new(_ClientIp, _ServerIp, dontFragment: false);
        StatelessStack<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> clientCarrier =
            FrameStack.Start(clientEth).Then(clientIp);

        EthernetLayer serverEth = new(_ClientMac, _ServerMac, maxFrameSize: SmallMtu);
        IPv4Layer serverIp = new(_ServerIp, _ClientIp, dontFragment: false);
        StatelessStack<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> serverCarrier =
            FrameStack.Start(serverEth).Then(serverIp);

        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn =
            TcpConnection.Open(clientCarrier, serverCarrier, 1234, 80,
                new TcpConnectionOptions(ClientIsn: 0, ServerIsn: 0, Mss: 40, WindowSize: 65535));

        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        // Single TCP segment of exactly MSS bytes; the carrier will fragment it
        // into multiple IPv4 fragments, all of which must reach the sink.
        byte[] payload = new byte[40];
        for (int i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(i & 0xFF);
        }

        conn.WriteFromClient(payload, sink);

        // IPv4 fragmentation must produce at least 2 wire frames.
        await Assert.That(frames.Count).IsGreaterThanOrEqualTo(2);
    }

    /// <summary>
    /// One 40-byte segment over an MTU-68 carrier arrives as two IPv4 fragments whose payloads reassemble to the
    /// TCP header plus the 40 bytes, and the client sequence advances by 40.
    /// </summary>
    [Test]
    public async Task WriteFromClientFragmentingCarrierDeliversAllFragmentsAndTotalBytes()
    {
        // MTU 68 → 34 IP payload bytes per fragment, aligned to 32.  One segment of
        // 20 (TCP) + 40 (MSS) = 60 bytes → fragments of 32 and 28 bytes.
        const ushort SmallMtu = 68;
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = TcpConnection.Open(
            FrameStack.Start(new EthernetLayer(_ServerMac, _ClientMac, maxFrameSize: SmallMtu)).Then(new IPv4Layer(
                _ClientIp, _ServerIp, dontFragment: false)),
            FrameStack.Start(new EthernetLayer(_ClientMac, _ServerMac, maxFrameSize: SmallMtu)).Then(new IPv4Layer(
                _ServerIp, _ClientIp, dontFragment: false)),
            1234, 80, new TcpConnectionOptions(ClientIsn: 0, ServerIsn: 0, Mss: 40, WindowSize: 65535));
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();
        byte[] payload = new byte[40];
        for (int i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(0xA0 + i);
        }

        conn.WriteFromClient(payload, sink);

        // Reassemble the IPv4 payloads in offset order: TCP header + application bytes.
        List<byte> datagram = [];
        foreach (byte[] frame in frames)
        {
            ushort totalLength = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(_EthHeaderSize + 2, 2));
            datagram.AddRange(frame.AsSpan(_TcpHeaderOffset, totalLength - _IPv4HeaderSize).ToArray());
        }
        await Assert.That(frames.Count).IsEqualTo(2);
        await Assert.That(datagram.Count).IsEqualTo(_TcpHeaderSize + payload.Length);
        await Assert.That(datagram.Skip(_TcpHeaderSize).SequenceEqual(payload)).IsTrue();
        await Assert.That(conn.ClientNextSeq).IsEqualTo(1u + 40u);
    }

    /// <summary>
    /// A SYN with options that does not fit a 40-byte frame budget with DF set throws
    /// <see cref="InvalidOperationException"/>, delivers nothing and leaves the client sequence at its ISN.
    /// </summary>
    [Test]
    public async Task EmitHandshakeSynOptionsBuildFailureThrows()
    {
        // A 40-byte frame budget cannot hold the 14 + 20 + 24 byte SYN with an MSS
        // option, and DF is set, so the build reports FragmentationRequired.
        TcpOptionsBuilder builder = new();
        builder.Mss(1460);
        const ushort TinyMtu = 40;
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = TcpConnection.Open(
            FrameStack.Start(new EthernetLayer(_ServerMac, _ClientMac, maxFrameSize: TinyMtu)).Then(new IPv4Layer(
                _ClientIp, _ServerIp)),
            FrameStack.Start(new EthernetLayer(_ClientMac, _ServerMac, maxFrameSize: TinyMtu)).Then(new IPv4Layer(
                _ServerIp, _ClientIp)),
            1234, 80, new TcpConnectionOptions(ClientSynOptions: builder.Build()));
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();

        await Assert.That(() => conn.EmitHandshake(sink)).Throws<InvalidOperationException>();
        await Assert.That(frames.Count).IsEqualTo(0);
        await Assert.That(conn.ClientNextSeq).IsEqualTo(1000u);
    }

    /// <summary>
    /// A data segment that does not fit a 60-byte frame budget with DF set throws
    /// <see cref="InvalidOperationException"/>, delivers nothing and keeps the client sequence at 101.
    /// </summary>
    [Test]
    public async Task WriteFromClientBuildFailureThrowsAndKeepsSequence()
    {
        // DF set and a 60-byte frame budget: a 40-byte segment (14 + 20 + 20 + 40 = 94)
        // cannot be emitted.  Nothing reaches the sink and the sequence does not move.
        const ushort SmallMtu = 60;
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = TcpConnection.Open(
            FrameStack.Start(new EthernetLayer(_ServerMac, _ClientMac, maxFrameSize: SmallMtu)).Then(new IPv4Layer(
                _ClientIp, _ServerIp)),
            FrameStack.Start(new EthernetLayer(_ClientMac, _ServerMac, maxFrameSize: SmallMtu)).Then(new IPv4Layer(
                _ServerIp, _ClientIp)),
            1234, 80, new TcpConnectionOptions(ClientIsn: 100, ServerIsn: 900, Mss: 40));
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        await Assert.That(() => conn.WriteFromClient(new byte[40], sink)).Throws<InvalidOperationException>();
        await Assert.That(frames.Count).IsEqualTo(0);
        await Assert.That(conn.ClientNextSeq).IsEqualTo(101u);
    }

    /// <summary>
    /// The mutator also runs for SYNs that carry options: it sees both handshake directions, its CWR flag reaches the
    /// SYN, the SYN keeps its option bytes and data offset, and the SYN+ACK acknowledges 1001.
    /// </summary>
    [Test]
    public async Task MutatorSeesSynWithOptions()
    {
        TcpOptionsBuilder builder = new();
        builder.Mss(1460);
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault(
            new TcpConnectionOptions(ClientIsn: 1000, ServerIsn: 9000, ClientSynOptions: builder.Build(),
                ServerSynOptions: builder.Build()));
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        List<(TcpDirection Dir, TcpLifecycle Phase, int Idx)> log = [];
        conn.OnSegment = (ref TcpSegmentDescriptor seg, in TcpSegmentContext ctx) =>
        {
            log.Add((ctx.Direction, ctx.Phase, ctx.SegmentIndex));
            if (ctx.SegmentIndex == 0)
            {
                seg.Flags |= TcpFlags.Cwr;
            }
        };

        conn.EmitHandshake(sink);

        await Assert.That(log.Count).IsEqualTo(3);
        await Assert.That(log[0]).IsEqualTo((TcpDirection.ClientToServer, TcpLifecycle.Handshake, 0));
        await Assert.That(log[1]).IsEqualTo((TcpDirection.ServerToClient, TcpLifecycle.Handshake, 1));
        await Assert.That(_ReadTcpFlags(frames[0])).IsEqualTo((byte)(TcpFlags.Syn | TcpFlags.Cwr));
        // Option bytes and DataOffset of the SYN are unchanged by the mutator path.
        await Assert.That(frames[0][_TcpHeaderOffset + 12] >> 4).IsEqualTo(6);
        await Assert.That(frames[0][_TcpHeaderOffset + 20]).IsEqualTo((byte)2);
        // SYN-ACK acknowledges the client SYN through the live session state.
        await Assert.That(_ReadTcpAck(frames[1])).IsEqualTo(1001u);
    }

    /// <summary>
    /// A SYN with options and a mutator-added 40-byte payload over an MTU-68 carrier arrives as two fragments
    /// carrying all 64 IPv4 payload bytes, and the SYN consumes its payload plus one sequence number.
    /// </summary>
    [Test]
    public async Task SynWithOptionsOnFragmentingCarrierDeliversEveryFragment()
    {
        // MTU 68 with DF cleared: a SYN with a 24-byte option block plus a mutator-added
        // 40-byte payload (20 + 4 + 40 = 64 IP payload bytes) needs two IPv4 fragments,
        // and both must reach the sink.
        TcpOptionsBuilder builder = new();
        builder.Mss(1460);
        const ushort SmallMtu = 68;
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = TcpConnection.Open(
            FrameStack.Start(new EthernetLayer(_ServerMac, _ClientMac, maxFrameSize: SmallMtu)).Then(new IPv4Layer(
                _ClientIp, _ServerIp, dontFragment: false)),
            FrameStack.Start(new EthernetLayer(_ClientMac, _ServerMac, maxFrameSize: SmallMtu)).Then(new IPv4Layer(
                _ServerIp, _ClientIp, dontFragment: false)),
            1234, 80, new TcpConnectionOptions(ClientIsn: 0, ServerIsn: 0, Mss: 40, ClientSynOptions: builder.Build()));
        byte[] synPayload = new byte[40];
        conn.OnSegment = (ref TcpSegmentDescriptor seg, in TcpSegmentContext ctx) =>
        {
            if (ctx.SegmentIndex == 0)
            {
                seg.Payload = synPayload;
            }
        };
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();

        conn.EmitHandshake(sink);

        // Frames 0 and 1 are the two SYN fragments; their IPv4 payloads add up to 64 bytes.
        int synBytes = 0;
        for (int i = 0; i < 2; i++)
        {
            synBytes += BinaryPrimitives.ReadUInt16BigEndian(frames[i].AsSpan(_EthHeaderSize + 2, 2)) - _IPv4HeaderSize;
        }
        await Assert.That(frames.Count).IsEqualTo(4);
        await Assert.That(synBytes).IsEqualTo(_TcpHeaderSize + 4 + synPayload.Length);
        // SYN consumed its payload plus one sequence number.
        await Assert.That(conn.ClientNextSeq).IsEqualTo(1u + 40u);
    }

    /// <summary>A connection opened with window 0 advertises window 0 in SYN and SYN+ACK.</summary>
    [Test]
    public async Task OpenWithZeroWindowEmitsZeroWindow()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault(
            new TcpConnectionOptions(WindowSize: 0));
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();

        conn.EmitHandshake(sink);

        await Assert.That(_ReadTcpWindow(frames[0])).IsEqualTo((ushort)0);
        await Assert.That(_ReadTcpWindow(frames[1])).IsEqualTo((ushort)0);
    }

    /// <summary>Opening a connection with MSS 0 throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task OpenWithZeroMssThrows()
    {
        await Assert.That(() => _OpenDefault(new TcpConnectionOptions(Mss: 0))).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// The MSS bounds of <see cref="TcpConnection.Open{TOld,TTail}"/> are inclusive: 1 and 65,515
    /// (IPv6 Payload Length minus the TCP header) open a connection with that MSS.
    /// </summary>
    [Test]
    [Arguments((ushort)1)]
    [Arguments((ushort)65_515)]
    public async Task OpenAcceptsMssAtBounds(ushort mss)
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn =
            _OpenDefault(new TcpConnectionOptions(Mss: mss));

        await Assert.That(conn.Mss).IsEqualTo(mss);
    }

    /// <summary>
    /// An MSS one above 65,515 (and the largest <see cref="ushort"/>) is rejected at
    /// <see cref="TcpConnection.Open{TOld,TTail}"/> with the option name, the value and the range.
    /// </summary>
    [Test]
    [Arguments((ushort)65_516)]
    [Arguments(ushort.MaxValue)]
    public async Task OpenRejectsMssAboveIpLimit(ushort mss)
    {
        ArgumentOutOfRangeException? error = await Assert.That(
            () => _OpenDefault(new TcpConnectionOptions(Mss: mss))).Throws<ArgumentOutOfRangeException>();

        await Assert.That(error?.ParamName).IsEqualTo("options");
        await Assert.That(error?.ActualValue).IsEqualTo((object)mss);
        await Assert.That(error?.Message).Contains("MSS must be in 1..65515.");
    }

    /// <summary>
    /// A per-call MSS of 0, one above 65,515 or the largest <see cref="ushort"/> is rejected by every write
    /// overload with the parameter name <c>mss</c>, the value and the range, before any segment reaches the sink.
    /// </summary>
    [Test]
    [Arguments((ushort)0)]
    [Arguments((ushort)65_516)]
    [Arguments(ushort.MaxValue)]
    public async Task WriteRejectsMssOverrideOutsideRange(ushort mss)
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        LengthPrefixedProducer producer = new([1, 2, 3]);

        ArgumentOutOfRangeException? raw = await Assert.That(
            () => conn.WriteFromServer(new byte[10], sink, mss: mss)).Throws<ArgumentOutOfRangeException>();
        ArgumentOutOfRangeException? produced = await Assert.That(
            () => conn.WriteFromClient(producer, sink, mss: mss)).Throws<ArgumentOutOfRangeException>();

        await Assert.That(raw?.ParamName).IsEqualTo("mss");
        await Assert.That(raw?.ActualValue).IsEqualTo((object)mss);
        await Assert.That(raw?.Message).Contains("MSS must be in 1..65515.");
        await Assert.That(produced?.ParamName).IsEqualTo("mss");
        await Assert.That(frames.Count).IsEqualTo(0);
    }

    /// <summary>
    /// A per-call MSS of 1 and of 65,515 is accepted: one byte per segment, and one segment for 100 bytes.
    /// </summary>
    [Test]
    [Arguments((ushort)1, 3)]
    [Arguments((ushort)65_515, 1)]
    public async Task WriteAcceptsMssOverrideAtBounds(ushort mss, int expectedSegments)
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        byte[] payload = new byte[expectedSegments == 3 ? 3 : 100];

        conn.WriteFromClient(payload, sink, mss: mss);

        await Assert.That(frames.Count).IsEqualTo(expectedSegments);
        await Assert.That(_TcpPayload(frames[0]).Length).IsEqualTo(Math.Min(mss, payload.Length));
    }

    /// <summary>
    /// The MSS bound is carrier-independent: over IPv4 a segment of more than 65,495 bytes passes the MSS check but
    /// cannot be carried, so the IPv4 layer fails the build (<c>InvalidLayerState</c>), nothing reaches the sink and
    /// the sequence does not move.  DF is clear, so the Ethernet frame budget does not refuse the segment first.
    /// </summary>
    [Test]
    public async Task WriteAboveIpv4PayloadLimitFailsAtBuild()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = TcpConnection.Open(
            FrameStack.Start(new EthernetLayer(_ServerMac, _ClientMac))
                .Then(new IPv4Layer(_ClientIp, _ServerIp, dontFragment: false)),
            FrameStack.Start(new EthernetLayer(_ClientMac, _ServerMac))
                .Then(new IPv4Layer(_ServerIp, _ClientIp, dontFragment: false)),
            1234, 80, new TcpConnectionOptions(ClientIsn: 100, Mss: 65_515));
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();

        InvalidOperationException? error = await Assert.That(
            () => conn.WriteFromClient(new byte[65_496], sink)).Throws<InvalidOperationException>();

        await Assert.That(error?.Message).Contains(nameof(BuildStatus.InvalidLayerState));
        await Assert.That(frames.Count).IsEqualTo(0);
        await Assert.That(conn.ClientNextSeq).IsEqualTo(100u);
    }

    /// <summary>
    /// Verifies that <see cref="TcpConnection{TOld,TTail}.WriteFromClient"/> emits
    /// all TCP segments when the payload exceeds MSS (multi-segment write).
    /// </summary>
    [Test]
    public async Task WriteFromClientMultiSegmentPayloadEmitsAllSegments()
    {
        // MSS of 60 bytes: a 150-byte payload requires exactly 3 TCP segments.
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn =
            TcpConnection.Open(
                _BuildClientCarrier(),
                _BuildServerCarrier(),
                1234,
                80,
                new TcpConnectionOptions(ClientIsn: 0, ServerIsn: 0, Mss: 60, WindowSize: 65535));

        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        byte[] payload = new byte[150];
        for (int i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(i & 0xFF);
        }

        conn.WriteFromClient(payload, sink);

        await Assert.That(frames.Count).IsEqualTo(3);

        // Reassemble TCP payload bytes and verify completeness.
        List<byte> allData = [];
        foreach (byte[] frame in frames)
        {
            int tcpDataOffset = (frame[_TcpHeaderOffset + 12] >> 4) * 4;
            int tcpPayloadStart = _TcpHeaderOffset + tcpDataOffset;
            allData.AddRange(frame.AsSpan(tcpPayloadStart).ToArray());
        }

        await Assert.That(allData.Count).IsEqualTo(payload.Length);
        for (int i = 0; i < payload.Length; i++)
        {
            await Assert.That(allData[i]).IsEqualTo(payload[i]);
        }
    }

    #endregion

    #region Dispose and sequence accounting

    /// <summary>A second <c>Dispose</c> throws nothing, and a disposed connection rejects the handshake with
    /// <see cref="ObjectDisposedException"/>.</summary>
    [Test]
    public async Task DisposeIsIdempotent()
    {
        TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        conn.Dispose();
        conn.Dispose();   // must not throw

        FrameSink sink = _ => { };
        await Assert.That(() => conn.EmitHandshake(sink)).Throws<ObjectDisposedException>();
    }

    /// <summary>An empty segment that a mutator flags SYN+FIN+ACK advances the client sequence by two (1001 →
    /// 1003).</summary>
    [Test]
    public async Task SynAndFinAdvanceSequenceByTwo()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault(
            new TcpConnectionOptions(ClientIsn: 1000, ServerIsn: 9000));
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();
        conn.OnSegment = (ref TcpSegmentDescriptor descriptor, in TcpSegmentContext _) =>
        {
            descriptor.Flags = (byte)(TcpFlags.Syn | TcpFlags.Fin | TcpFlags.Ack);
        };
        conn.WriteFromClient(ReadOnlySpan<byte>.Empty, sink, push: true);
        await Assert.That(conn.ClientNextSeq).IsEqualTo(1003u);
    }

    /// <summary>
    /// Client SYN options (an MSS option) appear only in the SYN (data offset 6, option kind 2); the SYN+ACK and
    /// ACK carry a plain 20-byte header (data offset 5).
    /// </summary>
    [Test]
    public async Task HandshakeClientSynOptionsOnlyOnFirstFrame()
    {
        TcpOptionsBuilder builder = new();
        builder.Mss(1460);
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault(
            new TcpConnectionOptions(ClientIsn: 1000, ServerIsn: 9000, ClientSynOptions: builder.Build()));
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        await Assert.That(frames[0][_TcpHeaderOffset + 12] >> 4).IsEqualTo(6);
        await Assert.That(frames[1][_TcpHeaderOffset + 12] >> 4).IsEqualTo(5);
        await Assert.That(frames[2][_TcpHeaderOffset + 12] >> 4).IsEqualTo(5);
        await Assert.That(frames[0][_TcpHeaderOffset + 20]).IsEqualTo((byte)2);
    }

    #endregion

    #region Segment count

    /// <summary>
    /// A write emits ceil(payload / MSS) segments, observed as frames at the sink. <c>push: false</c> keeps the empty
    /// payload at zero segments, so the count is the pure ceiling without the empty PSH segment.
    /// </summary>
    [Test]
    [Arguments(0, 1460, 0)]
    [Arguments(1, 1460, 1)]
    [Arguments(1460, 1460, 1)]
    [Arguments(1461, 1460, 2)]
    [Arguments(2920, 1460, 2)]
    [Arguments(2921, 1460, 3)]
    public async Task SegmentCountIsTheCeilingOfPayloadOverMss(int payloadLength, int mss, int expected)
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        conn.WriteFromClient(new byte[payloadLength], sink, push: false, mss: (ushort)mss);

        await Assert.That(frames.Count).IsEqualTo(expected);
    }

    /// <summary>A per-call MSS of 0 is rejected before any segment reaches the sink.</summary>
    [Test]
    public async Task WriteWithZeroMssOverrideThrows()
    {
        using TcpConnection<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>> conn = _OpenDefault();
        (FrameSink sink, List<byte[]> frames) = _NewFrameCollector();
        conn.EmitHandshake(sink);
        frames.Clear();

        await Assert.That(() => conn.WriteFromClient(new byte[10], sink, mss: 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(frames.Count).IsEqualTo(0);
    }

    #endregion
}
