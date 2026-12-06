// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using Icons = NetworkInspector.BaseApp.Components.Shared.Icons;

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The complete icon set by name: the sample plugin's page names a bundled icon no base page uses, the
/// Gallery's icon
/// catalog lists every icon with its name, filters by a part of the name and says how many match, and copies a name; a
/// page that names
/// an icon no one knows shows the neutral icon; nothing leaves the loopback address.</summary>
/// <remarks>Contained: a headless browser whose context aborts every request to another host and whose clipboard is the
/// in-page
/// stand-in (<see cref="PageClipboard"/>), and the in-process sample with its own settings folder.
/// Sync: the Gallery's icon card
/// (samples/Sample.Application/Pages/GalleryPage.razor: data-test=icon-catalog-card, icon-search, icon-count,
/// icon-list, icon-copy,
/// data-icon) and the sample plugin's page icon (samples/Sample.Application.Plugin/SamplePlugin.cs).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample with its plugin.
public sealed class IconCatalogPageTests : JourneyTest
{
    /// <summary>Replaces the browser clipboard with the in-page stand-in before the first page loads.</summary>
    /// <returns>A task.</returns>
    [Before(Test)]
    public Task UseThePageClipboardAsync() => PageClipboard.InstallAsync(Context);

    /// <summary>The path data of every stroke of an element's icon, joined with <c>|</c>; empty when it draws
    /// none.</summary>
    private const string _StrokesScript =
        "(e) => [...(e.querySelector('svg')?.querySelectorAll('path') ?? [])].map(p => p.getAttribute('d')).join('|')";

    /// <summary>The path data of the strokes of a bundled drawing, joined like <see cref="_StrokesScript"/>.</summary>
    /// <param name="name">A name of the bundled set.</param>
    /// <returns>The path data.</returns>
    private static string _Strokes(string name)
    {
        _ = Icons.TryGetDrawing(name, out string? drawing);
        return string.Join('|', Regex.Matches(drawing!, " d=\"([^\"]*)\"").Select(static match => match.Groups[1].Value));
    }

    [Test, Property("Card", "TEST-UI-ICONS-CATALOG")]
    public async Task APluginNamesAnUnusedIconAndTheGalleryFindsCountsAndCopiesNamesOffline()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        List<string> foreign = [];
        await Context.RouteAsync("**/*", async route =>
        {
            if (new Uri(route.Request.Url).Host is "127.0.0.1" or "localhost")
            {
                await route.ContinueAsync();
                return;
            }

            foreign.Add(route.Request.Url);
            await route.AbortAsync();
        });

        // A page added while running that names an icon no one knows: the rail draws the neutral icon for it.
        _ = await Shells.RunAsync(sample, "sample.page.add", "{\"id\":\"counter-2\",\"title\":\"Second counter\",\"icon\":\"sample.unknown\"}");
        await Page.SetViewportSizeAsync(1440, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator pluginEntry = Shells.Entry(Page, "sample-plugin");
        await Assertions.Expect(pluginEntry).ToBeVisibleAsync(new() { Timeout = 10_000 });
        string pluginStrokes = await pluginEntry.EvaluateAsync<string>(_StrokesScript);
        string unknownStrokes = await Shells.Entry(Page, "counter-2").EvaluateAsync<string>(_StrokesScript);
        using JsonDocument pages = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.pages"));
        string[] otherIcons = [.. pages.RootElement.GetProperty("pages").EnumerateArray()
            .Where(static row => row.GetProperty("id").GetString() != "sample-plugin")
            .Select(static row => row.GetProperty("icon").GetString()!)];

        // The Gallery's catalog: every icon at first, then the ones whose name holds "plug".
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"gallery\"}");
        await Shells.ExpectShownAsync(Page, "gallery");
        ILocator card = Page.Locator("[data-test=icon-catalog-card]");
        ILocator count = card.Locator("[data-test=icon-count]");
        ILocator list = card.Locator("[data-test=icon-list] .ni-list");
        await card.ScrollIntoViewIfNeededAsync();
        string allText = await count.InnerTextAsync();
        string allRows = await list.GetAttributeAsync("data-count") ?? string.Empty;
        string[] matching = [.. Icons.Names.Where(static name => name.Contains("plug", StringComparison.Ordinal))];
        await card.Locator("[data-test=icon-search]").FillAsync("plug");
        await Assertions.Expect(count).ToHaveTextAsync(Invariant($"{matching.Length} icons"));
        await Assertions.Expect(list).ToHaveAttributeAsync("data-count", Invariant($"{matching.Length}"));
        string[] shown = await list.Locator("[data-icon]").EvaluateAllAsync<string[]>("all => all.map(e => e.dataset.icon)");
        IReadOnlyList<string> names = await list.Locator("[data-icon] [data-test=icon-name]").AllInnerTextsAsync();
        string plugStrokes = await list.Locator("[data-icon='plug']").EvaluateAsync<string>(_StrokesScript);

        // Copy name of the row plug puts exactly its name on the clipboard.
        await PageClipboard.WriteAsync(Page, string.Empty);
        await list.Locator(".ni-list-row", new() { Has = Page.Locator("[data-icon='plug']") }).Locator("[data-test=icon-copy]").ClickAsync();
        string copied = await PageClipboard.WaitForTextAsync(Page);

        await Assert.That(pluginStrokes).IsEqualTo(_Strokes("plug"));
        await Assert.That(otherIcons).DoesNotContain("plug");
        await Assert.That(unknownStrokes).IsEqualTo(_Strokes(Icons.File));
        await Assert.That(allText).IsEqualTo(Invariant($"{Icons.Names.Length:N0} icons"));
        await Assert.That(allRows).IsEqualTo(Invariant($"{Icons.Names.Length}"));
        await Assert.That(matching).Contains("plug");
        await Assert.That(shown).IsNotEmpty();
        await Assert.That(shown.All(static name => name.Contains("plug", StringComparison.Ordinal))).IsTrue().Because(string
            .Join(", ", shown));
        await Assert.That(names).IsEquivalentTo(shown, CollectionOrdering.Matching);
        await Assert.That(plugStrokes).IsEqualTo(_Strokes("plug"));
        await Assert.That(copied).IsEqualTo("plug");
        await Assert.That(foreign).IsEmpty();
    }
}
