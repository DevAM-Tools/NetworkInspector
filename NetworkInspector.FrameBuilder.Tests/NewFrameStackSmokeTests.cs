// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder.Tests;

/// <summary>
/// Smoke tests for the cons-list <see cref="FB.FrameStack"/>
/// composition API.  Verifies the canonical Eth/IPv4/UDP path end-to-end
/// (length, EtherType, IP-Protocol, IPv4 header checksum, UDP length) against
/// field values computed by hand from the wire format.
/// </summary>
internal sealed class NewFrameStackSmokeTests
{
    #region Shared frame inputs

    /// <summary>Destination MAC address of every frame.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>Source MAC address of every frame.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Sample payload used to make every variable-width field non-zero.</summary>
    private static readonly byte[] _Payload = [0xDE, 0xAD, 0xBE, 0xEF, 0x01, 0x02, 0x03, 0x04];

    #endregion

    #region Auto-patched structural fields

    /// <summary>
    /// An Ethernet/IPv4/UDP frame with an 8-byte payload has the summed length, EtherType 0x0800, IP protocol 17, the
    /// patched IPv4 Total Length and UDP Length, and an IPv4 header checksum that verifies to 0.
    /// </summary>
    [Test]
    public async Task EthIPv4UdpHasCorrectStructuralFields()
    {
        IPv4Address srcIp = new(0x0A000001);
        IPv4Address dstIp = new(0x0A000002);

        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4Layer ip = new(srcIp, dstIp);
        // Explicit checksum 0 = "no checksum" (UDP/IPv4 only); avoids depending on
        // pseudo-header computation for the structural-fields assertion.
        FB.UdpLayer udp = new(5353, 5353, FB.Auto.Explicit((ushort)0));

        FB.CreatedStack<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.NoTrailer,
            FB.NoInterceptor> created = FB.FrameStack
                .Start(eth)
                .Then(ip)
                .Then(udp)
                .CreateWithFixedValues();

        byte[] frame = new byte[created.HeaderSize + _Payload.Length];
        (_, int len, _) = FrameTestHelpers.EmitOnce(in created, _Payload, frame);

        // Total length = 14 (Eth) + 20 (IPv4) + 8 (UDP) + payload.
        await Assert.That(len).IsEqualTo(14 + 20 + 8 + _Payload.Length);

        // EtherType = IPv4 (auto-patched from IPv4Layer.ProtocolType).
        ushort etherType = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(12, 2));
        await Assert.That(etherType).IsEqualTo((ushort)EtherTypes.IPv4);

        // IP Protocol field = UDP (auto-patched from UdpLayer.ProtocolType).
        await Assert.That(frame[14 + 9]).IsEqualTo((byte)IpProtocols.Udp);

        // IP TotalLength = 20 + 8 + payload (post-fix Length phase).
        ushort totalLen = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(14 + 2, 2));
        await Assert.That(totalLen).IsEqualTo((ushort)(20 + 8 + _Payload.Length));

        // IP header checksum verifies to 0 (post-fix OuterChecksum phase).
        ushort ipChecksum = ChecksumUtils.IPv4Header(frame.AsSpan(14, 20));
        await Assert.That(ipChecksum).IsEqualTo((ushort)0);

        // UDP Length = 8 + payload (post-fix Length phase).
        ushort udpLen = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(14 + 20 + 4, 2));
        await Assert.That(udpLen).IsEqualTo((ushort)(8 + _Payload.Length));
    }

    /// <summary>
    /// IP-in-IP tunnel (RFC 2003): outer IPv4 carries an inner IPv4 datagram
    /// as protocol 4.  The <c>Then(...)</c> network overload permits it because
    /// the inner IPv4 is an <see cref="INetworkChild"/> and the outer IPv4 an
    /// <see cref="IAcceptsNetworkChild"/>.  This test pins the outer Protocol to
    /// 4 explicitly; the automatic value is covered by
    /// <c>ProtocolNamespaceTests.IPv4InIPv4WritesProtocolFour</c>.
    /// </summary>
    [Test]
    public async Task IPv4InIPv4CompilesWithExplicitProtocolField()
    {
        IPv4Address tunnelSrc = new(0x0A000001);
        IPv4Address tunnelDst = new(0x0A000002);
        IPv4Address innerSrc = new(0xAC100001);
        IPv4Address innerDst = new(0xAC100002);

        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        // Outer IPv4: pin protocol=4 (IP-in-IP per IANA / RFC 2003).
        FB.IPv4Layer outerIp = new(tunnelSrc, tunnelDst, protocol: FB.Auto.Explicit((byte)4));
        FB.IPv4Layer innerIp = new(innerSrc, innerDst);

        FB.CreatedStack<
            FB.StatelessStack<FB.IPv4Layer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.NoTrailer,
            FB.NoInterceptor> created = FB.FrameStack
                .Start(eth)
                .Then(outerIp)
                .Then(innerIp)
                .CreateWithFixedValues();

        // Inner payload is empty for this minimal smoke test.
        byte[] frame = new byte[created.HeaderSize];
        (_, int len, _) = FrameTestHelpers.EmitOnce(in created, [], frame);

        // Total length = 14 (Eth) + 20 (outer IPv4) + 20 (inner IPv4).
        await Assert.That(len).IsEqualTo(14 + 20 + 20);

        // Outer EtherType auto-patched to IPv4.
        ushort etherType = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(12, 2));
        await Assert.That(etherType).IsEqualTo((ushort)EtherTypes.IPv4);

        // Outer IPv4 Protocol must be 4 (IP-in-IP), pinned by the user.
        await Assert.That(frame[14 + 9]).IsEqualTo((byte)4);

        // Outer IPv4 TotalLength = 20 + 20 = 40.
        ushort outerTotalLen = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(14 + 2, 2));
        await Assert.That(outerTotalLen).IsEqualTo((ushort)(20 + 20));

        // Inner IPv4 TotalLength = 20 (header only, no payload).
        ushort innerTotalLen = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(14 + 20 + 2, 2));
        await Assert.That(innerTotalLen).IsEqualTo((ushort)20);

        // Both IPv4 header checksums must verify to 0.
        await Assert.That(ChecksumUtils.IPv4Header(frame.AsSpan(14, 20))).IsEqualTo((ushort)0);
        await Assert.That(ChecksumUtils.IPv4Header(frame.AsSpan(14 + 20, 20))).IsEqualTo((ushort)0);
    }

    #endregion
}
