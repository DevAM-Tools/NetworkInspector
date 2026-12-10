// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Shared;

/// <summary>
/// Tests for <see cref="PreloadDecision"/>, the in-memory vs. mapped backend choice of the PCAPNG, BLF, and ASC file
/// sources.
/// </summary>
internal sealed class PreloadDecisionTests
{
    [Test]
    public async Task ZeroBudgetNeverPreloadsEvenEmptyFiles()
    {
        await Assert.That(PreloadDecision.ShouldPreload(0, LimitValue.Of(0))).IsFalse();
        await Assert.That(PreloadDecision.ShouldPreload(1, LimitValue.Of(0))).IsFalse();
    }

    [Test]
    [Arguments(0L, 100L, true)]
    [Arguments(100L, 100L, true)]
    [Arguments(101L, 100L, false)]
    public async Task FileUpToTheBudgetPreloads(long fileSize, long budget, bool expected)
    {
        await Assert.That(PreloadDecision.ShouldPreload(fileSize, LimitValue.Of(budget))).IsEqualTo(expected);
    }

    [Test]
    public async Task FileAboveArrayMaxLengthIsNeverPreloaded()
    {
        // An unlimited budget must not send a file into File.ReadAllBytes that no array can hold.
        await Assert.That(PreloadDecision.ShouldPreload(Array.MaxLength, LimitValue.Off)).IsTrue();
        await Assert.That(PreloadDecision.ShouldPreload((long)Array.MaxLength + 1, LimitValue.Off)).IsFalse();
        await Assert.That(PreloadDecision.ShouldPreload(long.MaxValue, LimitValue.Off)).IsFalse();
    }
}
