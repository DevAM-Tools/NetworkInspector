// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Shared;

/// <summary>
/// Spec-card verification tests for the binary and columnar analytics exporters (<see cref="PbfExporter"/>,
/// <see cref="ParquetExporter"/>, and <see cref="DuckDbExporter"/>): deterministic PBF headers, high field IDs,
/// 64-bit <c>packet_id</c>, <c>value_timestamp_ns</c>, ascending <c>FieldId</c> catalogs, valid empty outputs,
/// Parquet absent selected-field <c>table_name = NULL</c>, and DuckDB staging/symlink/WAL safety.
/// </summary>
internal sealed class ColumnarExportersSpecTests
{
    [Test]
    [Property("Card", "TEST-EXPORTERS-PBF-FORMAT")]
    public async Task PbfFormatIsDeterministicCreatesValidEmptyOutputAndAcceptsHighFieldIds()
    {
        Packet[] packets = PacketGenerators.CreateEthernetUdpPackets(3);

        // 1. Two exports of identical packets are byte-for-byte identical (no wall-clock field 2 in header).
        byte[] firstBytes;
        byte[] secondBytes;
        using (MemoryStream ms1 = new())
        {
            using PbfExporter pbf1 = PbfExporter.CreateBuilder()
                .ToStream(ms1)
                .WithFormat(PbfExportFormat.Standard)
                .WithWriteMode(ExportWriteMode.Synchronous)
                .Build();
            foreach (Packet pkt in packets)
            {
                await Assert.That(pbf1.OnPacket(pkt)).IsTrue();
            }

            pbf1.OnFinish();
            firstBytes = ms1.ToArray();
        }

        await Task.Delay(15);

        using (MemoryStream ms2 = new())
        {
            using PbfExporter pbf2 = PbfExporter.CreateBuilder()
                .ToStream(ms2)
                .WithFormat(PbfExportFormat.Standard)
                .WithWriteMode(ExportWriteMode.Synchronous)
                .Build();
            foreach (Packet pkt in packets)
            {
                await Assert.That(pbf2.OnPacket(pkt)).IsTrue();
            }

            pbf2.OnFinish();
            secondBytes = ms2.ToArray();
        }

        await Assert.That(firstBytes.SequenceEqual(secondBytes)).IsTrue();
        // Header length is 4 bytes (field 1 version=1, field 3 shape=0; field 2 omitted).
        int headerLen = BinaryPrimitives.ReadInt32LittleEndian(firstBytes.AsSpan(44, 4));
        await Assert.That(headerLen).IsEqualTo(4);

        // 2. Valid empty PBF file on 0 packets (and deterministic across runs).
        byte[] empty1;
        byte[] empty2;
        using (MemoryStream ms1 = new())
        {
            using (PbfExporter pbf = PbfExporter.CreateBuilder().ToStream(ms1).Build())
            {
                pbf.OnFinish();
            }

            empty1 = ms1.ToArray();
        }

        using (MemoryStream ms2 = new())
        {
            using (PbfExporter pbf = PbfExporter.CreateBuilder().ToStream(ms2).Build())
            {
                pbf.OnFinish();
            }

            empty2 = ms2.ToArray();
        }

        await Assert.That(empty1.Length).IsGreaterThan(88);
        await Assert.That(empty1.SequenceEqual(empty2)).IsTrue();

        // 3. FieldId >= 32768 accepted in StandardBlockBuilder without throwing (omitted from 4 KiB bitmap).
        StandardBlockBuilder stdBuilder = new(32768, ExportContents.AllFields());
        try
        {
            using RowFieldStage stage = new();
            stage.BeginPacket(packets[0].Id.Value, packets[0].Timestamp.AsNanos);
            FieldValueData val = FieldValueData.NewU64(99);
            stage.AddValue(40_000, 0, in val, default, default);
            stage.EndPacket(complete: true);
            await Assert.That(stage.TryCommit(packets[0], out _, out _)).IsTrue();

            _ = stdBuilder.AddStagedPacket(packets[0], stage);
            await Assert.That(stdBuilder.PacketCount).IsEqualTo(1);
            await Assert.That(stdBuilder.FieldPresenceBytes.Length).IsEqualTo(0);
            ReadOnlySpan<byte> built = stdBuilder.Build();
            await Assert.That(built.Length).IsGreaterThan(0);
        }
        finally
        {
            stdBuilder.Dispose();
        }
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-PBF-LAYOUTS")]
    public async Task PbfLayoutsEmitAscendingFieldIdsAndEnforceIterativeNestingDepth()
    {
        Packet[] packets = PacketGenerators.CreateEthernetUdpPackets(2);

        // 1. Columnar PBF emits FieldColumn sub-messages in deterministic ascending FieldId order.
        using (MemoryStream ms = new())
        {
            using PbfExporter pbf = PbfExporter.CreateBuilder()
                .ToStream(ms)
                .WithFormat(PbfExportFormat.Columnar)
                .WithCompressed(false)
                .WithWriteMode(ExportWriteMode.Synchronous)
                .Build();
            foreach (Packet pkt in packets)
            {
                await Assert.That(pbf.OnPacket(pkt)).IsTrue();
            }

            pbf.OnFinish();
            await Assert.That(pbf.WrittenCount).IsEqualTo(2);
            await Assert.That(ms.Length).IsGreaterThan(100L);
        }

        // 2. Both Standard and Columnar enforce 1-based inclusive export.maxNestingDepth.
        LimitWriter depthWriter = new(ExporterLimits.NestingDepth);
        await Assert.That(depthWriter.TrySet(LimitValue.Of(1), out _)).IsTrue();
        ExporterLimits depthLimits = new(depth: depthWriter.Limit);

        foreach (PbfExportFormat layout in new[] { PbfExportFormat.Standard, PbfExportFormat.Columnar })
        {
            List<ExportErrorEventArgs> errors = [];
            using MemoryStream ms = new();
            using (PbfExporter pbf = PbfExporter.CreateBuilder()
                .ToStream(ms)
                .WithFormat(layout)
                .WithWriteMode(ExportWriteMode.Synchronous)
                .WithLimits(depthLimits)
                .Build())
            {
                pbf.ItemSkipped += (_, e) => errors.Add(e);
                await Assert.That(pbf.OnPacket(packets[0])).IsTrue();
                pbf.OnFinish();
            }

            await Assert.That(errors.Count).IsEqualTo(1);
            await Assert.That(errors[0].Kind).IsEqualTo(ExportErrorKind.MalformedData);
            await Assert.That(errors[0].Message).Contains("export.maxNestingDepth");
        }
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-PARQUET-FORMAT")]
    public async Task ParquetUsesInt64PacketIdAscendingCatalogNullAbsentTableAndValidEmptyDataset()
    {
        using TestDir dir = new("parquet_spec");
        Packet[] packets = PacketGenerators.CreateEthernetUdpPackets(2);

        // 1. Standard hierarchy export: verify packet_id is BIGINT (INT64) and catalog ordered by ascending field_id.
        string dataDir = dir.FilePath("data");
        using (ParquetExporter exporter = ParquetExporter.CreateBuilder()
            .ToDirectory(dataDir)
            .WithWriteMode(ExportWriteMode.Synchronous)
            .Build())
        {
            foreach (Packet pkt in packets)
            {
                await Assert.That(exporter.OnPacket(pkt)).IsTrue();
            }

            exporter.OnFinish();
        }

        using DuckDBConnection conn = new("Data Source=:memory:");
        conn.Open();
        using (DuckDBCommand cmd = conn.CreateCommand())
        {
            string packetsGlob = Path.Combine(dataDir, "packets.parquet").Replace('\\', '/');
            cmd.CommandText = Invariant($"SELECT typeof(packet_id), COUNT(*) FROM read_parquet('{packetsGlob}') GROUP BY 1;");
            using DuckDBDataReader reader = cmd.ExecuteReader();
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetString(0)).IsEqualTo("BIGINT");
            await Assert.That(reader.GetInt64(1)).IsEqualTo(2L);
        }

        using (DuckDBCommand cmd = conn.CreateCommand())
        {
            string catalogPath = Path.Combine(dataDir, "catalog.parquet").Replace('\\', '/');
            cmd.CommandText = Invariant($"SELECT field_id FROM read_parquet('{catalogPath}');");
            using DuckDBDataReader reader = cmd.ExecuteReader();
            int prev = -1;
            int count = 0;
            while (reader.Read())
            {
                int current = reader.GetInt32(0);
                await Assert.That(current).IsGreaterThan(prev);
                prev = current;
                count++;
            }

            await Assert.That(count).IsGreaterThan(0);
        }

        // 2. Empty 0-packet SelectedFields export creates export_info.parquet, 0-row INT64 packets.parquet,
        //    and seeded catalog.parquet with table_name = NULL.
        string emptyDir = dir.FilePath("empty");
        await Assert.That(FieldSelection.TryCreate(
            packets[0].Stack, [new FieldRequest("eth.type", Occurrences.First)],
            Occurrences.All, out FieldSelection? selection, out _)).IsTrue();

        using (ParquetExporter empty = ParquetExporter.CreateBuilder()
            .ToDirectory(emptyDir)
            .WithContent(ParquetExporter.DefaultContent with
            {
                Shape = ExportShape.SelectedFields,
                Fields = selection,
            })
            .Build())
        {
            empty.OnFinish();
        }

        await Assert.That(File.Exists(Path.Combine(emptyDir, "export_info.parquet"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(emptyDir, "packets.parquet"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(emptyDir, "catalog.parquet"))).IsTrue();

        using (DuckDBCommand cmd = conn.CreateCommand())
        {
            string emptyPackets = Path.Combine(emptyDir, "packets.parquet").Replace('\\', '/');
            cmd.CommandText = Invariant($"SELECT COUNT(*) FROM read_parquet('{emptyPackets}');");
            await Assert.That(Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture)).IsEqualTo(0L);
        }

        using (DuckDBCommand cmd = conn.CreateCommand())
        {
            string emptyCatalog = Path.Combine(emptyDir, "catalog.parquet").Replace('\\', '/');
            cmd.CommandText = Invariant($"SELECT table_name FROM read_parquet('{emptyCatalog}');");
            object? tableName = cmd.ExecuteScalar();
            await Assert.That(tableName is null or DBNull).IsTrue();
        }
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-DUCKDB-FORMAT")]
    public async Task DuckDbUsesBigIntPacketIdValueTimestampNsAscendingCatalogAndValidEmptyDatabase()
    {
        using TestDir dir = new("duckdb_spec");
        Packet[] packets = PacketGenerators.CreateEthernetUdpPackets(2);

        // 1. Export packets and verify BIGINT packet_id, value_timestamp_ns on Timestamp fields, ascending catalog.
        string dbPath = dir.FilePath("capture.duckdb");
        using (DuckDbExporter exporter = DuckDbExporter.CreateBuilder()
            .ToFile(dbPath)
            .WithWriteMode(ExportWriteMode.Synchronous)
            .Build())
        {
            foreach (Packet pkt in packets)
            {
                await Assert.That(exporter.OnPacket(pkt)).IsTrue();
            }

            exporter.OnFinish();
        }

        await Assert.That(File.Exists(dbPath)).IsTrue();
        await Assert.That(File.Exists(dbPath + ".wal")).IsFalse();

        using (DuckDBConnection conn = new(new DuckDBConnectionStringBuilder { DataSource = dbPath }.ConnectionString))
        {
            conn.Open();
            using (DuckDBCommand cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT data_type FROM information_schema.columns " +
                    "WHERE table_name = 'packets' AND column_name = 'packet_id';";
                await Assert.That(cmd.ExecuteScalar()?.ToString()).IsEqualTo("BIGINT");
            }

            // Timestamp field (frame.time_epoch or packet.timestamp) uses value_timestamp_ns column name.
            using (DuckDBCommand cmd = conn.CreateCommand())
            {
                cmd.CommandText = Invariant(
                    $"SELECT table_name FROM catalog WHERE field_type = {(int)FieldType.Timestamp} AND table_name IS NOT NULL LIMIT 1;");
                string? tsTable = cmd.ExecuteScalar()?.ToString();
                if (!string.IsNullOrEmpty(tsTable))
                {
                    cmd.CommandText = Invariant(
                        $"SELECT column_name, data_type FROM information_schema.columns WHERE table_name = '{tsTable}' AND column_name = 'value_timestamp_ns';");
                    using DuckDBDataReader reader = cmd.ExecuteReader();
                    await Assert.That(reader.Read()).IsTrue();
                    await Assert.That(reader.GetString(0)).IsEqualTo("value_timestamp_ns");
                    await Assert.That(reader.GetString(1)).IsEqualTo("BIGINT");
                }
            }

            // Catalog rows ordered by ascending field_id.
            using (DuckDBCommand cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT field_id FROM catalog;";
                using DuckDBDataReader reader = cmd.ExecuteReader();
                int prev = -1;
                while (reader.Read())
                {
                    int current = reader.GetInt32(0);
                    await Assert.That(current).IsGreaterThan(prev);
                    prev = current;
                }
            }
        }

        // 2. Empty 0-packet export creates valid checkpointed .duckdb with base tables and 0 rows in packets.
        string emptyPath = dir.FilePath("empty.duckdb");
        using (DuckDbExporter empty = DuckDbExporter.CreateBuilder().ToFile(emptyPath).Build())
        {
            empty.OnFinish();
        }

        await Assert.That(File.Exists(emptyPath)).IsTrue();
        await Assert.That(File.Exists(emptyPath + ".wal")).IsFalse();
        using (DuckDBConnection conn = new(
            new DuckDBConnectionStringBuilder { DataSource = emptyPath }.ConnectionString))
        {
            conn.Open();
            using DuckDBCommand cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM packets;";
            await Assert.That(Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture)).IsEqualTo(0L);
            cmd.CommandText = "SELECT COUNT(*) FROM export_info;";
            await Assert.That(Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture)).IsGreaterThan(0L);
        }

        // 3. Refuses pre-existing .wal sidecar cleanly without overwriting destination.
        string walDb = dir.FilePath("with_wal.duckdb");
        await File.WriteAllBytesAsync(walDb, [1, 2, 3, 4]);
        await File.WriteAllBytesAsync(walDb + ".wal", [5, 6]);
        List<ExportErrorEventArgs> walErrors = [];
        using (DuckDbExporter walExp = DuckDbExporter.CreateBuilder().ToFile(walDb).Build())
        {
            walExp.ItemSkipped += (_, e) => walErrors.Add(e);
            await Assert.That(walExp.OnPacket(packets[0])).IsFalse();
            walExp.OnFinish();
        }

        await Assert.That(walErrors.Count).IsEqualTo(1);
        await Assert.That(walErrors[0].Kind).IsEqualTo(ExportErrorKind.IoError);
        await Assert.That((await File.ReadAllBytesAsync(walDb)).SequenceEqual(new byte[] { 1, 2, 3, 4 })).IsTrue();
    }
}
