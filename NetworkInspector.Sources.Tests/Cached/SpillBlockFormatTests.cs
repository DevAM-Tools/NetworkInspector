// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Cached;

/// <summary>
/// Unit tests for <see cref="Crc32C"/> (both hardware intrinsic and scalar paths) and <see cref="SpillBlockFormat"/>.
/// Thread-safety: stateless test fixture.
/// </summary>
internal sealed class SpillBlockFormatTests
{
    #region CRC32C tests

    /// <summary>Verifies RFC 3720 standard test vector (<c>"123456789"</c> → <c>0xE3069283</c>) on both
    /// paths.</summary>
    [Test]
    public async Task Crc32CMatchesRfc3720StandardVectorOnIntrinsicAndScalarPaths()
    {
        ReadOnlySpan<byte> vector = "123456789"u8;

        uint hardware = Crc32C.Compute(vector);
        uint scalar = Crc32C.ComputeScalar(vector);

        await Assert.That(hardware).IsEqualTo(0xE306_9283u);
        await Assert.That(scalar).IsEqualTo(0xE306_9283u);
    }

    /// <summary>Verifies empty, tail-aligned (1..15 bytes), and large buffers match between intrinsic and scalar
    /// CRC32C.</summary>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(7)]
    [Arguments(8)]
    [Arguments(15)]
    [Arguments(65_520)]
    public async Task Crc32CIntrinsicMatchesScalarAcrossLengths(int length)
    {
        byte[] data = new byte[length];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (byte)((i * 31) ^ 0x5A);
        }

        uint hardware = Crc32C.Compute(data);
        uint scalar = Crc32C.ComputeScalar(data);

        await Assert.That(hardware).IsEqualTo(scalar);
    }

    #endregion

    #region SpillBlockFormat tests

    /// <summary>Verifies round-trip encoding and decoding of empty, standard, custom-LinkType, and invalid-interface
    /// frames.</summary>
    [Test]
    public async Task WriteSealVerifyAndReadFramesRoundTripsExactly()
    {
        using RandomFrameSource dummySource = new(1, seed: 1);
        FrameInterfaceRegistry registry = new();
        FrameSourceId sourceId = registry.RegisterSource(dummySource);
        FrameInterfaceId iface0 = registry.Register(sourceId, "eth0", linkType: LinkType.Ethernet);

        byte[] payload1 = [0xDE, 0xAD, 0xBE, 0xEF, 0x01, 0x02];
        Frame frame0 = Frame.Create(0, new Timestamp(1_700_000_000_000_000_001L), ReadOnlyMemory<byte>.Empty, LinkType
            .Ethernet, iface0, registry).Value;
        Frame frame1 = Frame.Create(1, new Timestamp(-42L), payload1, (LinkType)70_001, FrameInterfaceId.Invalid,
            registry).Value;

        byte[] block = new byte[SpillBlockFormat.HeaderSize + SpillBlockFormat.RecordSize(0) + SpillBlockFormat
            .RecordSize(payload1.Length)];
        int offset0 = SpillBlockFormat.HeaderSize;
        int offset1 = SpillBlockFormat.WriteRecord(block, offset0, in frame0);
        int end = SpillBlockFormat.WriteRecord(block, offset1, in frame1);
        int usedBytes = end - SpillBlockFormat.HeaderSize;
        SpillBlockFormat.SealBlockHeader(block, usedBytes, frameCount: 2);

        await Assert.That(SpillBlockFormat.TryVerifyBlock(block)).IsTrue();
        await Assert.That(SpillBlockFormat.TryReadFrame(block, offset0, 0, registry, out Frame read0)).IsTrue();
        await Assert.That(SpillBlockFormat.TryReadFrame(block, offset1, 1, registry, out Frame read1)).IsTrue();

        await Assert.That(read0.Id).IsEqualTo(frame0.Id);
        await Assert.That(read0.Timestamp).IsEqualTo(frame0.Timestamp);
        await Assert.That(read0.LinkType).IsEqualTo(LinkType.Ethernet);
        await Assert.That(read0.InterfaceId).IsEqualTo(iface0);
        await Assert.That(read0.IsEmpty).IsTrue();

        await Assert.That(read1.Id).IsEqualTo(frame1.Id);
        await Assert.That(read1.Timestamp).IsEqualTo(new Timestamp(-42L));
        await Assert.That(read1.LinkType).IsEqualTo((LinkType)70_001);
        await Assert.That(read1.InterfaceId).IsEqualTo(FrameInterfaceId.Invalid);
        await Assert.That(read1.Data.Span.SequenceEqual(payload1)).IsTrue();
    }

    /// <summary>Verifies that header corruption, truncation, bad magic, or any payload bit flip fails
    /// <see cref="SpillBlockFormat.TryVerifyBlock"/>.</summary>
    [Test]
    public async Task TryVerifyBlockRejectsCorruptedHeaderPayloadAndTruncation()
    {
        FrameInterfaceRegistry registry = new();
        Frame frame = Frame.Create(0, new Timestamp(100), new byte[] { 1, 2, 3, 4 }, LinkType.Ethernet, FrameInterfaceId
            .Invalid, registry).Value;

        byte[] block = new byte[SpillBlockFormat.HeaderSize + SpillBlockFormat.RecordSize(4)];
        int end = SpillBlockFormat.WriteRecord(block, SpillBlockFormat.HeaderSize, in frame);
        SpillBlockFormat.SealBlockHeader(block, end - SpillBlockFormat.HeaderSize, frameCount: 1);

        // Truncated below header size
        await Assert.That(SpillBlockFormat.TryVerifyBlock(block.AsSpan(0, SpillBlockFormat.HeaderSize - 1))).IsFalse();

        // Bad magic
        byte[] badMagic = (byte[])block.Clone();
        badMagic[0] ^= 0x01;
        await Assert.That(SpillBlockFormat.TryVerifyBlock(badMagic)).IsFalse();

        // Payload bit flip
        byte[] flippedPayload = (byte[])block.Clone();
        flippedPayload[^1] ^= 0x80;
        await Assert.That(SpillBlockFormat.TryVerifyBlock(flippedPayload)).IsFalse();

        // Length mismatch (trailing byte)
        byte[] trailing = new byte[block.Length + 1];
        block.CopyTo(trailing, 0);
        await Assert.That(SpillBlockFormat.TryVerifyBlock(trailing)).IsFalse();

        // Negative frame count
        byte[] negativeCount = (byte[])block.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(negativeCount.AsSpan(8, 4), -1);
        await Assert.That(SpillBlockFormat.TryVerifyBlock(negativeCount)).IsFalse();
    }

    /// <summary>Verifies guard exceptions and invalid record offsets on <see cref="SpillBlockFormat"/>.</summary>
    [Test]
    public async Task GuardsRejectInvalidArgumentsAndCorruptRecords()
    {
        FrameInterfaceRegistry registry = new();
        Frame frame = Frame.Create(0, new Timestamp(1), new byte[] { 9 }, LinkType.Ethernet, FrameInterfaceId.Invalid,
            registry).Value;

        await Assert.That(() => SpillBlockFormat.RecordSize(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => SpillBlockFormat.WriteRecord(new byte[32], 0, in frame))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => SpillBlockFormat.WriteRecord(new byte[32], SpillBlockFormat.HeaderSize, in frame))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => SpillBlockFormat.SealBlockHeader(new byte[16], -1, 0))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => SpillBlockFormat.SealBlockHeader(new byte[16], 0, -1))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => SpillBlockFormat.SealBlockHeader(new byte[16], 1, 0))
            .Throws<ArgumentOutOfRangeException>();

        byte[] shortBlock = new byte[SpillBlockFormat.HeaderSize + SpillBlockFormat.RecordHeaderSize];
        await Assert.That(SpillBlockFormat.TryReadFrame(shortBlock, 0, 0, registry, out _)).IsFalse();
        await Assert.That(SpillBlockFormat.TryReadFrame(shortBlock, shortBlock.Length, 0, registry, out _)).IsFalse();

        // Negative data length in record header
        BinaryPrimitives.WriteInt32LittleEndian(shortBlock.AsSpan(SpillBlockFormat.HeaderSize + 16, 4), -5);
        await Assert.That(SpillBlockFormat.TryReadFrame(shortBlock, SpillBlockFormat.HeaderSize, 0, registry, out _))
            .IsFalse();

        // Invalid interface id (-2)
        BinaryPrimitives.WriteInt32LittleEndian(shortBlock.AsSpan(SpillBlockFormat.HeaderSize + 16, 4), 0);
        BinaryPrimitives.WriteInt32LittleEndian(shortBlock.AsSpan(SpillBlockFormat.HeaderSize + 8, 4), -2);
        await Assert.That(SpillBlockFormat.TryReadFrame(shortBlock, SpillBlockFormat.HeaderSize, 0, registry, out _))
            .IsFalse();

        // Unregistered valid interface id (99)
        BinaryPrimitives.WriteInt32LittleEndian(shortBlock.AsSpan(SpillBlockFormat.HeaderSize + 8, 4), 99);
        await Assert.That(SpillBlockFormat.TryReadFrame(shortBlock, SpillBlockFormat.HeaderSize, 0, registry, out _))
            .IsFalse();
    }

    #endregion
}
