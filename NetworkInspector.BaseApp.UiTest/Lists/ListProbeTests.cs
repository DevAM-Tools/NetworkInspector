// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>The list's probe output (the <c>data-pending</c> attribute and the <c>ni-list-ack</c> event) appears only
/// when the host
/// turned it on in code.</summary>
/// <remarks>
/// Sync: <c>data-pending</c> and <c>ni-list-ack</c> of <c>VirtualList.razor.js</c>;
/// <c>WebRegistrations.ListProbes</c>.
/// </remarks>
[Category("Slow")] // Slow by design: a browser and two in-process samples.
public sealed class ListProbeTests : JourneyTest
{
    /// <summary>What a scroll of the Lists page showed.</summary>
    /// <param name="Pending">Whether any element carried <c>data-pending</c>.</param>
    /// <param name="Acks">The <c>ni-list-ack</c> events since the scroll started.</param>
    /// <param name="First">The first rendered row after the scroll (decimal text).</param>
    private readonly record struct ScrollProbe(bool Pending, int Acks, string First);

    [Test, Property("Card", "TEST-BASE-TEST-AIDS-PROBES")]
    public async Task NoProbeOutputUnlessTurnedOn()
    {
        await Context.AddInitScriptAsync(ListProbes.Script);
        await Page.SetViewportSizeAsync(1280, 900);

        ScrollProbe off;
        await using (UiSample normal = await UiSample.StartWithoutListProbesAsync())
        {
            await normal.AcceptLicensesAsync();
            off = await _ScrollAsync(normal);
        }

        await using UiSample probed = await Shells.StartAcceptedAsync();
        ScrollProbe on = await _ScrollAsync(probed);

        await Assert.That(off.First).IsNotEqualTo("0");
        await Assert.That(off.Pending).IsFalse();
        await Assert.That(off.Acks).IsEqualTo(0);
        await Assert.That(on.First).IsNotEqualTo("0");
        await Assert.That(on.Pending).IsTrue();
        await Assert.That(on.Acks).IsGreaterThan(0);
    }

    /// <summary>Opens the Lists page, turns the wheel over the list until the server answered a scroll, and reads the
    /// probe output
    /// after the next two frames (the module handles an answer in the frame after the render).</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>What the scroll showed.</returns>
    private async Task<ScrollProbe> _ScrollAsync(UiSample sample)
    {
        await ListJourneys.OpenAsync(Page, sample);
        await ListProbes.ResetAsync(Page);
        ILocator list = ListJourneys.List(Page);
        string before = (await list.GetAttributeAsync("data-seq"))!; // The list root always renders data-seq.
        LocatorBoundingBoxResult box = (await list.BoundingBoxAsync())!;
        await Page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await Page.Mouse.WheelAsync(0, 400);
        _ = await Page.WaitForFunctionAsync(
            "(before) => { const list = document.querySelector('.ni-list'); return Number(list.dataset.seq) > Number(before) && list.dataset.first !== '0'; }",
            before, new() { Timeout = 15_000 });
        _ = await Page.EvaluateAsync("() => new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done)))");
        bool pending = await Page.EvaluateAsync<bool>("() => document.querySelector('[data-pending]') !== null");
        (int acks, double _) = await ListProbes.AcksAsync(Page);
        string first = (await list.GetAttributeAsync("data-first"))!; // The list root always renders data-first.
        return new ScrollProbe(pending, acks, first);
    }
}
