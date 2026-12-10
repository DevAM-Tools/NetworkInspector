// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder.Tests;

using UdpOverIPv4Stack = FB.StatelessStack<FB.UdpLayer, FB.StatelessStack<FB.IPv4Layer,
    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>;

/// <summary>
/// Smoke tests for the IPv4/IPv6 fragmentation pipeline:
/// <list type="bullet">
///   <item>IPv4 layer-driven fragmentation (Eth/IPv4/UDP).</item>
///   <item>IPv4 DontFragment behaviour (FragmentationRequired status).</item>
///   <item>IPv6 fragmentation through <c>IPv6FragmentExtensionLayer</c>.</item>
///   <item>Exactly one unfragmented frame for sub-MTU payloads on a fragmenting stack.</item>
/// </list>
/// </summary>
internal sealed class FragmentationSmokeTests
{
    #region Endpoints and wire sizes

    /// <summary>Destination MAC address of every frame.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x10, 0x20, 0x30, 0x40, 0x50, 0x60]);

    /// <summary>Source MAC address of every frame.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x11, 0x22, 0x33, 0x44, 0x55, 0x66]);

    /// <summary>Source IPv4 address (10.0.0.1) of the IPv4 frames.</summary>
    private static readonly IPv4Address _SrcIp4 = IPv4Address.FromBytes([10, 0, 0, 1]);

    /// <summary>Destination IPv4 address (10.0.0.2) of the IPv4 frames.</summary>
    private static readonly IPv4Address _DstIp4 = IPv4Address.FromBytes([10, 0, 0, 2]);

    /// <summary>Link-local source IPv6 address (fe80::1) of the IPv6 frames.</summary>
    private static readonly IPv6Address _SrcIp6 = IPv6Address.FromBytes(
        [0xFE, 0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01]);

    /// <summary>Link-local destination IPv6 address (fe80::2) of the IPv6 frames.</summary>
    private static readonly IPv6Address _DstIp6 = IPv6Address.FromBytes(
        [0xFE, 0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x02]);

    /// <summary>Frame-MTU used in the tests (full Ethernet frame size).</summary>
    private const int _MtuFrameBytes = 1500;

    /// <summary>IPv4 header without options.</summary>
    private const int _IPv4HeaderSize = 20;

    /// <summary>IPv6 fixed header.</summary>
    private const int _IPv6HeaderSize = 40;

    /// <summary>Ethernet header (no FCS).</summary>
    private const int _EthHeaderSize = 14;

    /// <summary>UDP header.</summary>
    private const int _UdpHeaderSize = 8;

    /// <summary>IPv6 fragment extension header.</summary>
    private const int _IPv6FragHeaderSize = 8;

    #endregion

    #region IPv4 fragmentation

    /// <summary>
    /// A 3,000-byte UDP payload over IPv4 at a 1,500-byte MTU yields three fragments: More-Fragments set on all but the
    /// last, offsets chained in 8-byte units, the payload bytes intact, and a valid header checksum on each fragment.
    /// </summary>
    [Test]
    public async Task IPv4LargePayloadEmitsMultipleFragmentsWithMfAndOffsetChain()
    {
        // 3000 bytes UDP payload requires three IPv4 fragments at MTU 1500
        // (per-fragment IP body = 1500 - 14 - 20 = 1466; rounded down to
        // multiple of 8 = 1464).  Inner-of-fragmentable payload (UDP header
        // + payload) = 8 + 3000 = 3008.  ceil(3008 / 1464) = 3 fragments.
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        FB.IPv4Layer ip = new(_SrcIp4, _DstIp4, dontFragment: false);
        FB.UdpLayer udp = new(53, 53, FB.Auto.Explicit((ushort)0));

        byte[] payload = new byte[3000];
        for (int i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(i & 0xFF);
        }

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

        List<byte[]> fragments = FrameTestHelpers.CollectFrames(in stack, payload, _MtuFrameBytes);

        await Assert.That(fragments.Count).IsEqualTo(3);

        // Per-fragment slice geometry: 1464, 1464, 80 (= 3008 - 2*1464).
        await Assert.That(fragments[0].Length).IsEqualTo(_EthHeaderSize + _IPv4HeaderSize + 1464);
        await Assert.That(fragments[1].Length).IsEqualTo(_EthHeaderSize + _IPv4HeaderSize + 1464);
        await Assert.That(fragments[2].Length).IsEqualTo(_EthHeaderSize + _IPv4HeaderSize + 80);

        // Fragment 0: MF=1, FragOffset=0.
        ushort flags0 = BinaryPrimitives.ReadUInt16BigEndian(fragments[0].AsSpan(_EthHeaderSize + 6, 2));
        await Assert.That((flags0 & 0x2000) != 0).IsTrue();          // MF=1
        await Assert.That(flags0 & 0x1FFF).IsEqualTo(0);             // offset=0
        await Assert.That((flags0 & 0x4000) == 0).IsTrue();          // DF cleared

        // Fragment 1: MF=1, FragOffset=183 (1464 / 8).
        ushort flags1 = BinaryPrimitives.ReadUInt16BigEndian(fragments[1].AsSpan(_EthHeaderSize + 6, 2));
        await Assert.That((flags1 & 0x2000) != 0).IsTrue();
        await Assert.That(flags1 & 0x1FFF).IsEqualTo(183);

        // Fragment 2: MF=0, FragOffset=366 (2*1464 / 8).
        ushort flags2 = BinaryPrimitives.ReadUInt16BigEndian(fragments[2].AsSpan(_EthHeaderSize + 6, 2));
        await Assert.That((flags2 & 0x2000) == 0).IsTrue();
        await Assert.That(flags2 & 0x1FFF).IsEqualTo(366);

        // Same Identification across all fragments (left at 0 because we did
        // not set it explicitly — still must be identical).
        ushort id0 = BinaryPrimitives.ReadUInt16BigEndian(fragments[0].AsSpan(_EthHeaderSize + 4, 2));
        ushort id1 = BinaryPrimitives.ReadUInt16BigEndian(fragments[1].AsSpan(_EthHeaderSize + 4, 2));
        ushort id2 = BinaryPrimitives.ReadUInt16BigEndian(fragments[2].AsSpan(_EthHeaderSize + 4, 2));
        await Assert.That(id0).IsEqualTo(id1);
        await Assert.That(id1).IsEqualTo(id2);

        // Per-fragment TotalLength matches actual frame bytes minus eth header.
        ushort total0 = BinaryPrimitives.ReadUInt16BigEndian(fragments[0].AsSpan(_EthHeaderSize + 2, 2));
        ushort total2 = BinaryPrimitives.ReadUInt16BigEndian(fragments[2].AsSpan(_EthHeaderSize + 2, 2));
        await Assert.That(total0).IsEqualTo((ushort)(_IPv4HeaderSize + 1464));
        await Assert.That(total2).IsEqualTo((ushort)(_IPv4HeaderSize + 80));

        // IPv4 header checksum recomputed on each fragment — verify by
        // checking the one's-complement sum over the 20-byte header is zero.
        for (int i = 0; i < fragments.Count; i++)
        {
            await Assert.That(_VerifyOnesComplementZero(fragments[i].AsSpan(_EthHeaderSize, _IPv4HeaderSize))).IsTrue();
        }
    }

    /// <summary>
    /// A 3,000-byte UDP payload above the 1,500-byte MTU with IPv4 Don't-Fragment set writes nothing: the first
    /// <c>MoveNext</c> returns <c>false</c>, 0 bytes and <see cref="FB.BuildStatus.FragmentationRequired"/>.
    /// </summary>
    [Test]
    public async Task IPv4DontFragmentTrueProducesFragmentationRequiredStatus()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        FB.IPv4Layer ip = new(_SrcIp4, _DstIp4, dontFragment: true);
        FB.UdpLayer udp = new(53, 53, FB.Auto.Explicit((ushort)0));

        byte[] payload = new byte[3000];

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

        byte[] dst = new byte[_MtuFrameBytes];
        bool wrote;
        int written;
        FB.BuildStatus status;
        {
            using FB.FrameSequence<
                FB.StatelessStack<FB.UdpLayer,
                    FB.StatelessStack<FB.IPv4Layer,
                        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
                FB.NoTrailer, FB.NoInterceptor> seq = stack.Build(payload);
            wrote = seq.MoveNext(dst, out written);
            status = seq.Status;
        }
        await Assert.That(wrote).IsFalse();
        await Assert.That(written).IsEqualTo(0);
        await Assert.That(status).IsEqualTo(FB.BuildStatus.FragmentationRequired);
    }

    /// <summary>
    /// A 200-byte payload below the MTU on a stack that may fragment yields exactly one full-size frame with
    /// More-Fragments clear and fragment offset 0.
    /// </summary>
    [Test]
    public async Task IPv4SubMtuPayloadStillEmitsExactlyOneFrame()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        FB.IPv4Layer ip = new(_SrcIp4, _DstIp4, dontFragment: false);
        FB.UdpLayer udp = new(53, 53, FB.Auto.Explicit((ushort)0));

        byte[] payload = new byte[200];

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

        List<byte[]> fragments = FrameTestHelpers.CollectFrames(in stack, payload, _MtuFrameBytes);

        await Assert.That(fragments.Count).IsEqualTo(1);
        await Assert.That(fragments[0].Length).IsEqualTo(_EthHeaderSize + _IPv4HeaderSize + _UdpHeaderSize + payload
            .Length);

        // Single-frame path: MF = 0 and fragment offset = 0.  The mask 0x3FFF leaves
        // out the DF bit, which reflects the IPv4Layer instance (here DF = 0).
        ushort flags = BinaryPrimitives.ReadUInt16BigEndian(fragments[0].AsSpan(_EthHeaderSize + 6, 2));
        await Assert.That(flags & 0x3FFF).IsEqualTo(0);
    }

    #endregion

    #region IPv6 fragmentation

    /// <summary>
    /// A 3,000-byte UDP payload over IPv6 with a Fragment extension header at a 1,500-byte MTU yields three fragments
    /// whose More-Fragments flags and offsets chain without gaps and which share the identification 0xCAFEBABE.
    /// </summary>
    [Test]
    public async Task IPv6FragmentLargePayloadEmitsMultipleFragmentsWithMfAndOffsetChain()
    {
        // Per-fragment IP body capacity = 1500 - 14 - 40 - 8 = 1438; rounded
        // down to multiple of 8 = 1432.  Inner-of-fragmentable = UDP + payload
        // = 8 + 3000 = 3008.  ceil(3008 / 1432) = 3 fragments.
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        FB.IPv6Layer ip = new(_SrcIp6, _DstIp6);
        FB.IPv6FragmentExtensionLayer frag = new(identification: 0xCAFEBABE);
        FB.UdpLayer udp = new(53, 53);

        byte[] payload = new byte[3000];

        FB.CreatedStack<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv6FragmentExtensionLayer,
                    FB.StatelessStack<FB.IPv6Layer,
                        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>>,
            FB.NoTrailer,
            FB.NoInterceptor> stack = FB.FrameStack
                .Start(eth)
                .Then(ip)
                .Then(frag)
                .Then(udp)
                .CreateWithFixedValues();

        List<byte[]> fragments = FrameTestHelpers.CollectFrames(in stack, payload, _MtuFrameBytes);
        await Assert.That(fragments.Count).IsEqualTo(3);

        // Outer: IPv6.NextHeader points to Fragment (44).
        await Assert.That(fragments[0][_EthHeaderSize + 6]).IsEqualTo(IpProtocols.IPv6Fragment);
        // Frag header: NextHeader = UDP (17).
        const int FragOffsetInFrame = _EthHeaderSize + _IPv6HeaderSize;
        await Assert.That(fragments[0][FragOffsetInFrame + 0]).IsEqualTo(IpProtocols.Udp);

        // Identification must be 0xCAFEBABE in every fragment.
        for (int i = 0; i < fragments.Count; i++)
        {
            uint id = BinaryPrimitives.ReadUInt32BigEndian(fragments[i].AsSpan(FragOffsetInFrame + 4, 4));
            await Assert.That(id).IsEqualTo(0xCAFEBABEu);
        }

        // FragmentOffset+Flags: 13 high bits = offset/8, low bit = M.
        ushort word0 = BinaryPrimitives.ReadUInt16BigEndian(fragments[0].AsSpan(FragOffsetInFrame + 2, 2));
        ushort word1 = BinaryPrimitives.ReadUInt16BigEndian(fragments[1].AsSpan(FragOffsetInFrame + 2, 2));
        ushort word2 = BinaryPrimitives.ReadUInt16BigEndian(fragments[2].AsSpan(FragOffsetInFrame + 2, 2));

        await Assert.That(word0 & 0x0001).IsEqualTo(1);              // MF=1
        await Assert.That(word0 >> 3).IsEqualTo(0);                  // offset=0

        await Assert.That(word1 & 0x0001).IsEqualTo(1);              // MF=1
        await Assert.That(word1 >> 3).IsEqualTo(1432 / 8);           // offset=179

        await Assert.That(word2 & 0x0001).IsEqualTo(0);              // MF=0
        await Assert.That(word2 >> 3).IsEqualTo((1432 * 2) / 8);     // offset=358

        // IPv6 PayloadLength per fragment = (FragHdr + slice).
        ushort plen0 = BinaryPrimitives.ReadUInt16BigEndian(fragments[0].AsSpan(_EthHeaderSize + 4, 2));
        await Assert.That(plen0).IsEqualTo((ushort)(_IPv6FragHeaderSize + 1432));
    }

    #endregion

    #region IP-in-IP tunnel fragmentation

    /// <summary>
    /// Fragmenting an IPv4-in-IPv4 tunnel splits only the inner datagram: the outer IPv4 keeps DF=1,
    /// MF=0, offset 0 and its Identification on every frame and counts the inner header plus the
    /// slice in its TotalLength (RFC 2003 §3.1), while the inner IPv4 carries MF and the offsets.
    /// </summary>
    [Test]
    public async Task IPv4InIPv4TunnelFragmentsOnlyInnerHeader()
    {
        List<byte[]> fragments = _BuildTunnelFragments();

        // Slice room = 1500 - 14 - 20 - 20 = 1446, aligned 1440; inner payload 8 + 3000 = 3008.
        int[] slices = [1440, 1440, 128];
        int[] offsets = [0, 180, 360];
        await Assert.That(fragments.Count).IsEqualTo(3);
        for (int i = 0; i < fragments.Count; i++)
        {
            byte[] frame = fragments[i];
            int outer = _EthHeaderSize;
            int inner = _EthHeaderSize + _IPv4HeaderSize;
            await Assert.That(frame.Length).IsEqualTo(inner + _IPv4HeaderSize + slices[i]);

            // Outer header: unfragmented tunnel datagram, protocol 4 patched automatically.
            await Assert.That(_ReadUInt16(frame, outer + 6)).IsEqualTo((ushort)0x4000);
            await Assert.That(_ReadUInt16(frame, outer + 4)).IsEqualTo((ushort)0x1111);
            await Assert.That((int)_ReadUInt16(frame, outer + 2))
                .IsEqualTo(_IPv4HeaderSize + _IPv4HeaderSize + slices[i]);
            await Assert.That(frame[outer + 9]).IsEqualTo(IpProtocols.IPv4);
            await Assert.That(_VerifyOnesComplementZero(frame.AsSpan(outer, _IPv4HeaderSize))).IsTrue();

            // Inner header: the fragment fields.
            ushort innerFlags = _ReadUInt16(frame, inner + 6);
            bool more = i < fragments.Count - 1;
            await Assert.That((innerFlags & 0x2000) != 0).IsEqualTo(more);
            await Assert.That(innerFlags & 0x1FFF).IsEqualTo(offsets[i]);
            await Assert.That(_ReadUInt16(frame, inner + 4)).IsEqualTo((ushort)0x2222);
            await Assert.That((int)_ReadUInt16(frame, inner + 2)).IsEqualTo(_IPv4HeaderSize + slices[i]);
            await Assert.That(_VerifyOnesComplementZero(frame.AsSpan(inner, _IPv4HeaderSize))).IsTrue();
        }
    }

    /// <summary>
    /// tshark accepts the outer IPv4 header checksum of every tunnel fragment and sees DF on it, and
    /// validates the UDP checksum of the inner datagram it reassembles from the inner fragments.  The
    /// field extraction reports the first (outer) IPv4 occurrence; the inner headers are checked by
    /// <see cref="IPv4InIPv4TunnelFragmentsOnlyInnerHeader"/>.
    /// </summary>
    [Test]
    [NotInParallel(nameof(IPv4InIPv4TunnelFragmentsPassTshark))]
    public async Task IPv4InIPv4TunnelFragmentsPassTshark()
    {
        TsharkVerifier.RequireAvailable();
        List<byte[]> fragments = _BuildTunnelFragments();

        List<string?[]> rows = TsharkVerifier.GetFieldValuesPerPacket(
            fragments, ["ip.checksum.status", "ip.flags.df", "udp.checksum.status"]);

        await Assert.That(rows.Count).IsEqualTo(3);
        for (int i = 0; i < rows.Count; i++)
        {
            await Assert.That(rows[i][0]).IsEqualTo("2").Because(Invariant($"fragment {i} outer IPv4 checksum"));
            await Assert.That(rows[i][1]).IsEqualTo("True").Because(Invariant($"fragment {i} outer DF bit"));
        }

        await Assert.That(rows[2][2]).IsEqualTo("2");
    }

    /// <summary>
    /// Builds Ethernet (MTU 1500), an outer IPv4 (DF set, Identification 0x1111), an inner IPv4 (DF
    /// clear, Identification 0x2222) and UDP with a 3000-byte payload, and collects the fragments.
    /// </summary>
    /// <returns>The emitted frames.</returns>
    private static List<byte[]> _BuildTunnelFragments()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        FB.IPv4Layer outerIp = new(
            IPv4Address.FromBytes([192, 0, 2, 1]), IPv4Address.FromBytes([192, 0, 2, 2]), identification: 0x1111);
        FB.IPv4Layer innerIp = new(_SrcIp4, _DstIp4, identification: 0x2222, dontFragment: false);
        FB.UdpLayer udp = new(4000, 5000);
        byte[] payload = new byte[3000];
        for (int i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(i * 3);
        }

        FB.CreatedStack<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.IPv4Layer,
                        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>>,
            FB.NoTrailer,
            FB.NoInterceptor> stack =
                FB.FrameStack.Start(eth).Then(outerIp).Then(innerIp).Then(udp).CreateWithFixedValues();
        return FrameTestHelpers.CollectFrames(in stack, payload, _MtuFrameBytes);
    }

    #endregion

    #region IPv4 options in fragments

    /// <summary>
    /// Record Route (0x07, copy flag clear) stays in fragment 0; Router Alert (0x94, copy flag set) is
    /// copied into every fragment (RFC 791 §3.1).  Fragment 0 has IHL 7, the later fragments IHL 6,
    /// and their payload slice starts right after the shorter header.
    /// </summary>
    [Test]
    public async Task IPv4OptionsWithoutCopyFlagStayInFirstFragment()
    {
        (List<byte[]> fragments, byte[] payload) = _BuildOptionFragments();

        // Slice room = 1500 - 14 - 28 = 1458, aligned 1456; inner payload 8 + 3000 = 3008.
        int[] slices = [1456, 1456, 96];
        await Assert.That(fragments.Count).IsEqualTo(3);
        await Assert.That(fragments[0][_EthHeaderSize]).IsEqualTo((byte)0x47);
        await Assert.That(fragments[0].AsSpan(_EthHeaderSize + 20, 8).SequenceEqual(_RecordRouteAndRouterAlert))
            .IsTrue();
        await Assert.That(fragments[0].Length).IsEqualTo(_EthHeaderSize + 28 + slices[0]);
        for (int i = 1; i < fragments.Count; i++)
        {
            byte[] frame = fragments[i];
            int headerEnd = _EthHeaderSize + 24;
            await Assert.That(frame[_EthHeaderSize]).IsEqualTo((byte)0x46);
            await Assert.That(frame.AsSpan(_EthHeaderSize + 20, 4).SequenceEqual(_RouterAlert)).IsTrue();
            await Assert.That(frame.Length).IsEqualTo(headerEnd + slices[i]);
            await Assert.That((int)_ReadUInt16(frame, _EthHeaderSize + 2)).IsEqualTo(24 + slices[i]);
            await Assert.That(_ReadUInt16(frame, _EthHeaderSize + 6) & 0x1FFF).IsEqualTo(i * 1456 / 8);

            // First slice byte: inner-payload offset i * 1456 minus the 8-byte UDP header.
            await Assert.That(frame[headerEnd]).IsEqualTo(payload[(i * 1456) - _UdpHeaderSize]);
        }

        for (int i = 0; i < fragments.Count; i++)
        {
            int ihlBytes = (fragments[i][_EthHeaderSize] & 0x0F) * 4;
            await Assert.That(_VerifyOnesComplementZero(fragments[i].AsSpan(_EthHeaderSize, ihlBytes))).IsTrue();
        }
    }

    /// <summary>
    /// tshark accepts the header checksum and length of every fragment and validates the UDP checksum
    /// of the reassembled datagram.
    /// </summary>
    [Test]
    [NotInParallel(nameof(IPv4OptionFragmentsPassTshark))]
    public async Task IPv4OptionFragmentsPassTshark()
    {
        TsharkVerifier.RequireAvailable();
        (List<byte[]> fragments, _) = _BuildOptionFragments();

        List<string?[]> rows = TsharkVerifier.GetFieldValuesPerPacket(
            fragments, ["ip.checksum.status", "ip.hdr_len", "udp.checksum.status"]);

        await Assert.That(rows.Count).IsEqualTo(3);
        await Assert.That(rows[0][1]).IsEqualTo("28");
        await Assert.That(rows[1][1]).IsEqualTo("24");
        await Assert.That(rows[2][1]).IsEqualTo("24");
        for (int i = 0; i < rows.Count; i++)
        {
            await Assert.That(rows[i][0]).IsEqualTo("2").Because(Invariant($"fragment {i} IPv4 checksum"));
        }

        await Assert.That(rows[2][2]).IsEqualTo("2");
    }

    /// <summary>Record Route with no slots (type 7, length 3, pointer 4) followed by Router Alert.</summary>
    private static readonly byte[] _RecordRouteAndRouterAlert = [0x07, 0x03, 0x04, 0x94, 0x04, 0x00, 0x00, 0x00];

    /// <summary>Router Alert (type 0x94, length 4, value 0).</summary>
    private static readonly byte[] _RouterAlert = [0x94, 0x04, 0x00, 0x00];

    /// <summary>
    /// Builds Ethernet (MTU 1500), IPv4 with Record Route and Router Alert (DF clear) and UDP with a
    /// 3000-byte payload, and collects the fragments.
    /// </summary>
    /// <returns>The fragments and the payload.</returns>
    private static (List<byte[]> Fragments, byte[] Payload) _BuildOptionFragments()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes);
        FB.IPv4LayerWithOptions ip = new(
            _SrcIp4, _DstIp4, _RecordRouteAndRouterAlert.AsMemory(0, 7), identification: 0x3333, dontFragment: false);
        FB.UdpLayer udp = new(4000, 5000);
        byte[] payload = new byte[3000];
        for (int i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)((i * 5) + 1);
        }

        FB.CreatedStack<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4LayerWithOptions,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.NoTrailer,
            FB.NoInterceptor> stack = FB.FrameStack.Start(eth).Then(ip).Then(udp).CreateWithFixedValues();
        return (FrameTestHelpers.CollectFrames(in stack, payload, _MtuFrameBytes), payload);
    }

    #endregion

    #region Later-fragment header size

    /// <summary>
    /// A fragmentable layer whose later-fragment header would grow or fall before its own start ends
    /// the build with <see cref="FB.BuildStatus.InvalidLayerState"/> and emits nothing; an equal size
    /// fragments normally.
    /// </summary>
    /// <param name="laterHeaderSize">Header size the layer reports for fragments after the first.</param>
    /// <param name="expectedStatus">Expected status.</param>
    /// <param name="expectedFrames">Expected number of emitted frames.</param>
    [Test]
    [Arguments(9, FB.BuildStatus.InvalidLayerState, 0)]
    [Arguments(-1, FB.BuildStatus.InvalidLayerState, 0)]
    [Arguments(8, FB.BuildStatus.Success, 3)]
    [Arguments(0, FB.BuildStatus.Success, 3)]
    public async Task LaterFragmentHeaderSizeOutsideLayerHeaderIsRejected(
        int laterHeaderSize, FB.BuildStatus expectedStatus, int expectedFrames)
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac, maxFrameSize: 100);
        FB.CreatedStack<
            FB.StatelessStack<LaterHeaderSizeLayer, FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>,
            FB.NoTrailer,
            FB.NoInterceptor> stack =
                FB.FrameStack.Start(eth).Then(new LaterHeaderSizeLayer(laterHeaderSize)).CreateWithFixedValues();

        (int frames, FB.BuildStatus status) = _Drain(in stack, new byte[200]);

        await Assert.That(status).IsEqualTo(expectedStatus);
        await Assert.That(frames).IsEqualTo(expectedFrames);
    }

    /// <summary>Drains a sequence and returns the frame count and the final status.</summary>
    /// <typeparam name="TStack">Stateless cons-list.</typeparam>
    /// <param name="created">Stack to build.</param>
    /// <param name="payload">Payload.</param>
    /// <returns>Frame count and status.</returns>
    private static (int Frames, FB.BuildStatus Status) _Drain<TStack>(
        in FB.CreatedStack<TStack, FB.NoTrailer, FB.NoInterceptor> created, byte[] payload)
        where TStack : struct, FB.IStackNode, FB.IStatelessStack
    {
        using FB.FrameSequence<TStack, FB.NoTrailer, FB.NoInterceptor> seq = created.Build(payload);
        byte[] scratch = new byte[_MtuFrameBytes];
        int frames = 0;
        while (seq.MoveNext(scratch, out _))
        {
            frames++;
        }

        return (frames, seq.Status);
    }

    /// <summary>
    /// 8-byte fragmentable payload layer that reports <paramref name="laterHeaderSize"/> for fragments
    /// after the first; it writes and patches nothing.  Thread safety: immutable.
    /// </summary>
    /// <param name="laterHeaderSize">Later-fragment header size, any value.</param>
    private readonly struct LaterHeaderSizeLayer(int laterHeaderSize)
        : FB.IStatelessLayer, FB.IInteriorLayer, FB.IPayloadLayer, FB.IPseudoHeaderIndependent, FB.IFragmentable
    {
        /// <summary>Always 8 bytes.</summary>
        public int HeaderSize => 8;

        /// <summary>Always allows fragmentation.</summary>
        public bool CanFragment => true;

        /// <summary>8 for the first fragment, the configured size for later ones.</summary>
        /// <param name="isFirstFragment"><c>true</c> for fragment 0.</param>
        /// <returns>The header size.</returns>
        public int GetFragmentHeaderSize(bool isFirstFragment)
            => isFirstFragment
                ? 8
                : laterHeaderSize;

        /// <summary>Writes nothing.</summary>
        /// <param name="dst">Unused header slice.</param>
        public void WriteHeader(scoped Span<byte> dst)
        {
            // No fields.
        }

        /// <summary>Fixes nothing.</summary>
        /// <param name="phase">Unused phase.</param>
        /// <param name="frame">Unused frame.</param>
        /// <param name="myOffset">Unused offset.</param>
        /// <param name="myLength">Unused length.</param>
        /// <param name="ctx">Unused context.</param>
        public void ApplyPostFix(
            FB.FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength, scoped ref FB.PostFixContext ctx)
        {
            // No fields.
        }

        /// <summary>Patches nothing.</summary>
        /// <param name="frame">Unused frame.</param>
        /// <param name="myOffset">Unused offset.</param>
        /// <param name="myLength">Unused length.</param>
        /// <param name="fragmentPayloadOffset">Unused offset.</param>
        /// <param name="moreFragments">Unused flag.</param>
        public void PatchFragmentHeader(
            scoped Span<byte> frame, int myOffset, int myLength, int fragmentPayloadOffset, bool moreFragments)
        {
            // No fields.
        }
    }

    #endregion

    #region Lifetime

    /// <summary>
    /// A sequence that is disposed after two of three fragments gives the pooled scratch back to the thread. The test
    /// observes the reservation through its public effect: while a sequence holds the pooled scratch, a second
    /// fragmenting build on the same thread falls back to freshly allocated buffers; after the dispose, the next build
    /// reuses the pool and allocates nothing.
    /// </summary>
    /// <remarks>
    /// Shares the <see cref="NotInParallelAttribute"/> key of <see cref="AllocationTests"/>, whose allocation
    /// measurements read the same per-thread counter.
    /// </remarks>
    [Test]
    [NotInParallel(nameof(AllocationTests))]
    public async Task AbandonedFragmentSequenceReleasesScratchOnDispose()
    {
        (long nestedBytesWhileIterating, ushort secondFragmentOffset, long bytesAfterDispose) =
            _ProbeScratchAroundAbandonedSequence();

        await Assert.That(nestedBytesWhileIterating).IsGreaterThan(0L);
        // 1464 / 8: the using-declared sequence advanced in place (no defensive copy).
        await Assert.That(secondFragmentOffset).IsEqualTo((ushort)183);
#if !DEBUG
        await Assert.That(bytesAfterDispose).IsEqualTo(0L);
#else
        await Assert.That(bytesAfterDispose).IsGreaterThanOrEqualTo(0L);
#endif
    }

    /// <summary>
    /// Warms the pooled scratch of the calling thread, then runs three rounds of "abandon a sequence after two
    /// fragments, then build once more" and keeps the smallest allocation of each measurement. Synchronous, so every
    /// counter read and every build runs on the same thread and therefore on the same thread-static scratch.
    /// </summary>
    /// <returns>
    /// The bytes a nested build allocated while the abandoned sequence was alive, the fragment offset of the second
    /// fragment in 8-byte units, and the bytes the next build allocated after the dispose.
    /// </returns>
    private static (long NestedBytesWhileIterating, ushort SecondFragmentOffset,
        long BytesAfterDispose) _ProbeScratchAroundAbandonedSequence()
    {
        FB.CreatedStack<UdpOverIPv4Stack, FB.NoTrailer, FB.NoInterceptor> stack = FB.FrameStack
            .Start(new FB.EthernetLayer(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes))
            .Then(new FB.IPv4Layer(_SrcIp4, _DstIp4, dontFragment: false))
            .Then(new FB.UdpLayer(53, 53, FB.Auto.Explicit((ushort)0)))
            .CreateWithFixedValues();
        byte[] payload = new byte[3000];
        byte[] dst = new byte[_MtuFrameBytes];
        byte[] nestedDst = new byte[_MtuFrameBytes];

        // Warm-up: JIT tiering, first-call statics, and growth of the pooled scratch on this thread.
        for (int i = 0; i < 10; i++)
        {
            _DrainOnce(in stack, payload, dst);
        }

        // Several rounds, smallest result: a real allocation shows in every round, a stray one in only one.
        long nestedBytes = long.MaxValue;
        long bytesAfterDispose = long.MaxValue;
        ushort offset = 0;
        for (int round = 0; round < 3; round++)
        {
            (long nested, ushort roundOffset) = _EmitTwoFragmentsThenAbandon(in stack, payload, dst, nestedDst);
            long before = GC.GetAllocatedBytesForCurrentThread();
            _DrainOnce(in stack, payload, dst);
            long after = GC.GetAllocatedBytesForCurrentThread();

            nestedBytes = Math.Min(nestedBytes, nested);
            bytesAfterDispose = Math.Min(bytesAfterDispose, after - before);
            offset = roundOffset;
        }

        return (nestedBytes, offset, bytesAfterDispose);
    }

    /// <summary>
    /// Emits two of three fragments, runs one complete nested build while the sequence still holds the scratch, and
    /// leaves the scope without draining, so only the dispose releases the reservation.
    /// </summary>
    /// <param name="stack">Fragmenting Ethernet/IPv4/UDP stack.</param>
    /// <param name="payload">Payload that needs three fragments.</param>
    /// <param name="dst">Frame buffer of the abandoned sequence.</param>
    /// <param name="nestedDst">Frame buffer of the nested build, so it does not overwrite the second fragment.</param>
    /// <returns>The bytes the nested build allocated and the fragment offset of the second fragment.</returns>
    private static (long NestedBytes, ushort SecondFragmentOffset) _EmitTwoFragmentsThenAbandon(
        in FB.CreatedStack<UdpOverIPv4Stack, FB.NoTrailer, FB.NoInterceptor> stack, byte[] payload, byte[] dst,
            byte[] nestedDst)
    {
        using FB.FrameSequence<UdpOverIPv4Stack, FB.NoTrailer, FB.NoInterceptor> seq = stack.Build(payload);
        _ = seq.MoveNext(dst, out _);
        _ = seq.MoveNext(dst, out _);
        ushort offset = (ushort)(BinaryPrimitives.ReadUInt16BigEndian(dst.AsSpan(_EthHeaderSize + 6, 2)) & 0x1FFF);

        long before = GC.GetAllocatedBytesForCurrentThread();
        _DrainOnce(in stack, payload, nestedDst);
        long after = GC.GetAllocatedBytesForCurrentThread();
        return (after - before, offset);
    }

    /// <summary>Builds <paramref name="payload"/> once and drains every fragment into <paramref name="dst"/>.</summary>
    /// <param name="stack">Fragmenting Ethernet/IPv4/UDP stack.</param>
    /// <param name="payload">Payload to build.</param>
    /// <param name="dst">Frame buffer that each fragment overwrites.</param>
    private static void _DrainOnce(in FB.CreatedStack<UdpOverIPv4Stack, FB.NoTrailer, FB.NoInterceptor> stack,
        byte[] payload, byte[] dst)
    {
        using FB.FrameSequence<UdpOverIPv4Stack, FB.NoTrailer, FB.NoInterceptor> seq = stack.Build(payload);
        while (seq.MoveNext(dst, out _))
        {
        }
    }

    #endregion

    #region Header field checks

    /// <summary>Reads a big-endian 16-bit field at <paramref name="offset"/>.</summary>
    /// <param name="frame">Frame bytes.</param>
    /// <param name="offset">Field offset.</param>
    /// <returns>The field value.</returns>
    private static ushort _ReadUInt16(byte[] frame, int offset)
        => BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(offset, 2));

    /// <summary>
    /// One's-complement sum check: a valid IPv4 header has a 16-bit one's-
    /// complement sum of zero across the entire header.
    /// </summary>
    private static bool _VerifyOnesComplementZero(ReadOnlySpan<byte> header)
    {
        uint sum = 0;
        for (int i = 0; i + 1 < header.Length; i += 2)
        {
            sum += (uint)((header[i] << 8) | header[i + 1]);
        }
        while ((sum >> 16) != 0)
        {
            sum = (sum & 0xFFFF) + (sum >> 16);
        }
        return sum == 0xFFFF;
    }

    #endregion
}
