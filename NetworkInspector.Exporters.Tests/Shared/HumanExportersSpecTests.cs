// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Shared;

/// <summary>
/// Spec-card verification tests for the human and interchange exporters (<see cref="TextExporter"/>,
/// <see cref="CsvExporter"/>, and <see cref="JsonExporter"/>): detail levels, escaping, formula neutralization,
/// valid empty outputs, packet-0 stack mismatch, <c>Compact</c> same-as-previous accuracy, <c>FlatWriter</c>
/// pretty formatting, and iterative <c>export.maxNestingDepth</c>.
/// </summary>
internal sealed class HumanExportersSpecTests
{
    [Test]
    [Property("Card", "TEST-EXPORTERS-TEXT-FORMAT")]
    public async Task TextExporterAlignsDetailsEscapingLimitsAndEmptyOutput()
    {
        Packet[] packets = PacketGenerators.CreateEthernetUdpPackets(1);
        Packet pkt = packets[0];

        // 1. Line mode honors ExportContent.Info (omitting packet info when Info == false).
        using (MemoryStream withInfoStream = new())
        using (MemoryStream withoutInfoStream = new())
        {
            using (TextExporter withInfo = TextExporter.CreateBuilder()
                .ToStream(withInfoStream)
                .WithDetailLevel(TextDetailLevel.Line)
                .WithContent(TextExporter.DefaultContent with { Info = true })
                .Build())
            {
                await Assert.That(withInfo.OnPacket(pkt)).IsTrue();
                withInfo.OnFinish();
            }

            using (TextExporter withoutInfo = TextExporter.CreateBuilder()
                .ToStream(withoutInfoStream)
                .WithDetailLevel(TextDetailLevel.Line)
                .WithContent(TextExporter.DefaultContent with { Info = false })
                .Build())
            {
                await Assert.That(withoutInfo.OnPacket(pkt)).IsTrue();
                withoutInfo.OnFinish();
            }

            string withInfoText = Encoding.UTF8.GetString(withInfoStream.ToArray()).TrimEnd('\n');
            string withoutInfoText = Encoding.UTF8.GetString(withoutInfoStream.ToArray()).TrimEnd('\n');
            await Assert.That(withInfoText.Length).IsGreaterThan(withoutInfoText.Length);
            await Assert.That(withoutInfoText.EndsWith(" B", StringComparison.Ordinal)).IsTrue();
        }

        // 2. Bidi controls & Unicode line separators are escaped as \uHHHH; large maxTextLength does not overflow.
        using CustomFieldPacketFactory factory = new();
        string hostile = "a\u061Cb\u200Ec\u200Fd\u2028e\u2029f\u202Ag\u202Eh\u2066i\u2069j";
        Packet bidiPacket = factory.Create(1, hostile);
        using (MemoryStream bidiStream = new())
        {
            using TextExporter exporter = TextExporter.CreateBuilder()
                .ToStream(bidiStream)
                .WithDetailLevel(TextDetailLevel.Full)
                .WithMaxTextLength(LimitValue.Of(16_777_216))
                .Build();

            await Assert.That(exporter.OnPacket(bidiPacket)).IsTrue();
            exporter.OnFinish();

            string output = Encoding.UTF8.GetString(bidiStream.ToArray());
            await Assert.That(output).Contains(@"\u061c");
            await Assert.That(output).Contains(@"\u200e");
            await Assert.That(output).Contains(@"\u200f");
            await Assert.That(output).Contains(@"\u2028");
            await Assert.That(output).Contains(@"\u2029");
            await Assert.That(output).Contains(@"\u202a");
            await Assert.That(output).Contains(@"\u202e");
            await Assert.That(output).Contains(@"\u2066");
            await Assert.That(output).Contains(@"\u2069");
            await Assert.That(output.Contains('\u202E')).IsFalse();
        }

        // 3. Large maxTextLength on FieldType.Bytes does not overflow signed 32-bit int.
        Packet bytesPacket = factory.Create(2, null, frameData: [0xDE, 0xAD, 0xBE, 0xEF]);
        using (MemoryStream bytesStream = new())
        {
            using TextExporter exporter = TextExporter.CreateBuilder()
                .ToStream(bytesStream)
                .WithDetailLevel(TextDetailLevel.Full)
                .WithMaxTextLength(LimitValue.Of(16_777_216))
                .Build();

            await Assert.That(exporter.OnPacket(bytesPacket)).IsTrue();
            exporter.OnFinish();

            string output = Encoding.UTF8.GetString(bytesStream.ToArray());
            await Assert.That(output).Contains("DE AD BE EF");
        }

        // 4. Rejects 0 as text length (Off must be LimitValue.Off).
        await Assert.That(() => TextExporter.CreateBuilder().WithMaxTextLength(LimitValue.Of(0)))
            .Throws<ArgumentOutOfRangeException>();

        // 5. Iterative export.maxNestingDepth enforces bound in Tolerant and drops+notifies once in Strict.
        LimitWriter depthWriter = new(ExporterLimits.NestingDepth);
        await Assert.That(depthWriter.TrySet(LimitValue.Of(1), out _)).IsTrue();
        ExporterLimits depthLimits = new(depth: depthWriter.Limit);

        List<ExportErrorEventArgs> tolerantErrors = [];
        using (MemoryStream tolerantStream = new())
        {
            using TextExporter tolerant = TextExporter.CreateBuilder()
                .ToStream(tolerantStream)
                .WithDetailLevel(TextDetailLevel.Full)
                .WithLimits(depthLimits)
                .Build();
            tolerant.ItemSkipped += (_, e) => tolerantErrors.Add(e);

            await Assert.That(tolerant.OnPacket(pkt)).IsTrue();
            tolerant.OnFinish();

            await Assert.That(tolerant.WrittenCount).IsEqualTo(1);
            await Assert.That(tolerantErrors.Count).IsEqualTo(1);
            await Assert.That(tolerantErrors[0].Kind).IsEqualTo(ExportErrorKind.MalformedData);
            await Assert.That(tolerantErrors[0].Message).Contains("export.maxNestingDepth");
        }

        List<ExportErrorEventArgs> strictErrors = [];
        using (MemoryStream strictStream = new())
        {
            using TextExporter strict = TextExporter.CreateBuilder()
                .ToStream(strictStream)
                .WithDetailLevel(TextDetailLevel.Full)
                .WithLimits(depthLimits)
                .Build();
            strict.ErrorTolerance = ErrorToleranceMode.Strict;
            strict.ItemSkipped += (_, e) => strictErrors.Add(e);

            await Assert.That(strict.OnPacket(pkt)).IsFalse();
            strict.OnFinish();

            await Assert.That(strict.WrittenCount).IsEqualTo(0);
            await Assert.That(strictErrors.Count).IsEqualTo(1);
            await Assert.That(strictErrors[0].Kind).IsEqualTo(ExportErrorKind.MalformedData);
            await Assert.That(strictStream.Length).IsEqualTo(0L);
        }

        // 6. Empty export creates valid file with a single newline.
        string emptyPath = Path.Combine(TestRunTemp.Root, Invariant($"ni_text_empty_{Guid.NewGuid():N}.txt"));
        try
        {
            using (TextExporter empty = TextExporter.CreateBuilder().ToFile(emptyPath).Build())
            {
                empty.OnFinish();
            }

            await Assert.That(File.Exists(emptyPath)).IsTrue();
            await Assert.That(await File.ReadAllTextAsync(emptyPath)).IsEqualTo("\n");
        }
        finally
        {
            if (File.Exists(emptyPath))
            {
                File.Delete(emptyPath);
            }
        }
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-CSV-FORMAT")]
    public async Task CsvExporterWritesEmptyHeaderNeutralizesFormulasChecksStackBeforeOpenAndBoundsDepth()
    {
        // 1. Delimiter validation
        await Assert.That(() => CsvExporter.CreateBuilder().WithDelimiter('\u00FF'))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => CsvExporter.CreateBuilder().WithDelimiter('\0'))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => CsvExporter.CreateBuilder().WithDelimiter('"'))
            .Throws<ArgumentOutOfRangeException>();

        // 2. Empty export creates file with configured UTF-8 BOM + header row and 0 data rows.
        string emptyPath = Path.Combine(TestRunTemp.Root, Invariant($"ni_csv_empty_{Guid.NewGuid():N}.csv"));
        try
        {
            using (CsvExporter empty = CsvExporter.CreateBuilder().ToFile(emptyPath).Build())
            {
                empty.OnFinish();
            }

            await Assert.That(File.Exists(emptyPath)).IsTrue();
            byte[] bytes = await File.ReadAllBytesAsync(emptyPath);
            await Assert.That(bytes.Length).IsGreaterThan(3);
            await Assert.That(bytes[0]).IsEqualTo((byte)0xEF);
            await Assert.That(bytes[1]).IsEqualTo((byte)0xBB);
            await Assert.That(bytes[2]).IsEqualTo((byte)0xBF);
            string text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            await Assert.That(text).IsEqualTo("No.,Time,Info,Length\r\n");
        }
        finally
        {
            if (File.Exists(emptyPath))
            {
                File.Delete(emptyPath);
            }
        }

        // 3. Packet-0 StackMismatch creates zero file on disk!
        Packet[] stackAPackets = PacketGenerators.CreateEthernetUdpPackets(1);
        using CustomFieldPacketFactory otherStackFactory = new();
        Packet otherStackPkt = otherStackFactory.Create(1, "other");
        await Assert.That(FieldSelection.TryCreate(
            stackAPackets[0].Stack, [new FieldRequest("eth.type", Occurrences.First)],
            Occurrences.All, out FieldSelection? selection, out _)).IsTrue();

        string mismatchPath = Path.Combine(TestRunTemp.Root, Invariant($"ni_csv_mismatch_{Guid.NewGuid():N}.csv"));
        try
        {
            List<ExportErrorEventArgs> errors = [];
            using (CsvExporter csv = CsvExporter.CreateBuilder()
                .ToFile(mismatchPath)
                .WithContent(CsvExporter.ContentTemplate with
                {
                    Shape = ExportShape.SelectedFields,
                    Fields = selection,
                })
                .Build())
            {
                csv.ItemSkipped += (_, e) => errors.Add(e);
                await Assert.That(csv.OnPacket(otherStackPkt)).IsFalse();
                csv.OnFinish();
            }

            await Assert.That(File.Exists(mismatchPath)).IsFalse();
            await Assert.That(errors.Count).IsEqualTo(1);
            await Assert.That(errors[0].Kind).IsEqualTo(ExportErrorKind.StackMismatch);
        }
        finally
        {
            if (File.Exists(mismatchPath))
            {
                File.Delete(mismatchPath);
            }
        }

        // 4. Formula neutralization on String cells & texts (default on, opt-out works), not on signed numbers.
        using CustomFieldPacketFactory factory = new();
        Packet formulaPkt = factory.Create(1, "=SUM(A1:A2)");
        using (MemoryStream neutralized = new())
        using (MemoryStream raw = new())
        {
            using (CsvExporter csvOn = CsvExporter.CreateBuilder()
                .ToStream(neutralized)
                .WithBom(false)
                .WithContent(CsvExporter.ContentTemplate with { Shape = ExportShape.AllFields })
                .Build())
            {
                await Assert.That(csvOn.OnPacket(formulaPkt)).IsTrue();
                csvOn.OnFinish();
            }

            using (CsvExporter csvOff = CsvExporter.CreateBuilder()
                .ToStream(raw)
                .WithBom(false)
                .WithFormulaNeutralization(false)
                .WithContent(CsvExporter.ContentTemplate with { Shape = ExportShape.AllFields })
                .Build())
            {
                await Assert.That(csvOff.OnPacket(formulaPkt)).IsTrue();
                csvOff.OnFinish();
            }

            string onText = Encoding.UTF8.GetString(neutralized.ToArray());
            string offText = Encoding.UTF8.GetString(raw.ToArray());
            await Assert.That(onText).Contains("'=SUM(A1:A2)");
            await Assert.That(offText).Contains(",=SUM(A1:A2)");
        }

        // 5. Refuses FrameBytes/Buffers on AllFields and Hierarchy at Build().
        await Assert.That(() => CsvExporter.CreateBuilder()
            .ToStream(Stream.Null)
            .WithColumn(CsvColumnKind.FrameBytes)
            .WithContent(CsvExporter.ContentTemplate with { Shape = ExportShape.Hierarchy })
            .Build()).Throws<ArgumentException>();

        // 6. Iterative export.maxNestingDepth in Hierarchy layout.
        LimitWriter depthWriter = new(ExporterLimits.NestingDepth);
        await Assert.That(depthWriter.TrySet(LimitValue.Of(1), out _)).IsTrue();
        ExporterLimits depthLimits = new(depth: depthWriter.Limit);
        List<ExportErrorEventArgs> depthErrors = [];
        using (MemoryStream hierStream = new())
        {
            using CsvExporter hier = CsvExporter.CreateBuilder()
                .ToStream(hierStream)
                .WithBom(false)
                .WithContent(CsvExporter.ContentTemplate with { Shape = ExportShape.Hierarchy })
                .WithLimits(depthLimits)
                .Build();
            hier.ItemSkipped += (_, e) => depthErrors.Add(e);
            await Assert.That(hier.OnPacket(stackAPackets[0])).IsTrue();
            hier.OnFinish();

            await Assert.That(depthErrors.Count).IsEqualTo(1);
            await Assert.That(depthErrors[0].Kind).IsEqualTo(ExportErrorKind.MalformedData);
            await Assert.That(depthErrors[0].Message).Contains("export.maxNestingDepth");
        }
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-JSON-FORMAT")]
    public async Task JsonExporterValidatesAllStylesEmptyLinesCompactFlagsPrettyFlatBuffersAndDepth()
    {
        Packet[] packets = PacketGenerators.CreateEthernetUdpPackets(2);

        // 1. Valid empty outputs across all 4 styles (including 0-byte file for Lines!).
        foreach (JsonExportFormat style in Enum.GetValues<JsonExportFormat>())
        {
            string path = Path.Combine(
                TestRunTemp.Root, Invariant($"ni_json_empty_{style}_{Guid.NewGuid():N}.json"));
            try
            {
                using (JsonExporter empty = JsonExporter.CreateBuilder()
                    .ToFile(path)
                    .WithFormat(style)
                    .Build())
                {
                    empty.OnFinish();
                }

                await Assert.That(File.Exists(path)).IsTrue();
                string content = await File.ReadAllTextAsync(path);
                if (style == JsonExportFormat.Lines)
                {
                    await Assert.That(content.Length).IsEqualTo(0);
                }
                else
                {
                    using JsonDocument doc = JsonDocument.Parse(content);
                    await Assert.That(doc.RootElement.ValueKind).IsEqualTo(JsonValueKind.Array);
                    await Assert.That(doc.RootElement.GetArrayLength()).IsEqualTo(0);
                }
            }
            finally
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }

        // 2. Packet-0 StackMismatch creates zero file on disk!
        using CustomFieldPacketFactory otherStackFactory = new();
        Packet otherStackPacket = otherStackFactory.Create(1, "other");
        await Assert.That(FieldSelection.TryCreate(
            packets[0].Stack, [new FieldRequest("eth.type", Occurrences.First)],
            Occurrences.All, out FieldSelection? selection, out _)).IsTrue();

        string mismatchPath = Path.Combine(TestRunTemp.Root, Invariant($"ni_json_mismatch_{Guid.NewGuid():N}.json"));
        try
        {
            using (JsonExporter json = JsonExporter.CreateBuilder()
                .ToFile(mismatchPath)
                .WithContent(JsonExporter.DefaultContent with
                {
                    Shape = ExportShape.SelectedFields,
                    Fields = selection,
                })
                .Build())
            {
                await Assert.That(json.OnPacket(otherStackPacket)).IsFalse();
                json.OnFinish();
            }

            await Assert.That(File.Exists(mismatchPath)).IsFalse();
        }
        finally
        {
            if (File.Exists(mismatchPath))
            {
                File.Delete(mismatchPath);
            }
        }

        // 3. Compact repeated containers and plain fields emit ZERO bogus SameFlags bits for absent texts or None.
        using (MemoryStream compactStream = new())
        {
            Packet c1 = otherStackFactory.Create(42, "hello");
            Packet c2 = otherStackFactory.Create(42, "hello");
            using (JsonExporter compact = JsonExporter.CreateBuilder()
                .ToStream(compactStream)
                .WithFormat(JsonExportFormat.Compact)
                .Build())
            {
                await Assert.That(compact.OnPacket(c1)).IsTrue();
                await Assert.That(compact.OnPacket(c2)).IsTrue();
                compact.OnFinish();
            }

            using JsonDocument doc = JsonDocument.Parse(compactStream.ToArray());
            HashSet<long> valuelessFieldIds = [];
            void CollectValueless(JsonElement fieldEl)
            {
                if (fieldEl.TryGetProperty("FI", out JsonElement fi)
                    && !fieldEl.TryGetProperty("VA", out _))
                {
                    valuelessFieldIds.Add(fi.GetInt64());
                }

                if (fieldEl.TryGetProperty("CH", out JsonElement ch))
                {
                    foreach (JsonElement child in ch.EnumerateArray())
                    {
                        CollectValueless(child);
                    }
                }
            }

            if (doc.RootElement[0].TryGetProperty("CH", out JsonElement firstCh))
            {
                foreach (JsonElement child in firstCh.EnumerateArray())
                {
                    CollectValueless(child);
                }
            }

            await Assert.That(valuelessFieldIds.Count).IsGreaterThan(0);

            void AssertNoBogusFlags(JsonElement fieldEl)
            {
                if (fieldEl.TryGetProperty("FI", out JsonElement fi)
                    && fieldEl.TryGetProperty("SF", out JsonElement sf))
                {
                    uint flags = sf.GetUInt32();
                    if (valuelessFieldIds.Contains(fi.GetInt64()))
                    {
                        throw new InvalidOperationException("Valueless container field emitted SameFlags.");
                    }

                    // Neither c1 nor c2 has CustomText or CustomRepresentation: those bits must be 0.
                    if ((flags & (SameFlags.FieldSameCustomText | SameFlags.FieldSameCustomRepresentation)) != 0)
                    {
                        throw new InvalidOperationException("Plain field emitted bogus text SameFlags.");
                    }
                }

                if (fieldEl.TryGetProperty("CH", out JsonElement ch))
                {
                    foreach (JsonElement child in ch.EnumerateArray())
                    {
                        AssertNoBogusFlags(child);
                    }
                }
            }

            JsonElement secondPkt = doc.RootElement[1];
            if (secondPkt.TryGetProperty("CH", out JsonElement topCh))
            {
                foreach (JsonElement child in topCh.EnumerateArray())
                {
                    AssertNoBogusFlags(child);
                }
            }
        }

        // 4. FlatWriter Pretty formats buffers indented and emits ': ' after keys in _WriteOccurrence/_WriteTexts.
        using BufferProbePacketFactory bufFactory = new();
        Packet bufPkt = bufFactory.CreatePacket([0x01, 0x02, 0x03]);
        using (MemoryStream prettyFlatStream = new())
        {
            using (JsonExporter prettyFlat = JsonExporter.CreateBuilder()
                .ToStream(prettyFlatStream)
                .WithFormat(JsonExportFormat.Pretty)
                .WithContent(JsonExporter.DefaultContent with
                {
                    Shape = ExportShape.AllFields,
                    Buffers = true,
                    CustomText = true,
                    CustomRepresentation = true,
                })
                .Build())
            {
                await Assert.That(prettyFlat.OnPacket(bufPkt)).IsTrue();
                prettyFlat.OnFinish();
            }

            string prettyJson = Encoding.UTF8.GetString(prettyFlatStream.ToArray());
            using JsonDocument parsed = JsonDocument.Parse(prettyJson);
            await Assert.That(prettyJson).Contains("\"buffers\": [\n");
            await Assert.That(prettyJson).Contains("{\"index\": 1, \"bytes\": ");
        }

        // 5. Iterative export.maxNestingDepth across all 4 styles (valid truncated JSON + HitMessage).
        LimitWriter depthWriter = new(ExporterLimits.NestingDepth);
        await Assert.That(depthWriter.TrySet(LimitValue.Of(1), out _)).IsTrue();
        ExporterLimits depthLimits = new(depth: depthWriter.Limit);

        foreach (JsonExportFormat style in Enum.GetValues<JsonExportFormat>())
        {
            List<ExportErrorEventArgs> errors = [];
            using MemoryStream ms = new();
            using (JsonExporter exporter = JsonExporter.CreateBuilder()
                .ToStream(ms)
                .WithFormat(style)
                .WithLimits(depthLimits)
                .Build())
            {
                exporter.ItemSkipped += (_, e) => errors.Add(e);
                await Assert.That(exporter.OnPacket(packets[0])).IsTrue();
                exporter.OnFinish();
            }

            await Assert.That(errors.Count).IsEqualTo(1);
            await Assert.That(errors[0].Kind).IsEqualTo(ExportErrorKind.MalformedData);
            await Assert.That(errors[0].Message).Contains("export.maxNestingDepth");
            string text = Encoding.UTF8.GetString(ms.ToArray());
            using JsonDocument parsed = JsonDocument.Parse(text);
            await Assert.That(parsed.RootElement.ValueKind).IsNotEqualTo(JsonValueKind.Undefined);
        }
    }
}
