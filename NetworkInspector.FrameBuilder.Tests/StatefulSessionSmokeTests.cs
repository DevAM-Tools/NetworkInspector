// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder.Tests;

/// <summary>
/// Smoke tests for the stateful layers and the
/// <see cref="Session{TStack,TTrailer,TInterceptor}"/> API:
/// <see cref="IPv4LayerWithAutoIpId"/> and <see cref="TcpLayerWithAutoSequence"/>.
/// </summary>
/// <remarks>
/// Each test opens a session, emits multiple packets, and asserts that
/// per-frame state (IPv4 Identification, TCP sequence number) advances as
/// expected.  Pool reuse is exercised by the <c>Session_Pool_*</c> tests.
/// </remarks>
[NotInParallel(nameof(StatefulSessionSmokeTests))]
internal sealed class StatefulSessionSmokeTests
{
    #region Frame fixture and wire readers

    /// <summary>Destination MAC of every test frame.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Source MAC of every test frame.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x66, 0x77, 0x88, 0x99, 0xAA, 0xBB]);

    /// <summary>Source IPv4 address 192.168.1.1.</summary>
    private static readonly IPv4Address _SrcIp4 = new(0xC0A80101);

    /// <summary>Destination IPv4 address 192.168.1.2.</summary>
    private static readonly IPv4Address _DstIp4 = new(0xC0A80102);

    /// <summary>IPv4 header size in bytes without options.</summary>
    private const int _IPv4HeaderSize = 20;

    /// <summary>TCP header size in bytes without options.</summary>
    private const int _TcpHeaderSize = 20;

    /// <summary>Ethernet II header size in bytes.</summary>
    private const int _EthHeaderSize = 14;

    /// <summary>UDP header size in bytes.</summary>
    private const int _UdpHeaderSize = 8;

    /// <summary>Read the IPv4 Identification field from a frame whose IPv4 header starts at offset 14.</summary>
    /// <param name="frame">Ethernet/IPv4 frame.</param>
    /// <returns>The big-endian Identification value.</returns>
    private static ushort _ReadIPv4Id(ReadOnlySpan<byte> frame)
        => BinaryPrimitives.ReadUInt16BigEndian(frame.Slice(_EthHeaderSize + 4, 2));

    /// <summary>Read the TCP sequence number from a frame whose TCP header starts at offset 14+20.</summary>
    /// <param name="frame">Ethernet/IPv4/TCP frame without IPv4 options.</param>
    /// <returns>The big-endian sequence number.</returns>
    private static uint _ReadTcpSeq(ReadOnlySpan<byte> frame)
        => BinaryPrimitives.ReadUInt32BigEndian(frame.Slice(_EthHeaderSize + _IPv4HeaderSize + 4, 4));

    /// <summary>Read the TCP ACK number from a frame whose TCP header starts at offset 14+20.</summary>
    /// <param name="frame">Ethernet/IPv4/TCP frame without IPv4 options.</param>
    /// <returns>The big-endian acknowledgment number.</returns>
    private static uint _ReadTcpAck(ReadOnlySpan<byte> frame)
        => BinaryPrimitives.ReadUInt32BigEndian(frame.Slice(_EthHeaderSize + _IPv4HeaderSize + 8, 4));

    #endregion

    #region Automatic IPv4 Identification

    /// <summary>Three packets of one session seeded with 100 carry the IPv4 Identification values 100, 101 and
    /// 102.</summary>
    [Test]
    public async Task AutoIpIdIncrementsByOnePerFrame()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4, initialIdentification: 100);
        FB.UdpLayer udp = new(srcPort: 1234, dstPort: 5678);

        StatefulCreatedStack<
            Stack<UdpLayer,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(udp));

        byte[] payload = [0xDE, 0xAD];
        byte[] buffer = new byte[stack.HeaderSize + payload.Length];

        using Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> session = stack.OpenSession();

        ushort[] ids = new ushort[3];
        for (int i = 0; i < 3; i++)
        {
            StatefulFrameSequence<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer,
                StackEnd>>>,
                NoTrailer, NoInterceptor> seq = session.NextPacket(payload);
            bool wrote = seq.MoveNext(buffer, out int n);
            await Assert.That(wrote).IsTrue();
            await Assert.That(n).IsEqualTo(buffer.Length);
            ids[i] = _ReadIPv4Id(buffer);
        }

        await Assert.That(ids[0]).IsEqualTo<ushort>(100);
        await Assert.That(ids[1]).IsEqualTo<ushort>(101);
        await Assert.That(ids[2]).IsEqualTo<ushort>(102);
    }

    /// <summary>A session seeded with 0xFFFF writes 0xFFFF into the first packet and wraps to 0 in the
    /// second.</summary>
    [Test]
    public async Task AutoIpIdWrapsAroundAtUshortMax()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4, initialIdentification: ushort.MaxValue);
        FB.UdpLayer udp = new(1234, 5678);

        StatefulCreatedStack<
            Stack<UdpLayer,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(udp));

        byte[] buffer = new byte[stack.HeaderSize];
        using Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> session = stack.OpenSession();

        // Frame 1: id = 0xFFFF
        StatefulFrameSequence<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> s1 = session.NextPacket(ReadOnlySpan<byte>.Empty);
        s1.MoveNext(buffer, out _);
        ushort id1 = _ReadIPv4Id(buffer);

        // Frame 2: id wraps to 0
        StatefulFrameSequence<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> s2 = session.NextPacket(ReadOnlySpan<byte>.Empty);
        s2.MoveNext(buffer, out _);
        ushort id2 = _ReadIPv4Id(buffer);

        await Assert.That(id1).IsEqualTo<ushort>(0xFFFF);
        await Assert.That(id2).IsEqualTo<ushort>(0);
    }

    /// <summary>A second session opened from the same stack restarts at the seed Identification 42, independent of the
    /// first.</summary>
    [Test]
    public async Task AutoIpIdDistinctSessionsHaveIndependentCounters()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4, initialIdentification: 42);
        FB.UdpLayer udp = new(1234, 5678);

        StatefulCreatedStack<
            Stack<UdpLayer,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(udp));

        byte[] buffer = new byte[stack.HeaderSize];

        using (Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> a = stack.OpenSession())
        {
            a.NextPacket(ReadOnlySpan<byte>.Empty).MoveNext(buffer, out _);
            a.NextPacket(ReadOnlySpan<byte>.Empty).MoveNext(buffer, out _);
            await Assert.That(_ReadIPv4Id(buffer)).IsEqualTo<ushort>(43);
        }

        // Second session — must restart at the seed value.
        using (Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> b = stack.OpenSession())
        {
            b.NextPacket(ReadOnlySpan<byte>.Empty).MoveNext(buffer, out _);
            await Assert.That(_ReadIPv4Id(buffer)).IsEqualTo<ushort>(42);
        }
    }

    #endregion

    #region Automatic TCP sequence numbers

    /// <summary>The TCP sequence number of each packet of a session advances by the previous packet's payload
    /// length.</summary>
    [Test]
    public async Task AutoTcpSeqAdvancesByPayloadLengthPerFrame()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4Layer ip = new(_SrcIp4, _DstIp4);
        FB.TcpLayerWithAutoSequence tcp = new(srcPort: 12345, dstPort: 80,
            initialSequence: 1000, initialAck: 5000,
            flags: TcpFlags.Ack);

        StatefulCreatedStack<
            Stack<TcpLayerWithAutoSequence,
                StatelessStack<IPv4Layer,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(tcp));

        byte[] p1 = new byte[100];
        byte[] p2 = new byte[50];
        byte[] p3 = new byte[200];

        byte[] buf = new byte[stack.HeaderSize + 256];
        using Session<Stack<TcpLayerWithAutoSequence, StatelessStack<IPv4Layer, StatelessStack<EthernetLayer,
            StackEnd>>>,
            NoTrailer, NoInterceptor> session = stack.OpenSession();

        // Frame 1 — seq = 1000, advances by 100 → next 1100.
        session.NextPacket(p1).MoveNext(buf, out int n1);
        uint seq1 = _ReadTcpSeq(buf.AsSpan(0, n1));
        uint ack1 = _ReadTcpAck(buf.AsSpan(0, n1));

        // Frame 2 — seq = 1100, advances by 50 → next 1150.
        session.NextPacket(p2).MoveNext(buf, out int n2);
        uint seq2 = _ReadTcpSeq(buf.AsSpan(0, n2));

        // Frame 3 — seq = 1150, advances by 200.
        session.NextPacket(p3).MoveNext(buf, out int n3);
        uint seq3 = _ReadTcpSeq(buf.AsSpan(0, n3));

        await Assert.That(seq1).IsEqualTo(1000U);
        await Assert.That(ack1).IsEqualTo(5000U);
        await Assert.That(seq2).IsEqualTo(1100U);
        await Assert.That(seq3).IsEqualTo(1150U);
    }

    /// <summary>
    /// An application layer inside the auto-sequence TCP layer is part of the TCP segment: over three
    /// packets the sequence advances by the TLS record header (55 bytes) plus the 10-byte payload
    /// each time (RFC 9293 §3.4).
    /// </summary>
    [Test]
    public async Task AutoTcpSeqAdvancesByInnerHeaderAndPayloadPerFrame()
    {
        TlsRecordLayer tls = TlsRecordLayer.BuildRecord(
            TlsContentType.ApplicationData, TlsRecordLayer.Tls12, new byte[50]);
        uint[] seqs = _EmitAutoSeqOverTls(tls, TcpFlags.Ack, packetCount: 3, payloadLength: 10);

        await Assert.That(tls.HeaderSize).IsEqualTo(55);
        await Assert.That(seqs[0]).IsEqualTo(1000U);
        await Assert.That(seqs[1]).IsEqualTo(1065U);
        await Assert.That(seqs[2]).IsEqualTo(1130U);
    }

    /// <summary>FIN still consumes one sequence number on top of the inner header and payload bytes.</summary>
    [Test]
    public async Task AutoTcpSeqFinAddsOneOnTopOfInnerBytes()
    {
        TlsRecordLayer tls = TlsRecordLayer.BuildRecord(
            TlsContentType.ApplicationData, TlsRecordLayer.Tls12, new byte[50]);
        uint[] seqs = _EmitAutoSeqOverTls(tls, TcpFlags.FinAck, packetCount: 2, payloadLength: 10);

        await Assert.That(seqs[1] - seqs[0]).IsEqualTo(55U + 10U + 1U);
    }

    /// <summary>
    /// Emits <paramref name="packetCount"/> packets over Ethernet, IPv4, an auto-sequence TCP layer and
    /// <paramref name="tls"/>, and returns the TCP sequence number of each.
    /// </summary>
    /// <param name="tls">TLS record layer inside TCP.</param>
    /// <param name="flags">TCP flags of every segment.</param>
    /// <param name="packetCount">Number of packets to emit.</param>
    /// <param name="payloadLength">Trailing payload bytes per packet.</param>
    /// <returns>The sequence number per packet, in emission order.</returns>
    private static uint[] _EmitAutoSeqOverTls(TlsRecordLayer tls, byte flags, int packetCount, int payloadLength)
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4Layer ip = new(_SrcIp4, _DstIp4);
        FB.TcpLayerWithAutoSequence tcp = new(srcPort: 12345, dstPort: 443, initialSequence: 1000, flags: flags);
        StatefulCreatedStack<
            Stack<TlsRecordLayer,
                Stack<TcpLayerWithAutoSequence,
                    StatelessStack<IPv4Layer,
                        StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(tcp).Then(tls));

        byte[] payload = new byte[payloadLength];
        byte[] buf = new byte[stack.HeaderSize + payloadLength];
        uint[] seqs = new uint[packetCount];
        using Session<
            Stack<TlsRecordLayer,
                Stack<TcpLayerWithAutoSequence, StatelessStack<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer, NoInterceptor> session = stack.OpenSession();
        for (int i = 0; i < packetCount; i++)
        {
            session.NextPacket(payload).MoveNext(buf, out int written);
            seqs[i] = _ReadTcpSeq(buf.AsSpan(0, written));
        }

        return seqs;
    }

    /// <summary>A SYN with empty payload carries sequence 4242 and the next packet 4243: SYN consumes one sequence
    /// number.</summary>
    [Test]
    public async Task AutoTcpSeqSynConsumesOneSequenceNumber()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4Layer ip = new(_SrcIp4, _DstIp4);
        FB.TcpLayerWithAutoSequence tcp = new(srcPort: 12345, dstPort: 80,
            initialSequence: 4242, flags: TcpFlags.Syn);

        StatefulCreatedStack<
            Stack<TcpLayerWithAutoSequence,
                StatelessStack<IPv4Layer,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(tcp));

        byte[] buf = new byte[stack.HeaderSize];
        using Session<Stack<TcpLayerWithAutoSequence, StatelessStack<IPv4Layer, StatelessStack<EthernetLayer,
            StackEnd>>>,
            NoTrailer, NoInterceptor> session = stack.OpenSession();

        // SYN frame — empty payload, but +1 advance.
        session.NextPacket(ReadOnlySpan<byte>.Empty).MoveNext(buf, out _);
        uint seq1 = _ReadTcpSeq(buf);

        // Next SYN frame uses the advanced sequence (would be 4243).
        session.NextPacket(ReadOnlySpan<byte>.Empty).MoveNext(buf, out _);
        uint seq2 = _ReadTcpSeq(buf);

        await Assert.That(seq1).IsEqualTo(4242U);
        await Assert.That(seq2).IsEqualTo(4243U);
    }

    #endregion

    #region Combined: auto-IPID + auto-TCP-Seq in one stack

    /// <summary>
    /// In one stack with both stateful layers, the second packet carries Identification 8 (from 7) and sequence 10
    /// (from 0 plus the 10-byte payload): both counters advance independently.
    /// </summary>
    [Test]
    public async Task CombinedAutoIpIdAndAutoTcpSeqBothAdvance()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4, initialIdentification: 7);
        FB.TcpLayerWithAutoSequence tcp = new(srcPort: 1, dstPort: 2,
            initialSequence: 0, flags: TcpFlags.Ack);

        StatefulCreatedStack<
            Stack<TcpLayerWithAutoSequence,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(tcp));

        byte[] payload = new byte[10];
        byte[] buf = new byte[stack.HeaderSize + payload.Length];

        using Session<Stack<TcpLayerWithAutoSequence, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer,
            StackEnd>>>,
            NoTrailer, NoInterceptor> session = stack.OpenSession();

        session.NextPacket(payload).MoveNext(buf, out int n1);
        ushort id1 = _ReadIPv4Id(buf.AsSpan(0, n1));
        uint seq1 = _ReadTcpSeq(buf.AsSpan(0, n1));

        session.NextPacket(payload).MoveNext(buf, out int n2);
        ushort id2 = _ReadIPv4Id(buf.AsSpan(0, n2));
        uint seq2 = _ReadTcpSeq(buf.AsSpan(0, n2));

        await Assert.That(id1).IsEqualTo<ushort>(7);
        await Assert.That(id2).IsEqualTo<ushort>(8);
        await Assert.That(seq1).IsEqualTo(0U);
        await Assert.That(seq2).IsEqualTo(10U);
    }

    #endregion

    #region Layer-reported status

    /// <summary>
    /// UDP over IPv6 with a pinned zero checksum in a stateful session writes nothing and ends with
    /// <see cref="BuildStatus.InvalidLayerState"/>.
    /// </summary>
    [Test]
    public async Task StatefulUdpOverIPv6PinnedZeroChecksumReturnsInvalidLayerState()
    {
        IPv6Address src = IPv6Address.FromBytes([0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1]);
        IPv6Address dst = IPv6Address.FromBytes([0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2]);
        StatefulCreatedStack<
            Stack<UdpLayer, Stack<IPv6FragmentExtensionLayerWithAutoId, StatelessStack<IPv6Layer,
                StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
                    .Then(new IPv6Layer(src, dst))
                    .Then(new IPv6FragmentExtensionLayerWithAutoId(initialIdentification: 7))
                    .Then(new UdpLayer(1, 2, Auto.Explicit((ushort)0))));
        byte[] buffer = new byte[stack.HeaderSize + 4];

        using Session<
            Stack<UdpLayer, Stack<IPv6FragmentExtensionLayerWithAutoId, StatelessStack<IPv6Layer,
                StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer,
            NoInterceptor> session = stack.OpenSession();

        (bool wrote, int written, BuildStatus status) = _EmitFirst(session, [1, 2, 3, 4], buffer);

        await Assert.That(wrote).IsFalse();
        await Assert.That(written).IsEqualTo(0);
        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
    }

    /// <summary>
    /// A 70,000-byte payload over a raw IPv4/TCP stack fails with <see cref="BuildStatus.InvalidLayerState"/>
    /// (Total Length cannot hold it), and the next packet still starts at sequence 1000: the failed packet moved no
    /// counter.
    /// </summary>
    [Test]
    public async Task StatefulOversizePayloadReturnsInvalidLayerStateAndKeepsCounters()
    {
        // Raw-IP root without IProvidesMtu: the single-frame path runs, the IPv4
        // TotalLength cannot represent the frame, and the TCP sequence must not
        // advance for a packet that was never emitted.
        StatefulCreatedStack<Stack<TcpLayerWithAutoSequence, StatelessStack<IPv4Layer, StackEnd>>, NoTrailer,
            NoInterceptor> stack =
            StatefulFrameStack.CreateForSession(
                FrameStack.Start(new IPv4Layer(_SrcIp4, _DstIp4))
                    .Then(new TcpLayerWithAutoSequence(srcPort: 1, dstPort: 2, initialSequence: 1000, flags: TcpFlags
                        .Ack)));
        byte[] oversize = new byte[70_000];
        byte[] buffer = new byte[stack.HeaderSize + oversize.Length];

        using Session<Stack<TcpLayerWithAutoSequence, StatelessStack<IPv4Layer, StackEnd>>, NoTrailer,
            NoInterceptor> session = stack.OpenSession();

        (bool wroteOversize, int writtenOversize, BuildStatus oversizeStatus) = _EmitFirst(session, oversize, buffer);
        (bool wroteNext, int writtenNext, BuildStatus nextStatus) = _EmitFirst(session, [1, 2], buffer);

        await Assert.That(wroteOversize).IsFalse();
        await Assert.That(writtenOversize).IsEqualTo(0);
        await Assert.That(oversizeStatus).IsEqualTo(BuildStatus.InvalidLayerState);
        await Assert.That(wroteNext).IsTrue();
        await Assert.That(nextStatus).IsEqualTo(BuildStatus.Success);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(_IPv4HeaderSize + 4, 4))).IsEqualTo(1000U);
        await Assert.That(writtenNext).IsEqualTo(_IPv4HeaderSize + _TcpHeaderSize + 2);
    }

    /// <summary>
    /// Runs the first <c>MoveNext</c> of a session packet.  Synchronous so the
    /// <c>ref struct</c> sequence never lives across an <c>await</c>.
    /// </summary>
    /// <typeparam name="TStack">Cons-list shape of the session.</typeparam>
    /// <param name="session">Open session; its counters advance only when the frame is written.</param>
    /// <param name="payload">Payload of the packet.</param>
    /// <param name="buffer">Destination of the first frame.</param>
    /// <returns>Whether a frame was written, its length, and the sequence status afterwards.</returns>
    private static (bool Wrote, int Written, BuildStatus Status) _EmitFirst<TStack>(
        Session<TStack, NoTrailer, NoInterceptor> session, ReadOnlySpan<byte> payload, Span<byte> buffer)
        where TStack : struct, IStackNode
    {
        using StatefulFrameSequence<TStack, NoTrailer, NoInterceptor> sequence = session.NextPacket(payload);
        bool wrote = sequence.MoveNext(buffer, out int written);
        return (wrote, written, sequence.Status);
    }

    #endregion

    #region Session pool and dispose lifecycle

    /// <summary>
    /// A session opened after another one was disposed (and its internals pooled) starts from the seed counters,
    /// not from the values the first session left behind.
    /// </summary>
    [Test]
    public async Task SessionPoolRecyclesInternalsAfterDispose()
    {
        // Verifies that the internals pool is operational: opening a second session
        // after disposing the first produces a correctly initialised session even
        // though the Session handle objects are distinct (handles are never pooled;
        // only the internal mutable state is pooled).
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4, initialIdentification: 7);
        FB.UdpLayer udp = new(1, 2);

        StatefulCreatedStack<
            Stack<UdpLayer,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(udp));

        byte[] buf = new byte[stack.HeaderSize + 4];

        // Session A: advance the IP-ID counter beyond the seed.
        using (Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> a = stack.OpenSession())
        {
            a.NextPacket([0, 0, 0, 0]).MoveNext(buf, out _);
            a.NextPacket([0, 0, 0, 0]).MoveNext(buf, out _);
            // IP-ID is now 9 after two frames (7 → 8 → 9).
        }

        // Session B (may reuse internals from pool) must restart at the seed value,
        // not continue from A's counter — Reset initialises state from the stack
        // definition, not from the prior run.
        using Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> b = stack.OpenSession();
        b.NextPacket([0, 0, 0, 0]).MoveNext(buf, out int nb);
        ushort id = _ReadIPv4Id(buf.AsSpan(0, nb));
        await Assert.That(id).IsEqualTo<ushort>(7);
    }

    /// <summary>A second <c>Dispose</c> of the same session is a no-op and throws nothing.</summary>
    [Test]
    public async Task SessionDisposedTwiceIsSafe()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4);
        FB.UdpLayer udp = new(1, 2);

        StatefulCreatedStack<
            Stack<UdpLayer,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(udp));

        Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>, NoTrailer,
            NoInterceptor> session = stack.OpenSession();
        session.Dispose();
        session.Dispose(); // must not throw — second Dispose is a no-op.
        // Reaching this line implies no exception was thrown.
        await Task.CompletedTask.ConfigureAwait(false);
    }

    /// <summary>
    /// Marker interceptor used to give the disposed-throws test its own
    /// generic instantiation — and therefore its own private pool, so it
    /// cannot race with other tests in this fixture.
    /// </summary>
    private readonly struct DisposedThrowsMarkerInterceptor : IFrameInterceptor
    {
        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnHeaderWritten<TLayer>(in TLayer layer, scoped Span<byte> headerSlice) where TLayer : struct,
            IProtocolLayer
        {
        }

        /// <inheritdoc />
        public void OnFrameComplete(scoped Span<byte> frame)
        {
        }
    }

    /// <summary><c>NextPacket</c> on a disposed session throws <see cref="ObjectDisposedException"/>.</summary>
    [Test]
    public async Task SessionNextPacketAfterDisposeThrows()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4);
        FB.UdpLayer udp = new(1, 2);

        // Isolated pool via the unique interceptor instantiation.
        StatefulCreatedStack<
            Stack<UdpLayer,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            DisposedThrowsMarkerInterceptor> stack = StatefulFrameStack.CreateForSession<
                Stack<UdpLayer,
                    Stack<IPv4LayerWithAutoIpId,
                        StatelessStack<EthernetLayer, StackEnd>>>,
                DisposedThrowsMarkerInterceptor>(
                FrameStack.Start(eth).Then(ip).Then(udp),
                new());

        Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, DisposedThrowsMarkerInterceptor> session = stack.OpenSession();
        session.Dispose();

        await Assert.That(() => session.NextPacket(ReadOnlySpan<byte>.Empty)).Throws<ObjectDisposedException>();
    }

    /// <summary>
    /// Marker interceptor used to isolate the stale-handle test pool from
    /// other pools so they do not interfere with each other.
    /// </summary>
    private readonly struct StaleHandleMarkerInterceptor : IFrameInterceptor
    {
        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnHeaderWritten<TLayer>(in TLayer layer, scoped Span<byte> headerSlice) where TLayer : struct,
            IProtocolLayer
        {
        }

        /// <inheritdoc />
        public void OnFrameComplete(scoped Span<byte> frame)
        {
        }
    }

    /// <summary>
    /// Verifies that once disposed, a session reference throws on all public methods,
    /// and that a new caller who rents the pooled internals cannot reactivate the
    /// stale handle — the old reference must keep throwing even after the internals
    /// are re-rented by a second caller.
    /// </summary>
    [Test]
    public async Task SessionStaleHandleAfterPoolReuseThrows()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4);
        FB.UdpLayer udp = new(1, 2);

        // Use an isolated interceptor type so this test owns its own pool slot.
        StatefulCreatedStack<
            Stack<UdpLayer,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            StaleHandleMarkerInterceptor> stack = StatefulFrameStack.CreateForSession<
                Stack<UdpLayer,
                    Stack<IPv4LayerWithAutoIpId,
                        StatelessStack<EthernetLayer, StackEnd>>>,
                StaleHandleMarkerInterceptor>(
                FrameStack.Start(eth).Then(ip).Then(udp),
                new());

        // Lease A: open and immediately dispose.
        Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>, NoTrailer,
            StaleHandleMarkerInterceptor> disposedA =
            stack.OpenSession();
        disposedA.Dispose();

        // After dispose, reference A must throw.
        bool threwBeforeReuse = false;
        try
        {
            _ = disposedA.NextPacket(ReadOnlySpan<byte>.Empty);
        }
        catch (ObjectDisposedException)
        {
            threwBeforeReuse = true;
        }
        await Assert.That(threwBeforeReuse).IsTrue();

        // Lease B: opens a new lease (may reuse the same pooled internals).
        using (Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, StaleHandleMarkerInterceptor> b =
            stack.OpenSession())
        {
            // B must be fully functional.
            byte[] buf = new byte[b.HeaderSize + 4];
            StatefulFrameSequence<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer,
                StackEnd>>>,
                NoTrailer, StaleHandleMarkerInterceptor> seq =
                b.NextPacket([0x01, 0x02, 0x03, 0x04]);
            bool hasFrame = seq.MoveNext(buf, out int n);
            await Assert.That(hasFrame).IsTrue();
            await Assert.That(n).IsGreaterThan(0);

            // A must STILL throw even though the internals are now live again inside B.
            // This is the stale-handle regression: version mismatch or _Disposed flag
            // must prevent the old handle from becoming usable again.
            bool threwAfterReuse = false;
            try
            {
                _ = disposedA.NextPacket(ReadOnlySpan<byte>.Empty);
            }
            catch (ObjectDisposedException)
            {
                threwAfterReuse = true;
            }
            await Assert.That(threwAfterReuse).IsTrue();
        }
    }

    /// <summary>Marker interceptor that gives the stale-sequence test its own pool.</summary>
    private readonly struct StaleSequenceMarkerInterceptor : IFrameInterceptor
    {
        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnHeaderWritten<TLayer>(in TLayer layer, scoped Span<byte> headerSlice) where TLayer : struct,
            IProtocolLayer
        {
        }

        /// <inheritdoc />
        public void OnFrameComplete(scoped Span<byte> frame)
        {
        }
    }

    /// <summary>
    /// A sequence created before its session was disposed and the internals re-rented writes nothing and reports
    /// <see cref="BuildStatus.SessionDisposed"/>, while the new session's counter is untouched.
    /// </summary>
    [Test]
    public async Task StaleSequenceAfterDisposeReturnsSessionDisposed()
    {
        StatefulCreatedStack<
            Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            StaleSequenceMarkerInterceptor> stack = StatefulFrameStack.CreateForSession<
                Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
                StaleSequenceMarkerInterceptor>(
                FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
                    .Then(new IPv4LayerWithAutoIpId(_SrcIp4, _DstIp4, initialIdentification: 500))
                    .Then(new UdpLayer(1, 2)),
                new());

        (bool staleWrote, BuildStatus staleStatus, ushort freshId) = _RunStaleSequenceAgainstReRentedSession(in stack);

        await Assert.That(staleWrote).IsFalse();
        await Assert.That(staleStatus).IsEqualTo(BuildStatus.SessionDisposed);
        // The re-rented session starts at its seed; the stale sequence must not
        // have advanced its IP-ID counter.
        await Assert.That(freshId).IsEqualTo<ushort>(500);
    }

    /// <summary>
    /// Creates a sequence on session A, disposes A, opens B (re-renting the pooled
    /// internals), drives the stale sequence, then emits one packet from B.
    /// Synchronous so the <c>ref struct</c> sequences never cross an <c>await</c>.
    /// </summary>
    private static (bool StaleWrote, BuildStatus StaleStatus, ushort FreshId) _RunStaleSequenceAgainstReRentedSession(
        in StatefulCreatedStack<
            Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            StaleSequenceMarkerInterceptor> stack)
    {
        byte[] buffer = new byte[stack.HeaderSize + 2];
        Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>, NoTrailer,
            StaleSequenceMarkerInterceptor> a =
            stack.OpenSession();
        using StatefulFrameSequence<
            Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            StaleSequenceMarkerInterceptor> stale = a.NextPacket([1, 2]);
        a.Dispose();

        using Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>, NoTrailer,
            StaleSequenceMarkerInterceptor> b =
            stack.OpenSession();
        bool staleWrote = stale.MoveNext(buffer, out _);
        BuildStatus staleStatus = stale.Status;

        using StatefulFrameSequence<
            Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            StaleSequenceMarkerInterceptor> fresh = b.NextPacket([1, 2]);
        _ = fresh.MoveNext(buffer, out int written);
        return (staleWrote, staleStatus, _ReadIPv4Id(buffer.AsSpan(0, written)));
    }

    /// <summary>
    /// The size properties answer for a live session (Ethernet with a 1,500-byte budget, IPv4, UDP: 42 header bytes,
    /// no trailer) and throw <see cref="ObjectDisposedException"/> once it is disposed, because the pooled internals
    /// may then describe another session.
    /// </summary>
    [Test]
    public async Task SizePropertiesThrowAfterDispose()
    {
        StatefulCreatedStack<
            Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac, maxFrameSize: 1500))
                    .Then(new IPv4LayerWithAutoIpId(_SrcIp4, _DstIp4))
                    .Then(new UdpLayer(1, 2)));
        Session<
            Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> session = stack.OpenSession();
        (int Header, int Trailer, int MaxFrame) live = (session.HeaderSize, session.TrailerSize, session.MaxFrameSize);

        session.Dispose();

        await Assert.That(live).IsEqualTo((_EthHeaderSize + _IPv4HeaderSize + _UdpHeaderSize, 0, 1500));
        await Assert.That(() => session.HeaderSize).Throws<ObjectDisposedException>();
        await Assert.That(() => session.TrailerSize).Throws<ObjectDisposedException>();
        await Assert.That(() => session.MaxFrameSize).Throws<ObjectDisposedException>();
    }

    /// <summary>
    /// Interceptor that holds a reference to an object, standing in for an interceptor that captures test fixtures.
    /// Its own generic instantiation gives the test a private, initially empty session pool.
    /// </summary>
    /// <param name="Captured">The object the interceptor keeps alive while the session is open.</param>
    private readonly record struct CapturingInterceptor(object Captured) : IFrameInterceptor
    {
        /// <inheritdoc />
        public void OnHeaderWritten<TLayer>(in TLayer layer, scoped Span<byte> headerSlice)
            where TLayer : struct, IProtocolLayer
        {
        }

        /// <inheritdoc />
        public void OnFrameComplete(scoped Span<byte> frame)
        {
        }
    }

    /// <summary>
    /// <see cref="Session{TStack,TTrailer,TInterceptor}.Dispose"/> clears the pooled internals: an object only the
    /// session's interceptor referenced is collectable after dispose, although the internals stay in the static pool.
    /// </summary>
    [Test]
    public async Task DisposeReleasesObjectsTheInterceptorCaptured()
    {
        WeakReference captured = _OpenAndDisposeCapturingSession();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        await Assert.That(captured.IsAlive).IsFalse();
    }

    /// <summary>
    /// Opens a session whose interceptor captures a fresh object, emits one packet, disposes the session and returns
    /// a weak reference to the object.  Not inlined, so no local of this frame keeps the object alive.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference _OpenAndDisposeCapturingSession()
    {
        object fixture = new byte[1024];
        StatefulCreatedStack<
            Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            CapturingInterceptor> stack = StatefulFrameStack.CreateForSession<
                Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
                CapturingInterceptor>(
                FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
                    .Then(new IPv4LayerWithAutoIpId(_SrcIp4, _DstIp4))
                    .Then(new UdpLayer(1, 2)),
                new CapturingInterceptor(fixture));
        byte[] buffer = new byte[stack.HeaderSize + 2];
        using (Session<
            Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            CapturingInterceptor> session = stack.OpenSession())
        {
            using StatefulFrameSequence<
                Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
                NoTrailer,
                CapturingInterceptor> sequence = session.NextPacket([1, 2]);
            _ = sequence.MoveNext(buffer, out _);
        }

        return new WeakReference(fixture);
    }

    #endregion
}

