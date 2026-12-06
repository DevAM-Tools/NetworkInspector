// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

/// <summary>
/// Option handling of <see cref="IPv4LayerWithOptions"/> in fragments after the first: only options
/// with the copy flag (bit 7 of the type) are repeated (RFC 791 §3.1), padded with EOOL to a 4-byte
/// boundary, and the header shrinks accordingly.  Wire-level fragmentation is covered by
/// <see cref="FragmentationSmokeTests"/>.
/// </summary>
internal sealed class IPv4LayerWithOptionsTests
{
    #region Configuration and state

    /// <summary>IPv4 source address.</summary>
    private static readonly IPv4Address _SrcIp4 = new(0x0A000001);

    /// <summary>IPv4 destination address.</summary>
    private static readonly IPv4Address _DstIp4 = new(0x0A000002);

    #endregion

    #region Later-fragment options

    /// <summary>
    /// The options of a later fragment, per option kind: copied options stay, non-copied ones and NOPs
    /// go, EOOL ends the list, and a malformed tail is kept verbatim.
    /// </summary>
    /// <param name="options">Raw options of the layer.</param>
    /// <param name="expectedLater">Options of a later fragment, EOOL-padded.</param>
    [Test]
    [Arguments(new byte[] { }, new byte[] { })]
    [Arguments(new byte[] { 0x07, 0x03, 0x04 }, new byte[] { })]
    [Arguments(new byte[] { 0x94, 0x04, 0x00, 0x00 }, new byte[] { 0x94, 0x04, 0x00, 0x00 })]
    [Arguments(new byte[] { 0x07, 0x03, 0x04, 0x94, 0x04, 0x00, 0x00 }, new byte[] { 0x94, 0x04, 0x00, 0x00 })]
    [Arguments(new byte[] { 0x01, 0x94, 0x04, 0x00, 0x00 }, new byte[] { 0x94, 0x04, 0x00, 0x00 })]
    [Arguments(
        new byte[] { 0x82, 0x04, 0x11, 0x22, 0x94, 0x04, 0x00, 0x00 },
        new byte[] { 0x82, 0x04, 0x11, 0x22, 0x94, 0x04, 0x00, 0x00 })]
    [Arguments(new byte[] { 0x00, 0x94, 0x04, 0x00, 0x00 }, new byte[] { })]
    [Arguments(new byte[] { 0x94 }, new byte[] { 0x94, 0x00, 0x00, 0x00 })]
    [Arguments(new byte[] { 0x82, 0x01, 0xAA }, new byte[] { 0x82, 0x01, 0xAA, 0x00 })]
    [Arguments(new byte[] { 0x07, 0x09, 0x04 }, new byte[] { 0x07, 0x09, 0x04, 0x00 })]
    public async Task LaterFragmentCarriesOnlyCopiedOptions(byte[] options, byte[] expectedLater)
    {
        IPv4LayerWithOptions layer = new(_SrcIp4, _DstIp4, options, dontFragment: false);
        byte[] header = new byte[layer.HeaderSize];
        layer.WriteHeader(header);

        layer.PatchFragmentHeader(header, 0, header.Length, fragmentPayloadOffset: 8, moreFragments: true);

        int laterSize = layer.GetFragmentHeaderSize(isFirstFragment: false);
        await Assert.That(laterSize).IsEqualTo(20 + expectedLater.Length);
        await Assert.That(header[0]).IsEqualTo((byte)(0x40 | (laterSize / 4)));
        await Assert.That(header.AsSpan(20, expectedLater.Length).SequenceEqual(expectedLater)).IsTrue();
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(6, 2))).IsEqualTo((ushort)0x2001);
    }

    /// <summary>The first fragment keeps the full header: size, IHL and every option byte.</summary>
    [Test]
    public async Task FirstFragmentKeepsEveryOption()
    {
        byte[] options = [0x07, 0x03, 0x04, 0x94, 0x04, 0x00, 0x00];
        IPv4LayerWithOptions layer = new(_SrcIp4, _DstIp4, options, dontFragment: false);
        byte[] header = new byte[layer.HeaderSize];
        layer.WriteHeader(header);
        byte[] before = [.. header];

        layer.PatchFragmentHeader(header, 0, header.Length, fragmentPayloadOffset: 0, moreFragments: true);

        await Assert.That(layer.GetFragmentHeaderSize(isFirstFragment: true)).IsEqualTo(28);
        await Assert.That(header[0]).IsEqualTo((byte)0x47);
        await Assert.That(header.AsSpan(20).SequenceEqual(before.AsSpan(20))).IsTrue();
    }

    /// <summary>A default instance has no options: both fragment sizes are 20 and the patch writes IHL 5.</summary>
    [Test]
    public async Task DefaultLayerHasMinimalFragmentHeaders()
    {
        IPv4LayerWithOptions layer = default;
        byte[] header = new byte[20];

        layer.PatchFragmentHeader(header, 0, header.Length, fragmentPayloadOffset: 16, moreFragments: false);

        await Assert.That(layer.GetFragmentHeaderSize(isFirstFragment: true)).IsEqualTo(20);
        await Assert.That(layer.GetFragmentHeaderSize(isFirstFragment: false)).IsEqualTo(20);
        await Assert.That(header[0]).IsEqualTo((byte)0x45);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(6, 2))).IsEqualTo((ushort)2);
    }

    #endregion
}
