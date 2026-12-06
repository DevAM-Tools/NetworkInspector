// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Stacks;

/// <summary>
/// Next-protocol auto-patching by namespace: the write walk writes the inner layer's value from the
/// outer layer's field namespace, so the same IPv4 layer gives EtherType 0x0800 to Ethernet and IP
/// protocol 4 to an outer IPv4 (RFC 2003), and IPv6 gives 0x86DD and 41 (RFC 4213).
/// </summary>
internal sealed class ProtocolNamespaceTests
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

    /// <summary>IPv6 source address (2001:db8::1).</summary>
    private static readonly IPv6Address _SrcIp6 = IPv6Address.FromBytes(
        [0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1]);

    /// <summary>IPv6 destination address (2001:db8::2).</summary>
    private static readonly IPv6Address _DstIp6 = IPv6Address.FromBytes(
        [0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2]);

    /// <summary>The Ethernet layer every test starts with.</summary>
    private static readonly EthernetLayer _Eth = new(_DstMac, _SrcMac);

    /// <summary>An IPv4 layer with an automatic Protocol field.</summary>
    private static readonly IPv4Layer _Ip4 = new(_SrcIp4, _DstIp4);

    /// <summary>An IPv6 layer with an automatic Next Header field.</summary>
    private static readonly IPv6Layer _Ip6 = new(_SrcIp6, _DstIp6);

    /// <summary>Offset of the EtherType inside the Ethernet header.</summary>
    private const int _EtherTypeOffset = 12;

    /// <summary>Offset of the Protocol field inside an IPv4 header.</summary>
    private const int _IPv4ProtocolOffset = 9;

    /// <summary>Offset of the Next Header field inside an IPv6 header.</summary>
    private const int _IPv6NextHeaderOffset = 6;

    #endregion

    #region IP-in-IP

    /// <summary>IPv4 inside IPv4 with an automatic Protocol field writes 4 (RFC 2003); Ethernet gets 0x0800.</summary>
    [Test]
    public async Task IPv4InIPv4WritesProtocolFour()
    {
        byte[] frame = _Build(FrameStack.Start(_Eth).Then(_Ip4).Then(_Ip4)
            .CreateWithFixedValues());

        await Assert.That(_ReadUInt16(frame, _EtherTypeOffset)).IsEqualTo(EtherTypes.IPv4);
        await Assert.That(frame[WireSizes.Ethernet + _IPv4ProtocolOffset]).IsEqualTo(IpProtocols.IPv4);
    }

    /// <summary>IPv6 inside IPv4 (6in4) writes 41 (RFC 4213).</summary>
    [Test]
    public async Task IPv6InIPv4WritesProtocolFortyOne()
    {
        byte[] frame = _Build(FrameStack.Start(_Eth).Then(_Ip4).Then(_Ip6)
            .CreateWithFixedValues());

        await Assert.That(frame[WireSizes.Ethernet + _IPv4ProtocolOffset]).IsEqualTo(IpProtocols.IPv6);
    }

    /// <summary>IPv4 inside IPv6 writes Next Header 4; Ethernet gets 0x86DD.</summary>
    [Test]
    public async Task IPv4InIPv6WritesNextHeaderFour()
    {
        byte[] frame = _Build(FrameStack.Start(_Eth).Then(_Ip6).Then(_Ip4)
            .CreateWithFixedValues());

        await Assert.That(_ReadUInt16(frame, _EtherTypeOffset)).IsEqualTo(EtherTypes.IPv6);
        await Assert.That(frame[WireSizes.Ethernet + _IPv6NextHeaderOffset]).IsEqualTo(IpProtocols.IPv4);
    }

    /// <summary>IPv6 inside IPv6 (RFC 2473) writes Next Header 41.</summary>
    [Test]
    public async Task IPv6InIPv6WritesNextHeaderFortyOne()
    {
        byte[] frame = _Build(FrameStack.Start(_Eth).Then(_Ip6).Then(_Ip6)
            .CreateWithFixedValues());

        await Assert.That(frame[WireSizes.Ethernet + _IPv6NextHeaderOffset]).IsEqualTo(IpProtocols.IPv6);
    }

    /// <summary>A pinned outer Protocol field wins over the tunnelled layer's value.</summary>
    [Test]
    public async Task IPv4InIPv4KeepsPinnedProtocol()
    {
        IPv4Layer outer = new(_SrcIp4, _DstIp4, protocol: Auto.Explicit((byte)99));
        byte[] frame = _Build(FrameStack.Start(_Eth).Then(outer).Then(_Ip4).CreateWithFixedValues());

        await Assert.That(frame[WireSizes.Ethernet + _IPv4ProtocolOffset]).IsEqualTo((byte)99);
    }

    /// <summary>
    /// Mixed (stateful) stacks use the same pairing: ICMPv4 inside an auto-ID IPv4 gets protocol 1, and
    /// ICMPv6 inside an auto-ID IPv6 fragment header gets Next Header 58 with a valid build.
    /// </summary>
    [Test]
    public async Task MixedStacksPatchNetworkChildren()
    {
        IcmpV4EchoLayer echo4 = new();
        IcmpV6EchoLayer echo6 = new();
        IPv6FragmentExtensionLayerWithAutoId fragment = new();
        (byte[] v4Frame, BuildStatus v4Status) = _BuildSession(StatefulFrameStack.CreateForSession(
            FrameStack.Start(_Eth).Then(new IPv4LayerWithAutoIpId(_SrcIp4, _DstIp4)).Then(echo4)));
        (byte[] v6Frame, BuildStatus v6Status) = _BuildSession(StatefulFrameStack.CreateForSession(
            FrameStack.Start(_Eth).Then(_Ip6).Then(fragment).Then(echo6)));

        await Assert.That(v4Status).IsEqualTo(BuildStatus.Success);
        await Assert.That(v4Frame[WireSizes.Ethernet + _IPv4ProtocolOffset]).IsEqualTo(IpProtocols.Icmp);
        await Assert.That(v6Status).IsEqualTo(BuildStatus.Success);
        await Assert.That(v6Frame[WireSizes.Ethernet + WireSizes.IPv6]).IsEqualTo(IpProtocols.IcmpV6);
    }

    #endregion

    #region Link and network children

    /// <summary>VLAN writes its TPID into Ethernet and the inner IPv6 EtherType into its own field.</summary>
    [Test]
    public async Task VlanCarriesIPv6EtherType()
    {
        byte[] frame = _Build(FrameStack.Start(_Eth).Then(new VlanLayer(10)).Then(_Ip6)
            .CreateWithFixedValues());

        await Assert.That(_ReadUInt16(frame, _EtherTypeOffset)).IsEqualTo((ushort)0x8100);
        await Assert.That(_ReadUInt16(frame, WireSizes.Ethernet + 2)).IsEqualTo(EtherTypes.IPv6);
    }

    /// <summary>ARP over Ethernet writes EtherType 0x0806.</summary>
    [Test]
    public async Task ArpWritesArpEtherType()
    {
        byte[] frame = _Build(FrameStack.Start(_Eth).Then(new ArpLayer(1, _SrcMac, _SrcIp4, _DstMac, _DstIp4))
            .CreateWithFixedValues());

        await Assert.That(_ReadUInt16(frame, _EtherTypeOffset)).IsEqualTo(EtherTypes.Arp);
    }

    /// <summary>ICMPv4 over IPv4 writes protocol 1.</summary>
    [Test]
    public async Task IcmpV4WritesProtocolOne()
    {
        IcmpV4EchoLayer echo = new();
        byte[] frame = _Build(FrameStack.Start(_Eth).Then(_Ip4).Then(echo).CreateWithFixedValues());

        await Assert.That(frame[WireSizes.Ethernet + _IPv4ProtocolOffset]).IsEqualTo(IpProtocols.Icmp);
    }

    /// <summary>A SNAP LLC header takes the EtherType of the IPv4 layer inside it.</summary>
    [Test]
    public async Task SnapLlcCarriesIPv4EtherType()
    {
        LlcLayer llc = LlcLayer.CreateSnap();
        byte[] frame = _Build(FrameStack.Start(_Eth).Then(llc).Then(_Ip4).CreateWithFixedValues());

        await Assert.That(_ReadUInt16(frame, WireSizes.Ethernet + 6)).IsEqualTo(EtherTypes.IPv4);
    }

    #endregion

    #region Capability values

    /// <summary>Every layer with an EtherType field consumes the EtherType namespace; IP layers the IP one.</summary>
    [Test]
    public async Task ConsumersReportTheirFieldNamespace()
    {
        await Assert.That(default(EthernetLayer).ConsumedNamespace).IsEqualTo(ProtocolNamespace.EtherType);
        await Assert.That(default(LinuxSllLayer).ConsumedNamespace).IsEqualTo(ProtocolNamespace.EtherType);
        await Assert.That(default(LinuxSll2Layer).ConsumedNamespace).IsEqualTo(ProtocolNamespace.EtherType);
        await Assert.That(default(LlcLayer).ConsumedNamespace).IsEqualTo(ProtocolNamespace.EtherType);
        await Assert.That(default(VlanLayer).ConsumedNamespace).IsEqualTo(ProtocolNamespace.EtherType);
        await Assert.That(default(IPv4Layer).ConsumedNamespace).IsEqualTo(ProtocolNamespace.IpProtocol);
        await Assert.That(default(IPv4LayerWithOptions).ConsumedNamespace).IsEqualTo(ProtocolNamespace.IpProtocol);
        await Assert.That(default(IPv4LayerWithAutoIpId).ConsumedNamespace).IsEqualTo(ProtocolNamespace.IpProtocol);
        await Assert.That(default(IPv6Layer).ConsumedNamespace).IsEqualTo(ProtocolNamespace.IpProtocol);
        await Assert.That(default(IPv6HopByHopLayer).ConsumedNamespace).IsEqualTo(ProtocolNamespace.IpProtocol);
        await Assert.That(default(IPv6RoutingLayer).ConsumedNamespace).IsEqualTo(ProtocolNamespace.IpProtocol);
        await Assert.That(default(IPv6DestinationOptionsLayer).ConsumedNamespace)
            .IsEqualTo(ProtocolNamespace.IpProtocol);
        await Assert.That(default(IPv6FragmentExtensionLayer).ConsumedNamespace)
            .IsEqualTo(ProtocolNamespace.IpProtocol);
        await Assert.That(default(IPv6FragmentExtensionLayerWithAutoId).ConsumedNamespace)
            .IsEqualTo(ProtocolNamespace.IpProtocol);
    }

    /// <summary>Link children report their EtherType: IPv4 0x0800, IPv6 0x86DD, ARP 0x0806, VLAN its TPID.</summary>
    [Test]
    public async Task LinkChildrenReportTheirEtherType()
    {
        await Assert.That(default(IPv4Layer).EtherType).IsEqualTo(EtherTypes.IPv4);
        await Assert.That(default(IPv4LayerWithOptions).EtherType).IsEqualTo(EtherTypes.IPv4);
        await Assert.That(default(IPv4LayerWithAutoIpId).EtherType).IsEqualTo(EtherTypes.IPv4);
        await Assert.That(default(IPv6Layer).EtherType).IsEqualTo(EtherTypes.IPv6);
        await Assert.That(default(ArpLayer).EtherType).IsEqualTo(EtherTypes.Arp);
        await Assert.That(new VlanLayer(10).EtherType).IsEqualTo((ushort)0x8100);
        await Assert.That(new VlanLayer(10, isQinQ: true).EtherType).IsEqualTo((ushort)0x88A8);
    }

    /// <summary>Network children report their IP protocol number (IANA), tunnelled IP 4 and 41.</summary>
    [Test]
    public async Task NetworkChildrenReportTheirIpProtocol()
    {
        await Assert.That(default(IPv4Layer).IpProtocol).IsEqualTo(IpProtocols.IPv4);
        await Assert.That(default(IPv4LayerWithOptions).IpProtocol).IsEqualTo(IpProtocols.IPv4);
        await Assert.That(default(IPv4LayerWithAutoIpId).IpProtocol).IsEqualTo(IpProtocols.IPv4);
        await Assert.That(default(IPv6Layer).IpProtocol).IsEqualTo(IpProtocols.IPv6);
        await Assert.That(default(IPv6HopByHopLayer).IpProtocol).IsEqualTo(IpProtocols.IPv6HopByHop);
        await Assert.That(default(IPv6RoutingLayer).IpProtocol).IsEqualTo(IpProtocols.IPv6Routing);
        await Assert.That(default(IPv6DestinationOptionsLayer).IpProtocol)
            .IsEqualTo(IpProtocols.IPv6DestinationOptions);
        await Assert.That(default(IPv6FragmentExtensionLayer).IpProtocol).IsEqualTo(IpProtocols.IPv6Fragment);
        await Assert.That(default(IPv6FragmentExtensionLayerWithAutoId).IpProtocol).IsEqualTo(IpProtocols.IPv6Fragment);
        await Assert.That(default(IcmpV4Layer).IpProtocol).IsEqualTo(IpProtocols.Icmp);
        await Assert.That(default(IcmpV4EchoLayer).IpProtocol).IsEqualTo(IpProtocols.Icmp);
        await Assert.That(default(IcmpV4DestUnreachLayer).IpProtocol).IsEqualTo(IpProtocols.Icmp);
        await Assert.That(default(IcmpV4RedirectLayer).IpProtocol).IsEqualTo(IpProtocols.Icmp);
        await Assert.That(default(IcmpV4TimeExceededLayer).IpProtocol).IsEqualTo(IpProtocols.Icmp);
        await Assert.That(default(IcmpV6Layer).IpProtocol).IsEqualTo(IpProtocols.IcmpV6);
        await Assert.That(default(IcmpV6EchoLayer).IpProtocol).IsEqualTo(IpProtocols.IcmpV6);
        await Assert.That(default(IcmpV6NeighborAdvertisementLayer).IpProtocol).IsEqualTo(IpProtocols.IcmpV6);
        await Assert.That(default(IcmpV6NeighborSolicitationLayer).IpProtocol).IsEqualTo(IpProtocols.IcmpV6);
        await Assert.That(default(IcmpV6RouterAdvertisementLayer).IpProtocol).IsEqualTo(IpProtocols.IcmpV6);
        await Assert.That(default(IcmpV6RouterSolicitationLayer).IpProtocol).IsEqualTo(IpProtocols.IcmpV6);
        await Assert.That(default(TcpLayer).IpProtocol).IsEqualTo(IpProtocols.Tcp);
        await Assert.That(default(TcpLayerWithOptions).IpProtocol).IsEqualTo(IpProtocols.Tcp);
        await Assert.That(default(TcpLayerWithAutoSequence).IpProtocol).IsEqualTo(IpProtocols.Tcp);
        await Assert.That(default(TcpStreamLayer).IpProtocol).IsEqualTo(IpProtocols.Tcp);
        await Assert.That(default(UdpLayer).IpProtocol).IsEqualTo(IpProtocols.Udp);
    }

    #endregion

    #region Payload children

    /// <summary>
    /// A payload layer has no value in the outer field's namespace: Ethernet under an LLC header and
    /// IPv4 under SOME/IP keep the zero their header writer put there.
    /// </summary>
    [Test]
    public async Task PayloadChildLeavesNextProtocolFieldUnpatched()
    {
        byte[] llcFrame = _Build(FrameStack.Start(_Eth).Then(LlcLayer.CreateSnap()).CreateWithFixedValues());
        byte[] someIpFrame = _Build(FrameStack.Start(_Eth).Then(_Ip4).Then(new SomeIpLayer(1, 2))
            .CreateWithFixedValues());

        await Assert.That(_ReadUInt16(llcFrame, _EtherTypeOffset)).IsEqualTo((ushort)0);
        await Assert.That(someIpFrame[WireSizes.Ethernet + _IPv4ProtocolOffset]).IsEqualTo((byte)0);
    }

    #endregion

    #region Frame building and field reading fixtures

    /// <summary>Builds the single frame of <paramref name="stack"/> without payload.</summary>
    /// <typeparam name="TStack">Stateless cons-list.</typeparam>
    /// <param name="stack">Stack to build.</param>
    /// <returns>The frame bytes.</returns>
    /// <exception cref="InvalidOperationException">The build did not emit a frame.</exception>
    private static byte[] _Build<TStack>(CreatedStack<TStack, NoTrailer, NoInterceptor> stack)
        where TStack : struct, IStackNode, IStatelessStack
    {
        byte[] frame = new byte[stack.HeaderSize];
        using FrameSequence<TStack, NoTrailer, NoInterceptor> sequence = stack.Build([]);
        if (!sequence.MoveNext(frame, out _))
        {
            throw new InvalidOperationException(Invariant($"No frame was built: {sequence.Status}."));
        }

        return frame;
    }

    /// <summary>Builds the first packet of a session over <paramref name="stack"/> without payload.</summary>
    /// <typeparam name="TStack">Mixed cons-list.</typeparam>
    /// <param name="stack">Stack to build.</param>
    /// <returns>The frame bytes and the build status.</returns>
    private static (byte[] Frame, BuildStatus Status) _BuildSession<TStack>(
        StatefulCreatedStack<TStack, NoTrailer, NoInterceptor> stack)
        where TStack : struct, IStackNode
    {
        byte[] frame = new byte[stack.HeaderSize];
        using Session<TStack, NoTrailer, NoInterceptor> session = stack.OpenSession();
        using StatefulFrameSequence<TStack, NoTrailer, NoInterceptor> sequence = session.NextPacket([]);
        _ = sequence.MoveNext(frame, out _);
        return (frame, sequence.Status);
    }

    /// <summary>Reads a big-endian 16-bit field.</summary>
    /// <param name="frame">Frame bytes.</param>
    /// <param name="offset">Field offset.</param>
    /// <returns>The field value.</returns>
    private static ushort _ReadUInt16(byte[] frame, int offset)
        => BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(offset, 2));

    #endregion
}
