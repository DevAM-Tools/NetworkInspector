// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Texts;

/// <summary>Surrogate-safe text clipping: <see cref="TextClip"/> and its core callers.</summary>
public sealed class TextClipTests
{
    /// <summary>A non-BMP emoji represented by one UTF-16 surrogate pair (2 code units).</summary>
    private const string _Emoji = "\U0001F600";

    [Test]
    public async Task WithEllipsisGuardsSurrogatePairsAndBounds()
    {
        string exact = new('a', 4);
        string bmpLong = new('a', 5);
        string splitPair = new string('a', 3) + _Emoji + "z";
        string wholePair = new string('a', 2) + _Emoji + "z";

        string clippedSplit = TextClip.WithEllipsis(splitPair, 4);
        string clippedWhole = TextClip.WithEllipsis(wholePair, 4);

        await Assert.That(TextClip.WithEllipsis(string.Empty, 4)).IsEqualTo(string.Empty);
        await Assert.That(TextClip.WithEllipsis(exact, 4)).IsEqualTo(exact);
        await Assert.That(TextClip.WithEllipsis(bmpLong, 4)).IsEqualTo("aaaa…");
        await Assert.That(clippedSplit).IsEqualTo("aaa…");
        await Assert.That(clippedWhole).IsEqualTo("aa" + _Emoji + "…");
        await Assert.That(JsonSerializer.SerializeToUtf8Bytes(clippedSplit).Length).IsGreaterThan(0);
        await Assert.That(() => TextClip.WithEllipsis(null!, 4)).Throws<ArgumentNullException>();
        await Assert.That(() => TextClip.WithEllipsis("abc", 0)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task PrefixIncludesSplitSurrogatePairAndGuardsMalformedLoneHighSurrogate()
    {
        string splitPair = new string('a', 3) + _Emoji + "z";
        string loneHigh = new string('a', 3) + "\uD83D" + "z";

        string clippedPair = TextClip.Prefix(splitPair, 4);
        string clippedLone = TextClip.Prefix(loneHigh, 4);

        await Assert.That(TextClip.Prefix("abcd", 4)).IsEqualTo("abcd");
        await Assert.That(TextClip.Prefix("abcdef", 4)).IsEqualTo("abcd");
        await Assert.That(clippedPair).IsEqualTo("aaa" + _Emoji);
        await Assert.That(clippedLone).IsEqualTo("aaa");
        await Assert.That(JsonSerializer.SerializeToUtf8Bytes(clippedPair).Length).IsGreaterThan(0);
        await Assert.That(JsonSerializer.SerializeToUtf8Bytes(clippedLone).Length).IsGreaterThan(0);
        await Assert.That(() => TextClip.Prefix(null!, 4)).Throws<ArgumentNullException>();
        await Assert.That(() => TextClip.Prefix("abc", 0)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task WithinAndCoreCallersNeverEmitLoneHighSurrogates()
    {
        string paramInput = new string('a', 63) + _Emoji + "z";
        string pathInput = new string('b', 1023) + _Emoji + "z";

        string clippedParam = StrictParameters.Clip(paramInput);
        string clippedPath = AgentFileAccess.ClipPath(pathInput);
        string clippedPage = PageRegistry.CutForDisplay(paramInput);

        await Assert.That(clippedParam).IsEqualTo(new string('a', 63));
        await Assert.That(clippedPath).IsEqualTo(new string('b', 1023) + "…");
        await Assert.That(clippedPage).IsEqualTo(new string('a', 63) + "…");
        await Assert.That(JsonSerializer.SerializeToUtf8Bytes(clippedParam).Length).IsGreaterThan(0);
        await Assert.That(JsonSerializer.SerializeToUtf8Bytes(clippedPath).Length).IsGreaterThan(0);
        await Assert.That(JsonSerializer.SerializeToUtf8Bytes(clippedPage).Length).IsGreaterThan(0);
        await Assert.That(() => TextClip.Within(null!, 4)).Throws<ArgumentNullException>();
        await Assert.That(() => TextClip.Within("abc", 0)).Throws<ArgumentOutOfRangeException>();
    }
}
