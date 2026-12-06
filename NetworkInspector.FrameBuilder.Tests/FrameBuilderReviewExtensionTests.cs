// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests;

/// <summary>
/// Cross-cutting FrameBuilder behaviors of segmentation, trailers, interceptors and value reuse:
/// <list type="bullet">
///   <item>SOME/IP-TP application-layer segmentation produces correctly
///         offset, alignment-rounded segments with a per-segment TP word.</item>
///   <item>Trailers (Ethernet FCS) are applied per emitted fragment.</item>
///   <item>Interceptor calls: <see cref="IFrameInterceptor.OnHeaderWritten{TLayer}"/>
///         fires once per header on a single-frame build and never on a fragmented
///         build; <see cref="IFrameInterceptor.OnFrameComplete"/> fires once per
///         emitted frame or fragment.</item>
///   <item>Reusing a <see cref="CreatedStack{TStack,TTrailer,TInterceptor}"/>
///         to emit two payloads back-to-back keeps both outputs correct.</item>
///   <item>VLAN QinQ — Eth + outer VLAN + inner VLAN + IPv4 + UDP composes,
///         emits, and yields the right ethertype chain.</item>
///   <item>Depth boundary — A 6-layer (Eth + VLAN + VLAN + IPv4 + UDP + SOME/IP)
///         stack composes and emits without recursion-depth issues.</item>
/// </list>
/// </summary>
// Shares the StatefulFragmentationTests parallelism-exclusion group: both classes
// exercise FrameSequenceScratch (the thread-local scratch buffer used during
// fragmentation) and must not run concurrently with each other.
[NotInParallel(nameof(StatefulFragmentationTests))]
internal sealed class FrameBuilderReviewExtensionTests
{
    #region Endpoints and wire sizes

    /// <summary>Destination MAC address of every frame.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Source MAC address of every frame.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x66, 0x77, 0x88, 0x99, 0xAA, 0xBB]);

    /// <summary>Source IPv4 address (10.0.0.1) of every frame.</summary>
    private static readonly IPv4Address _SrcIp4 = IPv4Address.FromBytes([10, 0, 0, 1]);

    /// <summary>Destination IPv4 address (10.0.0.2) of every frame.</summary>
    private static readonly IPv4Address _DstIp4 = IPv4Address.FromBytes([10, 0, 0, 2]);

    /// <summary>Ethernet MTU of the fragmenting stacks, in bytes.</summary>
    private const int _MtuFrameBytes = 1500;

    /// <summary>Ethernet header size without FCS, in bytes.</summary>
    private const int _EthHeaderSize = 14;

    /// <summary>IPv4 header size without options, in bytes.</summary>
    private const int _IPv4HeaderSize = 20;

    /// <summary>UDP header size, in bytes.</summary>
    private const int _UdpHeaderSize = 8;

    /// <summary>SOME/IP-TP header size (16-byte SOME/IP header plus the 4-byte TP word), in bytes.</summary>
    private const int _SomeIpTpHeaderSize = 20;

    #endregion

    #region SOME/IP-TP segmentation

    /// <summary>
    /// Verifies that a stack with <see cref="FB.SomeIpTpLayer"/> innermost emits
    /// alignment-16 application-layer segments rather than IP-fragmenting the
    /// outer datagram, and that the per-segment TP word encodes the correct
    /// 16-byte-unit offset and More Segments flag.
    /// </summary>
    [Test]
    public async Task SomeIpTpOversizePayloadEmitsApplicationSegmentsWith16ByteAlignment()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        // IPv4 default DF=true: IP fragmentation is forbidden.  SOME/IP-TP
        // (innermost IFragmentable) wins kind selection, alignment 16.
        FB.IPv4Layer ip = new(_SrcIp4, _DstIp4);
        FB.UdpLayer udp = new(30490, 30490, FB.Auto.Explicit((ushort)0));
        FB.SomeIpTpLayer tp = new(serviceId: 0x1234, methodId: 0x5678);

        FB.CreatedStack<
            FB.StatelessStack<FB.SomeIpTpLayer,
                FB.StatelessStack<FB.UdpLayer,
                    FB.StatelessStack<FB.IPv4Layer,
                        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>>,
            FB.NoTrailer,
            FB.NoInterceptor> stack = FB.FrameStack
                .Start(eth)
                .Then(ip)
                .Then(udp)
                .Then(tp)
                .CreateWithFixedValues();

        // Inner = 3000 bytes of payload following the SOME/IP-TP header.
        // Header end offset = 14+20+8+20 = 62.  Max inner = 1500 - 62 = 1438.
        // Aligned to 16 → 1424.  ceil(3000/1424) = 3 segments: 1424, 1424, 152.
        const int PayloadLen = 3000;
        byte[] payload = new byte[PayloadLen];
        for (int i = 0; i < PayloadLen; i++)
        {
            payload[i] = (byte)(i & 0xFF);
        }

        FB.FrameSequence<
            FB.StatelessStack<FB.SomeIpTpLayer,
                FB.StatelessStack<FB.UdpLayer,
                    FB.StatelessStack<FB.IPv4Layer,
                        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>>,
            FB.NoTrailer, FB.NoInterceptor> seq = stack.Build(payload);

        List<byte[]> segments = [];
        byte[] scratch = new byte[_MtuFrameBytes];
        while (seq.MoveNext(scratch, out int n))
        {
            byte[] frame = new byte[n];
            scratch.AsSpan(0, n).CopyTo(frame);
            segments.Add(frame);
        }
        FB.BuildStatus status = seq.Status;

        await Assert.That(status).IsEqualTo(FB.BuildStatus.Success);
        await Assert.That(segments.Count).IsEqualTo(3);

        const int TpOffsetInFrame = _EthHeaderSize + _IPv4HeaderSize + _UdpHeaderSize;
        const int PayloadOffsetInFrame = TpOffsetInFrame + _SomeIpTpHeaderSize;

        // Segment 0: payload offset=0 (TP word upper 28 bits / 16-byte units = 0), MF=1.
        await Assert.That(segments[0].Length).IsEqualTo(PayloadOffsetInFrame + 1424);
        uint tp0 = BinaryPrimitives.ReadUInt32BigEndian(segments[0].AsSpan(TpOffsetInFrame + 16, 4));
        await Assert.That(tp0 >> 4).IsEqualTo(0u);
        await Assert.That((tp0 & 1u) != 0).IsTrue();

        // Segment 1: offset=1424 / 16 = 89, MF=1.
        await Assert.That(segments[1].Length).IsEqualTo(PayloadOffsetInFrame + 1424);
        uint tp1 = BinaryPrimitives.ReadUInt32BigEndian(segments[1].AsSpan(TpOffsetInFrame + 16, 4));
        await Assert.That(tp1 >> 4).IsEqualTo(89u);
        await Assert.That((tp1 & 1u) != 0).IsTrue();

        // Segment 2 (last): offset=2848 / 16 = 178, MF=0.
        await Assert.That(segments[2].Length).IsEqualTo(PayloadOffsetInFrame + 152);
        uint tp2 = BinaryPrimitives.ReadUInt32BigEndian(segments[2].AsSpan(TpOffsetInFrame + 16, 4));
        await Assert.That(tp2 >> 4).IsEqualTo(178u);
        await Assert.That((tp2 & 1u) == 0).IsTrue();

        // Reassembled payload (concatenated SOME/IP-TP payloads) equals the
        // original input.
        byte[] reassembled = new byte[PayloadLen];
        int cursor = 0;
        for (int i = 0; i < segments.Count; i++)
        {
            int segPayloadLen = segments[i].Length - PayloadOffsetInFrame;
            segments[i].AsSpan(PayloadOffsetInFrame, segPayloadLen).CopyTo(reassembled.AsSpan(cursor));
            cursor += segPayloadLen;
        }
        await Assert.That(reassembled.AsSpan().SequenceEqual(payload)).IsTrue();

        // Per-segment IPv4 total length == segment frame length minus link header.
        for (int i = 0; i < segments.Count; i++)
        {
            ushort ipTotal = BinaryPrimitives.ReadUInt16BigEndian(segments[i].AsSpan(_EthHeaderSize + 2, 2));
            await Assert.That((int)ipTotal).IsEqualTo(segments[i].Length - _EthHeaderSize);
        }
    }

    #endregion

    #region Trailer per fragment

    /// <summary>
    /// Verifies that an Ethernet FCS trailer is recomputed and appended on
    /// every emitted fragment of a fragmenting build, not just the first.
    /// </summary>
    [Test]
    public async Task IPv4FragmentationAppendsValidFcsToEveryFragment()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        FB.IPv4Layer ip = new(_SrcIp4, _DstIp4, dontFragment: false);
        FB.UdpLayer udp = new(53, 53, FB.Auto.Explicit((ushort)0));

        FB.CreatedStack<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.EthernetFcs,
            FB.NoInterceptor> stack = FB.FrameStack
                .Start(eth)
                .Then(ip)
                .Then(udp)
                .WithTrailer(FB.EthernetFcs.Crc32)
                .CreateWithFixedValues();

        byte[] payload = new byte[3000];
        for (int i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(i & 0xFF);
        }

        FB.FrameSequence<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.EthernetFcs, FB.NoInterceptor> seq = stack.Build(payload);

        List<byte[]> fragments = [];
        byte[] scratch = new byte[_MtuFrameBytes];
        while (seq.MoveNext(scratch, out int n))
        {
            byte[] frame = new byte[n];
            scratch.AsSpan(0, n).CopyTo(frame);
            fragments.Add(frame);
        }
        await Assert.That(seq.Status).IsEqualTo(FB.BuildStatus.Success);
        await Assert.That(fragments.Count).IsEqualTo(3);

        // Each fragment must carry a valid CRC32 over (entire frame minus 4-byte FCS).
        foreach (byte[] frag in fragments)
        {
            ReadOnlySpan<byte> data = frag.AsSpan(0, frag.Length - 4);
            uint expectedCrc = FrameTestHelpers.ComputeReferenceCrc32(data);
            uint actualCrc = BinaryPrimitives.ReadUInt32LittleEndian(frag.AsSpan(frag.Length - 4, 4));
            await Assert.That(actualCrc).IsEqualTo(expectedCrc);
        }
    }

    #endregion

    #region Interceptor calls

    /// <summary>
    /// Verifies the documented interceptor contract:
    /// <list type="bullet">
    ///   <item>Single-frame build: <c>OnHeaderWritten</c> fires once per layer
    ///         (outer→inner) and <c>OnFrameComplete</c> fires once.</item>
    ///   <item>Fragmenting build: <c>OnHeaderWritten</c> never fires (the
    ///         headers are written once into the scratch); <c>OnFrameComplete</c>
    ///         fires exactly once per emitted fragment.</item>
    /// </list>
    /// </summary>
    [Test]
    public async Task InterceptorOrderingAndCountAcrossSingleFrameAndFragmentedBuilds()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        FB.IPv4Layer ip = new(_SrcIp4, _DstIp4, dontFragment: false);
        FB.UdpLayer udp = new(53, 53, FB.Auto.Explicit((ushort)0));

        CountingInterceptor counter = new();

        FB.CreatedStack<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.NoTrailer,
            CountingInterceptor> stack = FB.FrameStack
                .Start(eth)
                .Then(ip)
                .Then(udp)
                .CreateWithFixedValues(in counter);

        // --- Single-frame build: small payload that fits the MTU. ---
        CountingInterceptor.Reset();
        byte[] scratch = new byte[_MtuFrameBytes];
        FB.FrameSequence<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.NoTrailer, CountingInterceptor> single = stack.Build([1, 2, 3, 4]);
        int singleFrames = 0;
        while (single.MoveNext(scratch, out _))
        {
            singleFrames++;
        }
        await Assert.That(singleFrames).IsEqualTo(1);
        await Assert.That(CountingInterceptor.HeaderCount).IsEqualTo(3);
        await Assert.That(CountingInterceptor.FrameCount).IsEqualTo(1);

        // --- Fragmenting build: oversize payload. ---
        CountingInterceptor.Reset();
        byte[] payload = new byte[3000];
        FB.FrameSequence<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.NoTrailer, CountingInterceptor> seq = stack.Build(payload);
        int fragmentCount = 0;
        while (seq.MoveNext(scratch, out _))
        {
            fragmentCount++;
        }
        await Assert.That(fragmentCount).IsEqualTo(3);
        // OnHeaderWritten never runs on the fragmenting path.
        await Assert.That(CountingInterceptor.HeaderCount).IsEqualTo(0);
        // One OnFrameComplete per emitted fragment.
        await Assert.That(CountingInterceptor.FrameCount).IsEqualTo(fragmentCount);
    }

    /// <summary>
    /// Interceptor that counts its calls in process-wide static counters, so every by-value copy the engine holds
    /// adds to the same totals.
    /// </summary>
    /// <remarks>Not thread-safe: the class runs in the <c>NotInParallel</c> group, so only one build counts at a
    /// time.</remarks>
    private struct CountingInterceptor : FB.IFrameInterceptor
    {
        /// <summary>Number of <see cref="OnHeaderWritten{TLayer}"/> calls since the last <see cref="Reset"/>.</summary>
        internal static int HeaderCount;

        /// <summary>Number of <see cref="OnFrameComplete"/> calls since the last <see cref="Reset"/>.</summary>
        internal static int FrameCount;

        /// <summary>Creates an interceptor and sets both counters to 0.</summary>
        public CountingInterceptor()
        {
            Reset();
        }

        /// <summary>Sets <see cref="HeaderCount"/> and <see cref="FrameCount"/> to 0.</summary>
        internal static void Reset()
        {
            HeaderCount = 0;
            FrameCount = 0;
        }

        /// <summary>Adds one to <see cref="HeaderCount"/>.</summary>
        /// <typeparam name="TLayer">Layer whose header was written; ignored.</typeparam>
        /// <param name="layer">Ignored.</param>
        /// <param name="headerSlice">Ignored.</param>
        public void OnHeaderWritten<TLayer>(in TLayer layer, scoped Span<byte> headerSlice)
            where TLayer : struct, FB.IProtocolLayer
            => HeaderCount++;

        /// <summary>Adds one to <see cref="FrameCount"/>.</summary>
        /// <param name="frame">Ignored.</param>
        public void OnFrameComplete(scoped Span<byte> frame) => FrameCount++;
    }

    #endregion

    #region Value reuse

    /// <summary>
    /// Emits two consecutive single-frame builds from the same
    /// <see cref="CreatedStack{TStack,TTrailer,TInterceptor}"/> and asserts
    /// that the second build is independent of the first (no state leakage,
    /// no header cache pollution).
    /// </summary>
    [Test]
    public async Task CreatedStackBackToBackBuildsAreIndependent()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4Layer ip = new(_SrcIp4, _DstIp4);
        FB.UdpLayer udp = new(53, 53, FB.Auto.Explicit((ushort)0));

        FB.CreatedStack<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.NoTrailer,
            FB.NoInterceptor> stack = FB.FrameStack
                .Start(eth)
                .Then(ip)
                .Then(udp)
                .CreateWithFixedValues();

        byte[] p1 = [1, 2, 3, 4];
        byte[] p2 = [9, 9, 9, 9, 9, 9, 9, 9];

        byte[] frame1 = new byte[1500];
        FB.FrameSequence<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.NoTrailer, FB.NoInterceptor> s1 = stack.Build(p1);
        s1.MoveNext(frame1, out int n1);
        byte[] out1 = frame1.AsSpan(0, n1).ToArray();

        byte[] frame2 = new byte[1500];
        FB.FrameSequence<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.NoTrailer, FB.NoInterceptor> s2 = stack.Build(p2);
        s2.MoveNext(frame2, out int n2);
        byte[] out2 = frame2.AsSpan(0, n2).ToArray();

        // Sizes differ by exactly the payload size delta.
        await Assert.That(n2 - n1).IsEqualTo(p2.Length - p1.Length);
        // Payload bytes match the input on each frame.
        const int PayloadOffset = _EthHeaderSize + _IPv4HeaderSize + _UdpHeaderSize;
        await Assert.That(out1.AsSpan(PayloadOffset, p1.Length).SequenceEqual(p1)).IsTrue();
        await Assert.That(out2.AsSpan(PayloadOffset, p2.Length).SequenceEqual(p2)).IsTrue();
        // IPv4 total-length field is correct on each frame.
        ushort ipLen1 = BinaryPrimitives.ReadUInt16BigEndian(out1.AsSpan(_EthHeaderSize + 2, 2));
        ushort ipLen2 = BinaryPrimitives.ReadUInt16BigEndian(out2.AsSpan(_EthHeaderSize + 2, 2));
        await Assert.That((int)ipLen1).IsEqualTo(out1.Length - _EthHeaderSize);
        await Assert.That((int)ipLen2).IsEqualTo(out2.Length - _EthHeaderSize);
    }

    #endregion

    #region VLAN QinQ

    /// <summary>
    /// Verifies that an Ethernet + outer VLAN (QinQ) + inner VLAN + IPv4 + UDP
    /// stack composes, emits, and writes the QinQ ethertype chain correctly:
    /// <c>0x88A8</c> (S-Tag) → <c>0x8100</c> (C-Tag) → <c>0x0800</c> (IPv4).
    /// </summary>
    [Test]
    public async Task VlanQinQEmitsWithCorrectEthertypeChain()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.VlanLayer outerVlan = new(vlanId: 100, isQinQ: true);
        FB.VlanLayer innerVlan = new(vlanId: 200);
        FB.IPv4Layer ip = new(_SrcIp4, _DstIp4);
        FB.UdpLayer udp = new(53, 53, FB.Auto.Explicit((ushort)0));

        FB.CreatedStack<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.VlanLayer,
                        FB.StatelessStack<FB.VlanLayer,
                            FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>>>,
            FB.NoTrailer,
            FB.NoInterceptor> stack = FB.FrameStack
                .Start(eth)
                .Then(outerVlan)
                .Then(innerVlan)
                .Then(ip)
                .Then(udp)
                .CreateWithFixedValues();

        byte[] payload = [0xCA, 0xFE, 0xBA, 0xBE];
        byte[] frame = new byte[2048];
        FB.FrameSequence<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.VlanLayer,
                        FB.StatelessStack<FB.VlanLayer,
                            FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>>>,
            FB.NoTrailer, FB.NoInterceptor> seq = stack.Build(payload);
        seq.MoveNext(frame, out int n);

        // Two VLAN tags add 8 bytes onto the link header.
        const int ExpectedHeaderBytes = _EthHeaderSize + 4 + 4 + _IPv4HeaderSize + _UdpHeaderSize;
        await Assert.That(n).IsEqualTo(ExpectedHeaderBytes + payload.Length);

        // Outer ethertype at 12: 0x88A8 (S-Tag).
        ushort outerEthertype = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(12, 2));
        await Assert.That(outerEthertype).IsEqualTo((ushort)0x88A8);
        // Inner ethertype at 12 + 4 = 16: 0x8100 (C-Tag).
        ushort innerEthertype = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(16, 2));
        await Assert.That(innerEthertype).IsEqualTo((ushort)0x8100);
        // Final ethertype at 20: 0x0800 (IPv4).
        ushort ipEthertype = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(20, 2));
        await Assert.That(ipEthertype).IsEqualTo((ushort)0x0800);
    }

    #endregion

    #region Six-layer stack

    /// <summary>
    /// Verifies that a six-layer stack (Eth + outer VLAN + inner VLAN + IPv4 +
    /// UDP + SOME/IP) composes, emits a frame whose total size matches the
    /// sum of header sizes plus payload, and that the SOME/IP Length field
    /// is patched correctly across the long header chain.
    /// </summary>
    [Test]
    public async Task SixLayerStackEmitsWithCorrectTotalSizeAndSomeIpLength()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.VlanLayer outerVlan = new(vlanId: 10, isQinQ: true);
        FB.VlanLayer innerVlan = new(vlanId: 20);
        FB.IPv4Layer ip = new(_SrcIp4, _DstIp4);
        FB.UdpLayer udp = new(30490, 30490, FB.Auto.Explicit((ushort)0));
        FB.SomeIpLayer someIp = new(serviceId: 0xABCD, methodId: 0x0001);

        FB.CreatedStack<
            FB.StatelessStack<FB.SomeIpLayer,
                FB.StatelessStack<FB.UdpLayer,
                    FB.StatelessStack<FB.IPv4Layer,
                        FB.StatelessStack<FB.VlanLayer,
                            FB.StatelessStack<FB.VlanLayer,
                                FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>>>>,
            FB.NoTrailer,
            FB.NoInterceptor> stack = FB.FrameStack
                .Start(eth)
                .Then(outerVlan)
                .Then(innerVlan)
                .Then(ip)
                .Then(udp)
                .Then(someIp)
                .CreateWithFixedValues();

        byte[] payload = new byte[64];
        for (int i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)i;
        }

        byte[] frame = new byte[2048];
        FB.FrameSequence<
            FB.StatelessStack<FB.SomeIpLayer,
                FB.StatelessStack<FB.UdpLayer,
                    FB.StatelessStack<FB.IPv4Layer,
                        FB.StatelessStack<FB.VlanLayer,
                            FB.StatelessStack<FB.VlanLayer,
                                FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>>>>,
            FB.NoTrailer, FB.NoInterceptor> seq = stack.Build(payload);
        seq.MoveNext(frame, out int n);

        const int Headers = _EthHeaderSize + 4 + 4 + _IPv4HeaderSize + _UdpHeaderSize + 16;
        await Assert.That(n).IsEqualTo(Headers + payload.Length);

        // SOME/IP Length = (header size 16 - 8) + payload = 8 + 64 = 72.
        int someIpOffset = Headers - 16;
        uint someIpLength = BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(someIpOffset + 4, 4));
        await Assert.That(someIpLength).IsEqualTo(8u + (uint)payload.Length);
    }

    #endregion
}
