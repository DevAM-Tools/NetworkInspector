// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Stacks;

/// <summary>
/// Post-fix failure reporting: a status a layer sets in any of the five fix phases ends the build
/// with that status and emits nothing, on the single-frame, the fragmenting and the segmenting path;
/// and a transport without a usable pseudo-header reports <see cref="BuildStatus.InvalidLayerState"/>
/// instead of throwing inside <c>MoveNext</c>.
/// </summary>
internal sealed class PostFixStatusTests
{
    #region Configuration and state

    /// <summary>Destination MAC of every test frame.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x02, 0, 0, 0, 0, 0x01]);

    /// <summary>Source MAC of every test frame.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x02, 0, 0, 0, 0, 0x02]);

    /// <summary>IPv4 source address.</summary>
    private static readonly IPv4Address _SrcIp4 = new(0x0A000001);

    /// <summary>IPv4 destination address.</summary>
    private static readonly IPv4Address _DstIp4 = new(0x0A000002);

    /// <summary>Frame MTU of the fragmenting and segmenting tests.</summary>
    private const int _Mtu = 1500;

    #endregion

    #region Fix-phase status

    /// <summary>A failure in any phase of a single-frame build ends it without a frame.</summary>
    /// <param name="phase">Phase in which the layer fails.</param>
    [Test]
    [Arguments(FixPhase.Length)]
    [Arguments(FixPhase.PublishPseudoHeader)]
    [Arguments(FixPhase.InnerChecksum)]
    [Arguments(FixPhase.OuterChecksum)]
    [Arguments(FixPhase.Trailer)]
    public async Task SingleFrameFailureInAnyPhaseEndsBuild(FixPhase phase)
    {
        CreatedStack<
            StatelessStack<FailingPhaseLayer,
                StatelessStack<UdpLayer, StatelessStack<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
                .Then(new IPv4Layer(_SrcIp4, _DstIp4)).Then(new UdpLayer(1, 2)).Then(new FailingPhaseLayer(phase))
                .CreateWithFixedValues();

        (int frames, BuildStatus status) = _Drain(in stack, new byte[10]);

        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
        await Assert.That(frames).IsEqualTo(0);
    }

    /// <summary>
    /// IP fragmentation: a failure of a layer inside IPv4 in a phase that runs on the unfragmented
    /// datagram or on every fragment (Trailer) ends the build before the first fragment.
    /// </summary>
    /// <param name="phase">Phase in which the inner layer fails.</param>
    [Test]
    [Arguments(FixPhase.Length)]
    [Arguments(FixPhase.PublishPseudoHeader)]
    [Arguments(FixPhase.InnerChecksum)]
    [Arguments(FixPhase.Trailer)]
    public async Task FragmentingInnerFailureEndsBuild(FixPhase phase)
    {
        CreatedStack<
            StatelessStack<FailingPhaseLayer,
                StatelessStack<UdpLayer, StatelessStack<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac, maxFrameSize: _Mtu))
                .Then(new IPv4Layer(_SrcIp4, _DstIp4, dontFragment: false)).Then(new UdpLayer(1, 2))
                .Then(new FailingPhaseLayer(phase)).CreateWithFixedValues();

        (int frames, BuildStatus status) = _Drain(in stack, new byte[3000]);

        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
        await Assert.That(frames).IsEqualTo(0);
    }

    /// <summary>
    /// IP fragmentation: a failure of the outermost layer in a per-fragment phase (its length, its
    /// header checksum, the trailer) ends the build before the first fragment.
    /// </summary>
    /// <param name="phase">Phase in which the outer layer fails.</param>
    [Test]
    [Arguments(FixPhase.Length)]
    [Arguments(FixPhase.OuterChecksum)]
    [Arguments(FixPhase.Trailer)]
    public async Task FragmentingOuterFailureEndsBuild(FixPhase phase)
    {
        CreatedStack<
            StatelessStack<UdpLayer, StatelessStack<IPv4Layer, StatelessStack<FailingLinkLayer, StackEnd>>>,
            NoTrailer, NoInterceptor> stack = FrameStack.Start(new FailingLinkLayer(phase))
                .Then(new IPv4Layer(_SrcIp4, _DstIp4, dontFragment: false)).Then(new UdpLayer(1, 2))
                .CreateWithFixedValues();

        (int frames, BuildStatus status) = _Drain(in stack, new byte[3000]);

        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
        await Assert.That(frames).IsEqualTo(0);
    }

    /// <summary>
    /// Application segmentation: every segment runs every phase, so a failure of a layer outer to
    /// SOME/IP-TP in any phase ends the build before the first segment.
    /// </summary>
    /// <param name="phase">Phase in which the layer fails.</param>
    [Test]
    [Arguments(FixPhase.Length)]
    [Arguments(FixPhase.PublishPseudoHeader)]
    [Arguments(FixPhase.InnerChecksum)]
    [Arguments(FixPhase.OuterChecksum)]
    [Arguments(FixPhase.Trailer)]
    public async Task SegmentingFailureInAnyPhaseEndsBuild(FixPhase phase)
    {
        CreatedStack<
            StatelessStack<SomeIpTpLayer,
                StatelessStack<FailingPhaseLayer,
                    StatelessStack<UdpLayer, StatelessStack<IPv4Layer, StatelessStack<EthernetLayer, StackEnd>>>>>,
            NoTrailer, NoInterceptor> stack = FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac, maxFrameSize: _Mtu))
                .Then(new IPv4Layer(_SrcIp4, _DstIp4)).Then(new UdpLayer(1, 2)).Then(new FailingPhaseLayer(phase))
                .Then(new SomeIpTpLayer(0x1234, 1)).CreateWithFixedValues();

        (int frames, BuildStatus status) = _Drain(in stack, new byte[3000]);

        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
        await Assert.That(frames).IsEqualTo(0);
    }

    #endregion

    #region Pseudo-header

    /// <summary>
    /// TCP, TCP with options and UDP over a carrier that publishes no pseudo-header report
    /// <see cref="BuildStatus.InvalidLayerState"/>; a pinned checksum needs no pseudo-header.
    /// </summary>
    [Test]
    public async Task TransportWithoutPseudoHeaderReportsInvalidLayerState()
    {
        SilentProviderLayer silent = new();
        byte[] nops = [1, 1, 1, 1];
        BuildStatus udp = _Status(FrameStack.Start(silent).Then(new UdpLayer(1, 2)).CreateWithFixedValues());
        BuildStatus udpPinned = _Status(
            FrameStack.Start(silent).Then(new UdpLayer(1, 2, Auto.Explicit((ushort)0x1234))).CreateWithFixedValues());
        BuildStatus tcp = _Status(FrameStack.Start(silent).Then(new TcpLayer(1, 2)).CreateWithFixedValues());
        BuildStatus tcpOptions = _Status(
            FrameStack.Start(silent).Then(new TcpLayerWithOptions(1, 2, new TcpOptions(nops))).CreateWithFixedValues());

        await Assert.That(udp).IsEqualTo(BuildStatus.InvalidLayerState);
        await Assert.That(udpPinned).IsEqualTo(BuildStatus.Success);
        await Assert.That(tcp).IsEqualTo(BuildStatus.InvalidLayerState);
        await Assert.That(tcpOptions).IsEqualTo(BuildStatus.InvalidLayerState);
    }

    /// <summary>The stateful auto-sequence TCP layer reports a missing pseudo-header the same way.</summary>
    [Test]
    public async Task AutoSequenceTcpWithoutPseudoHeaderReportsInvalidLayerState()
    {
        (bool wrote, int written, BuildStatus status) = _EmitAutoSequenceOverSilentProvider();

        await Assert.That(wrote).IsFalse();
        await Assert.That(written).IsEqualTo(0);
        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
    }

    /// <summary>
    /// ICMPv6 needs an IPv6 pseudo-header: over a carrier that publishes none, and over an IPv6
    /// extension header placed on IPv4 (which publishes an IPv4 one), every ICMPv6 layer reports
    /// <see cref="BuildStatus.InvalidLayerState"/>.
    /// </summary>
    [Test]
    public async Task IcmpV6WithoutIPv6PseudoHeaderReportsInvalidLayerState()
    {
        SilentProviderLayer silent = new();
        IcmpV6EchoLayer echo = new();
        IPv6HopByHopLayer hopByHop = new();
        IcmpV6RouterSolicitationLayer solicitation = new();
        BuildStatus echoSilent = _Status(FrameStack.Start(silent).Then(echo).CreateWithFixedValues());
        BuildStatus echoOverIPv4 = _Status(FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
            .Then(new IPv4Layer(_SrcIp4, _DstIp4)).Then(hopByHop).Then(echo).CreateWithFixedValues());
        BuildStatus genericSilent = _Status(
            FrameStack.Start(silent).Then(new IcmpV6Layer(128)).CreateWithFixedValues());
        BuildStatus solicitationSilent = _Status(FrameStack.Start(silent).Then(solicitation).CreateWithFixedValues());

        await Assert.That(echoSilent).IsEqualTo(BuildStatus.InvalidLayerState);
        await Assert.That(echoOverIPv4).IsEqualTo(BuildStatus.InvalidLayerState);
        await Assert.That(genericSilent).IsEqualTo(BuildStatus.InvalidLayerState);
        await Assert.That(solicitationSilent).IsEqualTo(BuildStatus.InvalidLayerState);
    }

    /// <summary>A pinned ICMPv6 checksum needs no pseudo-header.</summary>
    [Test]
    public async Task IcmpV6PinnedChecksumNeedsNoPseudoHeader()
    {
        SilentProviderLayer silent = new();
        BuildStatus status = _Status(FrameStack.Start(silent)
            .Then(new IcmpV6RouterSolicitationLayer(Auto.Explicit((ushort)0xBEEF))).CreateWithFixedValues());

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
    }

    /// <summary>Emits one packet of an auto-sequence TCP layer over <see cref="SilentProviderLayer"/>.</summary>
    /// <returns>Whether a frame was written, its length and the status.</returns>
    private static (bool Wrote, int Written, BuildStatus Status) _EmitAutoSequenceOverSilentProvider()
    {
        SilentProviderLayer silent = new();
        StatefulCreatedStack<
            Stack<TcpLayerWithAutoSequence, StatelessStack<SilentProviderLayer, StackEnd>>,
            NoTrailer, NoInterceptor> stack =
            StatefulFrameStack.CreateForSession(FrameStack.Start(silent).Then(new TcpLayerWithAutoSequence(1, 2)));
        byte[] buffer = new byte[stack.HeaderSize];
        using Session<
            Stack<TcpLayerWithAutoSequence, StatelessStack<SilentProviderLayer, StackEnd>>,
            NoTrailer, NoInterceptor> session =
            stack.OpenSession();
        using StatefulFrameSequence<
            Stack<TcpLayerWithAutoSequence, StatelessStack<SilentProviderLayer, StackEnd>>,
            NoTrailer, NoInterceptor> sequence =
            session.NextPacket([]);
        bool wrote = sequence.MoveNext(buffer, out int written);
        return (wrote, written, sequence.Status);
    }

    #endregion

    #region Build and drain fixtures

    /// <summary>Builds <paramref name="stack"/> with a 4-byte payload and returns the status.</summary>
    /// <typeparam name="TStack">Stateless cons-list.</typeparam>
    /// <param name="stack">Stack to build.</param>
    /// <returns>The build status.</returns>
    private static BuildStatus _Status<TStack>(CreatedStack<TStack, NoTrailer, NoInterceptor> stack)
        where TStack : struct, IStackNode, IStatelessStack
        => _Drain(in stack, [1, 2, 3, 4]).Status;

    /// <summary>Drains a sequence and returns the frame count and the final status.</summary>
    /// <typeparam name="TStack">Stateless cons-list.</typeparam>
    /// <param name="stack">Stack to build.</param>
    /// <param name="payload">Payload.</param>
    /// <returns>Frame count and status.</returns>
    private static (int Frames, BuildStatus Status) _Drain<TStack>(
        in CreatedStack<TStack, NoTrailer, NoInterceptor> stack, byte[] payload)
        where TStack : struct, IStackNode, IStatelessStack
    {
        using FrameSequence<TStack, NoTrailer, NoInterceptor> sequence = stack.Build(payload);
        byte[] buffer = new byte[stack.HeaderSize + payload.Length];
        int frames = 0;
        while (sequence.MoveNext(buffer, out _))
        {
            frames++;
        }

        return (frames, sequence.Status);
    }

    #endregion

    #region Test layers

    /// <summary>
    /// 4-byte payload layer that sets <see cref="BuildStatus.InvalidLayerState"/> in one fix phase; it
    /// accepts further payload layers inside it.  Thread safety: immutable.
    /// </summary>
    /// <param name="failIn">Phase in which the layer reports the failure.</param>
    private readonly struct FailingPhaseLayer(FixPhase failIn)
        : IStatelessLayer, IInteriorLayer, IPayloadLayer, IPseudoHeaderIndependent
    {
        /// <summary>Always 4 bytes.</summary>
        public int HeaderSize => 4;

        /// <summary>Writes nothing.</summary>
        /// <param name="dst">Unused header slice.</param>
        public void WriteHeader(scoped Span<byte> dst)
        {
            // No fields.
        }

        /// <summary>Sets the failure status in the configured phase.</summary>
        /// <param name="phase">Current phase.</param>
        /// <param name="frame">Unused frame.</param>
        /// <param name="myOffset">Unused offset.</param>
        /// <param name="myLength">Unused length.</param>
        /// <param name="ctx">Context that receives the status.</param>
        public void ApplyPostFix(
            FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength, scoped ref PostFixContext ctx)
        {
            if (phase == failIn)
            {
                ctx.Status = BuildStatus.InvalidLayerState;
            }
        }
    }

    /// <summary>
    /// 14-byte root link layer with an EtherType field and a 1500-byte MTU that sets
    /// <see cref="BuildStatus.InvalidLayerState"/> in one fix phase.  Thread safety: immutable.
    /// </summary>
    /// <param name="failIn">Phase in which the layer reports the failure.</param>
    private readonly struct FailingLinkLayer(FixPhase failIn)
        : IStatelessLayer, IRootLayer, IInteriorLayer, IPseudoHeaderIndependent, IAcceptsLinkChild, IProvidesMtu
    {
        /// <summary>Always 14 bytes.</summary>
        public int HeaderSize => 14;

        /// <summary>Always 1500 bytes.</summary>
        public ushort LinkMtu => _Mtu;

        /// <summary>EtherType namespace.</summary>
        public ProtocolNamespace ConsumedNamespace => ProtocolNamespace.EtherType;

        /// <summary>Writes nothing.</summary>
        /// <param name="dst">Unused header slice.</param>
        public void WriteHeader(scoped Span<byte> dst)
        {
            // No fields.
        }

        /// <summary>Patches nothing.</summary>
        /// <param name="frame">Unused frame.</param>
        /// <param name="myOffset">Unused offset.</param>
        /// <param name="nextProtocol">Unused value.</param>
        public void PatchNextProtocol(scoped Span<byte> frame, int myOffset, ushort nextProtocol)
        {
            // No field.
        }

        /// <summary>Sets the failure status in the configured phase.</summary>
        /// <param name="phase">Current phase.</param>
        /// <param name="frame">Unused frame.</param>
        /// <param name="myOffset">Unused offset.</param>
        /// <param name="myLength">Unused length.</param>
        /// <param name="ctx">Context that receives the status.</param>
        public void ApplyPostFix(
            FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength, scoped ref PostFixContext ctx)
        {
            if (phase == failIn)
            {
                ctx.Status = BuildStatus.InvalidLayerState;
            }
        }
    }

    /// <summary>
    /// Root layer that claims to publish an IPv6 pseudo-header and to carry an IP protocol field but
    /// publishes nothing, as a broken custom carrier would.  Thread safety: immutable.
    /// </summary>
    private readonly struct SilentProviderLayer
        : IStatelessLayer, IRootLayer, IInteriorLayer, IPseudoHeaderIndependent,
            IAcceptsNetworkChild, IProvidesIPv6PseudoHeader
    {
        /// <summary>Always 20 bytes.</summary>
        public int HeaderSize => 20;

        /// <summary>IP protocol namespace.</summary>
        public ProtocolNamespace ConsumedNamespace => ProtocolNamespace.IpProtocol;

        /// <summary>Writes nothing.</summary>
        /// <param name="dst">Unused header slice.</param>
        public void WriteHeader(scoped Span<byte> dst)
        {
            // No fields.
        }

        /// <summary>Patches nothing.</summary>
        /// <param name="frame">Unused frame.</param>
        /// <param name="myOffset">Unused offset.</param>
        /// <param name="nextProtocol">Unused value.</param>
        public void PatchNextProtocol(scoped Span<byte> frame, int myOffset, ushort nextProtocol)
        {
            // No field.
        }

        /// <summary>Publishes nothing in any phase.</summary>
        /// <param name="phase">Unused phase.</param>
        /// <param name="frame">Unused frame.</param>
        /// <param name="myOffset">Unused offset.</param>
        /// <param name="myLength">Unused length.</param>
        /// <param name="ctx">Unused context.</param>
        public void ApplyPostFix(
            FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength, scoped ref PostFixContext ctx)
        {
            // Deliberately no pseudo-header.
        }
    }

    #endregion
}
