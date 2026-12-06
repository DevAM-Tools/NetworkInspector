// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Roundtrip;

/// <summary>
/// End-to-end BLF roundtrip tests:
///   1. Generate frames in memory.
///   2. Export with <see cref="BlfExporter"/>.
///   3. Validate the file with tshark 4.6.x (frame count, length, bytes, timestamps,
///      interface mapping). tshark 4.6 has built-in BLF support.
///   4. Reimport with <see cref="BlfSource"/> and compare every frame against the
///      original (data, timestamp, link type, interface mapping).
/// <para>
/// Object timestamps are nanoseconds relative to the millisecond <c>start_date</c> anchor.
/// Comparisons use <see cref="RoundtripAssertions.ExactNs"/>. One fixture keeps a residual
/// that is not a multiple of 10 µs; the others still use 10 µs steps.
/// </para>
/// <para>tshark is required — tests fail when it is missing.</para>
/// </summary>
[Category("Slow")]
internal sealed class BlfRoundtripTests
{
    /// <summary>Reference Unix epoch base in nanoseconds (April 2026, 10 µs aligned).</summary>
    private const long _EpochBaseNs = 1_777_000_000_000_000_000L;

    /// <summary>10 µs step used by fixtures that do not exercise a sub-step residual.</summary>
    private const long _TickNs = 10_000L;

    // ========================================================================
    // 1. Empty file (0 frames).
    // ========================================================================
    [Test]
    public async Task EmptyFileRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_empty");
        string path = dir.FilePath("empty.blf");

        using (BlfExporter exporter = _CreateLocalTimeBuilder().ToFile(path).Build())
        {
            exporter.OnFinish();
        }

        // Deterministic contract: a successfully-built exporter MUST produce a
        // parseable BLF file even when no frames were written. The file therefore
        // has to exist, contain a valid LOGG header (so tshark and BlfSource can
        // both open it), and surface zero packets.
        await Assert.That(File.Exists(path)).IsTrue();

        int count = TsharkVerifier.GetPacketCount(path);
        await Assert.That(count).IsEqualTo(0);

        using BlfSource source = BlfSource.Open(path, _LocalTimeOptions(ScanMode.Lazy));
        RoundtripAssertions.StartSource(source);
        await Assert.That(source.NextFrame()).IsNull();
    }

    // ========================================================================
    // 2. Single Ethernet frame.
    // ========================================================================
    [Test]
    public async Task SingleEthernetRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_eth");
        string path = dir.FilePath("eth.blf");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-test", LinkType.Ethernet,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });
        Frame[] originals =
        [
            factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs + (123L * _TickNs),
                FrameGenerators.BuildEthernetIpv4UdpFrame(64)),
        ];

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    /// <summary>
    /// A timestamp that is not a multiple of 10 µs must come back as the same nanosecond value.
    /// </summary>
    [Test]
    public async Task EthernetNanosecondResidualRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_ns");
        string path = dir.FilePath("ns.blf");

        const long timestampNs = _EpochBaseNs + 1_234_567L;
        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-ns", LinkType.Ethernet,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });
        Frame[] originals =
        [
            factory.Create(ifId, LinkType.Ethernet, timestampNs,
                FrameGenerators.BuildEthernetIpv4UdpFrame(64)),
        ];

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 3. CAN classic — standard 11-bit and extended 29-bit IDs, varied DLCs.
    // ========================================================================
    [Test]
    public async Task CanClassicRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_can");
        string path = dir.FilePath("can.blf");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("can0", LinkType.CanSocketcan,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });

        List<Frame> originals = new();
        // DLC 0..8 plus standard + extended IDs
        for (int dlc = 0; dlc <= 8; dlc++)
        {
            byte[] data = new byte[dlc];
            for (int i = 0; i < dlc; i++)
            {
                data[i] = (byte)(0x10 + i);
            }
            originals.Add(factory.Create(ifId, LinkType.CanSocketcan,
                _EpochBaseNs + (((long)dlc + 1) * _TickNs),
                _ClassicSocketCan((uint)(0x100 + dlc), data)));
        }
        // Extended IDs (29-bit)
        originals.Add(factory.Create(ifId, LinkType.CanSocketcan,
            _EpochBaseNs + (50L * _TickNs),
            _ClassicSocketCan(0x1ABCDEF0, [0xDE, 0xAD, 0xBE, 0xEF], extended: true)));

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    /// <summary>
    /// Classic CAN ID in the 11-bit numeric range but with SocketCAN EFF set must round-trip
    /// as ID bit 31, not as a flags-byte EFF bit.
    /// </summary>
    [Test]
    public async Task CanClassicExtendedLowIdPreservedRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_can_eff_low");
        string path = dir.FilePath("can_eff_low.blf");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("can0", LinkType.CanSocketcan,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });

        Frame[] originals =
        [
            factory.Create(ifId, LinkType.CanSocketcan, _EpochBaseNs + _TickNs,
                _ClassicSocketCan(0x123, [0xAA, 0xBB], extended: true)),
        ];

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    [Test]
    public async Task CanXlRoundtrip()
    {
        using TestDir dir = new("rt_blf_canxl");
        string path = dir.FilePath("canxl.blf");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("canxl0", LinkType.CanSocketcan,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });

        Frame[] originals =
        [
            factory.Create(ifId, LinkType.CanSocketcan, _EpochBaseNs + _TickNs,
                SocketCanGenerators.BuildCanXl(0x01, [0xAA, 0xBB, 0xCC, 0xDD], vcid: 0x1A, sdt: 0x05,
                    acceptanceField: 0x11, sec: true)),
        ];

        _ExportAndClose(path, originals);

        // Installed tshark 4.6 wiretap does not count Type 139 objects. NI reimport is the
        // layout proof for this object type; tshark encap/XLF checks belong with a 4.7+ dump tool.
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }
    [Test]
    public async Task CanFdRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_canfd");
        string path = dir.FilePath("canfd.blf");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("canfd0", LinkType.CanSocketcan,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)2 });

        // CAN FD valid DLCs map to 0,1,...,8,12,16,20,24,32,48,64 — exercise the boundaries.
        int[] dlcs = [0, 1, 8, 12, 16, 20, 24, 32, 48, 64];
        Frame[] originals = new Frame[dlcs.Length * 2];
        int idx = 0;
        for (int i = 0; i < dlcs.Length; i++)
        {
            byte[] payload = new byte[dlcs[i]];
            for (int j = 0; j < payload.Length; j++)
            {
                payload[j] = (byte)((i * 13) + j);
            }
            // Without BRS
            originals[idx++] = factory.Create(ifId, LinkType.CanSocketcan,
                _EpochBaseNs + (((long)idx + 1) * _TickNs),
                SocketCanGenerators.BuildCanFd((uint)(0x200 + i), payload));
            // With BRS + extended id
            originals[idx++] = factory.Create(ifId, LinkType.CanSocketcan,
                _EpochBaseNs + (((long)idx + 1) * _TickNs),
                SocketCanGenerators.BuildCanFd((uint)(0x10000000 + i), payload, extended: true, brs: true));
        }

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 5. LIN.
    // ========================================================================
    [Test]
    public async Task LinRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_lin");
        string path = dir.FilePath("lin.blf");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("lin0", LinkType.Lin,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });
        Frame[] originals =
        [
            factory.Create(ifId, LinkType.Lin, _EpochBaseNs + _TickNs,
                LinGenerators.BuildLinFrame(0x05, [0x11, 0x22, 0x33], checksum: 0x42)),
            factory.Create(ifId, LinkType.Lin, _EpochBaseNs + (2L * _TickNs),
                LinGenerators.BuildLinFrame(0x07, [0xAA, 0xBB, 0xCC, 0xDD], checksum: 0x77)),
        ];

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 6. FlexRay.
    // ========================================================================
    [Test]
    public async Task FlexRayRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_fr");
        string path = dir.FilePath("fr.blf");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("fr0", LinkType.Flexray,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });
        Frame[] originals =
        [
            factory.Create(ifId, LinkType.Flexray, _EpochBaseNs + _TickNs,
                FlexRayGenerators.BuildFlexRayFrame(0, 10, 3, 0xABCD, [0xDE, 0xAD, 0xBE, 0xEF], sync: true)),
            factory.Create(ifId, LinkType.Flexray, _EpochBaseNs + (2L * _TickNs),
                FlexRayGenerators.BuildFlexRayFrame(0, 20, 4, 0x1234, [0x01, 0x02, 0x03, 0x04, 0x05])),
        ];

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 7. Mixed bus types with multiple channels.
    // ========================================================================
    [Test]
    public async Task MixedAllBusTypesMultipleChannelsRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_mixed");
        string path = dir.FilePath("mixed.blf");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId eth = factory.AddInterface("eth-1", LinkType.Ethernet,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });
        FrameInterfaceId can1 = factory.AddInterface("can-1", LinkType.CanSocketcan,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });
        FrameInterfaceId can2 = factory.AddInterface("can-2", LinkType.CanSocketcan,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)2 });
        FrameInterfaceId lin = factory.AddInterface("lin-1", LinkType.Lin,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });
        FrameInterfaceId fr = factory.AddInterface("fr-1", LinkType.Flexray,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });

        Frame[] originals =
        [
            factory.Create(eth,  LinkType.Ethernet,    _EpochBaseNs + (1L * _TickNs),
                FrameGenerators.BuildEthernetIpv4UdpFrame(32)),
            factory.Create(can1, LinkType.CanSocketcan, _EpochBaseNs + (2L * _TickNs),
                _ClassicSocketCan(0x111, [1, 2, 3])),
            factory.Create(can2, LinkType.CanSocketcan, _EpochBaseNs + (3L * _TickNs),
                SocketCanGenerators.BuildCanFd(0x222, new byte[16], brs: true)),
            factory.Create(lin,  LinkType.Lin,         _EpochBaseNs + (4L * _TickNs),
                LinGenerators.BuildLinFrame(0x09, [0x55, 0x66])),
            factory.Create(fr,   LinkType.Flexray,     _EpochBaseNs + (5L * _TickNs),
                FlexRayGenerators.BuildFlexRayFrame(0, 5, 1, 0xCAFE, [0xDE, 0xAD])),
            // Second Ethernet on the same channel — must still map consistently.
            factory.Create(eth,  LinkType.Ethernet,    _EpochBaseNs + (6L * _TickNs),
                FrameGenerators.BuildEthernetIpv4UdpFrame(48)),
        ];

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 8. Bulk 10 000 frames.
    // ========================================================================
    [Test]
    public async Task EthernetBulk10kFramesRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_bulk");
        string path = dir.FilePath("bulk.blf");

        const int count = 10_000;
        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-bulk", LinkType.Ethernet,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });

        Frame[] originals = new Frame[count];
        for (int i = 0; i < count; i++)
        {
            long ts = _EpochBaseNs + ((long)(i + 1) * _TickNs);
            byte[] data = FrameGenerators.BuildEthernetIpv4UdpFrame(32 + (i % 16));
            originals[i] = factory.Create(ifId, LinkType.Ethernet, ts, data);
        }

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 9. Compression matrix — every level produces a tshark-readable file with
    //    identical reimport semantics.
    // ========================================================================
    [Test]
    [Arguments(BlfCompressionLevel.None)]
    [Arguments(BlfCompressionLevel.Fast)]
    [Arguments(BlfCompressionLevel.Default)]
    [Arguments(BlfCompressionLevel.Best)]
    public async Task CompressionLevelsRoundtrip(BlfCompressionLevel level)
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new(Invariant($"rt_blf_cmp_{level}"));
        string path = dir.FilePath("cmp.blf");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-cmp", LinkType.Ethernet,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });
        Frame[] originals = new Frame[256];
        for (int i = 0; i < originals.Length; i++)
        {
            originals[i] = factory.Create(ifId, LinkType.Ethernet,
                _EpochBaseNs + ((long)(i + 1) * _TickNs),
                FrameGenerators.BuildEthernetIpv4UdpFrame(64 + (i % 32)));
        }

        using (BlfExporter exporter = _CreateLocalTimeBuilder()
            .ToFile(path)
            .WithCompressionLevel(level)
            .Build())
        {
            foreach (Frame f in originals)
            {
                exporter.OnFrame(f);
            }
            exporter.OnFinish();
        }

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 10a. Non-monotonic timestamps — clamping path.
    //      When a frame arrives with an absolute timestamp *earlier* than the
    //      file's start anchor (= the first frame's timestamp), BlfWriter cannot
    //      represent a negative relative tick, so it clamps the offset to zero.
    //      The output must be a valid BLF file that tshark accepts, and the
    //      reimport must surface the clamped (= start-anchor) timestamp for the
    //      out-of-order frame.
    // ========================================================================
    [Test]
    public async Task NonMonotonicTimestampClampsToStartAnchorRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_nonmono");
        string path = dir.FilePath("nonmono.blf");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-ts", LinkType.Ethernet,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });

        byte[] data0 = FrameGenerators.BuildEthernetIpv4UdpFrame(8);
        byte[] data1 = FrameGenerators.BuildEthernetIpv4UdpFrame(9);
        byte[] data2 = FrameGenerators.BuildEthernetIpv4UdpFrame(10);

        // Frame 2 has a timestamp earlier than frame 0 (the start anchor).
        // The BLF writer clamps its relative tick to 0, so it appears in the
        // output with the same absolute time as frame 0.
        Frame[] originals =
        [
            factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs + (500L  * _TickNs), data0),
            factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs + (1_000L * _TickNs), data1),
            factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs + (250L  * _TickNs), data2), // non-monotonic
        ];

        _ExportAndClose(path, originals);

        // Build the expected representation after clamping: frame 2 appears with
        // the start-anchor timestamp (= frame 0's timestamp) in the output file.
        long startAnchorNs = _EpochBaseNs + (500L * _TickNs);
        Frame[] expectedAfterClamping =
        [
            originals[0],
            originals[1],
            factory.Create(ifId, LinkType.Ethernet, startAnchorNs, data2),
        ];

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, expectedAfterClamping, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, expectedAfterClamping);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 10b. Identical (duplicate) timestamps — must round-trip exactly.
    // ========================================================================
    [Test]
    public async Task IdenticalTimestampsRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_ts");
        string path = dir.FilePath("ts.blf");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-ts", LinkType.Ethernet,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });

        // Two frames share the same timestamp; both must round-trip intact.
        Frame[] originals =
        [
            factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs + (500L * _TickNs),
                FrameGenerators.BuildEthernetIpv4UdpFrame(8)),
            factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs + (1_000L * _TickNs),
                FrameGenerators.BuildEthernetIpv4UdpFrame(9)),
            factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs + (1_000L * _TickNs),
                FrameGenerators.BuildEthernetIpv4UdpFrame(10)), // duplicate of frame 1
        ];

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 11. Stream output (MemoryStream) roundtrip.
    // ========================================================================
    [Test]
    public async Task StreamOutputRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_stream");
        string path = dir.FilePath("stream.blf");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-stream", LinkType.Ethernet,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });
        Frame[] originals = new Frame[8];
        for (int i = 0; i < originals.Length; i++)
        {
            originals[i] = factory.Create(ifId, LinkType.Ethernet,
                _EpochBaseNs + ((long)(i + 1) * _TickNs),
                FrameGenerators.BuildEthernetIpv4UdpFrame(16 + i));
        }

        using (MemoryStream ms = new())
        {
            using (BlfExporter exporter = _CreateLocalTimeBuilder()
                .ToStream(ms).Build())
            {
                foreach (Frame f in originals)
                {
                    exporter.OnFrame(f);
                }
                exporter.OnFinish();
            }

            await File.WriteAllBytesAsync(path, ms.ToArray()).ConfigureAwait(false);
        }

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);

        using BlfSource source = BlfSource.FromData(
            await File.ReadAllBytesAsync(path).ConfigureAwait(false), "stream.blf", _LocalTimeOptions(ScanMode.Lazy));
        FrameInterfaceRegistry registry = RoundtripAssertions.StartSource(source);
        RoundtripAssertions.AssertReimportMatchesOriginals(source, registry, originals, RoundtripAssertions.ExactNs);

        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 12. Reimport in Full vs Lazy scan mode — both must yield identical frames.
    // ========================================================================
    [Test]
    public async Task ReimportFullScanVsLazyScan()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_scan");
        string path = dir.FilePath("scan.blf");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-scan", LinkType.Ethernet,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });
        Frame[] originals = new Frame[50];
        for (int i = 0; i < originals.Length; i++)
        {
            originals[i] = factory.Create(ifId, LinkType.Ethernet,
                _EpochBaseNs + ((long)(i + 1) * 100L * _TickNs),
                FrameGenerators.BuildEthernetIpv4UdpFrame(64));
        }

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);

        // Pass 1: lazy scan
        using (BlfSource lazy = BlfSource.Open(path, _LocalTimeOptions(ScanMode.Lazy)))
        {
            FrameInterfaceRegistry reg = RoundtripAssertions.StartSource(lazy);
            RoundtripAssertions.AssertReimportMatchesOriginals(lazy, reg, originals, RoundtripAssertions.ExactNs);
        }

        // Pass 2: full scan
        using (BlfSource full = BlfSource.Open(path, _LocalTimeOptions(ScanMode.Full)))
        {
            FrameInterfaceRegistry reg = RoundtripAssertions.StartSource(full);
            RoundtripAssertions.AssertReimportMatchesOriginals(full, reg, originals, RoundtripAssertions.ExactNs);
        }

        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 13. Random access via FrameById.
    // ========================================================================
    [Test]
    public async Task ReimportRandomAccessFrameById()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_blf_rand");
        string path = dir.FilePath("rand.blf");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-rand", LinkType.Ethernet,
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = (ushort)1 });
        const int count = 32;
        Frame[] originals = new Frame[count];
        for (int i = 0; i < count; i++)
        {
            originals[i] = factory.Create(ifId, LinkType.Ethernet,
                _EpochBaseNs + ((long)(i + 1) * _TickNs),
                FrameGenerators.BuildEthernetIpv4UdpFrame(24 + i));
        }

        _ExportAndClose(path, originals);

        // Random access requires the index to be populated → use Full scan.
        using BlfSource source = BlfSource.Open(path, _LocalTimeOptions(ScanMode.Full));
        RoundtripAssertions.StartSource(source);

        int[] order = new int[count];
        for (int i = 0; i < count; i++)
        {
            order[i] = (i % 2 == 0) ? (count - 1 - (i / 2)) : (i / 2);
        }

        foreach (int idx in order)
        {
            Frame? got = source.FrameById(idx);
            await Assert.That(got).IsNotNull();
            await Assert.That(got!.Value.Data.Span.SequenceEqual(originals[idx].Data.Span)).IsTrue();
            await Assert.That(got.Value.Timestamp.AsNanos).IsEqualTo(originals[idx].Timestamp.AsNanos);
            await Assert.That(got.Value.LinkType).IsEqualTo(originals[idx].LinkType);
        }

        await Assert.That(source.FrameById(count)).IsNull();
    }

    // ========================================================================
    // Helpers
    // ========================================================================

    /// <summary>
    /// Exporter builder for the tshark-verified round trips. tshark (like the Vector tools) reads the BLF start date
    /// (SYSTEMTIME) as local civil time, while the exporter writes UTC by default. Writing local time here makes the
    /// external reader and the original timestamps agree on any machine time zone.
    /// </summary>
    private static BlfExporter.Builder _CreateLocalTimeBuilder() =>
        BlfExporter.CreateBuilder().WithTimestampTimeZone(TimeZoneInfo.Local);

    /// <summary>Reader options matching <see cref="_CreateLocalTimeBuilder"/>: the start date is read as local
    /// time.</summary>
    private static BlfSourceOptions _LocalTimeOptions(ScanMode scanMode) =>
        new() { ScanMode = scanMode, TimestampTimeZone = TimeZoneInfo.Local };

    private static void _ExportAndClose(string path, IReadOnlyList<Frame> frames)
    {
        using BlfExporter exporter = _CreateLocalTimeBuilder()
            .ToFile(path)
            .Build();

        foreach (Frame f in frames)
        {
            exporter.OnFrame(f);
        }

        exporter.OnFinish();
    }

    /// <summary>
    /// Classic SocketCAN bytes as reimported: 8-byte header plus <paramref name="data"/>.
    /// The on-disk object still stores 8 data bytes; the captured buffer does not keep a zero tail.
    /// </summary>
    private static byte[] _ClassicSocketCan(uint canId, ReadOnlySpan<byte> data, bool extended = false)
    {
        byte[] padded = SocketCanGenerators.BuildCanClassic(canId, data, extended);
        int captured = 8 + Math.Min(data.Length, 8);
        return padded.AsSpan(0, captured).ToArray();
    }

    private static void _ReimportAndAssert(string path, IReadOnlyList<Frame> originals)
    {
        using BlfSource source = BlfSource.Open(path, _LocalTimeOptions(ScanMode.Lazy));
        FrameInterfaceRegistry registry = RoundtripAssertions.StartSource(source);
        RoundtripAssertions.AssertReimportMatchesOriginals(source, registry, originals, RoundtripAssertions.ExactNs);
    }
}
