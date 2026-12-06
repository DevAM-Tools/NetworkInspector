// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Lists;

/// <summary>List ids are unique in the process, also across item types and threads.</summary>
public sealed class ListIdsTests
{
    [Test]
    public async Task ListsOfDifferentItemTypesGetDifferentIds()
    {
        await using VirtualList<string> texts = new();
        await using VirtualList<long> numbers = new();
        await using VirtualList<string> moreTexts = new();

        string[] rows = [texts.RowId(0), numbers.RowId(0), moreTexts.RowId(0)];
        long[] numbersInOrder = [.. rows.Select(static row => long.Parse(row["ni-list-".Length..^"-r0".Length], CultureInfo
            .InvariantCulture))];

        // One counter for every item type: later lists get larger numbers in construction order (other tests may take
        // numbers in
        // between, never the same one).
        await Assert.That(rows.Distinct().Count()).IsEqualTo(3).Because(string.Join(", ", rows));
        await Assert.That(numbersInOrder[0] < numbersInOrder[1] && numbersInOrder[1] < numbersInOrder[2]).IsTrue()
            .Because(string.Join(", ", rows));
        await Assert.That(rows.All(static row => row.StartsWith("ni-list-", StringComparison.Ordinal) && row.EndsWith("-r0",
            StringComparison.Ordinal)))
            .IsTrue();
    }

    [Test]
    public async Task ConcurrentCallsHandOutDistinctIds()
    {
        string[] ids = new string[1000];

        Parallel.For(0, ids.Length, index => ids[index] = ListIds.Next());

        await Assert.That(ids.Distinct().Count()).IsEqualTo(ids.Length);
    }
}
