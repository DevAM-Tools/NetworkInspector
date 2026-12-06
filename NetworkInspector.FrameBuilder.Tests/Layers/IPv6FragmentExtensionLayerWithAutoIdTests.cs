// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

using AutoFragmentStack = FB.Stack<
    FB.UdpLayer, FB.Stack<FB.IPv6FragmentExtensionLayerWithAutoId, FB.StatelessStack<FB.IPv6Layer,
        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>>;

/// <summary>
/// Proves <see cref="IPv6FragmentExtensionLayerWithAutoId"/> (RFC 8200 §4.5): the zero-initialized and a typical
/// header with its session counter, the 32-bit counter wrap, Next Header patching with and without a pinned value, the
/// Fragment Offset and M flag word, and inside a session one Identification per logical packet shared by all of its
/// fragments.
/// </summary>
/// <remarks>
/// The layer has no parameter guard: every seed and Next Header is valid. Runs in the parallelism group of
/// <see cref="StatefulFragmentationTests"/>, which groups the tests that fragment through the shared scratch buffer.
/// </remarks>
[NotInParallel(nameof(StatefulFragmentationTests))]
internal sealed class IPv6FragmentExtensionLayerWithAutoIdTests
{
    #region Fixtures

    /// <summary>Destination MAC of the carrier frames.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Source MAC of the carrier frames.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x66, 0x77, 0x88, 0x99, 0xAA, 0xBB]);

    /// <summary>Source address 2001:db8::1.</summary>
    private static readonly IPv6Address _SrcIp = IPv6Address.FromBytes([0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 1]);

    /// <summary>Destination address 2001:db8::2.</summary>
    private static readonly IPv6Address _DstIp = IPv6Address.FromBytes([0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 2]);

    /// <summary>Ethernet frame budget: 1500 bytes split a 3,000-byte UDP payload into three fragments of 1432 bytes or
    /// less.</summary>
    private const int _MtuFrameBytes = 1500;

    /// <summary>Offset of the Fragment header in an Ethernet / IPv6 frame.</summary>
    private const int _FragmentOffset = WireSizes.Ethernet + WireSizes.IPv6;

    /// <summary>Initializes a fresh session state from <paramref name="layer"/> and writes one header with
    /// it.</summary>
    /// <param name="layer">Layer under test.</param>
    /// <returns>The 8 header bytes and the state after the write.</returns>
    private static (byte[] Header, SessionState State) _WriteFirst(IPv6FragmentExtensionLayerWithAutoId layer)
    {
        SessionState state = default;
        layer.InitializeState(ref state);
        byte[] header = new byte[layer.HeaderSize];
        layer.WriteHeader(header, ref state);
        return (header, state);
    }

    /// <summary>Opens a session on Ethernet (MTU 1500) / IPv6 / the auto-ID Fragment header seeded with
    /// <paramref name="seed"/> / UDP.</summary>
    /// <param name="seed">Initial Identification.</param>
    /// <returns>The open session; the caller disposes it.</returns>
    private static Session<AutoFragmentStack, NoTrailer, NoInterceptor> _OpenSession(uint seed)
    {
        StatefulCreatedStack<AutoFragmentStack, NoTrailer, NoInterceptor> stack = StatefulFrameStack.CreateForSession(
            FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac, maxFrameSize: _MtuFrameBytes))
                .Then(new IPv6Layer(_SrcIp, _DstIp))
                .Then(new IPv6FragmentExtensionLayerWithAutoId(initialIdentification: seed))
                .Then(new UdpLayer(53, 53)));
        return stack.OpenSession();
    }

    /// <summary>Reads the 32-bit Identification of the Fragment header.</summary>
    /// <param name="frame">Ethernet / IPv6 / Fragment frame.</param>
    /// <returns>The Identification.</returns>
    private static uint _ReadIdentification(byte[] frame)
        => BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(_FragmentOffset + 4, 4));

    /// <summary>Reads the Fragment Offset and flags word of the Fragment header.</summary>
    /// <param name="frame">Ethernet / IPv6 / Fragment frame.</param>
    /// <returns>Offset in 8-byte units in the upper 13 bits, M flag in bit 0.</returns>
    private static ushort _ReadOffsetWord(byte[] frame)
        => BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(_FragmentOffset + 2, 2));

    #endregion

    #region Header and counter

    /// <summary>
    /// <c>default</c> seeds the counter with 0 and flags the slot as used; its first header is all zero (Next Header
    /// left
    /// for patching) and the counter advances to 1.
    /// </summary>
    [Test]
    public async Task DefaultSeedsZeroAndWritesZeroHeader()
    {
        (byte[] header, SessionState state) = _WriteFirst(default);

        await Assert.That(header.Length).IsEqualTo(8);
        await Assert.That(Convert.ToHexString(header)).IsEqualTo("0000000000000000");
        await Assert.That(state.HasIPv6AutoFragId).IsTrue();
        await Assert.That(state.IPv6NextFragId).IsEqualTo(1u);
    }

    /// <summary>
    /// A pinned Next Header 17 and seed 0xCAFEBABE write <c>11 00 0000 CAFEBABE</c> and advance the counter by one.
    /// </summary>
    [Test]
    public async Task TypicalConstructionWritesPinnedNextHeaderAndSeed()
    {
        IPv6FragmentExtensionLayerWithAutoId layer = new(initialIdentification: 0xCAFEBABE, nextHeader: Auto.Explicit(
            (byte)17));

        (byte[] header, SessionState state) = _WriteFirst(layer);

        await Assert.That(Convert.ToHexString(header)).IsEqualTo("11000000CAFEBABE");
        await Assert.That(state.IPv6NextFragId).IsEqualTo(0xCAFEBABFu);
    }

    /// <summary>The counter wraps from <see cref="uint.MaxValue"/> to 0, the next header carries 0.</summary>
    [Test]
    public async Task CounterWrapsAtUInt32Max()
    {
        IPv6FragmentExtensionLayerWithAutoId layer = new(initialIdentification: uint.MaxValue);
        (byte[] first, SessionState state) = _WriteFirst(layer);
        byte[] second = new byte[layer.HeaderSize];

        layer.WriteHeader(second, ref state);

        await Assert.That(Convert.ToHexString(first.AsSpan(4, 4))).IsEqualTo("FFFFFFFF");
        await Assert.That(Convert.ToHexString(second.AsSpan(4, 4))).IsEqualTo("00000000");
        await Assert.That(state.IPv6NextFragId).IsEqualTo(1u);
    }

    /// <summary>
    /// The layer publishes protocol 44 and consumes the IP protocol namespace; the header is 8 bytes and the layer
    /// always allows fragmentation.
    /// </summary>
    [Test]
    public async Task ReportsFragmentProtocolAndAlwaysFragments()
    {
        IPv6FragmentExtensionLayerWithAutoId layer = new();

        await Assert.That(layer.HeaderSize).IsEqualTo(8);
        await Assert.That(layer.ProtocolType).IsEqualTo((ushort)44);
        await Assert.That(layer.IpProtocol).IsEqualTo((byte)44);
        await Assert.That(layer.ExtensionProtocol).IsEqualTo((byte)44);
        await Assert.That(layer.ConsumedNamespace).IsEqualTo(ProtocolNamespace.IpProtocol);
        await Assert.That(layer.CanFragment).IsTrue();
    }

    #endregion

    #region Patching

    /// <summary>An automatic Next Header takes the inner protocol; a pinned one keeps its value.</summary>
    /// <param name="pinned">Whether the Next Header is pinned to 6.</param>
    /// <param name="expected">Expected Next Header after the patch with 17.</param>
    [Test]
    [Arguments(false, (byte)17)]
    [Arguments(true, (byte)6)]
    public async Task PatchNextProtocolHonorsPinnedValue(bool pinned, byte expected)
    {
        IPv6FragmentExtensionLayerWithAutoId layer = pinned
            ? new(nextHeader: Auto.Explicit((byte)6))
            : new();
        (byte[] header, _) = _WriteFirst(layer);

        layer.PatchNextProtocol(header, 0, 17);

        await Assert.That(header[0]).IsEqualTo(expected);
    }

    /// <summary>
    /// The offset word holds the fragment payload offset in 8-byte units in its upper 13 bits and the M flag in bit 0:
    /// first, middle, last, and the largest offset 65528.
    /// </summary>
    /// <param name="payloadOffset">Fragment payload offset in bytes, a multiple of 8.</param>
    /// <param name="moreFragments">M flag.</param>
    /// <param name="expectedHex">Expected bytes 2 and 3.</param>
    [Test]
    [Arguments(0, false, "0000")]
    [Arguments(0, true, "0001")]
    [Arguments(1432, true, "0599")]
    [Arguments(2864, false, "0B30")]
    [Arguments(65528, true, "FFF9")]
    public async Task PatchFragmentHeaderWritesOffsetAndMoreFlag(int payloadOffset, bool moreFragments,
        string expectedHex)
    {
        IPv6FragmentExtensionLayerWithAutoId layer = new(initialIdentification: 7);
        (byte[] header, _) = _WriteFirst(layer);

        layer.PatchFragmentHeader(header, 0, header.Length, payloadOffset, moreFragments);

        await Assert.That(Convert.ToHexString(header.AsSpan(2, 2))).IsEqualTo(expectedHex);
        await Assert.That(Convert.ToHexString(header.AsSpan(4, 4))).IsEqualTo("00000007");
    }

    #endregion

    #region Session composition

    /// <summary>
    /// Two small packets of a session carry the seed and the seed plus one, IPv6 Next Header 44, Fragment Next Header
    /// 17,
    /// offset 0 without the M flag, and a UDP checksum that verifies over the pseudo-header of the final destination.
    /// </summary>
    [Test]
    public async Task SessionAdvancesIdentificationPerPacket()
    {
        using Session<AutoFragmentStack, NoTrailer, NoInterceptor> session = _OpenSession(seed: 7);

        (List<byte[]> first, BuildStatus firstStatus) = FrameTestHelpers.CollectPacketFrames(session, [1, 2, 3, 4],
            _MtuFrameBytes);
        (List<byte[]> second, BuildStatus secondStatus) = FrameTestHelpers.CollectPacketFrames(session, [5, 6, 7, 8],
            _MtuFrameBytes);

        await Assert.That(firstStatus).IsEqualTo(BuildStatus.Success);
        await Assert.That(secondStatus).IsEqualTo(BuildStatus.Success);
        await Assert.That(first.Count).IsEqualTo(1);
        await Assert.That(second.Count).IsEqualTo(1);
        await Assert.That(_ReadIdentification(first[0])).IsEqualTo(7u);
        await Assert.That(_ReadIdentification(second[0])).IsEqualTo(8u);
        await Assert.That(first[0][WireSizes.Ethernet + 6]).IsEqualTo((byte)44);
        await Assert.That(first[0][_FragmentOffset]).IsEqualTo((byte)17);
        await Assert.That(_ReadOffsetWord(first[0])).IsEqualTo((ushort)0);
        await Assert.That(FrameTestHelpers.VerifyIPv6UpperLayerChecksum(first[0], WireSizes.Ethernet, 17,
            _FragmentOffset + 8))
            .IsEqualTo((ushort)0);
    }

    /// <summary>
    /// A 3,000-byte payload splits into three fragments that share the seed as Identification, chain their offsets
    /// 0, 179 and 358 (8-byte units) with the M flag on all but the last; the next packet carries the seed plus one.
    /// </summary>
    [Test]
    public async Task FragmentsOfOnePacketShareIdentification()
    {
        using Session<AutoFragmentStack, NoTrailer, NoInterceptor> session = _OpenSession(seed: 0x01020304);

        (List<byte[]> fragments, BuildStatus status) = FrameTestHelpers.CollectPacketFrames(session, new byte[3000],
            _MtuFrameBytes);
        (List<byte[]> next, _) = FrameTestHelpers.CollectPacketFrames(session, [1, 2], _MtuFrameBytes);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(fragments.Count).IsEqualTo(3);
        for (int i = 0; i < fragments.Count; i++)
        {
            await Assert.That(_ReadIdentification(fragments[i])).IsEqualTo(0x01020304u).Because(Invariant($"fragment {i}"));
        }

        await Assert.That(_ReadOffsetWord(fragments[0])).IsEqualTo((ushort)0x0001);
        await Assert.That(_ReadOffsetWord(fragments[1])).IsEqualTo((ushort)((179 << 3) | 1));
        await Assert.That(_ReadOffsetWord(fragments[2])).IsEqualTo((ushort)(358 << 3));
        await Assert.That(_ReadIdentification(next[0])).IsEqualTo(0x01020305u);
    }

    #endregion
}
