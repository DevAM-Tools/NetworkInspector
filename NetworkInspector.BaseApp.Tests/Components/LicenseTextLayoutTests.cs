// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>License texts as paragraphs: blank lines separate them, plain hard line breaks are joined, list items and
/// indented lines
/// keep their own line, and every line end form is accepted.</summary>
public sealed class LicenseTextLayoutTests
{
    [Test]
    [Arguments("")]
    [Arguments("  \n ")]
    public async Task EmptyOrBlankTextHasNoParagraph(string text)
    {
        IReadOnlyList<string> paragraphs = LicenseTextLayout.Paragraphs(text);

        await Assert.That(paragraphs).IsEmpty();
    }

    [Test]
    public async Task OneLineIsOneParagraph()
    {
        IReadOnlyList<string> paragraphs = LicenseTextLayout.Paragraphs("one");

        await Assert.That(paragraphs).IsEquivalentTo(["one"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("a\r\nb")]
    [Arguments("a\rb")]
    public async Task CrLfAndCrJoinLikeLf(string text)
    {
        IReadOnlyList<string> paragraphs = LicenseTextLayout.Paragraphs(text);

        await Assert.That(paragraphs).IsEquivalentTo(["a b"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task PlainLinesJoinAndBlankLineSeparates()
    {
        IReadOnlyList<string> paragraphs = LicenseTextLayout.Paragraphs("a\nb\n\nc");

        await Assert.That(paragraphs).IsEquivalentTo(["a b", "c"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("Terms:\n- one\n- two")]
    [Arguments("1. one\n2. two")]
    [Arguments("(a) x\n(b) y")]
    [Arguments("text\n   indented")]
    public async Task ListItemsAndIndentedLinesKeepTheirLine(string text)
    {
        IReadOnlyList<string> paragraphs = LicenseTextLayout.Paragraphs(text);

        await Assert.That(paragraphs).IsEquivalentTo([text], CollectionOrdering.Matching);
    }

    [Test]
    public async Task SeveralBlankLinesSeparateOnce()
    {
        IReadOnlyList<string> paragraphs = LicenseTextLayout.Paragraphs("a\n\n\n\nb");

        await Assert.That(paragraphs).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("x\n* one")]
    [Arguments("x\n• one")]
    [Arguments("x\na. one")]
    [Arguments("x\nb) one")]
    [Arguments("x\n123. one")]
    [Arguments("x\n(12) one")]
    [Arguments("x\n(iv) one")]
    [Arguments("x\n\tone")]
    public async Task EveryMarkerFormKeepsItsLine(string text)
    {
        IReadOnlyList<string> paragraphs = LicenseTextLayout.Paragraphs(text);

        await Assert.That(paragraphs).IsEquivalentTo([text], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("x\n-one", "x -one")]
    [Arguments("x\n-", "x -")]
    [Arguments("x\n1234. one", "x 1234. one")]
    [Arguments("x\n1.5 million", "x 1.5 million")]
    [Arguments("x\nab. one", "x ab. one")]
    [Arguments("x\n(abcd) one", "x (abcd) one")]
    [Arguments("x\n() one", "x () one")]
    [Arguments("x\n(a)", "x (a)")]
    public async Task MarkerLookalikesJoinWithASpace(string text, string joined)
    {
        IReadOnlyList<string> paragraphs = LicenseTextLayout.Paragraphs(text);

        await Assert.That(paragraphs).IsEquivalentTo([joined], CollectionOrdering.Matching);
    }

    [Test]
    public async Task TrailingWhitespaceOfEachLineIsRemoved()
    {
        IReadOnlyList<string> paragraphs = LicenseTextLayout.Paragraphs("a  \nb\t\n- c ");

        await Assert.That(paragraphs).IsEquivalentTo(["a b\n- c"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task LineEndsAtStartAndEndAddNothing()
    {
        IReadOnlyList<string> paragraphs = LicenseTextLayout.Paragraphs("\r\n\r\na\r\n");

        await Assert.That(paragraphs).IsEquivalentTo(["a"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task NullTextThrows()
    {
        // The null-forgiving operator: the test passes null on purpose to reach the guard.
        await Assert.That(() => LicenseTextLayout.Paragraphs(null!)).Throws<ArgumentNullException>();
    }
}
