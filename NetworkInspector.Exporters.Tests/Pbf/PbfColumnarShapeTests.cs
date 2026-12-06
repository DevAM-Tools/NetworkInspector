// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Pbf;

/// <summary>
/// The three export shapes of the PBF columnar format, fed by a tree-free parse with the exporter's own observer: the
/// file
/// header (format version 1 and the shape code), the blocks (no topology outside the hierarchy shape), and the position
/// column of
/// the field columns (occurrence numbers in the flat shapes). The files are written uncompressed so the tests read the
/// blocks
/// with a small protobuf scanner of their own.
/// </summary>
internal sealed class PbfColumnarShapeTests
{
    #region Helpers

    private static PbfExporter _Build(Stream stream, ExportContent content) =>
        PbfExporter.CreateBuilder()
            .ToStream(stream)
            .WithFormat(PbfExportFormat.Columnar)
            .WithCompressed(false)
            .WithContent(content)
            .WithWriteMode(ExportWriteMode.Synchronous)
            .Build();

    private static int _FieldId(string name) => TestHarness.GetStack().GetFieldId(name)!.Value.Value;

    /// <summary>The positions written for one field across all blocks, in file order.</summary>
    private static List<int> _Positions(List<List<PbfField>> blocks, int fieldId)
    {
        List<int> positions = [];
        foreach (List<PbfField> block in blocks)
        {
            foreach (PbfField field in block)
            {
                if (field.Number != PbfFieldNumbers.ColumnarFieldColumns)
                {
                    continue;
                }

                List<PbfField> column = PbfFileScanner.Fields(field.Payload!);
                if ((int)PbfFileScanner.Value(column, PbfFieldNumbers.ColumnFieldId) != fieldId)
                {
                    continue;
                }

                foreach (PbfField entry in column)
                {
                    if (entry.Number == PbfFieldNumbers.ColumnNodeIds)
                    {
                        positions.Add((int)entry.Varint);
                    }
                }
            }
        }

        return positions;
    }

    #endregion

    [Test]
    [Arguments(ExportShape.SelectedFields, 1UL)]
    [Arguments(ExportShape.AllFields, 2UL)]
    [Arguments(ExportShape.Hierarchy, 0UL)]
    public async Task TheFileHeaderCarriesFormatVersionOneAndTheShapeCode(ExportShape shape, ulong expectedCode)
    {
        using MemoryStream stream = new();
        ExportContent content = shape == ExportShape.SelectedFields
            ? ExportContents.Selected(new FieldRequest("udp.dstport"))
            : new ExportContent { Shape = shape };

        using (PbfExporter exporter = _Build(stream, content))
        {
            _ = TreeFreeFeed.Run(exporter, ShapeFrames.TunnelUdpCan());
            exporter.OnFinish();
        }

        PbfVerifier verifier = PbfVerifier.FromBytes(stream.ToArray());
        (List<PbfField> header, _) = PbfFileScanner.FromBytes(stream.ToArray());

        await Assert.That(verifier.HasValidHeaderMagic).IsTrue();
        await Assert.That(verifier.HasValidFooterMagic).IsTrue();
        await Assert.That(PbfFileScanner.Value(header, PbfFieldNumbers.HeaderVersion)).IsEqualTo(1UL);
        await Assert.That(PbfFileScanner.Value(header, PbfFieldNumbers.HeaderShape)).IsEqualTo(expectedCode);
    }

    [Test]
    public async Task FlatShapesWriteNoTopologyAndTheHierarchyDoes()
    {
        foreach ((ExportShape shape, bool expectTopology) in new[] { (ExportShape.AllFields, false), (ExportShape
            .Hierarchy, true) })
        {
            using MemoryStream stream = new();
            using (PbfExporter exporter = _Build(stream, new ExportContent { Shape = shape }))
            {
                _ = TreeFreeFeed.Run(exporter, ShapeFrames.TunnelUdpCan());
                exporter.OnFinish();
            }

            (_, List<List<PbfField>> blocks) = PbfFileScanner.FromBytes(stream.ToArray());
            bool hasTopology = blocks.Exists(static block => block.Exists(static field => field.Number
                == PbfFieldNumbers.ColumnarTopology));

            await Assert.That(blocks.Count).IsGreaterThan(0);
            await Assert.That(hasTopology).IsEqualTo(expectTopology);
        }
    }

    [Test]
    [Arguments(Occurrences.First, new[] { 0 })]
    [Arguments(Occurrences.Last, new[] { 0 })]
    [Arguments(Occurrences.All, new[] { 0, 1 })]
    public async Task TheTunnelPacketWritesOccurrenceNumbersInThePositionColumn(Occurrences choice, int[] expected)
    {
        using MemoryStream stream = new();

        using (PbfExporter exporter = _Build(stream, ExportContents.Selected(new FieldRequest("ip.src", choice))))
        {
            _ = TreeFreeFeed.Run(exporter, [PacketGenerators.CreateTunnelFrame(0)]);
            exporter.OnFinish();
        }

        (_, List<List<PbfField>> blocks) = PbfFileScanner.FromBytes(stream.ToArray());

        await Assert.That(_Positions(blocks, _FieldId("ip.src"))).IsEquivalentTo(expected);
    }

    [Test]
    public async Task ATreePacketTheObserverDidNotSeeWritesTheSameFileAsTheTreeFreeFeed()
    {
        using MemoryStream treeFreeStream = new();
        using MemoryStream treeStream = new();
        ExportContent content = ExportContents.Selected(new FieldRequest("ip.src"), new FieldRequest("udp.dstport"));

        List<Frame> frames = ShapeFrames.TunnelUdpCan();
        List<PacketId> ids = [];
        using (PbfExporter exporter = _Build(treeFreeStream, content))
        {
            _ = TreeFreeFeed.Run(exporter, frames, packet =>
            {
                ids.Add(packet.Id);
                return true;
            });
            exporter.OnFinish();
        }

        // A library user who ignores the parse demand passes ordinary tree packets: the exporter reads the selected
        // fields
        // straight from the tree and must write what the tree-free feed wrote.
        using (PbfExporter exporter = _Build(treeStream, content))
        {
            ParseOptions options = new();
            for (int i = 0; i < frames.Count; i++)
            {
                // IDs are part of the encoded bytes. A process-wide ID allocator may cross a varint boundary between
                // runs.
                if (!Packet.TryParse(ids[i], TestHarness.GetStack(), frames[i], in options, out Packet? packet,
                    out ParseFailure failure)
                    || packet is null)
                {
                    throw new InvalidOperationException(failure.ToString());
                }
                await Assert.That(packet.HasFieldTree).IsTrue();
                _ = exporter.OnPacket(packet);
            }

            exporter.OnFinish();
        }

        (_, List<List<PbfField>> freeBlocks) = PbfFileScanner.FromBytes(treeFreeStream.ToArray());
        (_, List<List<PbfField>> treeBlocks) = PbfFileScanner.FromBytes(treeStream.ToArray());

        await Assert.That(string.Join(",", _Positions(treeBlocks, _FieldId("ip.src"))))
            .IsEqualTo(string.Join(",", _Positions(freeBlocks, _FieldId("ip.src"))));
        await Assert.That(string.Join(",", _Positions(treeBlocks, _FieldId("udp.dstport"))))
            .IsEqualTo(string.Join(",", _Positions(freeBlocks, _FieldId("udp.dstport"))));
        bool sameData = PbfFileScanner.AfterHeader(treeStream.ToArray()).SequenceEqual(PbfFileScanner.AfterHeader(
            treeFreeStream.ToArray()));
        await Assert.That(sameData).IsTrue();
    }

    [Test]
    public async Task APacketTheFilterRejectedLeavesNoRowsInTheBlock()
    {
        using MemoryStream stream = new();
        List<Frame> frames = [ShapeFrames.TunnelUdpCan()[1], ShapeFrames.TunnelUdpCan()[1], ShapeFrames.TunnelUdpCan()[
            1]];

        using (PbfExporter exporter = _Build(stream, ExportContents.Selected(new FieldRequest("udp.dstport"))))
        {
            int index = 0;
            _ = TreeFreeFeed.Run(exporter, frames, offer: _ => index++ != 1);
            exporter.OnFinish();

            await Assert.That(exporter.PacketCount).IsEqualTo(2);
        }

        (_, List<List<PbfField>> blocks) = PbfFileScanner.FromBytes(stream.ToArray());

        await Assert.That(_Positions(blocks, _FieldId("udp.dstport")).Count).IsEqualTo(2);
    }

    /// <summary>
    /// The hierarchy shape cannot write a packet parsed without a field tree: it is skipped and counted, with the error
    /// kind and
    /// message that all columnar exporters use, no exception reaches the caller, and the file holds no block.
    /// </summary>
    [Test]
    public async Task AHierarchyPacketWithoutAFieldTreeIsSkippedAsASerializationError()
    {
        using MemoryStream stream = new();
        ParseOptions noTree = new(FieldTreeMode.Skip);
        Packet packet = TestHarness.ParseFrame(ShapeFrames.TunnelUdpCan()[1], in noTree);
        List<ExportErrorEventArgs> events = [];
        bool accepted;

        using (PbfExporter exporter = _Build(stream, new ExportContent { Shape = ExportShape.Hierarchy }))
        {
            exporter.ItemSkipped += (_, args) => events.Add(args);

            accepted = exporter.OnPacket(packet);
            exporter.OnFinish();

            await Assert.That(exporter.SkippedCount).IsEqualTo(1);
            await Assert.That(exporter.WrittenCount).IsEqualTo(0);
        }

        (_, List<List<PbfField>> blocks) = PbfFileScanner.FromBytes(stream.ToArray());

        await Assert.That(packet.HasFieldTree).IsFalse();
        await Assert.That(accepted).IsTrue(); // tolerant mode: the packet is skipped and the export goes on
        await Assert.That(events.Count).IsEqualTo(1);
        await Assert.That(events[0].Kind).IsEqualTo(ExportErrorKind.SerializationError);
        await Assert.That(events[0].Message).IsEqualTo("Skip packets cannot be exported (HasFieldTree is false).");
        await Assert.That(blocks.Count).IsEqualTo(0);
    }
}
