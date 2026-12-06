// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Blf;

/// <summary>
/// Hostile file-header and container-header values: the readers must reject or count them, never misread the stream.
/// </summary>
internal sealed class BlfContainerHardeningTests
{
    private static readonly byte[] _CanFrame = TestFrames.BuildSocketCanClassic(0x123, [0x11, 0x22, 0x33, 0x44, 0x55,
        0x66, 0x77, 0x88]);

    private static BlfCaptureBuilder _InnerCanFrames(int count)
    {
        BlfCaptureBuilder inner = new();
        for (int i = 0; i < count; i++)
        {
            inner.AddCanFrame(1, _CanFrame, (i + 1) * 1_000_000L);
        }

        return inner;
    }

    [Test]
    [Arguments(0x7FFFFFFFu)]
    [Arguments(0x80000000u)]
    [Arguments(0x80000090u)]
    [Arguments(0xFFFFFFF0u)]
    [Arguments(0xFFFFFFFFu)]
    public async Task StreamSourceRejectsHeaderSizeThatCannotBeABuffer(uint headerSize)
    {
        byte[] data = new BlfCaptureBuilder().AddCanFrame(1, _CanFrame, 1_000_000).Build();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), headerSize);

        using BlfStreamSource source = BlfStreamSource.FromStream(new MemoryStream(data), "huge-header.blf");
        SourceTestFixture.InitializeAndStartSource(source);

        await Assert.That(() => source.NextFrame()).Throws<BlfException>();
    }

    [Test]
    public async Task StrictStreamStopsInsideContainerBeforeTheFollowingOuterFrame()
    {
        BlfCaptureBuilder inner = _InnerCanFrames(1).AddRawObject(BlfConstants.ObjTypeCanMessage, 2_000_000, [1, 0, 0,
            8]);
        byte[] capture = new BlfCaptureBuilder().AddLogContainer(BlfConstants.CompressionNone, inner)
            .AddCanFrame(1, _CanFrame, 3_000_000).Build();
        using BlfStreamSource source = BlfStreamSource.FromStream(new MemoryStream(capture),
            options: new BlfSourceOptions { ErrorTolerance = ErrorToleranceMode.Strict });
        SourceTestFixture.InitializeAndStartSource(source);

        await Assert.That(source.NextFrame()).IsNotNull();
        await Assert.That(source.NextFrame()).IsNull();
        await Assert.That(source.SkippedFrameCount).IsEqualTo(1);
        await Assert.That(source.NextFrame()).IsNull();
    }

    [Test]
    public async Task TrailingPartialObjectInAContainerIsReportedOnceAcrossReaders()
    {
        byte[] data = new BlfCaptureBuilder().AddCorruptLogContainer(BlfConstants.CompressionNone, 2, "LO"u8.ToArray())
            .Build();
        using BlfSource lazy = BlfSource.FromData(data, "partial.blf");
        using BlfSource full = BlfSource.FromData(data, "partial.blf", options: new BlfSourceOptions { ScanMode = ScanMode.Full });
        using BlfStreamSource stream = BlfStreamSource.FromStream(new MemoryStream(data));
        foreach (IErrorTolerantFrameSource source in new IErrorTolerantFrameSource[] { lazy, full, stream })
        {
            int reports = 0;
            source.FrameSkipped += (_, _) => reports++;
            SourceTestFixture.InitializeAndStartSource(source);
            await Assert.That(source.NextFrame()).IsNull();
            await Assert.That(source.NextFrame()).IsNull();
            await Assert.That(reports).IsEqualTo(1);
        }
    }

    [Test]
    public async Task ScanMarksCanBeReleasedBetweenBatches()
    {
        BlfCaptureBuilder builder = new();
        for (int i = 0; i < 2; i++)
        {
            builder.AddLogContainerWithWrongSize(BlfConstants.CompressionNone, _InnerCanFrames(1), 5);
            builder.AddCanFrame(1, _CanFrame, i * 1_000_000L);
        }
        byte[] data = builder.Build();
        using BlfDataBackend backend = BlfDataBackend.FromMemory(data);
        _ = BlfFileInfo.TryParse(data, TimeZoneInfo.Utc, out BlfFileInfo? info);
        BlfIncrementalScanner scanner = new(backend, info!, new BlfFrameIndex()) { RecordMarks = true };
        for (int i = 0; i < 2; i++)
        {
            await Assert.That(scanner.ScanNext()).IsTrue();
            await Assert.That(scanner.TakeMarks()!.Single().FrameIndex).IsEqualTo(i);
            await Assert.That(scanner.TakeMarks()).IsNull();
        }
    }

    [Test]
    public async Task StreamSourceStillSkipsAnOrdinaryExtendedHeader()
    {
        // A 160-byte header: 16 extra bytes that are read and discarded before the first object.
        byte[] plain = new BlfCaptureBuilder().AddCanFrame(1, _CanFrame, 1_000_000).Build();
        byte[] data = new byte[plain.Length + 16];
        plain.AsSpan(0, 144).CopyTo(data);
        plain.AsSpan(144).CopyTo(data.AsSpan(160));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 160);

        using BlfStreamSource source = BlfStreamSource.FromStream(new MemoryStream(data), "extended-header.blf");
        SourceTestFixture.InitializeAndStartSource(source);
        Frame? frame = source.NextFrame();

        await Assert.That(frame).IsNotNull();
        await Assert.That(frame!.Value.Data.Span.SequenceEqual(_CanFrame)).IsTrue();
    }

    [Test]
    [Arguments(0u)]
    [Arguments(7u)]
    [Arguments(9u)]
    public async Task UncompressedContainerDeclaringTheWrongSizeIsASizeMismatch(uint declared)
    {
        byte[] payload = new byte[8];

        BlfException? ex = await Assert.That(() => BlfContainer.Decompress(payload, BlfConstants.CompressionNone,
            declared))
            .Throws<BlfException>();

        await Assert.That(ex).IsNotNull();
    }

    [Test]
    public async Task UncompressedContainerDeclaringTheExactSizeIsCopied()
    {
        byte[] payload = [1, 2, 3, 4, 5, 6, 7, 8];

        byte[] copy = BlfContainer.Decompress(payload, BlfConstants.CompressionNone, 8);

        await Assert.That(copy.SequenceEqual(payload)).IsTrue();
    }

    [Test]
    public async Task StreamSourceCountsAnUncompressedContainerWithWrongSizeAsSkipped()
    {
        byte[] data = new BlfCaptureBuilder()
            .AddLogContainerWithWrongSize(BlfConstants.CompressionNone, _InnerCanFrames(3), 5)
            .AddLogContainer(BlfConstants.CompressionNone, _InnerCanFrames(2))
            .Build();

        using BlfStreamSource source = BlfStreamSource.FromStream(new MemoryStream(data), "wrong-size.blf");
        SourceTestFixture.InitializeAndStartSource(source);
        int frames = 0;
        while (source.NextFrame() is not null)
        {
            frames++;
        }

        await Assert.That(frames).IsEqualTo(2);
        await Assert.That(source.SkippedFrameCount).IsEqualTo(1);
        await Assert.That(source.HasErrors).IsTrue();
    }

    [Test]
    public async Task FileSourceCountsAnUncompressedContainerWithWrongSizeAsSkipped()
    {
        byte[] data = new BlfCaptureBuilder()
            .AddLogContainerWithWrongSize(BlfConstants.CompressionNone, _InnerCanFrames(3), 5)
            .AddLogContainer(BlfConstants.CompressionNone, _InnerCanFrames(2))
            .Build();

        using BlfSource source = BlfSource.FromData(data, "wrong-size.blf", new BlfSourceOptions { ScanMode = ScanMode.Full });
        SourceTestFixture.InitializeAndStartSource(source);
        int frames = 0;
        while (source.NextFrame() is not null)
        {
            frames++;
        }

        await Assert.That(frames).IsEqualTo(2);
        await Assert.That(source.SkippedFrameCount).IsGreaterThan(0);
    }
}
