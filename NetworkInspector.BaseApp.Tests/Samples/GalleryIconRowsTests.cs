// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using IconRows = Sample.Application.Pages.GalleryPage.IconRows;

namespace NetworkInspector.BaseApp.Tests.Samples;

/// <summary>The rows of the Gallery's icon catalog: every bundled icon until a search, then the icons whose name holds
/// the search text,
/// each search a replacement the lists see; and the card's texts in both languages.</summary>
/// <remarks>Host effect: Contained (in-process).</remarks>
public sealed class GalleryIconRowsTests
{
    /// <summary>Every name the source holds now, read in one call.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The names in row order.</returns>
    private static async Task<string[]> _ReadAllAsync(IconRows rows)
    {
        string[] buffer = new string[checked((int)rows.Count)];
        int read = await rows.ReadAsync(0, buffer, CancellationToken.None);
        return buffer[..read];
    }

    [Test]
    public async Task BeforeASearchEveryIconIsARowInOrdinalOrder()
    {
        IconRows rows = new(new RecordingSink());

        string[] names = await _ReadAllAsync(rows);

        await Assert.That(rows.Count).IsEqualTo(Icons.Names.Length);
        await Assert.That(rows.Generation).IsEqualTo(1L);
        await Assert.That(names.SequenceEqual(Icons.Names)).IsTrue();
    }

    [Test]
    [Arguments("plug")]
    [Arguments("Plug")]
    [Arguments("  plug ")]
    public async Task ASearchKeepsTheNamesThatHoldTheTextIgnoringCaseAndOuterSpace(string text)
    {
        IconRows rows = new(new RecordingSink());
        List<RowSourceChange> changes = [];
        rows.Changed += (_, change) => changes.Add(change);
        string[] expected = [.. Icons.Names.Where(static name => name.Contains("plug", StringComparison.Ordinal))];

        rows.Search(text);
        string[] names = await _ReadAllAsync(rows);

        await Assert.That(names).IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(names).Contains("plug");
        await Assert.That(changes).IsEquivalentTo([new RowSourceChange(expected.Length, 2, true)], CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task ASearchWithoutMatchLeavesNoRowAndAnEmptyOrNullSearchBringsEveryIconBack()
    {
        IconRows rows = new(new RecordingSink());

        rows.Search("no-icon-is-called-this");
        long none = rows.Count;
        rows.Search(string.Empty);
        long all = rows.Count;
        rows.Search(null);

        await Assert.That(none).IsEqualTo(0L);
        await Assert.That(all).IsEqualTo(Icons.Names.Length);
        await Assert.That(rows.Count).IsEqualTo(Icons.Names.Length);
        await Assert.That(rows.Generation).IsEqualTo(4L);
    }

    [Test]
    public async Task ReadCopiesTheRowsAndStopsAtTheEnd()
    {
        IconRows rows = new(new RecordingSink());
        rows.Search("plug");
        long count = rows.Count;
        string[] buffer = new string[4];

        int first = await rows.ReadAsync(0, buffer, CancellationToken.None);
        string firstName = buffer[0];
        int last = await rows.ReadAsync(count - 1, buffer, CancellationToken.None);
        string lastName = buffer[0];
        int past = await rows.ReadAsync(count, buffer, CancellationToken.None);
        int negative = await rows.ReadAsync(-1, buffer, CancellationToken.None);

        await Assert.That(first).IsEqualTo((int)Math.Min(4, count));
        await Assert.That(firstName).IsEqualTo(Icons.Names.First(static name => name.Contains("plug", StringComparison
            .Ordinal)));
        await Assert.That(last).IsEqualTo(1);
        await Assert.That(lastName).IsEqualTo(Icons.Names.Last(static name => name.Contains("plug", StringComparison
            .Ordinal)));
        await Assert.That((past, negative)).IsEqualTo((0, 0));
    }

    [Test]
    public async Task TheCardTextsNameTheCountAndTheIconInBothLanguages()
    {
        SampleTexts english = new();
        SampleTextsGerman german = new();

        await Assert.That(english.IconCount(2359)).IsEqualTo("2,359 icons");
        await Assert.That(english.IconCount(1)).IsEqualTo("1 icon");
        await Assert.That(english.IconCount(0)).IsEqualTo("0 icons");
        await Assert.That(german.IconCount(1)).IsEqualTo("1 Symbol");
        await Assert.That(english.CopyIconName("plug")).IsEqualTo("Copy name plug");
        await Assert.That((english.IconsTitle, english.SearchIcons)).IsEqualTo(("Icons", "Search icons by name"));
        await Assert.That(german.IconCount(2359)).IsEqualTo("2,359 Symbole");
        await Assert.That(german.CopyIconName("plug")).IsEqualTo("Namen plug kopieren");
        await Assert.That((german.IconsTitle, german.SearchIcons)).IsEqualTo(("Symbole", "Symbole nach Namen suchen"));
    }
}
