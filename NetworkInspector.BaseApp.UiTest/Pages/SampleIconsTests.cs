// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>Every page of the sample's rail carries an icon of its own: with the demo plugin loaded and a page added
/// while running, no
/// two rail entries draw the same icon, so no sample or plugin page borrows the icon of a base page.</summary>
/// <remarks>Contained: a headless browser and the in-process sample with its own settings folder. The test compares the
/// drawn markup
/// of each entry's icon, so two names with one drawing count as one icon. Sync: the page icons of
/// samples/Sample.Application/SampleApplication.cs (SamplePages), SampleRuntimePages.cs (the default icon of a page
/// added while
/// running), and samples/Sample.Application.Plugin/SamplePlugin.cs.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample with its plugin.
public sealed class SampleIconsTests : JourneyTest
{
    [Test, Property("Card", "TEST-BASE-SAMPLE-ICONS-DISTINCT")]
    public async Task NoTwoRailEntriesShareAnIcon()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.page.add", "{\"id\":\"counter-2\",\"title\":\"Second counter\"}");
        await Page.SetViewportSizeAsync(1440, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Assertions.Expect(Shells.Entry(Page, "sample-plugin")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Assertions.Expect(Shells.Entry(Page, "counter-2")).ToBeVisibleAsync();

        // Each entry of the rail: its page id and the markup of its icon.
        string[][] entries = await Page.Locator(".ni-rail .ni-menu-entry[data-page]").EvaluateAllAsync<string[][]>(
            "all => all.map(e => [e.dataset.page, e.querySelector('svg')?.innerHTML.trim() ?? ''])");
        string[] shared = [.. entries.GroupBy(static entry => entry[1], StringComparer.Ordinal).Where(static drawing =>
            drawing.Count() > 1)
            .Select(static drawing => string.Join(" = ", drawing.Select(static entry => entry[0])))];
        string[] pages = [.. entries.Select(static entry => entry[0])];

        await Assert.That(shared).IsEmpty().Because(string.Join(" · ", shared));
        await Assert.That(entries.All(static entry => entry[1].Length > 0)).IsTrue();
        foreach (string page in (string[])["counter-2", "sample-plugin", "demo", "messages"])
        {
            await Assert.That(pages).Contains(page).Because(string.Join(", ", pages));
        }
    }
}
