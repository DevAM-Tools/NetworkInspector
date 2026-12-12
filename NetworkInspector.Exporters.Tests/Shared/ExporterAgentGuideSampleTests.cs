// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Shared;

/// <summary>
/// Spec verification tests for <c>TEST-EXPORTERS-AGENT-GUIDE</c>: verifies <c>docs/agents/exporters.md</c>
/// exists, is linked from <c>docs/agents.md</c>, stays within 80 lines, and executes all four worked C# API examples.
/// </summary>
internal sealed class ExporterAgentGuideSampleTests
{
    private static string _FindRepoRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "NetworkInspector.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Repository root containing NetworkInspector.slnx was not found.");
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-AGENT-GUIDE")]
    public async Task AgentGuideExistsIsLinkedWithin80LinesAndExamplesExecute()
    {
        string root = _FindRepoRoot();
        string guidePath = Path.Combine(root, "docs", "agents", "exporters.md");
        string indexPath = Path.Combine(root, "docs", "agents.md");

        await Assert.That(File.Exists(guidePath)).IsTrue();
        string[] lines = File.ReadAllLines(guidePath);
        await Assert.That(lines.Length).IsLessThanOrEqualTo(80);
        string indexContent = File.ReadAllText(indexPath);
        await Assert.That(indexContent).Contains("agents/exporters.md");

        using TestDir dir = new("agent_guide_samples");
        Frame[] frames = PacketGenerators.CreateEthernetFrames(3);
        Packet[] packets = PacketGenerators.CreateEthernetUdpPackets(3);

        // 1. Capture frame export (PCAPNG / BLF / ASC)
        string pcapngPath = dir.FilePath("capture.pcapng");
        string blfPath = dir.FilePath("capture.blf");
        string ascPath = dir.FilePath("capture.asc");

        using (PcapngExporter pcapng = PcapngExporter.CreateBuilder()
            .ToFile(pcapngPath).WithSnapLength(LimitValue.Of(128)).Build())
        {
            foreach (Frame frame in frames)
            {
                if (!pcapng.OnFrame(frame))
                {
                    break;
                }
            }

            pcapng.OnFinish();
            await Assert.That(pcapng.WrittenCount).IsEqualTo(3);
        }

        using (BlfExporter blf = BlfExporter.CreateBuilder()
            .ToFile(blfPath).WithTimestampTimeZone(TimeZoneInfo.Utc).Build())
        {
            foreach (Frame frame in frames)
            {
                if (!blf.OnFrame(frame))
                {
                    break;
                }
            }

            blf.OnFinish();
            await Assert.That(blf.WrittenCount).IsEqualTo(3);
        }

        using (AscExporter asc = AscExporter.CreateBuilder()
            .ToFile(ascPath).WithTimestampDecimals(9).WithTimestampTimeZone(TimeZoneInfo.Utc).Build())
        {
            foreach (Frame frame in frames)
            {
                if (!asc.OnFrame(frame))
                {
                    break;
                }
            }

            asc.OnFinish();
            await Assert.That(asc.WrittenCount).IsEqualTo(3);
        }

        await Assert.That(new FileInfo(pcapngPath).Length).IsGreaterThan(0L);
        await Assert.That(new FileInfo(blfPath).Length).IsGreaterThan(0L);
        await Assert.That(new FileInfo(ascPath).Length).IsGreaterThan(0L);

        // 2. Human & interchange packet export (Text / CSV / JSON)
        string txtPath = dir.FilePath("packets.txt");
        string csvPath = dir.FilePath("packets.csv");
        string jsonPath = dir.FilePath("packets.jsonl");

        using (TextExporter text = TextExporter.CreateBuilder()
            .ToFile(txtPath).WithDetailLevel(TextDetailLevel.Standard).WithMaxTextLength(LimitValue.Of(128)).Build())
        using (CsvExporter csv = CsvExporter.CreateBuilder()
            .ToFile(csvPath).WithHeader(true).WithFormulaNeutralization(true).Build())
        using (JsonExporter json = JsonExporter.CreateBuilder()
            .ToFile(jsonPath).WithFormat(JsonExportFormat.Lines).Build())
        {
            foreach (Packet packet in packets)
            {
                text.OnPacket(packet);
                csv.OnPacket(packet);
                json.OnPacket(packet);
            }

            text.OnFinish();
            csv.OnFinish();
            json.OnFinish();
            await Assert.That(text.WrittenCount).IsEqualTo(3);
            await Assert.That(csv.WrittenCount).IsEqualTo(3);
            await Assert.That(json.WrittenCount).IsEqualTo(3);
        }

        await Assert.That(File.ReadAllLines(jsonPath).Length).IsEqualTo(3);

        // 3. Binary block export (PBF)
        string pbfPath = dir.FilePath("packets.pbf");
        using (PbfExporter pbf = PbfExporter.CreateBuilder()
            .ToFile(pbfPath).WithFormat(PbfExportFormat.Columnar).WithCompressed(true).Build())
        {
            foreach (Packet packet in packets)
            {
                if (!pbf.OnPacket(packet))
                {
                    break;
                }
            }

            pbf.OnFinish();
            await Assert.That(pbf.WrittenCount).IsEqualTo(3);
        }

        await Assert.That(new FileInfo(pbfPath).Length).IsGreaterThan(0L);

        // 4. Columnar analytics export (Parquet & DuckDB)
        string parquetDir = Path.Combine(dir.DirectoryPath, "parquet");
        string duckDbPath = dir.FilePath("packets.duckdb");
        using (ParquetExporter parquet = ParquetExporter.CreateBuilder()
            .ToDirectory(parquetDir).WithCompression(ParquetCompression.Zstd).Build())
        using (DuckDbExporter duckDb = DuckDbExporter.CreateBuilder()
            .ToFile(duckDbPath).WithStorageVersion(DuckDbStorageVersion.V1Dot5).Build())
        {
            foreach (Packet packet in packets)
            {
                parquet.OnPacket(packet);
                duckDb.OnPacket(packet);
            }

            parquet.OnFinish();
            duckDb.OnFinish();
            await Assert.That(parquet.WrittenCount).IsEqualTo(3);
            await Assert.That(duckDb.WrittenCount).IsEqualTo(3);
        }

        await Assert.That(File.Exists(Path.Combine(parquetDir, "packets.parquet"))).IsTrue();
        await Assert.That(File.Exists(duckDbPath)).IsTrue();
        using DuckDBConnection connection = new(Invariant($"Data Source={duckDbPath}"));
        connection.Open();
        await Assert.That(DuckDbReadBack.Scalar(connection, "SELECT COUNT(*) FROM packets")).IsEqualTo(3L);
    }
}
