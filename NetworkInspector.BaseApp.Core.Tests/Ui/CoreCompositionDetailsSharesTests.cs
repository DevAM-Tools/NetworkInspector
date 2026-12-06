// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>The public entry to the details shares on the composition: the base part itself, empty at the start,
/// following
/// <c>ui.details.resize</c>. In-process with a temporary settings folder (Contained).</summary>
[Category("Slow")] // Slow by design: the test composes the whole core.
public sealed class CoreCompositionDetailsSharesTests
{
    [Test]
    public async Task DetailsSharesIsTheBasePartAndFollowsTheCommand()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        UiStatePart<DetailsShares> part = core.DetailsShares;
        DetailsShares before = part.Value;

        JsonCommandAnswer answer = await core.Commands.Run("ui.details.resize", "{\"page\":\"jobs\",\"share\":0.3}");

        await Assert.That(part).IsSameReferenceAs(core.Parts.Runtime.Ui.Details.Part);
        await Assert.That(before).IsSameReferenceAs(DetailsShares.Empty);
        await Assert.That(answer.Ok).IsTrue();
        await Assert.That(core.DetailsShares.Value.ShareOf("jobs")).IsEqualTo(0.3);
    }
}
