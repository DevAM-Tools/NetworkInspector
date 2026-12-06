// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>The line writer hands on whole lines only, without their line breaks.</summary>
public sealed class LineWriterTests
{
    [Test]
    public async Task CompletedLinesArriveWithoutBreaks()
    {
        List<string> lines = [];
        using LineWriter writer = new(lines.Add);

        writer.Write("first\r\nsec");
        writer.WriteLine("ond");
        writer.Write("open");

        await Assert.That(lines).IsEquivalentTo(["first", "second"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task EmptyLineArrivesEmpty()
    {
        List<string> lines = [];
        using LineWriter writer = new(lines.Add);

        writer.WriteLine();
        writer.Write((string?)null);

        await Assert.That(lines).IsEquivalentTo([string.Empty]);
    }
}
