// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Text;

/// <summary>
/// Unit tests for <see cref="TextDetailLevel.Line"/> (<c>text:level=line</c>): tree-free <see cref="ParseDemand"/>,
/// C0/DEL/C1/backslash control-character escaping, <c>MaxTextLength</c> (<c>truncate</c>) bounds, and optional
/// <c>FrameBytes</c> and <c>Buffers</c> hex blocks.
/// </summary>
internal sealed class TextLineDetailTests
{
    #region Single-line detail level

    /// <summary>
    /// Verifies that <see cref="TextDetailLevel.Line"/> requests packet-only parsing without a field tree, escapes C0,
    /// DEL, C1,
    /// and backslash characters in packet summaries, truncates at 256 escaped characters by default while honoring
    /// <c>WithMaxTextLength(0)</c>, and appends optional frame and buffer hex dumps without requiring a field tree.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test, Property("Card", "TEST-CLI-TEXT-LINE")]
    public async Task LineDetailLevelUsesTreeFreeDemandEscapesControlCharactersHonorsTruncateAndWritesHexBlocks()
    {
        using CustomFieldPacketFactory factory = new();

        // Build a hostile summary > 256 characters containing C0 (\r, \n, \t, \u001b), DEL (\u007f), C1 CSI (\u009b),
        // and backslash.
        string prefix = "DNS\r\n\t\u001b[31m\u007f\u009b2J\\query ";
        string longInfo = prefix + new string('A', 300);

        // Parse a tree-free packet (FieldTreeMode.Skip -> HasFieldTree == false) on a fresh stack with dense
        // PacketId(0).
        Packet fullPacket = factory.Create(1, "hello", info: longInfo, frameData: new byte[42]);
        FrameInterfaceRegistry freshReg = new();
        StackBuilder stackBuilder = new(new SettingsManager(), freshReg);
        stackBuilder.RegisterStandardProtocols();
        using Stack freshStack = stackBuilder.Build();
        Frame freshFrame = Frame.Create(
            new FrameId(0),
            new Timestamp(1_700_000_000_000_000_000L),
            FrameGenerators.BuildEthernetIpv4UdpFrame(18),
            LinkType.Ethernet,
            FrameInterfaceId.Invalid,
            freshReg).Value;
        ParseOptions skipOptions = new(FieldTreeMode.Skip);
        bool skipParsed = Packet.TryParse(
            new PacketId(0),
            freshStack,
            freshFrame,
            in skipOptions,
            out Packet? treeFreePacket,
            out ParseFailure failure);
        await Assert.That(skipParsed).IsTrue().Because(failure.ToString());
        await Assert.That(treeFreePacket!.HasFieldTree).IsFalse();

        // 1. Default MaxTextLength (256): demands ParseDepth.Packet, accepts HasFieldTree == false, escapes controls,
        // and truncates with ellipsis.
        using (MemoryStream defaultStream = new())
        {
            using TextExporter exporter = TextExporter.CreateBuilder()
                .ToStream(defaultStream)
                .WithDetailLevel(TextDetailLevel.Line)
                .Build();

            await Assert.That(exporter.ParseDemand.Depth).IsEqualTo(ParseDepth.Packet);
            await Assert.That(exporter.OnPacket(treeFreePacket)).IsTrue();
            await Assert.That(exporter.OnPacket(fullPacket)).IsTrue();
            exporter.OnFinish();

            await Assert.That(exporter.SkippedCount).IsEqualTo(0);
            await Assert.That(exporter.WrittenCount).IsEqualTo(2);

            string output = Encoding.UTF8.GetString(defaultStream.ToArray());
            // Consecutive packets in Line mode have no blank separator line (\n\n).
            await Assert.That(output.Contains("\n\n", StringComparison.Ordinal)).IsFalse();
            await Assert.That(output.Contains('\r', StringComparison.Ordinal)).IsFalse();
            await Assert.That(output.Contains('\u001b', StringComparison.Ordinal)).IsFalse();
            await Assert.That(output.Contains('\u007f', StringComparison.Ordinal)).IsFalse();
            await Assert.That(output.Contains('\u009b', StringComparison.Ordinal)).IsFalse();

            string[] lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            await Assert.That(lines.Length).IsEqualTo(2);
            await Assert.That(lines[0].StartsWith("1  [", StringComparison.Ordinal)).IsTrue();
            await Assert.That(lines[1].StartsWith("2  [", StringComparison.Ordinal)).IsTrue();
            await Assert.That(lines[1]).Contains("  42 B  ");
            await Assert.That(lines[1]).Contains(@"DNS\r\n\t\x1b[31m\x7f\u009b2J\\query ");
            await Assert.That(lines[1].EndsWith('…')).IsTrue();
        }

        // 2. MaxTextLength = 0 (unlimited): writes the entire escaped summary without ellipsis.
        using (MemoryStream unlimitedStream = new())
        {
            using TextExporter unlimited = TextExporter.CreateBuilder()
                .ToStream(unlimitedStream)
                .WithDetailLevel(TextDetailLevel.Line)
                .WithMaxTextLength(LimitValue.Off)
                .Build();

            await Assert.That(unlimited.OnPacket(fullPacket)).IsTrue();
            unlimited.OnFinish();

            string text = Encoding.UTF8.GetString(unlimitedStream.ToArray()).TrimEnd('\n');
            await Assert.That(text.EndsWith(new string('A', 300), StringComparison.Ordinal)).IsTrue();
            await Assert.That(text.Contains('…', StringComparison.Ordinal)).IsFalse();
        }

        // 3. FrameBytes = true and Buffers = true append hex dump blocks after the single-line header.
        using BufferProbePacketFactory bufferFactory = new();
        Packet withBuffer = bufferFactory.CreatePacket([0xDE, 0xAD, 0xBE, 0xEF]);
        using (MemoryStream dumpStream = new())
        {
            ExportContent dumpContent = new()
            {
                FrameBytes = true,
                Buffers = true,
            };
            using TextExporter dumpExporter = TextExporter.CreateBuilder()
                .ToStream(dumpStream)
                .WithDetailLevel(TextDetailLevel.Line)
                .WithContent(dumpContent)
                .Build();

            await Assert.That(dumpExporter.OnPacket(withBuffer)).IsTrue();
            dumpExporter.OnFinish();

            string dumpText = Encoding.UTF8.GetString(dumpStream.ToArray());
            await Assert.That(dumpText).Contains("Frame bytes (14):");
            await Assert.That(dumpText).Contains("Buffer 1 (4):");
            await Assert.That(dumpText).Contains("DE AD BE EF");
        }
    }

    /// <summary>Covers undefined detail-level guard, empty packet info formatting, flat-shape collector demand, and
    /// non-Line skip-packet rejection.</summary>
    [Test]
    public async Task LineDetailCoversUndefinedEnumGuardEmptyInfoFlatDemandAndNonLineTreeGuard()
    {
        await Assert.That(() => TextExporter.CreateBuilder().WithDetailLevel((TextDetailLevel)99))
            .Throws<ArgumentOutOfRangeException>();

        // Empty packet info omits trailing two-space separator and ends cleanly after "<frameLength> B\n".
        using CustomFieldPacketFactory factory = new();
        Packet emptyInfoPacket = factory.Create(7, "val", info: string.Empty, frameData: new byte[12]);
        using (MemoryStream stream = new())
        {
            using TextExporter exporter = TextExporter.CreateBuilder()
                .ToStream(stream)
                .WithDetailLevel(TextDetailLevel.Line)
                .Build();
            await Assert.That(exporter.OnPacket(emptyInfoPacket)).IsTrue();
            exporter.OnFinish();

            string line = Encoding.UTF8.GetString(stream.ToArray());
            await Assert.That(line.EndsWith("  12 B\n", StringComparison.Ordinal)).IsTrue();
        }

        // Flat shape combined with DetailLevel.Line still attaches the collector's parse observer rather than bare
        // packet-only demand.
        using (MemoryStream flatStream = new())
        {
            using TextExporter flatExporter = TextExporter.CreateBuilder()
                .ToStream(flatStream)
                .WithDetailLevel(TextDetailLevel.Line)
                .WithContent(new ExportContent { Shape = ExportShape.AllFields })
                .Build();
            await Assert.That(flatExporter.ParseDemand.Observer.Observer).IsNotNull();
        }

        // Non-Line hierarchy detail level continues to skip HasFieldTree == false packets.
        FrameInterfaceRegistry skipReg = new();
        StackBuilder skipSb = new(new SettingsManager(), skipReg);
        skipSb.RegisterStandardProtocols();
        using Stack skipStack = skipSb.Build();
        Frame skipFrame = Frame.Create(
            new FrameId(0),
            new Timestamp(1_700_000_000_000_000_000L),
            FrameGenerators.BuildEthernetIpv4UdpFrame(18),
            LinkType.Ethernet,
            FrameInterfaceId.Invalid,
            skipReg).Value;
        ParseOptions skipOptions = new(FieldTreeMode.Skip);
        _ = Packet.TryParse(
            new PacketId(0),
            skipStack,
            skipFrame,
            in skipOptions,
            out Packet? skipPacket,
            out _);
        using (MemoryStream standardStream = new())
        {
            using TextExporter standardExporter = TextExporter.CreateBuilder()
                .ToStream(standardStream)
                .WithDetailLevel(TextDetailLevel.Standard)
                .Build();
            await Assert.That(standardExporter.OnPacket(skipPacket!)).IsTrue(); // Invariant: parsed above.
            await Assert.That(standardExporter.SkippedCount).IsEqualTo(1);
        }
    }

    #endregion
}
