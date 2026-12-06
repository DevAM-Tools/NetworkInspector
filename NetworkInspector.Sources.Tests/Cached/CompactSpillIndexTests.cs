// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Cached;

/// <summary>
/// Unit tests for <see cref="CompactSpillIndex"/> memory density, O(1) region resolution, and RAM-to-disk handoff.
/// Thread-safety: stateless test fixture.
/// </summary>
internal sealed class CompactSpillIndexTests
{
    #region Density and lookup tests

    /// <summary>Verifies that indexing 200,000 frames across 64 KiB blocks stays well below 4 bytes per
    /// frame.</summary>
    [Test]
    public async Task IndexingTwoHundredThousandFramesUsesUnderFourBytesPerFrame()
    {
        const int frameCount = 200_000;
        const int blockSize = CachedFrameSourceOptions.DefaultSpillBlockSize;
        const int recordCapacity = blockSize - SpillBlockFormat.HeaderSize;
        const int recordSize = SpillBlockFormat.RecordHeaderSize + 64;

        CompactSpillIndex index = new(blockSize);
        byte[] dummyBuffer = new byte[1];

        long virtualOffset = 0;
        int currentBlock = index.AddBlock(virtualOffset, dummyBuffer);
        int usedInBlock = 0;

        for (int i = 0; i < frameCount; i++)
        {
            if (usedInBlock + recordSize > recordCapacity)
            {
                index.MarkBlockSpilled(currentBlock, virtualOffset, SpillBlockFormat.HeaderSize + usedInBlock);
                currentBlock = index.AddBlock(virtualOffset, dummyBuffer);
                usedInBlock = 0;
            }

            index.AppendFrame(virtualOffset, currentBlock);
            virtualOffset += recordSize;
            usedInBlock += recordSize;
        }

        await Assert.That(index.Count).IsEqualTo(frameCount);
        await Assert.That(index.EstimatedBytes).IsLessThan(frameCount * 4L);

        // Verify exact resolution at 0, group boundaries (63, 64, 65), mid-stream, and last frame.
        int[] probes = [0, 1, 63, 64, 65, 1_000, 100_000, frameCount - 1];
        int framesPerBlock = recordCapacity / recordSize;
        for (int p = 0; p < probes.Length; p++)
        {
            int frameId = probes[p];
            int expectedBlock = frameId / framesPerBlock;
            int expectedRecordOffset = SpillBlockFormat.HeaderSize + ((frameId % framesPerBlock) * recordSize);

            bool located = index.TryLocate(frameId, out int blockIndex, out int recordOffset);
            await Assert.That(located).IsTrue();
            await Assert.That(blockIndex).IsEqualTo(expectedBlock);
            await Assert.That(recordOffset).IsEqualTo(expectedRecordOffset);
        }

        await Assert.That(index.TryLocate(-1, out _, out _)).IsFalse();
        await Assert.That(index.TryLocate(frameCount, out _, out _)).IsFalse();
    }

    /// <summary>Verifies mixed normal, early-sealed, and multi-region jumbo blocks resolve accurately.</summary>
    [Test]
    public async Task MixedSmallAndJumboBlocksResolveCorrectlyAcrossRegionBoundaries()
    {
        const int blockSize = CachedFrameSourceOptions.MinSpillBlockSize;
        CompactSpillIndex index = new(blockSize);
        byte[] buf0 = new byte[64];
        byte[] buf1 = new byte[256_000];
        byte[] buf2 = new byte[64];

        // Block 0: two tiny frames (total 80 bytes) sealed early because of an incoming jumbo frame.
        int b0 = index.AddBlock(0, buf0);
        index.AppendFrame(0, b0);
        index.AppendFrame(40, b0);
        index.SealBlockInRam(b0, SpillBlockFormat.HeaderSize + 80);

        // Block 1: one 200 KiB jumbo frame spanning 12+ 16 KiB regions.
        int b1 = index.AddBlock(80, buf1);
        index.AppendFrame(80, b1);
        index.MarkBlockSpilled(b1, fileOffset: 4_096, sealedByteLength: SpillBlockFormat.HeaderSize + 200_000);

        // Block 2: frame starting after the jumbo block.
        int b2 = index.AddBlock(200_080, buf2);
        index.AppendFrame(200_080, b2);

        await Assert.That(index.TryLocate(0, out int rb0, out int ro0)).IsTrue();
        await Assert.That(rb0).IsEqualTo(0);
        await Assert.That(ro0).IsEqualTo(SpillBlockFormat.HeaderSize);

        await Assert.That(index.TryLocate(1, out int rb1, out int ro1)).IsTrue();
        await Assert.That(rb1).IsEqualTo(0);
        await Assert.That(ro1).IsEqualTo(SpillBlockFormat.HeaderSize + 40);

        await Assert.That(index.TryLocate(2, out int rb2, out int ro2)).IsTrue();
        await Assert.That(rb2).IsEqualTo(1);
        await Assert.That(ro2).IsEqualTo(SpillBlockFormat.HeaderSize);

        await Assert.That(index.TryLocate(3, out int rb3, out int ro3)).IsTrue();
        await Assert.That(rb3).IsEqualTo(2);
        await Assert.That(ro3).IsEqualTo(SpillBlockFormat.HeaderSize);

        // Verify ReadBlockLocation reports RAM buffer for unspilled block and disk coordinates for spilled block.
        index.ReadBlockLocation(b0, out byte[]? ram0, out long file0, out int len0);
        await Assert.That(ReferenceEquals(ram0, buf0)).IsTrue();
        await Assert.That(file0).IsEqualTo(-1L);
        await Assert.That(len0).IsEqualTo(0);

        index.ReadBlockLocation(b1, out byte[]? ram1, out long file1, out int len1);
        await Assert.That(ram1).IsNull();
        await Assert.That(file1).IsEqualTo(4_096L);
        await Assert.That(len1).IsEqualTo(SpillBlockFormat.HeaderSize + 200_000);
    }

    /// <summary>Verifies constructor and writer parameter guards on <see cref="CompactSpillIndex"/>.</summary>
    [Test]
    public async Task GuardsRejectInvalidArguments()
    {
        await Assert.That(() => new CompactSpillIndex(CachedFrameSourceOptions.MinSpillBlockSize - 1))
            .Throws<ArgumentOutOfRangeException>();

        CompactSpillIndex index = new(CachedFrameSourceOptions.MinSpillBlockSize);
        await Assert.That(() => index.AddBlock(-1, new byte[1])).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => index.AddBlock(0, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => index.AppendFrame(-1, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => index.AppendFrame(0, 0)).Throws<ArgumentOutOfRangeException>();
    }

    #endregion
}
