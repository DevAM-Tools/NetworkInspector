// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Roundtrip;

/// <summary>
/// End-to-end PCAPNG roundtrip tests:
///   1. Generate frames in memory.
///   2. Export with <see cref="PcapngExporter"/> (nanosecond timestamps).
///   3. Validate the file with tshark 4.6.x (frame count, length, bytes, timestamps,
///      interface mapping).
///   4. Reimport with <see cref="PcapngSource"/> and compare every frame against the
///      original.
/// <para>tshark is required — tests fail when it is missing.</para>
/// </summary>
[Category("Slow")]
internal sealed class PcapngRoundtripTests
{
    /// <summary>Reference Unix epoch base for all generated timestamps (April 2026).</summary>
    private const long _EpochBaseNs = 1_777_000_000_000_000_000L;

    // ========================================================================
    // 1. Empty file (0 frames) — exporter must not crash, tshark sees 0 packets,
    //    reimport returns no frames.
    // ========================================================================
    [Test]
    public async Task EmptyFileRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_pcapng_empty");
        string path = dir.FilePath("empty.pcapng");

        using (PcapngExporter exporter = PcapngExporter.CreateBuilder().ToFile(path).Build())
        {
            exporter.OnFinish();
        }

        // Deterministic contract: an empty export MUST still produce a valid
        // PCAPNG file with SHB and zero packets.
        await Assert.That(File.Exists(path)).IsTrue();

        int count = TsharkVerifier.GetPacketCount(path);
        await Assert.That(count).IsEqualTo(0);

        using PcapngSource source = PcapngSource.Open(path);
        RoundtripAssertions.StartSource(source);
        await Assert.That(source.NextFrame()).IsNull();
    }

    // ========================================================================
    // 2. Snap length truncation keeps EPB original length and tshark frame.len.
    // ========================================================================
    [Test]
    public async Task SnapLengthTruncationPreservesOriginalLength()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_pcapng_snaplen");
        string path = dir.FilePath("snaplen.pcapng");

        const uint snapLength = 96;

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-snap", LinkType.Ethernet);
        byte[] originalData = FrameGenerators.BuildEthernetIpv4UdpFrame(512);
        Frame original = factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs + 42L, originalData);

        using (PcapngExporter exporter = PcapngExporter.CreateBuilder()
            .ToFile(path)
            .WithSnapLength(snapLength)
            .Build())
        {
            exporter.OnFrame(original);
            exporter.OnFinish();
        }

        PcapngVerifier verifier = PcapngVerifier.Open(path);
        await Assert.That(verifier.FrameCount).IsEqualTo(1);

        PcapngVerifier.EpbInfo epb = verifier.Frames[0];
        await Assert.That(epb.CapturedLength).IsEqualTo(snapLength);
        await Assert.That(epb.OriginalLength).IsEqualTo((uint)originalData.Length);

        List<TsharkRecord> records = TsharkVerifier.GetPacketRecords(path);
        await Assert.That(records.Count).IsEqualTo(1);
        await Assert.That(records[0].FrameLen).IsEqualTo(originalData.Length);

        using PcapngSource source = PcapngSource.Open(path);
        RoundtripAssertions.StartSource(source);
        Frame? reimported = source.NextFrame();
        await Assert.That(reimported).IsNotNull();
        await Assert.That(reimported!.Value.Data.Length).IsEqualTo((int)snapLength);
        await Assert.That(reimported.Value.Length).IsEqualTo((int)snapLength);
    }

    // ========================================================================
    // 3. Single Ethernet/IPv4/UDP frame — canonical smoke test.
    // ========================================================================
    [Test]
    public async Task SingleEthernetIpv4UdpRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_pcapng_single");
        string path = dir.FilePath("single.pcapng");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-test", LinkType.Ethernet);
        Frame[] originals =
        [
            factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs + 123_456_789L,
                FrameGenerators.BuildEthernetIpv4UdpFrame(64)),
        ];

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 3. Bulk 10 000 Ethernet frames — exercises buffer reuse & lazy scan path.
    // ========================================================================
    [Test]
    public async Task EthernetBulk10kFramesRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_pcapng_bulk");
        string path = dir.FilePath("bulk.pcapng");

        const int count = 10_000;
        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-bulk", LinkType.Ethernet);

        Frame[] originals = new Frame[count];
        for (int i = 0; i < count; i++)
        {
            // Sub-microsecond timestamp deltas to exercise nanosecond resolution.
            long ts = _EpochBaseNs + (i * 1_234L);
            byte[] data = FrameGenerators.BuildEthernetIpv4UdpFrame(32 + (i % 16));
            originals[i] = factory.Create(ifId, LinkType.Ethernet, ts, data);
        }

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 4. FlexRay roundtrip.
    // ========================================================================
    [Test]
    public async Task FlexRayRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_pcapng_fr");
        string path = dir.FilePath("flexray.pcapng");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("fr-test", LinkType.Flexray);
        Frame[] originals =
        [
            factory.Create(ifId, LinkType.Flexray, _EpochBaseNs + 1L,
                FlexRayGenerators.BuildFlexRayFrame(0, 10, 3, 0xABCD, [0xDE, 0xAD, 0xBE, 0xEF], sync: true)),
            factory.Create(ifId, LinkType.Flexray, _EpochBaseNs + 2L,
                FlexRayGenerators.BuildFlexRayFrame(1, 20, 4, 0x1234, [0x01, 0x02, 0x03, 0x04, 0x05])),
        ];

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 5. LIN roundtrip.
    // ========================================================================
    [Test]
    public async Task LinRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_pcapng_lin");
        string path = dir.FilePath("lin.pcapng");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("lin-test", LinkType.Lin);
        Frame[] originals =
        [
            factory.Create(ifId, LinkType.Lin, _EpochBaseNs + 100L,
                LinGenerators.BuildLinFrame(0x05, [0x11, 0x22, 0x33], checksum: 0x42)),
            factory.Create(ifId, LinkType.Lin, _EpochBaseNs + 200L,
                LinGenerators.BuildLinFrame(0x07, [0xAA, 0xBB, 0xCC, 0xDD], checksum: 0x77)),
        ];

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 6. CAN classic + CAN FD via SocketCAN encapsulation.
    // ========================================================================
    [Test]
    public async Task CanSocketCanClassicAndFdRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_pcapng_can");
        string path = dir.FilePath("can.pcapng");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("can-test", LinkType.CanSocketcan);
        Frame[] originals =
        [
            factory.Create(ifId, LinkType.CanSocketcan, _EpochBaseNs,
                SocketCanGenerators.BuildCanClassic(0x123, [1, 2, 3, 4])),
            factory.Create(ifId, LinkType.CanSocketcan, _EpochBaseNs + 10L,
                SocketCanGenerators.BuildCanClassic(0x1ABCDEF0, [0xAA, 0xBB], extended: true)),
            factory.Create(ifId, LinkType.CanSocketcan, _EpochBaseNs + 20L,
                SocketCanGenerators.BuildCanFd(0x456, new byte[16], brs: true)),
            factory.Create(ifId, LinkType.CanSocketcan, _EpochBaseNs + 30L,
                SocketCanGenerators.BuildCanFd(0x789, new byte[64], extended: true, brs: true)),
        ];

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 7. Mixed link types in one capture — produces multiple IDBs.
    // ========================================================================
    [Test]
    public async Task MixedLinkTypesMultipleInterfacesRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_pcapng_mixed");
        string path = dir.FilePath("mixed.pcapng");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ethId = factory.AddInterface("eth0", LinkType.Ethernet);
        FrameInterfaceId frId = factory.AddInterface("fr0", LinkType.Flexray);
        FrameInterfaceId linId = factory.AddInterface("lin0", LinkType.Lin);
        FrameInterfaceId canId = factory.AddInterface("can0", LinkType.CanSocketcan);

        Frame[] originals =
        [
            factory.Create(ethId, LinkType.Ethernet, _EpochBaseNs + 10L,
                FrameGenerators.BuildEthernetIpv4UdpFrame(32)),
            factory.Create(frId, LinkType.Flexray, _EpochBaseNs + 20L,
                FlexRayGenerators.BuildFlexRayFrame(0, 5, 1, 0xCAFE, [0xDE, 0xAD])),
            factory.Create(linId, LinkType.Lin, _EpochBaseNs + 30L,
                LinGenerators.BuildLinFrame(0x11, [0x55, 0x66])),
            factory.Create(canId, LinkType.CanSocketcan, _EpochBaseNs + 40L,
                SocketCanGenerators.BuildCanClassic(0x321, [9, 8, 7])),
            // Second Ethernet frame — must still map to the same tshark interface.
            factory.Create(ethId, LinkType.Ethernet, _EpochBaseNs + 50L,
                FrameGenerators.BuildEthernetIpv4UdpFrame(48)),
        ];

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);

        // tshark must report at least 4 distinct interfaces (one per link type).
        List<string> ifNames = TsharkVerifier.GetInterfaceNames(path);
        await Assert.That(ifNames.Count).IsGreaterThanOrEqualTo(4);

        _ReimportAndAssert(path, originals);
    }

    // ========================================================================
    // 8. Min (0-byte UDP payload) and jumbo (9000-byte) frames.
    // ========================================================================
    [Test]
    public async Task EmptyPayloadAndJumboRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_pcapng_minmax");
        string path = dir.FilePath("minmax.pcapng");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-minmax", LinkType.Ethernet);

        byte[] minimal = FrameGenerators.BuildEthernetIpv4UdpFrame(0);
        byte[] jumbo = FrameGenerators.BuildEthernetIpv4UdpFrame(9000);
        Frame[] originals =
        [
            factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs, minimal),
            factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs + 1L, jumbo),
        ];

        // Snap length must accommodate the jumbo frame (default is 65535 → fine).
        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 9. Identical and non-monotonic timestamps. Capture formats must accept them
    //    and the reimport must surface them unchanged.
    // ========================================================================
    [Test]
    public async Task IdenticalAndNonMonotonicTimestampsRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_pcapng_ts");
        string path = dir.FilePath("ts.pcapng");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-ts", LinkType.Ethernet);
        Frame[] originals =
        [
            factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs + 1_000_000_000L,
                FrameGenerators.BuildEthernetIpv4UdpFrame(8)),
            factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs + 1_000_000_000L,
                FrameGenerators.BuildEthernetIpv4UdpFrame(9)), // identical timestamp
            factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs + 500_000_000L,
                FrameGenerators.BuildEthernetIpv4UdpFrame(10)), // earlier than previous
        ];

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);
        _ReimportAndAssert(path, originals);
        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 10. Stream output (MemoryStream) roundtrip.
    // ========================================================================
    [Test]
    public async Task StreamOutputRoundtrip()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_pcapng_stream");
        string path = dir.FilePath("stream.pcapng");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-stream", LinkType.Ethernet);
        Frame[] originals = new Frame[4];
        for (int i = 0; i < originals.Length; i++)
        {
            originals[i] = factory.Create(ifId, LinkType.Ethernet,
                _EpochBaseNs + (i * 1_000L),
                FrameGenerators.BuildEthernetIpv4UdpFrame(16 + i));
        }

        // Export to MemoryStream first, then materialize to a file so tshark can read it.
        using (MemoryStream ms = new())
        {
            using (PcapngExporter exporter = PcapngExporter.CreateBuilder()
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

        // Reimport via in-memory FromData (the Stream-equivalent code path on the source side).
        using PcapngSource source = PcapngSource.FromData(await File.ReadAllBytesAsync(path).ConfigureAwait(false), "stream.pcapng");
        FrameInterfaceRegistry registry = RoundtripAssertions.StartSource(source);
        RoundtripAssertions.AssertReimportMatchesOriginals(source, registry, originals, RoundtripAssertions.ExactNs);

        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 11. Reimport in Full vs Lazy scan mode — both must yield identical frames.
    // ========================================================================
    [Test]
    public async Task ReimportFullScanVsLazyScan()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_pcapng_scan");
        string path = dir.FilePath("scan.pcapng");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-scan", LinkType.Ethernet);
        Frame[] originals = new Frame[50];
        for (int i = 0; i < originals.Length; i++)
        {
            originals[i] = factory.Create(ifId, LinkType.Ethernet,
                _EpochBaseNs + (i * 1_000_000L),
                FrameGenerators.BuildEthernetIpv4UdpFrame(64));
        }

        _ExportAndClose(path, originals);

        RoundtripAssertions.AssertTsharkMatchesOriginals(path, originals, RoundtripAssertions.ExactNs);

        // Pass 1: lazy scan
        using (PcapngSource lazy = PcapngSource.Open(path, new PcapngSourceOptions { ScanMode = ScanMode.Lazy }))
        {
            FrameInterfaceRegistry reg = RoundtripAssertions.StartSource(lazy);
            RoundtripAssertions.AssertReimportMatchesOriginals(lazy, reg, originals, RoundtripAssertions.ExactNs);
        }

        // Pass 2: full scan
        using (PcapngSource full = PcapngSource.Open(path, new PcapngSourceOptions { ScanMode = ScanMode.Full }))
        {
            FrameInterfaceRegistry reg = RoundtripAssertions.StartSource(full);
            RoundtripAssertions.AssertReimportMatchesOriginals(full, reg, originals, RoundtripAssertions.ExactNs);
        }

        await ValueTask.CompletedTask.ConfigureAwait(false);
    }

    // ========================================================================
    // 12. Random access via FrameById matches sequential NextFrame for every frame.
    // ========================================================================
    [Test]
    public async Task ReimportRandomAccessFrameById()
    {
        TsharkVerifier.RequireAvailable();
        using TestDir dir = new("rt_pcapng_rand");
        string path = dir.FilePath("rand.pcapng");

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-rand", LinkType.Ethernet);
        const int count = 32;
        Frame[] originals = new Frame[count];
        for (int i = 0; i < count; i++)
        {
            originals[i] = factory.Create(ifId, LinkType.Ethernet,
                _EpochBaseNs + (i * 1_000L),
                FrameGenerators.BuildEthernetIpv4UdpFrame(24 + i));
        }

        _ExportAndClose(path, originals);

        using PcapngSource source = PcapngSource.Open(path, new PcapngSourceOptions { ScanMode = ScanMode.Full });
        RoundtripAssertions.StartSource(source);

        // Visit in reverse plus interleaved — every random access must return a frame
        // whose data matches the corresponding original.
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

        // Out of bounds returns null.
        await Assert.That(source.FrameById(count)).IsNull();
    }

    [Test]
    public async Task InterfaceNameRoundtripPreservesIfName()
    {
        using MemoryStream ms = new();
        using PcapngExporter exporter = PcapngExporter.CreateBuilder().ToStream(ms).Build();

        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth0", LinkType.Ethernet);
        byte[] frameData = FrameGenerators.BuildEthernetIpv4UdpFrame(32);
        Frame frame = factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs, frameData);
        exporter.OnFrame(frame);
        exporter.OnFinish();

        PcapngVerifier verifier = PcapngVerifier.FromData(ms.ToArray());
        await Assert.That(verifier.InterfaceCount).IsEqualTo(1);
        await Assert.That(verifier.Interfaces[0].Name).IsEqualTo("eth0");

        using PcapngSource source = PcapngSource.FromData(ms.ToArray(), "roundtrip.pcapng");
        FrameInterfaceRegistry registry = RoundtripAssertions.StartSource(source);
        Frame? reimported = source.NextFrame();
        await Assert.That(reimported).IsNotNull();
        FrameInterfaceInfo? info = registry.Get(reimported!.Value.InterfaceId);
        await Assert.That(info).IsNotNull();
        await Assert.That(info!.UiName).IsEqualTo("eth0");

        using MemoryStream second = new();
        using PcapngExporter exporter2 = PcapngExporter.CreateBuilder().ToStream(second).Build();
        exporter2.OnFrame(reimported.Value);
        exporter2.OnFinish();
        PcapngVerifier secondPass = PcapngVerifier.FromData(second.ToArray());
        await Assert.That(secondPass.Interfaces[0].Name).IsEqualTo("eth0");
    }

    /// <summary>
    /// An IDB <c>if_fcslen</c> of 4 survives a read, an export, and a second read.
    /// Packet bytes stay the same length. An interface without the property writes no option.
    /// </summary>
    [Test]
    public async Task IfFcsLenSurvivesExport()
    {
        byte[] payload = [0x01, 0x02, 0x03, 0x04];
        using MemoryStream first = new();
        PcapngWriter writer = new(first);
        writer.WriteSectionHeader(null);
        writer.WriteInterfaceDescription(
            LinkType.Ethernet,
            65535,
            PcapngWriter.TsResolNanoseconds,
            "eth0",
            (byte)4,
            null,
            null,
            []);
        writer.WriteEnhancedPacket(
            0,
            Timestamp.FromNanos(_EpochBaseNs),
            payload,
            (uint)payload.Length,
            PcapngWriter.TsResolNanoseconds);
        writer.ReturnBuffers();
        byte[] originalFile = first.ToArray();

        using PcapngSource source = PcapngSource.FromData(originalFile, "fcs.pcapng");
        FrameInterfaceRegistry registry = RoundtripAssertions.StartSource(source);
        Frame? frame = source.NextFrame();
        await Assert.That(frame).IsNotNull();
        await Assert.That(frame!.Value.Data.Length).IsEqualTo(payload.Length);
        FrameInterfaceInfo? info = registry.Get(frame.Value.InterfaceId);
        await Assert.That(info).IsNotNull();
        await Assert.That(info!.Properties[PcapInterfacePropertyKeys.FcsLength]).IsEqualTo((byte)4);

        using MemoryStream exported = new();
        using (PcapngExporter exporter = PcapngExporter.CreateBuilder().ToStream(exported).Build())
        {
            exporter.OnFrame(frame.Value);
            exporter.OnFinish();
        }

        using PcapngSource again = PcapngSource.FromData(exported.ToArray(), "fcs-again.pcapng");
        FrameInterfaceRegistry registryAgain = RoundtripAssertions.StartSource(again);
        Frame? second = again.NextFrame();
        await Assert.That(second).IsNotNull();
        await Assert.That(second!.Value.Data.Length).IsEqualTo(payload.Length);
        await Assert.That(second.Value.Data.Span.SequenceEqual(payload)).IsTrue();
        FrameInterfaceInfo? infoAgain = registryAgain.Get(second.Value.InterfaceId);
        await Assert.That(infoAgain).IsNotNull();
        await Assert.That(infoAgain!.Properties[PcapInterfacePropertyKeys.FcsLength]).IsEqualTo((byte)4);
    }

    [Test]
    public async Task InterfaceWithoutFcsLengthOmitsOption()
    {
        RoundtripFrameFactory factory = new();
        FrameInterfaceId ifId = factory.AddInterface("eth-plain", LinkType.Ethernet);
        byte[] payload = [0x0A, 0x0B, 0x0C, 0x0D];
        Frame frame = factory.Create(ifId, LinkType.Ethernet, _EpochBaseNs, payload);

        using MemoryStream ms = new();
        using (PcapngExporter exporter = PcapngExporter.CreateBuilder().ToStream(ms).Build())
        {
            exporter.OnFrame(frame);
            exporter.OnFinish();
        }

        using PcapngSource source = PcapngSource.FromData(ms.ToArray(), "no-fcs.pcapng");
        FrameInterfaceRegistry registry = RoundtripAssertions.StartSource(source);
        Frame? reimported = source.NextFrame();
        await Assert.That(reimported).IsNotNull();
        await Assert.That(reimported!.Value.Data.Length).IsEqualTo(payload.Length);
        FrameInterfaceInfo? info = registry.Get(reimported.Value.InterfaceId);
        await Assert.That(info).IsNotNull();
        await Assert.That(info!.Properties.ContainsKey(PcapInterfacePropertyKeys.FcsLength)).IsFalse();
    }

    // ========================================================================
    // Helpers
    // ========================================================================

    /// <summary>Writes <paramref name="frames"/> to <paramref name="path"/> with the default
    /// nanosecond-resolution PCAPNG exporter, flushes and disposes.</summary>
    private static void _ExportAndClose(string path, IReadOnlyList<Frame> frames)
    {
        using PcapngExporter exporter = PcapngExporter.CreateBuilder()
            .ToFile(path)
            .Build();

        foreach (Frame f in frames)
        {
            exporter.OnFrame(f);
        }

        exporter.OnFinish();
    }

    /// <summary>Opens a <see cref="PcapngSource"/>, drains it sequentially and asserts
    /// every frame matches the originals byte-exact and with nanosecond timestamps.</summary>
    private static void _ReimportAndAssert(string path, IReadOnlyList<Frame> originals)
    {
        using PcapngSource source = PcapngSource.Open(path);
        FrameInterfaceRegistry registry = RoundtripAssertions.StartSource(source);
        RoundtripAssertions.AssertReimportMatchesOriginals(source, registry, originals, RoundtripAssertions.ExactNs);
    }
}
