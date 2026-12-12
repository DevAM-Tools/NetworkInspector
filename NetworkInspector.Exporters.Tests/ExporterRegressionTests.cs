// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests;

/// <summary>Checks exported data, metadata and progress across writer lifetimes and failures.</summary>
[Category("Slow")]
internal sealed class ExporterRegressionTests
{
    [Test]
    public async Task CompactRemembersExportedBytes()
    {
        byte[] reused = [1];
        PreviousFieldValueStore store = new(8);
        FieldValueData first = FieldValueData.NewBytes(reused);
        _ = store.CompareAndUpdate(4, true, in first, null, null);
        reused[0] = 2;
        FieldValueData second = FieldValueData.NewBytes(reused);
        uint flags = store.CompareAndUpdate(4, true, in second, null, null);
        await Assert.That(flags & SameFlags.FieldSameValue).IsEqualTo(0u);
    }

    [Test]
    public async Task PartialDuckDbBatchKeepsItsByteEstimate()
    {
        using TestDir dir = new("duck_progress");
        using DuckDbExporter exporter = DuckDbExporter.CreateBuilder().ToFile(dir.FilePath("capture.duckdb")).Build();
        _ = exporter.OnPacket(PacketGenerators.CreateEthernetUdpPackets(1)[0]);
        long before = exporter.EstimatedOutputBytes;
        exporter.OnFinish();
        await Assert.That(exporter.EstimatedOutputBytes).IsEqualTo(before);
    }

    [Test]
    public async Task JsonProgressCountsEachPacketOnce()
    {
        using MemoryStream stream = new();
        using JsonExporter exporter = JsonExporter.CreateBuilder().ToStream(stream).Build();
        _ = exporter.OnPacket(PacketGenerators.CreateEthernetUdpPackets(1)[0]);
        await Assert.That(exporter.EstimatedOutputBytes).IsEqualTo(stream.Length);
    }

    [Test]
    public async Task AscKeepsAbsoluteNanoseconds()
    {
        const long nanos = 1_700_000_000_000_123_456;
        using MemoryStream stream = new();
        using AscExporter exporter = AscExporter.CreateBuilder().ToStream(stream).WithTimestampDecimals(9).Build();
        Frame frame = InterfaceFrameFactory.Create("CAN 1", null, LinkType.CanSocketcan, SocketCanGenerators.BuildCanClassic(
            1, [1]), nanos);
        _ = exporter.OnFrame(frame);
        exporter.OnFinish();
        using AscSource source = AscSource.FromData(stream.ToArray(), "test.asc");
        FrameInterfaceRegistry registry = new();
        source.Start(registry.RegisterSource(source), registry);
        await Assert.That(source.NextFrame()!.Value.Timestamp.AsNanos % 1_000_000L).IsEqualTo(123_456L);
    }

    [Test]
    public async Task PcapngKeepsBothInterfaceNames()
    {
        using MemoryStream stream = new();
        using PcapngExporter exporter = PcapngExporter.CreateBuilder().ToStream(stream).Build();
        foreach (string name in new[] { "first_interface", "second_interface" })
        {
            FrameInterfaceRegistry registry = new();
            FrameSourceId source = registry.RegisterSource(TestHarness.CreateNullFrameSource());
            FrameInterfaceId id = registry.Register(source, name, null, LinkType.Ethernet);
            _ = exporter.OnFrame(Frame.Create(0, Timestamp.FromNanos(1), new byte[14], LinkType.Ethernet, id, registry)
                .Value);
        }
        exporter.OnFinish();
        await Assert.That(Encoding.ASCII.GetString(stream.ToArray()).Contains("second_interface", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task RolledBackDnsFieldsHaveNoCatalogRecord()
    {
        using TestDir dir = new("duck_catalog");
        string path = dir.FilePath("capture.duckdb");
        using ColumnarPacketBatch batch = new(ExportContents.Full, 100, 1024 * 1024, true);
        batch.AddPacket(PacketGenerators.CreateDnsQueryPackets("test.example")[0]);
        int blocked = batch.FieldBags.Keys.Last();
        using DuckDbBulkWriter writer = new(path, ExportContents.Full, [], 0, 0, DuckDbStorageVersions
            .DefaultSettingValue);
        DuckDBConnectionStringBuilder builder = new() { DataSource = path };
        using DuckDBConnection connection = new(builder.ConnectionString);
        connection.Open();
        DuckDbReadBack.Execute(connection, Invariant($"CREATE TABLE field_{blocked}(unrelated INTEGER)"));
        _ = Assert.Throws<IndexOutOfRangeException>(() => writer.WriteBatch(batch));
        DuckDbReadBack.Execute(connection, Invariant($"DROP TABLE field_{blocked}"));
        batch.Reset();
        batch.AddPacket(TestHarness.ParseFrame(PacketGenerators.CreateCanFrame()));
        writer.WriteBatch(batch);
        writer.Complete();
        long missing = DuckDbReadBack.Scalar(connection,
            "SELECT COUNT(*) FROM catalog c WHERE table_name IS NOT NULL AND NOT EXISTS (SELECT 1 FROM duckdb_tables() t WHERE t.table_name=c.table_name)");
        await Assert.That(missing).IsEqualTo(0L);
    }

    private sealed class FailFirstFlushStream : MemoryStream
    {
        private bool _Fail = true;

        public override void Flush()
        {
            if (_Fail)
            {
                _Fail = false;
                throw new IOException("Test flush failure");
            }
            base.Flush();
        }
    }

    [Test]
    public async Task PbfMarksOnlyObservedFields()
    {
        ExportContent content = ExportContents.Selected(new FieldRequest("udp.dstport"));
        using ColumnarBlockBuilder block = new(32768, content);
        ExportFieldCollector collector = new(content, block.Batch);
        Packet packet = TestHarness.ParseFrame(PacketGenerators.CreateCanFrame());
        bool added = ColumnarFeed.TryAdd(block.Batch, collector, packet, out _, out _);
        _ = block.Build();
        int length = block.FieldPresence.AsBytes().Length;
        await Assert.That(added).IsTrue();
        await Assert.That(length).IsEqualTo(0);
    }

    [Test]
    public async Task SelectedDuckTablesRemainDiscoverableAfterAllRowsAreSkipped()
    {
        using TestDir dir = new("duck_selection");
        string path = dir.FilePath("capture.duckdb");
        ExportContent content = ExportContents.Selected(new FieldRequest("udp.dstport"));
        using DuckDbBulkWriter writer = new(path, content, [], 0, 0, DuckDbStorageVersions.DefaultSettingValue);
        writer.Complete();
        DuckDBConnectionStringBuilder builder = new() { DataSource = path };
        using DuckDBConnection connection = new(builder.ConnectionString);
        connection.Open();
        await Assert.That(DuckDbReadBack.Count(connection, "catalog")).IsEqualTo(1L);
    }

    [Test]
    public async Task JsonStopsAfterAnUncertainFlush()
    {
        using FailFirstFlushStream stream = new();
        using JsonExporter exporter = JsonExporter.CreateBuilder().ToStream(stream).WithFlushPerPacket(true).Build();
        Packet[] packets = PacketGenerators.CreateEthernetUdpPackets(2);
        _ = exporter.OnPacket(packets[0]);
        _ = exporter.OnPacket(packets[1]);
        exporter.OnFinish();
        using JsonDocument document = JsonDocument.Parse(stream.ToArray());
        await Assert.That(document.RootElement.GetArrayLength()).IsEqualTo(1);
    }

    [Test]
    public async Task ReplacingAnExistingDatabasePreservesItOnCancellation()
    {
        using TestDir dir = new("duck_cancel");
        string path = dir.FilePath("capture.duckdb");
        Packet packet = PacketGenerators.CreateEthernetUdpPackets(1)[0];
        using (DuckDbExporter original = DuckDbExporter.CreateBuilder().ToFile(path).Build())
        {
            original.OnPacket(packet);
        }
        byte[] before = File.ReadAllBytes(path);
        using CancellationTokenSource cancellation = new();
        using (DuckDbExporter replacement = DuckDbExporter.CreateBuilder().ToFile(path).WithCancellationToken(
            cancellation.Token).Build())
        {
            replacement.OnPacket(packet);
            cancellation.Cancel();
        }
        await Assert.That(before.SequenceEqual(File.ReadAllBytes(path))).IsTrue();
        await Assert.That(Directory.GetFiles(dir.DirectoryPath).Length).IsEqualTo(1);
    }

    [Test]
    public async Task SupersededPayloadsRemainChargedUntilRollback()
    {
        using BatchByteArena arena = new();
        FieldColumnBag bag = new(1, FieldType.Bytes, arena);
        ArenaMark start = arena.Mark();
        bag.Add(1, 0, FieldValue.NewBytes(new byte[512]).Data, null, null);
        bag.ReplaceLast(FieldValue.NewBytes(ReadOnlyMemory<byte>.Empty).Data, null, null);
        await Assert.That(arena.SupersededBytes).IsEqualTo(512L);
        await Assert.That(bag.EstimatedSizeBytes).IsLessThan(512L);
        arena.TruncateTo(start);
        await Assert.That(arena.SupersededBytes).IsEqualTo(0L);
    }

    [Test]
    public async Task SelectionExposesReadOnlyEntries()
    {
        FieldSelection fields = ExportContents.Selected(new FieldRequest("udp.dstport")).Fields!;
        IList<SelectedField> list = (IList<SelectedField>)fields.Fields;
        await Assert.That(() => list[0] = default).Throws<NotSupportedException>();
    }

    [Test]
    public async Task BlfSupportsTheEntireTimestampDifference()
    {
        using MemoryStream stream = new();
        BlfWriter writer = new(stream, -9_000_000_000_000_000_000L, 65536);
        await Assert.That(writer.ToRelative(9_000_000_000_000_000_000L)).IsEqualTo(18_000_000_000_000_000_000UL);
    }

    [Test]
    public async Task ChangedPacketLimitAppliesToTheOpenBatch()
    {
        NetworkInspector.Limits.LimitWriter limit = new(ExporterLimits.BatchPackets);
        ExporterLimits limits = new(packets: limit.Limit);
        using ColumnarPacketBatch batch = new(ExportContents.Selected(new FieldRequest("ip.src")), 100, long.MaxValue, false,
            limits);
        Packet packet = PacketGenerators.CreateEthernetUdpPackets(1)[0];
        ExportFieldCollector collector = new(ExportContents.Selected(new FieldRequest("ip.src")), batch);
        _ = ColumnarFeed.TryAdd(batch, collector, packet, out _, out _);
        await Assert.That(batch.ShouldFlush).IsFalse();
        _ = limit.TrySet(NetworkInspector.Limits.LimitValue.Of(1), out _);
        await Assert.That(batch.ShouldFlush).IsTrue();
        _ = limit.TrySet(NetworkInspector.Limits.LimitValue.Off, out _);
        await Assert.That(batch.ShouldFlush).IsFalse();
    }

    [Test]
    public async Task DisabledNestingLimitWritesBeyondTheDefaultDepth()
    {
        NetworkInspector.Limits.LimitWriter depth = new(ExporterLimits.NestingDepth);
        _ = depth.TrySet(NetworkInspector.Limits.LimitValue.Off, out _);
        StandardBlockBuilder block = new(32768, PbfExporter.DefaultContent, limits: new ExporterLimits(depth: depth
            .Limit));
        try
        {
            _ = block.AddPacket(Pbf.PbfInternalTests.CreateDeepPacket(96));
            await Assert.That(block.TruncatedFieldCount).IsEqualTo(0);
            await Assert.That(block.PacketCount).IsEqualTo(1);
        }
        finally
        {
            block.Dispose();
        }
    }

    [Test]
    public async Task SkipEventsIdentifyEachOfferedPacket()
    {
        Frame frame = TestHarness.CreateFrame(0, 0, FrameGenerators.BuildEthernetIpv4UdpFrame(32));
        ParseOptions options = new(FieldTreeMode.Skip);
        if (!Packet.TryParse(TestHarness.NextPacketId(), TestHarness.GetStack(), frame, in options, out Packet? packet,
            out ParseFailure failure)
            || packet is null)
        {
            throw new InvalidOperationException(failure.ToString());
        }
        using MemoryStream output = new();
        using JsonExporter exporter = JsonExporter.CreateBuilder().ToStream(output).Build();
        List<int> indices = [];
        exporter.ItemSkipped += (_, e) => indices.Add(e.ItemIndex);
        exporter.OnPacket(packet);
        exporter.OnPacket(packet);
        await Assert.That(indices.SequenceEqual([0, 1])).IsTrue();
        await Assert.That(exporter.PacketCount).IsEqualTo(0);
    }

    [Test]
    public async Task FailedParquetCloseReleasesEveryOtherEntry()
    {
        CloseFailureTarget target = new();
        using ParquetExporter exporter = ParquetExporter.CreateBuilder().ToTarget(target).Build();
        exporter.OnPacket(PacketGenerators.CreateEthernetUdpPackets(1)[0]);
        exporter.OnFinish();
        await Assert.That(exporter.HasErrors).IsTrue();
        await Assert.That(target.Streams.Count).IsGreaterThan(2);
        await Assert.That(target.Streams.All(stream => stream.Closes == 1)).IsTrue();
    }

    private sealed class CloseFailureTarget : IExportTarget
    {
        internal List<CloseProbe> Streams { get; } = [];

        public bool TryOpenWrite(ExportEntryName name, [NotNullWhen(true)] out Stream? stream, out string failure)
        {
            CloseProbe probe = new(name.Text == "packets.parquet");
            Streams.Add(probe);
            stream = probe;
            failure = string.Empty;
            return true;
        }
    }

    private sealed class CloseProbe(bool fail) : MemoryStream
    {
        internal int Closes { get; private set; }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                Closes++;
                if (fail)
                {
                    throw new IOException("Injected packets footer close failure.");
                }
            }
        }
    }

    [Test]
    public async Task FailedReplacementInitializationPreservesOriginalBytes()
    {
        using TestDir dir = new("duck_init");
        string path = dir.FilePath("capture.duckdb");
        using (DuckDbExporter original = DuckDbExporter.CreateBuilder().ToFile(path).Build())
        {
            original.OnPacket(PacketGenerators.CreateEthernetUdpPackets(1)[0]);
        }
        byte[] before = File.ReadAllBytes(path);
        bool failed = false;
        try
        {
            using DuckDbBulkWriter replacement = new(path, DuckDbExporter.DefaultContent, [], 0, 0, "undefined-version");
        }
        catch (DuckDBException)
        {
            failed = true;
        }
        await Assert.That(failed).IsTrue();
        await Assert.That(before.SequenceEqual(File.ReadAllBytes(path))).IsTrue();
        await Assert.That(Directory.GetFiles(dir.DirectoryPath).Length).IsEqualTo(1);
    }

    [Test]
    public async Task LinkedFieldsFolderIsRefusedBeforeRemovingTheEarlierTable()
    {
        using TestDir dir = new("parquet_preflight");
        string dataset = Directory.CreateDirectory(dir.FilePath("dataset")).FullName;
        string empty = Directory.CreateDirectory(dir.FilePath("empty")).FullName;
        string table = Path.Combine(dataset, "packets.parquet");
        File.WriteAllText(table, "prior table");
        string fields = Path.Combine(dataset, "fields");
        if (OperatingSystem.IsWindows())
        {
            // Junctions exercise the same reparse-point guard and can be created by an ordinary Windows account.
            System.Diagnostics.ProcessStartInfo command = new("cmd.exe", "/d /c mklink /J dataset\\fields empty")
            {
                WorkingDirectory = dir.DirectoryPath,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using System.Diagnostics.Process junction = System.Diagnostics.Process.Start(command)!;
            junction.WaitForExit();
            await Assert.That(junction.ExitCode).IsEqualTo(0);
        }
        else
        {
            Directory.CreateSymbolicLink(fields, empty);
        }

        ParquetDirectoryTarget target = new(dataset);
        bool opened = target.TryOpenWrite(ParquetBatchSink.EntryOf("packets.parquet"), out Stream? output, out string problem);
        output?.Dispose();
        await Assert.That(opened).IsFalse();
        await Assert.That(problem).Contains("Linked dataset entry");
        await Assert.That(File.ReadAllText(table)).IsEqualTo("prior table");

        DirectoryExportTarget direct = new(dataset);
        bool openedChild = direct.TryOpenWrite(ParquetBatchSink.EntryOf("fields/field_1.parquet"), out output, out problem);
        output?.Dispose();
        await Assert.That(openedChild).IsFalse();
        await Assert.That(problem).Contains("Linked dataset entry");
        await Assert.That(Directory.GetFileSystemEntries(empty).Length).IsEqualTo(0);
    }

    [Test]
    public async Task DisabledTrailerIndexRetainsNoTimestampRanges()
    {
        using MemoryStream output = new();
        using PbfBlockWriter writer = new(output, false, 4096, includeTrailerIndex: false);
        StandardBlockBuilder standard = new(32768, PbfExporter.DefaultContent);
        using PbfBlock block = new(standard, null);
        _ = standard.AddPacket(PacketGenerators.CreateEthernetUdpPackets(1)[0]);
        writer.Write(block);
        await Assert.That(writer.BlockCount).IsEqualTo(1);
        await Assert.That(writer.BlockIndex.Count).IsEqualTo(0);
    }
}
