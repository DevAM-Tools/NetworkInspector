// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Tests;

/// <summary>Exercises the real thread-local address scopes during dispatch, including another stack with packet id
/// zero.</summary>
internal sealed class ProtocolCacheTests
{
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TunnelReportsItsInnerAddressesOnlyToThePacketBeingParsed(bool innerIpv6)
    {
        using Stack other = ProtocolTestHelper.BuildStack();
        Packet foreign = ProtocolTestHelper.ParseFrame(other, [], 0, Timestamp.FromMillis(0));
        AddressProbe probe = new(foreign);
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        ProtocolRegistration.RegisterStandardProtocols(builder);
        ProtocolId id = builder.RegisterProtocol(probe);
        builder.RegisterParserInU64TableByName(IPv4Protocol.IpProtoTableName, 253, id);
        byte tunnelType = innerIpv6 ? (byte)41 : (byte)4;
        builder.RegisterParserInU64TableByName(IPv4Protocol.IpProtoTableName, tunnelType, builder.GetProtocolId(
            innerIpv6
            ? "ipv6"
            : "ip")!.Value);
        using Stack stack = builder.Build();
        EthernetLayer eth = new(default, default);
        IPv4Layer outer = new(new IPv4Address(1), new IPv4Address(2), protocol: tunnelType);
        IPv4Layer inner4 = new(new IPv4Address(3), new IPv4Address(4), protocol: 253);
        IPv6Layer inner6 = new(new IPv6Address(5, 6), new IPv6Address(7, 8), nextHeader: 253);
        byte[] frame = innerIpv6
            ? FrameStack.Start(eth).Then(outer).Then(inner6).CreateWithFixedValues().EmitFrame([42])
            : FrameStack.Start(eth).Then(outer).Then(inner4).CreateWithFixedValues().EmitFrame([42]);
        Packet own = ProtocolTestHelper.ParseFrame(stack, frame, 0, Timestamp.FromMillis(0));
        bool lingering = IPv4Protocol.TryGetCachedAddresses(own, out _, out _) || IPv6Protocol.TryGetCachedAddresses(
            own, out _, out _);

        await Assert.That(probe.Calls).IsEqualTo(1);
        await Assert.That(probe.ForeignMatched).IsFalse();
        await Assert.That(probe.Source4.RawValue).IsEqualTo(innerIpv6 ? 1U : 3U);
        await Assert.That(probe.Destination4.RawValue).IsEqualTo(innerIpv6 ? 2U : 4U);
        await Assert.That(probe.Found6).IsEqualTo(innerIpv6);
        if (innerIpv6)
        {
            await Assert.That(probe.Source6).IsEqualTo(new IPv6Address(5, 6));
            await Assert.That(probe.Destination6).IsEqualTo(new IPv6Address(7, 8));
        }
        await Assert.That(lingering).IsFalse();
    }

    private sealed class AddressProbe(Packet foreign) : IProtocol
    {
        public string Name => "ipaddressprobe";
        public string UiName => "IP address probe";
        internal int Calls { get; private set; }
        internal bool ForeignMatched { get; private set; }
        internal IPv4Address Source4 { get; private set; }
        internal IPv4Address Destination4 { get; private set; }
        internal bool Found6 { get; private set; }
        internal IPv6Address Source6 { get; private set; }
        internal IPv6Address Destination6 { get; private set; }

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            Calls++;
            ForeignMatched = IPv4Protocol.TryGetCachedAddresses(foreign, out _, out _) || IPv6Protocol
                .TryGetCachedAddresses(foreign, out _, out _);
            IPv4Protocol.TryGetCachedAddresses(parentField.Packet, out IPv4Address src4, out IPv4Address dst4);
            Source4 = src4;
            Destination4 = dst4;
            Found6 = IPv6Protocol.TryGetCachedAddresses(parentField.Packet, out IPv6Address src6, out IPv6Address dst6);
            Source6 = src6;
            Destination6 = dst6;
            return data.Length;
        }
    }
}
