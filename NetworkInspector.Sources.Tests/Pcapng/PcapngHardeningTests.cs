// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Pcapng;

/// <summary>
/// Hostile or broken PCAPNG input and lifecycle edges: a malformed Interface Description Block keeps its index, an
/// empty
/// file takes the mapped path without leaking, a disposed lazy source does not claim a total, and the factories reject
/// null names.
/// </summary>
internal sealed class PcapngHardeningTests
{
    #region Helpers

    private static readonly byte[] _EthernetFrame = TestFrames.BuildEthernetFrame(
        [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF], [0x00, 0x11, 0x22, 0x33, 0x44, 0x55], 0x0800, [1, 2, 3, 4]);

    private static readonly byte[] _CanFrame = TestFrames.BuildSocketCanClassic(0x123, [1, 2, 3, 4, 5, 6, 7, 8]);

    /// <summary>An Interface Description Block that is only its 12-byte frame: too short to hold a link type.</summary>
    private static byte[] _MalformedIdb()
    {
        byte[] block = new byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(block, 0x0000_0001);
        BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(4), 12);
        BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(8), 12);
        return block;
    }

    /// <summary>
    /// Interface 0: Ethernet. Interface 1: malformed IDB. Interface 2: SocketCAN. One packet on each of 1 and 2, then
    /// one on 0.
    /// </summary>
    private static byte[] _CaptureWithMalformedMiddleInterface()
    {
        using PcapngCaptureBuilder writer = new();
        writer.AddInterface(LinkType.Ethernet);
        writer.WriteRawBlock(_MalformedIdb());
        writer.AddInterface(LinkType.CanSocketcan);
        writer.WriteFrame(1, 1_000_000_000, _EthernetFrame);
        writer.WriteFrame(2, 2_000_000_000, _CanFrame);
        writer.WriteFrame(0, 3_000_000_000, _EthernetFrame);
        return writer.Build();
    }

    private static List<Frame> _Drain(IFrameSource source)
    {
        List<Frame> frames = [];
        while (source.NextFrame() is { } frame)
        {
            frames.Add(frame);
        }

        return frames;
    }

    #endregion

    #region Malformed Interface Description Block

    [Test]
    [Arguments(ScanMode.Full)]
    [Arguments(ScanMode.Lazy)]
    public async Task FileSourceKeepsTheIndexOfAMalformedInterfaceBlock(ScanMode scanMode)
    {
        byte[] data = _CaptureWithMalformedMiddleInterface();
        using TempCaptureFile file = new(data, ".pcapng");
        using PcapngSource source = PcapngSource.Open(file.Path, new PcapngSourceOptions { ScanMode = scanMode });
        List<FrameReadErrorEventArgs> skips = [];
        source.FrameSkipped += (_, error) => skips.Add(error);
        _ = SourceTestFixture.InitializeAndStartSource(source);

        List<Frame> frames = _Drain(source);

        // The packet on the malformed interface is skipped; the packet on interface 2 keeps the SocketCAN interface of
        // the
        // third IDB (it used to be unresolved or attributed to the wrong interface); interface 0 is untouched.
        await Assert.That(frames.Count).IsEqualTo(2);
        await Assert.That(frames[0].LinkType).IsEqualTo(LinkType.CanSocketcan);
        await Assert.That(frames[0].Data.Span.SequenceEqual(_CanFrame)).IsTrue();
        await Assert.That(frames[1].LinkType).IsEqualTo(LinkType.Ethernet);
        await Assert.That(skips.Count(skip => skip.Kind == FrameReadErrorKind.MalformedHeader)).IsEqualTo(1);
        await Assert.That(skips.Count(skip => skip.Kind == FrameReadErrorKind.UnresolvedInterface)).IsEqualTo(1);
    }

    [Test]
    public async Task FileSourceRandomAccessSkipsThePacketOfAMalformedInterface()
    {
        byte[] data = _CaptureWithMalformedMiddleInterface();
        using PcapngSource source = PcapngSource.FromData(data, "malformed-idb.pcapng");
        _ = SourceTestFixture.InitializeAndStartSource(source);

        int indexed = source.EstimatedFrameCount ?? -1;

        // Only the packets of usable interfaces are indexed, in file order.
        await Assert.That(indexed).IsEqualTo(2);
        await Assert.That(source.FrameById(0)!.Value.LinkType).IsEqualTo(LinkType.CanSocketcan);
        await Assert.That(source.FrameById(1)!.Value.LinkType).IsEqualTo(LinkType.Ethernet);
    }

    [Test]
    public async Task StreamSourceKeepsTheIndexOfAMalformedInterfaceBlock()
    {
        byte[] data = _CaptureWithMalformedMiddleInterface();
        using PcapngStreamSource source = PcapngStreamSource.FromStream(new MemoryStream(data), "malformed-idb.pcapng");
        List<FrameReadErrorEventArgs> skips = [];
        source.FrameSkipped += (_, error) => skips.Add(error);
        _ = SourceTestFixture.InitializeAndStartSource(source);

        List<Frame> frames = _Drain(source);

        await Assert.That(frames.Count).IsEqualTo(2);
        await Assert.That(frames[0].LinkType).IsEqualTo(LinkType.CanSocketcan);
        await Assert.That(frames[1].LinkType).IsEqualTo(LinkType.Ethernet);
        await Assert.That(skips.Count(skip => skip.Kind == FrameReadErrorKind.MalformedHeader)).IsEqualTo(1);
        await Assert.That(skips.Count(skip => skip.Kind == FrameReadErrorKind.UnresolvedInterface)).IsEqualTo(1);
    }

    #endregion

    #region Empty file and the mapped backend

    [Test]
    public async Task MmapPoolRejectsAnEmptyFileAndReleasesTheFile()
    {
        using TempCaptureFile file = new([], ".pcapng");

        using CaptureFileGuard guard = CaptureFileGuard.Open(file.Path);
        await Assert.That(() => new MmapPool(guard)).Throws<IOException>();

        guard.Dispose();
        // A FileStream that was left open (FileShare.Read) would make this delete fail on Windows.
        File.Delete(file.Path);
        await Assert.That(File.Exists(file.Path)).IsFalse();
    }

    [Test]
    public async Task MmapPoolStillMapsANonEmptyFile()
    {
        using TempCaptureFile file = new([1, 2, 3, 4], ".bin");
        using CaptureFileGuard guard = CaptureFileGuard.Open(file.Path);
        using MmapPool pool = new(guard);

        byte[] bytes = pool.GetPrimarySpan(1, 2).ToArray();

        await Assert.That(pool.FileSize).IsEqualTo(4L);
        await Assert.That(bytes).IsEquivalentTo(new byte[] { 2, 3 });
    }

    [Test]
    public async Task EmptyFileOnTheMappedPathIsReportedLikeAPreloadedEmptyFile()
    {
        using TempCaptureFile file = new([], ".pcapng");
        PcapException? preloaded = await Assert.That(() => PcapngSource.Open(file.Path,
            new PcapngSourceOptions { PreloadBudget = 1024 }))
            .Throws<PcapException>();

        PcapException? mapped = await Assert.That(() => PcapngSource.Open(file.Path,
            new PcapngSourceOptions { PreloadBudget = null }))
            .Throws<PcapException>();

        await Assert.That(mapped!.Message).IsEqualTo(preloaded!.Message);
    }

    [Test]
    public async Task EmptyBlfFileOnTheMappedPathIsReportedAsABlfError()
    {
        using TempCaptureFile file = new([], ".blf");

        await Assert.That(() => BlfSource.Open(file.Path, new BlfSourceOptions { PreloadBudget = null }))
            .Throws<BlfException>();

        File.Delete(file.Path);
        await Assert.That(File.Exists(file.Path)).IsFalse();
    }

    #endregion

    #region Lifecycle

    [Test]
    public async Task DisposedHalfScannedLazySourceKeepsItsEstimateUnknown()
    {
        using PcapngCaptureBuilder writer = new();
        writer.AddInterface(LinkType.Ethernet);
        for (int i = 0; i < 20; i++)
        {
            writer.WriteFrame(0, (i + 1) * 1_000_000_000L, _EthernetFrame);
        }

        using TempCaptureFile file = new(writer.Build(), ".pcapng");
        PcapngSource source = PcapngSource.Open(file.Path, new PcapngSourceOptions { ScanMode = ScanMode.Lazy });
        _ = SourceTestFixture.InitializeAndStartSource(source);
        _ = source.NextFrame();
        int? whileRunning = source.EstimatedFrameCount;

        source.Dispose();
        int? afterDispose = source.EstimatedFrameCount;

        await Assert.That(whileRunning).IsNull();
        await Assert.That(afterDispose).IsNull();
    }

    [Test]
    public async Task DisposedFullyScannedSourceKeepsItsCount()
    {
        using PcapngCaptureBuilder writer = new();
        writer.AddInterface(LinkType.Ethernet);
        for (int i = 0; i < 5; i++)
        {
            writer.WriteFrame(0, (i + 1) * 1_000_000_000L, _EthernetFrame);
        }

        PcapngSource source = PcapngSource.FromData(writer.Build(), "full.pcapng");
        _ = SourceTestFixture.InitializeAndStartSource(source);

        source.Dispose();

        await Assert.That(source.EstimatedFrameCount).IsEqualTo(5);
    }

    [Test]
    public async Task StreamFactoryRejectsANullName()
    {
        await Assert.That(() => PcapngStreamSource.FromStream(new MemoryStream(), null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    [Property("Card", "TEST-SOURCES-PCAPNG-BLOCKS")]
    public async Task HostileInterfaceDescriptionAndBinaryFilterDoNotThrowOrLeak()
    {
        // Build a valid PCAPNG with an IDB containing a control+bidi if_description and a binary (kind=1) if_filter.
        byte[] shb = _BuildRawBlock(0x0A0D_0D0Au, [
            0x4D, 0x3C, 0x2B, 0x1A, // byte-order magic (LE)
            0x01, 0x00, 0x00, 0x00, // version 1.0
            0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // section length = -1
        ]);

        byte[] descBytes = Encoding.UTF8.GetBytes("eth0\0\x1B[31m\u202Edesc");
        byte[] binaryFilter = [0x01, 0xDE, 0xAD, 0xBE, 0xEF]; // kind=1 (BPF bytecode, not UTF-8 text)
        using MemoryStream idbBody = new();
        idbBody.Write([0x01, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00]); // linkType=1, reserved=0, snapLen=65535
        _WriteOption(idbBody, 3, descBytes); // opt_if_description
        _WriteOption(idbBody, 11, binaryFilter); // opt_if_filter
        _WriteOption(idbBody, 0, []); // opt_endofopt
        byte[] idb = _BuildRawBlock(0x0000_0001u, idbBody.ToArray());

        byte[] capture = [.. shb, .. idb];

        using PcapngSource fileSource = PcapngSource.FromData(capture, "hostile-idb.pcapng");
        FrameInterfaceRegistry fileRegistry = new();
        FrameSourceId fileSourceId = fileRegistry.RegisterSource(fileSource);
        fileSource.Start(fileSourceId, fileRegistry);
        await Assert.That(fileSource.NextFrame()).IsNull();
        FrameInterfaceInfo iface = fileRegistry.Get(new FrameInterfaceId(0))!;
        await Assert.That(iface.Description).IsNotNull();
        await Assert.That(iface.Description!).DoesNotContain("\0");
        await Assert.That(iface.Description!).DoesNotContain("\x1B");
        await Assert.That(iface.Description!).DoesNotContain("\u202E");
        await Assert.That(iface.Properties.ContainsKey("if.filter")).IsFalse();

        using PcapngStreamSource streamSource = PcapngStreamSource.FromStream(new MemoryStream(capture), "hostile-idb");
        FrameInterfaceRegistry streamRegistry = new();
        FrameSourceId streamSourceId = streamRegistry.RegisterSource(streamSource);
        streamSource.Start(streamSourceId, streamRegistry);
        await Assert.That(streamSource.NextFrame()).IsNull();
        FrameInterfaceInfo streamIface = streamRegistry.Get(new FrameInterfaceId(0))!;
        await Assert.That(streamIface.Description!).DoesNotContain("\x1B");
        await Assert.That(streamIface.Properties.ContainsKey("if.filter")).IsFalse();
    }

    [Test]
    [Property("Card", "TEST-SOURCES-PCAPNG-LIMITS")]
    public async Task ShrinkingLiveMaxBlockSizeAfterIndexingStillServesIndexedFrameById()
    {
        using PcapngCaptureBuilder writer = new();
        writer.AddInterface(LinkType.Ethernet, nanosecondResolution: true);
        byte[] largePayload = new byte[5_000];
        Array.Fill(largePayload, (byte)0xAB);
        writer.WriteFrame(0, 1_000_000_000L, largePayload);
        byte[] capture = writer.Build();

        LimitWriter limitWriter = new(PcapngSource.MaxBlockSizeLimit);
        PcapngSourceOptions options = new()
        {
            LiveLimits = def => def == limitWriter.Limit.Definition ? limitWriter.Limit : null,
        };
        using PcapngSource source = PcapngSource.FromData(capture, "live-shrink.pcapng", options);
        SourceTestFixture.InitializeAndStartSource(source);

        // Shrink the live limit below the already-indexed 5 KiB packet block.
        await Assert.That(limitWriter.TrySet(LimitValue.Of(4096), out _)).IsTrue();

        Frame? byId = source.FrameById(0);
        await Assert.That(byId).IsNotNull();
        await Assert.That(byId!.Value.Data.Length).IsEqualTo(5_000);
    }

    private static byte[] _BuildRawBlock(uint blockType, byte[] body)
    {
        int paddedBody = (body.Length + 3) & ~3;
        uint totalLen = (uint)(12 + paddedBody);
        byte[] block = new byte[totalLen];
        BinaryPrimitives.WriteUInt32LittleEndian(block, blockType);
        BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(4), totalLen);
        body.CopyTo(block, 8);
        BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan((int)totalLen - 4), totalLen);
        return block;
    }

    private static void _WriteOption(MemoryStream stream, ushort code, byte[] value)
    {
        Span<byte> header = stackalloc byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(header, code);
        BinaryPrimitives.WriteUInt16LittleEndian(header[2..], (ushort)value.Length);
        stream.Write(header);
        stream.Write(value);
        int pad = (4 - (value.Length & 3)) & 3;
        for (int i = 0; i < pad; i++)
        {
            stream.WriteByte(0);
        }
    }

    #endregion
}
