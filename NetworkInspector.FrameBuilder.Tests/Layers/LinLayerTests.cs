// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

/// <summary>
/// DLT_LIN payload padding: 4 bytes when the data length is 0..4, 8 bytes when it is 5..8.
/// </summary>
internal sealed class LinLayerTests
{
    /// <summary>0–4 data bytes give a 12-byte header (8 + 4 data), 5–8 data bytes a 16-byte header (8 + 8
    /// data).</summary>
    /// <param name="dataLength">Number of LIN data bytes.</param>
    /// <param name="expectedSize">Expected header size in bytes.</param>
    [Test]
    [Arguments(0, 12)]
    [Arguments(1, 12)]
    [Arguments(4, 12)]
    [Arguments(5, 16)]
    [Arguments(8, 16)]
    public async Task HeaderSizePadsPayloadToFourOrEight(int dataLength, int expectedSize)
    {
        byte[] data = new byte[dataLength];
        LinLayer layer = new(frameId: 1, data);

        await Assert.That(layer.HeaderSize).IsEqualTo(expectedSize);
    }

    /// <summary>One data byte writes length nibble 1, the byte at offset 8 and three zero pad bytes behind
    /// it.</summary>
    [Test]
    public async Task WriteHeaderOneDataBytePadsThreeZerosAndKeepsLengthNibble()
    {
        LinLayer layer = new(frameId: 1, data: [0x5A]);
        byte[] frame = new byte[layer.HeaderSize];

        layer.WriteHeader(frame);

        await Assert.That(frame.Length).IsEqualTo(12);
        await Assert.That(frame[4] >> 4).IsEqualTo((byte)1);
        await Assert.That(frame[8]).IsEqualTo((byte)0x5A);
        await Assert.That(frame[9]).IsEqualTo((byte)0);
        await Assert.That(frame[10]).IsEqualTo((byte)0);
        await Assert.That(frame[11]).IsEqualTo((byte)0);
    }

    /// <summary>Five data bytes write length nibble 5, the bytes at offsets 8–12 and three zero pad bytes behind
    /// them.</summary>
    [Test]
    public async Task WriteHeaderFiveDataBytesPadsThreeZeros()
    {
        LinLayer layer = new(frameId: 2, data: [1, 2, 3, 4, 5]);
        byte[] frame = new byte[layer.HeaderSize];

        layer.WriteHeader(frame);

        await Assert.That(frame.Length).IsEqualTo(16);
        await Assert.That(frame[4] >> 4).IsEqualTo((byte)5);
        await Assert.That(frame[8]).IsEqualTo((byte)1);
        await Assert.That(frame[12]).IsEqualTo((byte)5);
        await Assert.That(frame[13]).IsEqualTo((byte)0);
        await Assert.That(frame[14]).IsEqualTo((byte)0);
        await Assert.That(frame[15]).IsEqualTo((byte)0);
    }

    /// <summary>A checksum type other than 1 (classic) or 2 (enhanced) throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    /// <param name="checksumType">Invalid checksum type.</param>
    [Test]
    [Arguments((byte)0)]
    [Arguments((byte)3)]
    [Arguments((byte)255)]
    public async Task LinInvalidChecksumTypeThrows(byte checksumType)
    {
        await Assert.That(() => new LinLayer(frameId: 1, checksumType: checksumType))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// Writing into a 0xEE-filled buffer zeroes the pad bytes and keeps the classic checksum 0xFE computed over the
    /// single data byte only.
    /// </summary>
    [Test]
    public async Task WriteHeaderInDirtyBufferClearsPadAndKeepsChecksumOverDataOnly()
    {
        // Classic checksum over [0x01] only: ~0x01 = 0xFE.  Pad bytes must be zero even
        // when the destination holds residue from an earlier frame.
        LinLayer layer = new(frameId: 1, data: [0x01], checksumType: 1);
        byte[] frame = new byte[layer.HeaderSize];
        frame.AsSpan().Fill(0xEE);

        layer.WriteHeader(frame);

        await Assert.That(frame[4] & 0x03).IsEqualTo(1);
        await Assert.That(frame[6]).IsEqualTo((byte)0xFE);
        await Assert.That(frame[8]).IsEqualTo((byte)0x01);
        await Assert.That(frame.AsSpan(9, 3).SequenceEqual(new byte[3])).IsTrue();
    }
}
