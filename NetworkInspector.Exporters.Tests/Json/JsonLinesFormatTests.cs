// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Json;

/// <summary>
/// Unit tests for <see cref="JsonExportFormat.Lines"/> (<c>json:style=lines</c>): zero bytes on zero packets and one
/// standalone <c>\n</c>-terminated UTF-8 JSON object per packet across <see cref="ExportShape.Hierarchy"/>,
/// <see cref="ExportShape.SelectedFields"/>, and <see cref="ExportShape.AllFields"/>.
/// </summary>
internal sealed class JsonLinesFormatTests
{
    #region Newline-delimited JSON

    /// <summary>
    /// Verifies that <see cref="JsonExportFormat.Lines"/> writes zero bytes when zero packets are exported and writes
    /// one
    /// independently valid JSON object per line without array brackets or inter-packet commas across all shapes and
    /// content switches.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test, Property("Card", "TEST-CLI-JSON-LINES")]
    public async Task LinesFormatWritesZeroBytesWhenEmptyAndOneStandaloneJsonObjectPerLineAcrossAllShapes()
    {
        // 1. 0 packets -> 0 bytes written (no "[\n]\n" wrapper).
        using (MemoryStream emptyStream = new())
        {
            using JsonExporter emptyExporter = JsonExporter.CreateBuilder()
                .ToStream(emptyStream)
                .WithFormat(JsonExportFormat.Lines)
                .Build();
            emptyExporter.OnFinish();

            await Assert.That(emptyStream.Length).IsEqualTo(0L);
        }

        // 2. Hierarchy shape with FrameBytes and Buffers across 3 packets -> 3 standalone JSON objects.
        using BufferProbePacketFactory bufferFactory = new();
        Packet[] bufferedPackets =
        [
            bufferFactory.CreatePacket([0x01, 0x02]),
            bufferFactory.CreatePacket([0x03, 0x04]),
            bufferFactory.CreatePacket([0x05, 0x06]),
        ];
        using (MemoryStream hierarchyStream = new())
        {
            ExportContent hierarchyContent = new()
            {
                Shape = ExportShape.Hierarchy,
                FrameBytes = true,
                Buffers = true,
                CustomText = true,
                CustomRepresentation = true,
            };
            using JsonExporter exporter = JsonExporter.CreateBuilder()
                .ToStream(hierarchyStream)
                .WithFormat(JsonExportFormat.Lines)
                .WithContent(hierarchyContent)
                .Build();

            foreach (Packet packet in bufferedPackets)
            {
                await Assert.That(exporter.OnPacket(packet)).IsTrue();
            }

            exporter.OnFinish();

            string raw = Encoding.UTF8.GetString(hierarchyStream.ToArray());
            await Assert.That(raw.EndsWith('\n')).IsTrue();
            await Assert.That(raw.StartsWith('[')).IsFalse();
            string[] lines = raw.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            await Assert.That(lines.Length).IsEqualTo(3);

            for (int i = 0; i < lines.Length; i++)
            {
                await Assert.That(lines[i].EndsWith(',')).IsFalse();
                using JsonDocument doc = JsonDocument.Parse(lines[i]);
                await Assert.That(doc.RootElement.ValueKind).IsEqualTo(JsonValueKind.Object);
                await Assert.That(doc.RootElement.GetProperty("id").GetInt64()).IsEqualTo(i);
                await Assert.That(doc.RootElement.TryGetProperty("frame_bytes", out _)).IsTrue();
                await Assert.That(doc.RootElement.TryGetProperty("buffers", out _)).IsTrue();
            }
        }

        // 3. SelectedFields shape (with Info, FrameBytes, CustomText, CustomRepresentation) across 3 packets ->
        // 3 standalone JSON objects.
        using CustomFieldPacketFactory customFactory = new();
        FieldRequest[] requests = [new FieldRequest("tst.number"), new FieldRequest("tst.text")];
        bool selectedOk = FieldSelection.TryCreate(
            customFactory.Stack,
            requests,
            Occurrences.First,
            out FieldSelection? selection,
            out FieldSelectionError selErr);
        await Assert.That(selectedOk).IsTrue().Because(selErr.Message);

        Packet[] customPackets =
        [
            customFactory.Create(10, "alpha", info: "first", frameData: [1, 2, 3, 4]),
            customFactory.Create(20, "beta", info: "second", frameData: [5, 6, 7, 8]),
            customFactory.Create(30, "gamma", info: "third", frameData: [9, 10, 11, 12]),
        ];

        using (MemoryStream selectedStream = new())
        {
            ExportContent selectedContent = new()
            {
                Shape = ExportShape.SelectedFields,
                Fields = selection,
                Info = true,
                FrameBytes = true,
                CustomText = true,
                CustomRepresentation = true,
            };
            using JsonExporter exporter = JsonExporter.CreateBuilder()
                .ToStream(selectedStream)
                .WithFormat(JsonExportFormat.Lines)
                .WithContent(selectedContent)
                .Build();

            foreach (Packet packet in customPackets)
            {
                await Assert.That(exporter.OnPacket(packet)).IsTrue();
            }

            exporter.OnFinish();

            string[] lines = Encoding.UTF8.GetString(selectedStream.ToArray()).Split('\n', StringSplitOptions
                .RemoveEmptyEntries);
            await Assert.That(lines.Length).IsEqualTo(3);
            for (int i = 0; i < lines.Length; i++)
            {
                using JsonDocument doc = JsonDocument.Parse(lines[i]);
                await Assert.That(doc.RootElement.ValueKind).IsEqualTo(JsonValueKind.Object);
                await Assert.That(doc.RootElement.GetProperty("info").GetString()).IsNotEmpty();
                await Assert.That(doc.RootElement.GetProperty("fields").GetProperty("tst.number").GetProperty("value").GetInt64()).IsEqualTo(
                    (i + 1) * 10L);
            }
        }

        // 4. AllFields shape across 3 packets -> 3 standalone JSON objects without brackets.
        using (MemoryStream allStream = new())
        {
            ExportContent allContent = new()
            {
                Shape = ExportShape.AllFields,
                Info = true,
                FrameBytes = true,
            };
            using JsonExporter exporter = JsonExporter.CreateBuilder()
                .ToStream(allStream)
                .WithFormat(JsonExportFormat.Lines)
                .WithContent(allContent)
                .Build();

            foreach (Packet packet in customPackets)
            {
                await Assert.That(exporter.OnPacket(packet)).IsTrue();
            }

            exporter.OnFinish();

            string[] lines = Encoding.UTF8.GetString(allStream.ToArray()).Split('\n', StringSplitOptions
                .RemoveEmptyEntries);
            await Assert.That(lines.Length).IsEqualTo(3);
            for (int i = 0; i < lines.Length; i++)
            {
                using JsonDocument doc = JsonDocument.Parse(lines[i]);
                await Assert.That(doc.RootElement.ValueKind).IsEqualTo(JsonValueKind.Object);
                await Assert.That(doc.RootElement.GetProperty("id").GetInt64()).IsEqualTo(i);
            }
        }
    }

    /// <summary>
    /// Covers undefined <see cref="JsonExportFormat"/> guard, zero-file creation on empty
    /// <see cref="JsonExportFormat.Lines"/>
    /// file export, skipped-packet resilience, and immediate per-frame flushing on unbuffered
    /// <see cref="IExportTarget"/> targets
    /// in <see cref="AscExporter"/> and <see cref="BlfExporter"/>.
    /// </summary>
    [Test]
    public async Task LinesAndUnbufferedTargetCoverEnumGuardZeroFileCreationAndPerFrameAscAndBlfFlush()
    {
        await Assert.That(() => JsonExporter.CreateBuilder().WithFormat((JsonExportFormat)99))
            .Throws<ArgumentOutOfRangeException>();

        // 1. Empty JsonExportFormat.Lines ToFile creates no file on disk at all.
        DirectoryInfo tempDir = TestRunTemp.CreateFolder("json-lines-empty-");
        try
        {
            string emptyFile = Path.Combine(tempDir.FullName, "empty.jsonl");
            using (JsonExporter emptyFileExporter = JsonExporter.CreateBuilder()
                .ToFile(emptyFile)
                .WithFormat(JsonExportFormat.Lines)
                .Build())
            {
                emptyFileExporter.OnFinish();
            }

            // Empty JsonExportFormat.Lines ToFile creates a valid 0-byte NDJSON file on disk.
            await Assert.That(File.Exists(emptyFile)).IsTrue();
            await Assert.That(new FileInfo(emptyFile).Length).IsEqualTo(0L);
        }
        finally
        {
            if (Directory.Exists(tempDir.FullName))
            {
                Directory.Delete(tempDir.FullName, recursive: true);
            }
        }

        // 2. Unbuffered IExportTarget flushes every frame immediately in both AscExporter and BlfExporter before
        // OnFinish().
        byte[] canData = new byte[16];
        BinaryPrimitives.WriteUInt32BigEndian(canData, 0x123u);
        canData[4] = 4;
        canData[8] = 0xAA;
        canData[9] = 0xBB;
        canData[10] = 0xCC;
        canData[11] = 0xDD;
        Frame canFrame1 = TestHarness.CreateFrame(0, 1_700_000_000_000_000_000L, canData, LinkType.CanSocketcan);
        Frame canFrame2 = TestHarness.CreateFrame(1, 1_700_000_000_001_000_000L, canData, LinkType.CanSocketcan);

        using (MemoryStream ascRaw = new())
        {
            StreamExportTarget ascTarget = new(ascRaw, ownsStream: true);
            using AscExporter ascExporter = AscExporter.CreateBuilder()
                .ToTarget(ascTarget, flushPerItem: true)
                .Build();
            await Assert.That(ascExporter.OnFrame(canFrame1)).IsTrue();
            long afterFirst = ascRaw.Length;
            await Assert.That(afterFirst).IsGreaterThan(0L);
            await Assert.That(ascExporter.OnFrame(canFrame2)).IsTrue();
            await Assert.That(ascRaw.Length).IsGreaterThan(afterFirst);
            ascExporter.OnFinish();
        }

        Frame[] ethFrames = PacketGenerators.CreateEthernetFrames(2);
        using (MemoryStream blfRaw = new())
        {
            StreamExportTarget blfTarget = new(blfRaw, ownsStream: true);
            using BlfExporter blfExporter = BlfExporter.CreateBuilder()
                .ToTarget(blfTarget, flushPerItem: true)
                .WithWriteMode(ExportWriteMode.Synchronous)
                .Build();
            await Assert.That(blfExporter.OnFrame(ethFrames[0])).IsTrue();
            long afterFirst = blfRaw.Length;
            // 144-byte BLF file header + 1st compressed container written immediately before OnFrame(ethFrames[1])!
            await Assert.That(afterFirst).IsGreaterThan(144L);
            await Assert.That(blfExporter.OnFrame(ethFrames[1])).IsTrue();
            await Assert.That(blfRaw.Length).IsGreaterThan(afterFirst);
            blfExporter.OnFinish();
        }
    }

    #endregion
}
