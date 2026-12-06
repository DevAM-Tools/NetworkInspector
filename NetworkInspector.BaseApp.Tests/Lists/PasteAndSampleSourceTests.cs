// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Lists;

/// <summary>The server side of the paste button: status, length against the live limit, and strict UTF-8.</summary>
public sealed class PasteTests
{
    /// <summary>The English base texts.</summary>
    private static readonly BaseTexts _Texts = new();

    [Test]
    public async Task LengthAboveLimitShowsHitSentenceAndRaisesNothing()
    {
        LimitWriter writer = new(BaseAppLimits.UiClipboardReadSize);
        _ = writer.TrySet(LimitValue.Of(1024), out _);

        bool atLimit = PasteRules.TryAccept(PasteRules.Ok, 1024, writer.Limit, _Texts, out string? none);
        bool above = PasteRules.TryAccept(PasteRules.Ok, 1025, writer.Limit, _Texts, out string? problem);
        bool forged = PasteRules.TryAccept(PasteRules.Ok, -1, writer.Limit, _Texts, out string? negative);

        await Assert.That(atLimit).IsTrue();
        await Assert.That(none).IsNull();
        await Assert.That(above).IsFalse();
        await Assert.That(problem).Contains("Pasting 1,025 bytes");
        await Assert.That(problem).Contains("ui.clipboardReadSize");
        await Assert.That(forged).IsFalse();
        await Assert.That(negative).IsEqualTo(_Texts.ClipboardReadFailed);
    }

    [Test]
    public async Task InvalidUtf8IsRefused()
    {
        bool invalid = PasteRules.TryDecode([0xC3, 0x28], 2, _Texts, out string? text, out string? problem);
        bool shorter = PasteRules.TryDecode("ab"u8, 3, _Texts, out _, out string? missing);
        bool valid = PasteRules.TryDecode("Grüße"u8, 7, _Texts, out string? decoded, out _);

        await Assert.That(invalid).IsFalse();
        await Assert.That(text).IsNull();
        await Assert.That(problem).IsEqualTo(_Texts.PasteInvalidText);
        await Assert.That(shorter).IsFalse();
        await Assert.That(missing).IsEqualTo(_Texts.ClipboardReadFailed);
        await Assert.That(valid).IsTrue();
        await Assert.That(decoded).IsEqualTo("Grüße");
    }

    [Test]
    public async Task NoUserActionStatusRaisesNothing()
    {
        Limit limit = new LimitWriter(BaseAppLimits.UiClipboardReadSize).Limit;

        bool timer = PasteRules.TryAccept(PasteRules.NoUserAction, 5, limit, _Texts, out string? problem);
        bool refused = PasteRules.TryAccept("refused", 0, limit, _Texts, out string? browser);
        bool unknown = PasteRules.TryAccept(null, 5, limit, _Texts, out string? forged);

        await Assert.That(timer).IsFalse();
        await Assert.That(problem).IsEqualTo(_Texts.PasteNeedsUserAction);
        await Assert.That(refused).IsFalse();
        await Assert.That(browser).IsEqualTo(_Texts.ClipboardReadFailed);
        await Assert.That(unknown).IsFalse();
        await Assert.That(forged).IsEqualTo(_Texts.ClipboardReadFailed);
    }

    [Test]
    public async Task AnEmptyClipboardIsNamedAsSuchAndOneByteIsRead()
    {
        Limit limit = new LimitWriter(BaseAppLimits.UiClipboardReadSize).Limit;

        bool empty = PasteRules.TryAccept(PasteRules.Ok, 0, limit, _Texts, out string? problem);
        bool one = PasteRules.TryAccept(PasteRules.Ok, 1, limit, _Texts, out string? none);

        await Assert.That(empty).IsFalse();
        await Assert.That(problem).IsEqualTo("The clipboard holds no text.");
        await Assert.That(one).IsTrue();
        await Assert.That(none).IsNull();
    }
}

/// <summary>The sample's synthetic source: the sorted mapping and the fault range.</summary>
public sealed class SyntheticRowSourceTests
{
    [Test]
    public async Task SortedAscendingFirstRowHasSmallestSize()
    {
        Sample.Application.Lists.SyntheticRowSource source = new(new RecordingSink());
        source.SetCount(10_000_000_000);
        source.SetSort(Sample.Application.Lists.SyntheticSort.SizeAscending);
        Sample.Application.Lists.SampleRow[] rows = new Sample.Application.Lists.SampleRow[4];
        _ = await source.ReadAsync(0, rows, CancellationToken.None);
        Sample.Application.Lists.SampleRow[] last = new Sample.Application.Lists.SampleRow[1];
        _ = await source.ReadAsync(source.Count - 1, last, CancellationToken.None);

        await Assert.That(rows.Select(static row => row.Size)).IsEquivalentTo([40L, 40L, 40L, 40L]);
        await Assert.That(rows.Select(static row => row.Number)).IsEquivalentTo([0L, 1460L, 2920L, 4380L]);
        await Assert.That(last[0].Size).IsEqualTo(1499);
        await Assert.That(source.Generation).IsEqualTo(2);
    }

    [Test]
    [Arguments(10_000_000_000L)]
    [Arguments(1_461L)]
    [Arguments(1_460L)]
    [Arguments(1L)]
    public async Task SortedMappingIsInverseOfTryFind(long count)
    {
        Sample.Application.Lists.SyntheticRowSource source = new(new RecordingSink());
        source.SetCount(count);
        List<string> wrong = [];
        foreach (Sample.Application.Lists.SyntheticSort sort in Enum
            .GetValues<Sample.Application.Lists.SyntheticSort>())
        {
            source.SetSort(sort);
            foreach (long row in new[] { 0, 1, count / 2, count - 2, count - 1 }.Where(r => r >= 0 && r < count)
                .Distinct())
            {
                Sample.Application.Lists.SampleRow[] one = new Sample.Application.Lists.SampleRow[1];
                _ = await source.ReadAsync(row, one, CancellationToken.None);
                if (!source.TryFind(one[0], out long found) || found != row)
                {
                    wrong.Add(Invariant($"{sort} {row} → {found}"));
                }
            }
        }

        await Assert.That(wrong).IsEmpty();
    }

    [Test]
    public async Task FaultRangeThrowsOnlyWhenMeetingRows100To109()
    {
        Sample.Application.Lists.SyntheticRowSource source = new(new RecordingSink());
        source.SetFaulty(true);
        Sample.Application.Lists.SampleRow[] ten = new Sample.Application.Lists.SampleRow[10];

        int before = await source.ReadAsync(90, ten, CancellationToken.None);
        int after = await source.ReadAsync(110, ten, CancellationToken.None);

        await Assert.That(before).IsEqualTo(10);
        await Assert.That(after).IsEqualTo(10);
        await Assert.That(async () => await source.ReadAsync(95, ten, CancellationToken.None)).Throws<IOException>();
        await Assert.That(async () => await source.ReadAsync(109, ten.AsMemory(0, 1), CancellationToken.None))
            .Throws<IOException>();
        await Assert.That(source.Generation).IsEqualTo(0);
    }
}
