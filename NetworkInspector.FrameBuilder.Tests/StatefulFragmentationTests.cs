// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests;

/// <summary>
/// Tests for fragmentation on the stateful session path and for ACK mutation of an open session.
/// </summary>
/// <remarks>
/// <para>
/// Covers:
/// <list type="bullet">
///   <item>Stateful fragmentation loop: oversize payloads on a stateful
///         IPv4 stack produce multiple correct fragments instead of a
///         single oversize frame.</item>
///   <item><see cref="IPv4LayerWithAutoIpId"/> implements
///         <see cref="IFragmentable"/>: <c>dontFragment=false</c> permits
///         splitting; <c>dontFragment=true</c> raises
///         <see cref="BuildStatus.FragmentationRequired"/>.</item>
///   <item>Counter discipline: IPv4 Identification advances by exactly
///         one per <em>logical packet</em> (not per fragment); TCP sequence
///         number advances by the full payload size (not per fragment).</item>
///   <item><see cref="Session{TStack,TTrailer,TInterceptor}.UpdateAck"/>
///         updates the ACK number written into subsequent frames.</item>
///   <item>Scratch reentrancy guard: nested fragmenting builds on the
///         same thread (e.g. via an interceptor) do not corrupt the outer
///         iterator's cached headers.</item>
/// </list>
/// </para>
/// </remarks>
[NotInParallel(nameof(StatefulFragmentationTests))]
internal sealed class StatefulFragmentationTests
{
    #region Frame fixture and wire readers

    /// <summary>Destination MAC of every test frame.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Source MAC of every test frame.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x66, 0x77, 0x88, 0x99, 0xAA, 0xBB]);

    /// <summary>Source IPv4 address 10.0.0.1.</summary>
    private static readonly IPv4Address _SrcIp4 = IPv4Address.FromBytes([10, 0, 0, 1]);

    /// <summary>Destination IPv4 address 10.0.0.2.</summary>
    private static readonly IPv4Address _DstIp4 = IPv4Address.FromBytes([10, 0, 0, 2]);

    /// <summary>Ethernet MTU in bytes asserted by the link layer; also the size of every fragment buffer.</summary>
    private const int _MtuFrameBytes = 1500;

    /// <summary>Ethernet II header size in bytes.</summary>
    private const int _EthHeaderSize = 14;

    /// <summary>IPv4 header size in bytes without options.</summary>
    private const int _IPv4HeaderSize = 20;

    /// <summary>UDP header size in bytes.</summary>
    private const int _UdpHeaderSize = 8;

    /// <summary>TCP header size in bytes without options.</summary>
    private const int _TcpHeaderSize = 20;

    /// <summary>Reads the IPv4 Identification field of an Ethernet/IPv4 frame.</summary>
    /// <param name="frame">Frame that starts with a 14-byte Ethernet header.</param>
    /// <returns>The big-endian Identification value.</returns>
    private static ushort _ReadIPv4Id(ReadOnlySpan<byte> frame)
        => BinaryPrimitives.ReadUInt16BigEndian(frame.Slice(_EthHeaderSize + 4, 2));

    /// <summary>Reads the IPv4 flags and fragment-offset word of an Ethernet/IPv4 frame.</summary>
    /// <param name="frame">Frame that starts with a 14-byte Ethernet header.</param>
    /// <returns>The big-endian word: bit 0x2000 is MF, the low 13 bits are the offset in 8-byte units.</returns>
    private static ushort _ReadIPv4FlagsField(ReadOnlySpan<byte> frame)
        => BinaryPrimitives.ReadUInt16BigEndian(frame.Slice(_EthHeaderSize + 6, 2));

    /// <summary>Reads the TCP acknowledgment number of an Ethernet/IPv4/TCP frame without IPv4 options.</summary>
    /// <param name="frame">Frame that starts with a 14-byte Ethernet header and a 20-byte IPv4 header.</param>
    /// <returns>The big-endian acknowledgment number.</returns>
    private static uint _ReadTcpAck(ReadOnlySpan<byte> frame)
        => BinaryPrimitives.ReadUInt32BigEndian(frame.Slice(_EthHeaderSize + _IPv4HeaderSize + 8, 4));

    /// <summary>Reads the TCP sequence number of an Ethernet/IPv4/TCP frame without IPv4 options.</summary>
    /// <param name="frame">Frame that starts with a 14-byte Ethernet header and a 20-byte IPv4 header.</param>
    /// <returns>The big-endian sequence number.</returns>
    private static uint _ReadTcpSeq(ReadOnlySpan<byte> frame)
        => BinaryPrimitives.ReadUInt32BigEndian(frame.Slice(_EthHeaderSize + _IPv4HeaderSize + 4, 4));

    #endregion

    #region Stateful IPv4 fragmentation

    /// <summary>
    /// A 3000-byte UDP payload over an auto-ID IPv4 layer that allows fragmentation, with a 1500-byte MTU, yields
    /// three fragments that share the seeded Identification 4242 with MF/offset 1/0, 1/183 and 0/366.
    /// </summary>
    [Test]
    public async Task StatefulIPv4OversizePayloadEmitsMultipleFragmentsWithSameIPID()
    {
        // Per-fragment IP body = 1500 - 14 - 20 = 1466 → rounded down to
        // multiple of 8 = 1464.  Inner-of-fragmentable payload (UDP header
        // + payload) = 8 + 3000 = 3008 → ceil(3008/1464) = 3 fragments.
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4, initialIdentification: 4242, dontFragment: false);
        FB.UdpLayer udp = new(53, 53, FB.Auto.Explicit((ushort)0));

        StatefulCreatedStack<
            Stack<UdpLayer,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(udp));

        byte[] payload = new byte[3000];
        for (int i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(i & 0xFF);
        }

        using Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> session = stack.OpenSession();
        StatefulFrameSequence<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> seq = session.NextPacket(payload);

        List<byte[]> fragments = [];
        byte[] scratch = new byte[_MtuFrameBytes];
        while (seq.MoveNext(scratch, out int n))
        {
            byte[] frame = new byte[n];
            scratch.AsSpan(0, n).CopyTo(frame);
            fragments.Add(frame);
        }
        BuildStatus status = seq.Status;

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(fragments.Count).IsEqualTo(3);

        // All fragments must share the IPID seeded for this packet.
        await Assert.That(_ReadIPv4Id(fragments[0])).IsEqualTo<ushort>(4242);
        await Assert.That(_ReadIPv4Id(fragments[1])).IsEqualTo<ushort>(4242);
        await Assert.That(_ReadIPv4Id(fragments[2])).IsEqualTo<ushort>(4242);

        // Fragment 0: MF=1, offset=0; Fragment 1: MF=1, offset=183; Fragment 2: MF=0, offset=366.
        ushort f0 = _ReadIPv4FlagsField(fragments[0]);
        ushort f1 = _ReadIPv4FlagsField(fragments[1]);
        ushort f2 = _ReadIPv4FlagsField(fragments[2]);
        await Assert.That((f0 & 0x2000) != 0).IsTrue();
        await Assert.That(f0 & 0x1FFF).IsEqualTo(0);
        await Assert.That((f1 & 0x2000) != 0).IsTrue();
        await Assert.That(f1 & 0x1FFF).IsEqualTo(183);
        await Assert.That((f2 & 0x2000) == 0).IsTrue();
        await Assert.That(f2 & 0x1FFF).IsEqualTo(366);
    }

    /// <summary>
    /// The same oversize payload over an auto-ID IPv4 layer with Don't Fragment set writes nothing and ends with
    /// <see cref="BuildStatus.FragmentationRequired"/>.
    /// </summary>
    [Test]
    public async Task StatefulIPv4OversizePayloadDontFragmentTrueReturnsFragmentationRequired()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4, initialIdentification: 1, dontFragment: true);
        FB.UdpLayer udp = new(53, 53, FB.Auto.Explicit((ushort)0));

        StatefulCreatedStack<
            Stack<UdpLayer,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(udp));

        byte[] payload = new byte[3000];

        using Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> session = stack.OpenSession();
        StatefulFrameSequence<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> seq = session.NextPacket(payload);

        byte[] dst = new byte[_MtuFrameBytes];
        bool wrote = seq.MoveNext(dst, out int written);
        BuildStatus status = seq.Status;

        await Assert.That(wrote).IsFalse();
        await Assert.That(written).IsEqualTo(0);
        await Assert.That(status).IsEqualTo(BuildStatus.FragmentationRequired);
    }

    /// <summary>
    /// Two fragmented packets in one session carry Identification values that differ by exactly one: the counter
    /// advances per logical packet, not per fragment.
    /// </summary>
    [Test]
    public async Task StatefulIPv4OversizeAcrossTwoPacketsAdvancesIPIdByOnePerPacket()
    {
        // Two oversize packets, each yielding multiple fragments.  IPID must
        // advance by exactly one between the packets, not by the per-packet
        // fragment count.
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4, initialIdentification: 1000, dontFragment: false);
        FB.UdpLayer udp = new(53, 53, FB.Auto.Explicit((ushort)0));

        StatefulCreatedStack<
            Stack<UdpLayer,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(udp));

        byte[] payload = new byte[3000];
        using Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> session = stack.OpenSession();

        ushort firstId = 0;
        ushort secondId = 0;
        int firstFragCount = 0;
        int secondFragCount = 0;
        for (int packet = 0; packet < 2; packet++)
        {
            (ushort id, int count) = _DrainPacket(session, payload);
            if (packet == 0)
            {
                firstId = id;
                firstFragCount = count;
            }
            else
            {
                secondId = id;
                secondFragCount = count;
            }
        }

        await Assert.That(firstFragCount).IsEqualTo(3);
        await Assert.That(secondFragCount).IsEqualTo(3);
        await Assert.That(firstId).IsEqualTo<ushort>(1000);
        await Assert.That(secondId).IsEqualTo<ushort>(1001);
    }

    /// <summary>Drains one packet from the session and returns the IPID of fragment 0 plus the fragment
    /// count.</summary>
    private static (ushort firstFragmentId, int fragmentCount) _DrainPacket(
        Session<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>, NoTrailer,
            NoInterceptor> session,
        ReadOnlySpan<byte> payload)
    {
        using StatefulFrameSequence<Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer,
            StackEnd>>>,
            NoTrailer, NoInterceptor> seq = session.NextPacket(payload);
        byte[] scratch = new byte[_MtuFrameBytes];
        int fragIdx = 0;
        ushort firstFragmentId = 0;
        while (seq.MoveNext(scratch, out int n))
        {
            if (fragIdx == 0)
            {
                firstFragmentId = _ReadIPv4Id(scratch);
            }
            fragIdx++;
        }
        return (firstFragmentId, fragIdx);
    }

    #endregion

    #region TCP sequence advances by full payload length (once per logical packet)

    /// <summary>
    /// Two fragmented 4000-byte TCP packets in one session start at sequence 5,000,000 and 5,004,000: the auto
    /// sequence advances by the payload length, not by the fragment sizes.
    /// </summary>
    [Test]
    public async Task StatefulTcpOversizePayloadTcpSeqAdvancesByFullPayloadLength()
    {
        // 4000-byte TCP payload across IPv4/Eth at MTU 1500.  Inner-of-IPv4
        // payload = 20 (TCP header) + 4000 = 4020.  Per-fragment slot = 1464.
        // Fragments: ceil(4020/1464) = 3.  TCP seq must advance by exactly 4000
        // between two such packets (not by 3*1464).
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4, initialIdentification: 1, dontFragment: false);
        FB.TcpLayerWithAutoSequence tcp = new(srcPort: 1, dstPort: 2, initialSequence: 5_000_000, initialAck: 0);

        StatefulCreatedStack<
            Stack<TcpLayerWithAutoSequence,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(tcp));

        byte[] payload = new byte[4000];
        using Session<Stack<TcpLayerWithAutoSequence, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer,
            StackEnd>>>,
            NoTrailer, NoInterceptor> session = stack.OpenSession();

        // Packet 1: drain in one synchronous block, capture seq from first fragment.
        uint seqP1 = _DrainTcpPacketFirstSeq(session, payload);

        // Packet 2.
        uint seqP2 = _DrainTcpPacketFirstSeq(session, payload);

        await Assert.That(seqP1).IsEqualTo<uint>(5_000_000);
        // Advance by full payload length, NOT by sum of fragment sizes.
        await Assert.That(seqP2).IsEqualTo<uint>(5_000_000u + 4000u);
    }

    /// <summary>Drains one stateful TCP packet from the session and returns the TCP sequence number of fragment
    /// 0.</summary>
    /// <param name="session">Open session whose counters advance by this packet.</param>
    /// <param name="payload">TCP payload of the packet.</param>
    /// <returns>The sequence number in the first emitted fragment; 0 when no fragment was emitted.</returns>
    private static uint _DrainTcpPacketFirstSeq(
        Session<Stack<TcpLayerWithAutoSequence, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> session,
        ReadOnlySpan<byte> payload)
    {
        using StatefulFrameSequence<Stack<TcpLayerWithAutoSequence, Stack<IPv4LayerWithAutoIpId,
            StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> seq = session.NextPacket(payload);
        byte[] scratch = new byte[_MtuFrameBytes];
        uint firstSeq = 0;
        int idx = 0;
        while (seq.MoveNext(scratch, out _))
        {
            if (idx == 0)
            {
                firstSeq = _ReadTcpSeq(scratch);
            }
            idx++;
        }
        return firstSeq;
    }

    #endregion

    #region Session ACK update

    /// <summary>
    /// Each <c>UpdateAck</c> call changes the acknowledgment number of the next frame of the session: 0, then
    /// 0xCAFEBABE, then 0x12345678.
    /// </summary>
    [Test]
    public async Task SessionUpdateAckUpdatesAckOnSubsequentFrames()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4, initialIdentification: 1);
        FB.TcpLayerWithAutoSequence tcp = new(srcPort: 100, dstPort: 200, initialSequence: 0, initialAck: 0);

        StatefulCreatedStack<
            Stack<TcpLayerWithAutoSequence,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(tcp));

        byte[] payload = [0x42];
        byte[] dst = new byte[stack.HeaderSize + payload.Length];
        using Session<Stack<TcpLayerWithAutoSequence, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer,
            StackEnd>>>,
            NoTrailer, NoInterceptor> session = stack.OpenSession();

        // Frame 1: ACK = 0 (initial).
        StatefulFrameSequence<Stack<TcpLayerWithAutoSequence, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer,
            StackEnd>>>,
            NoTrailer, NoInterceptor> s1 = session.NextPacket(payload);
        s1.MoveNext(dst, out _);
        uint ack1 = _ReadTcpAck(dst);

        // Application sees an inbound ACK; mutate the session.
        session.UpdateAck(0xCAFEBABE);

        // Frame 2: must carry the updated ACK.
        StatefulFrameSequence<Stack<TcpLayerWithAutoSequence, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer,
            StackEnd>>>,
            NoTrailer, NoInterceptor> s2 = session.NextPacket(payload);
        s2.MoveNext(dst, out _);
        uint ack2 = _ReadTcpAck(dst);

        // Update again; frame 3 reflects the new value.
        session.UpdateAck(0x12345678);
        StatefulFrameSequence<Stack<TcpLayerWithAutoSequence, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer,
            StackEnd>>>,
            NoTrailer, NoInterceptor> s3 = session.NextPacket(payload);
        s3.MoveNext(dst, out _);
        uint ack3 = _ReadTcpAck(dst);

        await Assert.That(ack1).IsEqualTo<uint>(0);
        await Assert.That(ack2).IsEqualTo<uint>(0xCAFEBABE);
        await Assert.That(ack3).IsEqualTo<uint>(0x12345678);
    }

    /// <summary><c>UpdateAck</c> on a disposed session throws <see cref="ObjectDisposedException"/>.</summary>
    [Test]
    public async Task SessionUpdateAckAfterDisposeThrowsObjectDisposedException()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4, initialIdentification: 1);
        FB.TcpLayerWithAutoSequence tcp = new(1, 2, 0, 0);

        StatefulCreatedStack<
            Stack<TcpLayerWithAutoSequence,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(tcp));

        Session<Stack<TcpLayerWithAutoSequence, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> session = stack.OpenSession();
        session.Dispose();

        await Assert.That(() => session.UpdateAck(123)).Throws<ObjectDisposedException>();
    }

    #endregion

    #region Scratch reentrancy guard

    /// <summary>
    /// Interceptor that, on the FIRST OnFrameComplete, runs a complete
    /// fragmenting build on the same thread.  The outer build is itself
    /// fragmenting; without the reentrancy guard, the inner build would
    /// overwrite the outer iterator's cached headers and produce corrupted
    /// fragments.
    /// </summary>
    private struct ReentrantFragmentInterceptor : FB.IFrameInterceptor
    {
        /// <summary><c>true</c> once the nested build ran; it runs at most once per interceptor copy.</summary>
        private bool _Triggered;

        /// <summary>Receives a copy of every fragment of the nested build; shared by all copies of this
        /// struct.</summary>
        public List<byte[]> InnerFragments;

        /// <summary>Creates an interceptor that has not yet run its nested build.</summary>
        /// <param name="innerFragments">List that collects the nested build's fragments.</param>
        public ReentrantFragmentInterceptor(List<byte[]> innerFragments)
        {
            _Triggered = false;
            InnerFragments = innerFragments;
        }

        /// <summary>Ignores header callbacks; the test observes only completed frames.</summary>
        /// <typeparam name="TLayer">Layer type of the written header.</typeparam>
        /// <param name="layer">Unused.</param>
        /// <param name="headerSlice">Unused.</param>
        public void OnHeaderWritten<TLayer>(in TLayer layer, scoped Span<byte> headerSlice)
            where TLayer : struct, IProtocolLayer
        {
        }

        /// <summary>
        /// On the first call, runs a nested 3000-byte fragmenting build with different ports on the same thread and
        /// collects its fragments into <see cref="InnerFragments"/>; later calls do nothing.
        /// </summary>
        /// <param name="frame">The completed outer frame; not changed.</param>
        public void OnFrameComplete(scoped Span<byte> frame)
        {
            if (_Triggered)
            {
                return;
            }
            _Triggered = true;

            // Run a nested fragmenting build that DELIBERATELY uses different
            // header values so any header-cache cross-contamination would be
            // visible to the outer-loop verification below.
            FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
            FB.IPv4Layer ip = new(_SrcIp4, _DstIp4, dontFragment: false);
            FB.UdpLayer udp = new(7777, 8888, FB.Auto.Explicit((ushort)0));

            FB.CreatedStack<
                FB.StatelessStack<FB.UdpLayer,
                    FB.StatelessStack<FB.IPv4Layer,
                        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
                FB.NoTrailer,
                FB.NoInterceptor> nested = FB.FrameStack
                    .Start(eth)
                    .Then(ip)
                    .Then(udp)
                    .CreateWithFixedValues();

            byte[] payload = new byte[3000];
            for (int i = 0; i < payload.Length; i++)
            {
                payload[i] = (byte)(0x80 ^ (i & 0xFF));
            }

            using FB.FrameSequence<
                FB.StatelessStack<FB.UdpLayer,
                    FB.StatelessStack<FB.IPv4Layer,
                        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
                FB.NoTrailer, FB.NoInterceptor> seq = nested.Build(payload);

            byte[] scratch = new byte[_MtuFrameBytes];
            while (seq.MoveNext(scratch, out int n))
            {
                byte[] frameCopy = new byte[n];
                scratch.AsSpan(0, n).CopyTo(frameCopy);
                InnerFragments.Add(frameCopy);
            }
        }
    }

    /// <summary>
    /// A fragmenting build whose interceptor runs another fragmenting build on the same thread still emits three
    /// outer fragments that all carry the outer IPv4 addresses, and the nested build completes too.
    /// </summary>
    [Test]
    public async Task ScratchReentrantBuildFromInterceptorDoesNotCorruptOuterFragments()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        FB.IPv4Layer ip = new(_SrcIp4, _DstIp4, dontFragment: false);
        FB.UdpLayer udp = new(53, 53, FB.Auto.Explicit((ushort)0));

        List<byte[]> innerFragments = [];
        ReentrantFragmentInterceptor interceptor = new(innerFragments);

        FB.CreatedStack<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.NoTrailer,
            ReentrantFragmentInterceptor> stack = FB.FrameStack.CreateWithFixedValues(
                FB.FrameStack.Start(eth).Then(ip).Then(udp),
                interceptor);

        byte[] payload = new byte[3000];
        for (int i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(i & 0xFF);
        }

        FB.FrameSequence<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.NoTrailer, ReentrantFragmentInterceptor> seq = stack.Build(payload);

        List<byte[]> outerFragments = [];
        byte[] scratch = new byte[_MtuFrameBytes];
        while (seq.MoveNext(scratch, out int n))
        {
            byte[] frame = new byte[n];
            scratch.AsSpan(0, n).CopyTo(frame);
            outerFragments.Add(frame);
        }

        // Outer build: 3 fragments.  All must keep the OUTER IP src/dst bytes
        // (10.0.0.1 / 10.0.0.2) — if the inner build had clobbered the cached
        // headers, fragments 1+ would carry stale or zero IP addresses.
        await Assert.That(outerFragments.Count).IsEqualTo(3);
        for (int i = 0; i < outerFragments.Count; i++)
        {
            byte[] srcIpBytes = outerFragments[i].AsSpan(_EthHeaderSize + 12, 4).ToArray();
            byte[] dstIpBytes = outerFragments[i].AsSpan(_EthHeaderSize + 16, 4).ToArray();
            await Assert.That(srcIpBytes.AsSpan().SequenceEqual([(byte)10, (byte)0, (byte)0, (byte)1])).IsTrue();
            await Assert.That(dstIpBytes.AsSpan().SequenceEqual([(byte)10, (byte)0, (byte)0, (byte)2])).IsTrue();
        }

        // Inner build also produced 3 fragments and was untouched by the outer.
        await Assert.That(innerFragments.Count).IsEqualTo(3);
    }

    #endregion

    #region Application segmentation over an auto-ID IPv4 layer

    /// <summary>
    /// SOME/IP-TP segments are separate UDP/IPv4 datagrams, so every segment gets its own IPv4
    /// Identification (RFC 6864 §4.1): 500, 501, 502, and the next packet continues at 503.
    /// </summary>
    [Test]
    public async Task SomeIpTpSegmentsOverAutoIpIdGetIncrementingIdentification()
    {
        (List<byte[]> segments, BuildStatus status, ushort nextPacketId) =
            _EmitSomeIpTpOverAutoIpId(payloadLength: 3000);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(segments.Count).IsEqualTo(3);
        await Assert.That(_ReadIPv4Id(segments[0])).IsEqualTo<ushort>(500);
        await Assert.That(_ReadIPv4Id(segments[1])).IsEqualTo<ushort>(501);
        await Assert.That(_ReadIPv4Id(segments[2])).IsEqualTo<ushort>(502);
        await Assert.That(nextPacketId).IsEqualTo<ushort>(503);
    }

    /// <summary>
    /// Every rewritten segment stays an unfragmented datagram with valid IPv4 and UDP checksums, and
    /// tshark reads distinct IPv4 Identifications.
    /// </summary>
    [Test]
    [NotInParallel(nameof(SomeIpTpSegmentsOverAutoIpIdPassTsharkChecksums))]
    public async Task SomeIpTpSegmentsOverAutoIpIdPassTsharkChecksums()
    {
        TsharkVerifier.RequireAvailable();
        (List<byte[]> segments, _, _) = _EmitSomeIpTpOverAutoIpId(payloadLength: 3000);

        List<string?[]> rows = TsharkVerifier.GetFieldValuesPerPacket(
            segments, ["ip.id", "ip.checksum.status", "udp.checksum.status", "ip.flags.mf"]);

        await Assert.That(rows.Count).IsEqualTo(3);
        await Assert.That(rows[0][0]).IsEqualTo("0x01f4");
        await Assert.That(rows[1][0]).IsEqualTo("0x01f5");
        await Assert.That(rows[2][0]).IsEqualTo("0x01f6");
        for (int i = 0; i < rows.Count; i++)
        {
            await Assert.That(rows[i][1]).IsEqualTo("2").Because(Invariant($"segment {i} IPv4 checksum"));
            await Assert.That(rows[i][2]).IsEqualTo("2").Because(Invariant($"segment {i} UDP checksum"));
            await Assert.That(rows[i][3]).IsEqualTo("False").Because(Invariant($"segment {i} is not an IP fragment"));
        }
    }

    /// <summary>
    /// Emits one SOME/IP-TP packet of <paramref name="payloadLength"/> bytes over Ethernet (MTU 1500),
    /// <see cref="IPv4LayerWithAutoIpId"/> seeded with 500 and UDP, then a small second packet.
    /// </summary>
    /// <param name="payloadLength">Payload bytes of the segmented packet.</param>
    /// <returns>
    /// The segments of the first packet, its status and the IPv4 Identification of the second packet.
    /// </returns>
    private static (List<byte[]> Segments, BuildStatus Status, ushort NextPacketId) _EmitSomeIpTpOverAutoIpId(
        int payloadLength)
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        FB.IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4, initialIdentification: 500);
        FB.UdpLayer udp = new(30490, 30490);
        FB.SomeIpTpLayerWithAutoCounter tp = new(serviceId: 0x1234, methodId: 0x0001);
        StatefulCreatedStack<
            Stack<SomeIpTpLayerWithAutoCounter,
                Stack<UdpLayer,
                    Stack<IPv4LayerWithAutoIpId,
                        StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(udp).Then(tp));

        byte[] payload = new byte[payloadLength];
        for (int i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(i * 7);
        }

        using Session<
            Stack<SomeIpTpLayerWithAutoCounter,
                Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer, NoInterceptor> session = stack.OpenSession();
        List<byte[]> segments = [];
        byte[] scratch = new byte[_MtuFrameBytes];
        BuildStatus status;
        using (StatefulFrameSequence<
            Stack<SomeIpTpLayerWithAutoCounter,
                Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer, NoInterceptor> seq = session.NextPacket(payload))
        {
            while (seq.MoveNext(scratch, out int n))
            {
                segments.Add(scratch.AsSpan(0, n).ToArray());
            }

            status = seq.Status;
        }

        _ = session.NextPacket([1, 2, 3, 4]).MoveNext(scratch, out int written);
        return (segments, status, _ReadIPv4Id(scratch.AsSpan(0, written)));
    }

    #endregion
}
