// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The text of a count badge of the page rail: the count with digit groups up to 999, <c>999+</c> above, and a
/// refusal of a
/// count that shows no badge.</summary>
public sealed class PageRailBadgeTests
{
    [Test]
    [Arguments(1L, "1")]
    [Arguments(999L, "999")]
    [Arguments(1_000L, "999+")]
    [Arguments(1_500L, "999+")]
    [Arguments(long.MaxValue, "999+")]
    public async Task CountsUpTo999ShowWholeAndLargerOnesShow999Plus(long count, string text) =>
        await Assert.That(PageRail.CappedCount(count)).IsEqualTo(text);

    [Test]
    [Arguments(0L)]
    [Arguments(-1L)]
    [Arguments(long.MinValue)]
    public async Task ACountWithoutABadgeIsRefused(long count) =>
        await Assert.That(() => PageRail.CappedCount(count)).Throws<ArgumentOutOfRangeException>();
}
