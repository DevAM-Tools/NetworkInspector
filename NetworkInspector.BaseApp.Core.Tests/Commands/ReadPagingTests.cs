// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>One row of a test list.</summary>
/// <param name="Text">The text.</param>
public sealed record PagedRow(string Text);

/// <summary>The pager: row and byte bounds, cursors by position and by key, tampering, and concurrent
/// readers.</summary>
public sealed class ReadPagingTests
{
    /// <summary>A pager with live limits the test sets.</summary>
    /// <param name="rows">The text of agent.pageRows.</param>
    /// <param name="bytes">The text of agent.pageDataSize.</param>
    /// <returns>The pager.</returns>
    private static ReadPaging _Pager(string rows = "1000", string bytes = "1 MiB")
    {
        LimitWriter pageRows = new(BaseAppLimits.AgentPageRows);
        LimitWriter pageBytes = new(BaseAppLimits.AgentPageDataSize);
        _Set(pageRows, rows);
        _Set(pageBytes, bytes);
        return new ReadPaging(pageRows.Limit, pageBytes.Limit, BaseJson.Options);
    }

    /// <summary>Sets a limit from text or throws.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="text">The value text.</param>
    private static void _Set(LimitWriter writer, string text)
    {
        if (!writer.Limit.Definition.TryParse(text, out LimitValue value, out string? problem) || !writer.TrySet(value,
            out problem))
        {
            throw new InvalidOperationException(problem);
        }
    }

    /// <summary>A list of numbered rows.</summary>
    /// <param name="count">How many.</param>
    /// <returns>The rows.</returns>
    private static PagedRow[] _Rows(int count) => [.. Enumerable.Range(0, count).Select(static index => new PagedRow(
        Invariant($"r{index}")))];

    /// <summary>Rows keyed by a decreasing key below a bound.</summary>
    /// <param name="keys">The keys, newest (largest) first.</param>
    /// <returns>The source of <see cref="ReadPaging.TryPageByKey{TEntry}"/>.</returns>
    private static Func<long?, IEnumerable<(long Key, PagedRow Entry)>> _Keyed(Func<long[]> keys) => below =>
        keys().Where(key => below is null || key < below.Value).Select(static key => (key, new PagedRow(Invariant(
            $"k{key}"))));

    [Test]
    public async Task EmptyListIsOneEmptyPageWithoutCursor()
    {
        bool ok = _Pager().TryPage("test", 1, Array.Empty<PagedRow>(), null, null, out ReadPage<PagedRow>? page, out _);

        await Assert.That(ok).IsTrue();
        await Assert.That(page!.Entries).IsEmpty();
        await Assert.That(page.Cursor).IsNull();
        await Assert.That(page.Cut).IsNull();
    }

    [Test]
    public async Task OneEntryAndTwoEntriesWithPageSizeOne()
    {
        ReadPaging pager = _Pager();
        _ = pager.TryPage("test", 1, _Rows(1), null, null, out ReadPage<PagedRow>? single, out _);
        _ = pager.TryPage("test", 1, _Rows(2), 1, null, out ReadPage<PagedRow>? first, out _);
        _ = pager.TryPage("test", 1, _Rows(2), 1, first!.Cursor, out ReadPage<PagedRow>? second, out _);

        await Assert.That(single!.Entries.Count).IsEqualTo(1);
        await Assert.That(single.Cursor).IsNull();
        await Assert.That(first.Entries.Single().Text).IsEqualTo("r0");
        await Assert.That(first.Cut).IsEqualTo("Page ends at pageSize 1. Read on with the cursor.");
        await Assert.That(second!.Entries.Single().Text).IsEqualTo("r1");
        await Assert.That(second.Cursor).IsNull();
    }

    [Test]
    public async Task ChangedCursorOtherListAndOtherVersionAreRefused()
    {
        ReadPaging pager = _Pager();
        PagedRow[] rows = _Rows(3);
        _ = pager.TryPage("test", 7, rows, 1, null, out ReadPage<PagedRow>? first, out _);
        string cursor = first!.Cursor!;
        // A middle character: the last one carries two fill bits that a decoder ignores.
        char middle = cursor[20];
        string changed = cursor[..20] + (middle == 'A' ? 'B' : 'A') + cursor[21..];

        bool tampered = pager.TryPage("test", 7, rows, 1, changed, out _, out CommandError? tamperError);
        bool otherList = pager.TryPage("other", 7, rows, 1, cursor, out _, out CommandError? listError);
        bool otherVersion = pager.TryPage("test", 8, rows, 1, cursor, out _, out CommandError? versionError);
        bool otherPager = _Pager().TryPage("test", 7, rows, 1, cursor, out _, out _);
        bool garbage = pager.TryPage("test", 7, rows, 1, "not a cursor", out _, out _);

        await Assert.That(tampered || otherList || otherVersion || otherPager || garbage).IsFalse();
        foreach (CommandError? error in (CommandError?[])[tamperError, listError, versionError])
        {
            await Assert.That(error!.Value.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
            await Assert.That(error.Value.Parameter).IsEqualTo("cursor");
            await Assert.That(error.Value.Message).IsEqualTo("The cursor does not belong to this list or the list changed since; read again without a cursor.");
        }
    }

    [Test]
    public async Task PositionOutsideTheListIsRefused()
    {
        ReadPaging pager = _Pager();
        _ = pager.TryPage("test", 1, _Rows(3), 2, null, out ReadPage<PagedRow>? first, out _);

        // The cursor points at position 2; a list of 2 rows has no position 2, a list of 3 has.
        bool shorter = pager.TryPage("test", 1, _Rows(2), 2, first!.Cursor, out _, out _);
        bool same = pager.TryPage("test", 1, _Rows(3), 2, first.Cursor, out ReadPage<PagedRow>? rest, out _);

        await Assert.That(shorter).IsFalse();
        await Assert.That(same).IsTrue();
        await Assert.That(rest!.Entries.Single().Text).IsEqualTo("r2");
    }

    [Test]
    public async Task PageSizeZeroAndAboveTheCeilingAreRefused()
    {
        ReadPaging pager = _Pager(rows: "5");
        bool zero = pager.TryPage("test", 1, _Rows(3), 0, null, out _, out CommandError? zeroError);
        bool above = pager.TryPage("test", 1, _Rows(3), 6, null, out _, out CommandError? aboveError);
        bool at = pager.TryPage("test", 1, _Rows(3), 5, null, out _, out _);

        await Assert.That(zero || above).IsFalse();
        await Assert.That(at).IsTrue();
        await Assert.That(zeroError!.Value.Message).IsEqualTo("pageSize must be at least 1.");
        await Assert.That(aboveError!.Value.Message).IsEqualTo("pageSize 6 is above agent.pageRows 5.");
        await Assert.That(aboveError.Value.Parameter).IsEqualTo("pageSize");
    }

    [Test]
    public async Task RunningSumAtTheLargestCeilingDoesNotWrap()
    {
        ReadPaging pager = _Pager(rows: "off", bytes: "1 GiB");
        bool ok = pager.TryPage("test", 1, _Rows(10_000), null, null, out ReadPage<PagedRow>? page, out _);

        await Assert.That(ok).IsTrue();
        await Assert.That(page!.Entries.Count).IsEqualTo(10_000);
        await Assert.That(page.Cursor).IsNull();
    }

    [Test]
    public async Task KeyCursorSurvivesInsertsAndFormatsDoNotMix()
    {
        ReadPaging pager = _Pager();
        List<long> keys = [.. Enumerable.Range(1, 10).Select(static key => (long)key).Reverse()];
        Func<long?, IEnumerable<(long Key, PagedRow Entry)>> source = _Keyed(() => [.. keys]);
        _ = pager.TryPageByKey("messages", source, 4, null, out ReadPage<PagedRow>? first, out _);

        // 1,000 newer keys arrive at the front; the cursor still continues below key 7.
        for (long key = 11; key <= 1_010; key++)
        {
            keys.Insert(0, key);
        }

        bool continued = pager.TryPageByKey("messages", source, 4, first!.Cursor, out ReadPage<PagedRow>? second, out _);
        _ = pager.TryPageByKey("messages", source, 2, second!.Cursor, out ReadPage<PagedRow>? last, out _);

        // The enumeration ends exactly at the page size: the last page has no cursor.
        await Assert.That(continued).IsTrue();
        await Assert.That(second.Entries.Select(static row => row.Text).ToArray()).IsEquivalentTo(["k6", "k5", "k4", "k3"],
            CollectionOrdering.Matching);
        await Assert.That(last!.Entries.Select(static row => row.Text).ToArray()).IsEquivalentTo(["k2", "k1"],
            CollectionOrdering.Matching);
        await Assert.That(last.Cursor).IsNull();

        // A position cursor is refused by the key pager and the other way round.
        _ = pager.TryPage("messages", 1, _Rows(3), 1, null, out ReadPage<PagedRow>? indexed, out _);
        bool keyTakesIndex = pager.TryPageByKey("messages", source, 4, indexed!.Cursor, out _, out _);
        bool indexTakesKey = pager.TryPage("messages", 1, _Rows(3), 1, first.Cursor, out _, out _);
        await Assert.That(keyTakesIndex || indexTakesKey).IsFalse();
    }

    [Test]
    public async Task ByteCeilingCutsBeforeTheEntryAndRefusesOneTooLarge()
    {
        // Each row {"text":"r0"} is 13 bytes; 4 KiB holds 315 of them.
        ReadPaging pager = _Pager(bytes: "4 KiB");
        bool cut = pager.TryPage("test", 1, _Rows(400), null, null, out ReadPage<PagedRow>? page, out _);
        bool large = pager.TryPage("test", 1, [new PagedRow(new string('x', 5_000))], null, null, out _,
            out CommandError? error);

        await Assert.That(cut).IsTrue();
        await Assert.That(page!.Cut).IsEqualTo("Page cut before 4 KiB: agent.pageDataSize is 4 KiB. Read on with the cursor.");
        await Assert.That(page.Cursor).IsNotNull();
        await Assert.That(page.Entries.Sum(static row => JsonSerializer.SerializeToUtf8Bytes(row, BaseJson.Options)
            .Length)).IsLessThanOrEqualTo(4_096);
        await Assert.That(large).IsFalse();
        await Assert.That(error!.Value.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
        await Assert.That(error.Value.Parameter).IsEqualTo("agent.pageDataSize");
    }

    [Test]
    public async Task EightThreadsWithOneCursorGetEqualPages()
    {
        ReadPaging pager = _Pager();
        PagedRow[] rows = _Rows(100);
        _ = pager.TryPage("test", 3, rows, 10, null, out ReadPage<PagedRow>? first, out _);
        string cursor = first!.Cursor!;

        string[][] pages = await Task.WhenAll(Enumerable.Range(0, 8).Select(reader => Task.Run(() =>
        {
            _ = pager.TryPage("test", 3, rows, 10, cursor, out ReadPage<PagedRow>? page, out _);
            return page!.Entries.Select(static row => row.Text).ToArray();
        })));

        foreach (string[] page in pages)
        {
            await Assert.That(page).IsEquivalentTo(pages[0], CollectionOrdering.Matching);
        }

        await Assert.That(pages[0][0]).IsEqualTo("r10");
    }
}

/// <summary>Every paged command of the base takes pageSize and cursor and continues from its own cursor.</summary>
[Category("Slow")] // Slow by design: composes the whole core once.
public sealed class PagedCommandsTests
{
    [Test]
    public async Task EveryPagedCommandTakesPageSizeAndCursor()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            TestComposition.WithTestKindOnly);
        _ = await core.Commands.Run(LicenseCommands.Accept, new LicenseAcceptParameters(core.Licenses.Hash));
        core.Messages.Emit(MessageType.Info, "paged", "one");
        core.Messages.Emit(MessageType.Info, "paged", "two");

        foreach (string name in (string[])["messages.list", "jobs.list", "commands.log", "plugins.list", "license.read"])
        {
            JsonCommandAnswer first = await core.Commands.Run(name, "{\"pageSize\":1}");
            await Assert.That(first.Ok).IsTrue().Because(name);
            using JsonDocument page = JsonDocument.Parse(first.ResultJson!);
            JsonElement cursor = page.RootElement.GetProperty("cursor");
            if (cursor.ValueKind == JsonValueKind.String)
            {
                JsonCommandAnswer next = await core.Commands.Run(name, JsonSerializer.Serialize(new { pageSize = 1,
                    cursor = cursor.GetString() }));
                await Assert.That(next.Ok).IsTrue().Because(name);
            }
        }
    }
}
