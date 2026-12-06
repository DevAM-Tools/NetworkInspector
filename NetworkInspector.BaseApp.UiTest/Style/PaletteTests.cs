// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Style;

/// <summary>The data palette in the browser: the Gallery lists it with names, a widget, the sample's own page mark, and
/// the instance
/// badge take the same palette color in both themes, and a stored widget color outside the palette shows no color with
/// one Warning.</summary>
[Category("Slow")] // Slow by design: a browser with one or two windows and an in-process sample per test.
public sealed class PaletteTests : JourneyTest
{
    /// <summary>Widget A of the sample's default dashboard.</summary>
    private const long _A = NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys.A;

    /// <summary>Widget B of the sample's default dashboard.</summary>
    private const long _B = NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys.B;

    [Test, Property("Card", "TEST-UI-PALETTE")]
    public async Task WidgetAndPageMarkShareColorThreeInBothThemes()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);

        // The Gallery lists the palette: at least ten swatches, each with its name.
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "gallery").AbsoluteUri);
        ILocator listed = Page.Locator("[data-test=palette-card] [data-test=palette-color]");
        await Assertions.Expect(listed.First).ToBeVisibleAsync();
        string[] names = [.. await Page.Locator("[data-test=palette-card] [data-test=palette-name]").AllInnerTextsAsync()];
        int swatches = await Page.Locator("[data-test=palette-card] .ni-widget-swatch").CountAsync();

        // The user picks palette color 3 for widget A in its header palette, which offers the whole palette by name.
        await NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys.OpenAsync(Page, sample);
        ILocator frame = NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys.Frame(Page, _A);
        await frame.Locator("[data-test=widget-color]").ClickAsync();
        ILocator palette = Page.Locator(Invariant($"[data-popover='widget-color-{_A}']"));
        string[] offered = [.. await palette.Locator("[data-color]:not([data-color='none'])").EvaluateAllAsync<string[]>(
            "all => all.map(e => e.getAttribute('aria-label'))")];
        await palette.Locator("[data-color='3']").ClickAsync();
        await Assertions.Expect(frame).ToHaveClassAsync(new Regex(@"\bni-widget-c3\b"));

        // The sample gives counter instance 1 palette color 3 too.
        _ = await Shells.RunAsync(sample, "instances.setColor", "{\"target\":\"counter:1\",\"color\":3}");

        // Dark: the widget edge, the sample page's mark (from --data-3), and the instance badge on the Settings tab of
        // counter 1. The
        // shown page is shared by the windows of a run, so one window reads them page by page. Every read waits with
        // ToHaveCSSAsync
        // for its value first: under load a page may render again after a change, and a read before that render would
        // be stale.
        NetworkInspector.BaseApp.Styling.PaletteColor three = NetworkInspector.BaseApp.Styling.PaletteColors.All[2];
        string darkEdge = await _ColorAsync(frame, "border-top-color", three.Dark);
        await _OpenCounterAsync(sample);
        string darkMark = await _ColorAsync(_Mark(Page), "background-color", three.Dark);
        await _OpenSettingsAsync(sample);
        string darkBadge = await _ColorAsync(_Badge(Page), "background-color", three.Dark);

        // Switch to light: all three follow, to the light value of color 3, each read after it shows that value.
        _ = await Shells.RunAsync(sample, "ui.theme.set", "{\"value\":\"light\"}");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", "light");
        string lightBadge = await _ColorAsync(_Badge(Page), "background-color", three.Light);
        await _OpenCounterAsync(sample);
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", "light");
        string lightMark = await _ColorAsync(_Mark(Page), "background-color", three.Light);
        await NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys.OpenAsync(Page, sample);
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", "light");
        string lightEdge = await _ColorAsync(frame, "border-top-color", three.Light);

        await Assert.That(names.Length).IsGreaterThanOrEqualTo(10);
        await Assert.That(swatches).IsEqualTo(names.Length);
        await Assert.That(names.All(static name => name.Trim().Length > 0)).IsTrue();
        await Assert.That(offered).IsEquivalentTo(
            ["Blue", "Green", "Yellow", "Orange", "Red", "Purple", "Teal", "Gray", "Pink", "Olive"], CollectionOrdering.Matching);
        await Assert.That(darkEdge).IsEqualTo(_Rgb(three.Dark)).Because("the dark widget edge");
        await Assert.That(darkMark).IsEqualTo(darkEdge).Because("the dark page mark");
        await Assert.That(darkBadge).IsEqualTo(darkEdge).Because("the dark instance badge");
        await Assert.That(lightEdge).IsEqualTo(_Rgb(three.Light)).Because("the light widget edge");
        await Assert.That(lightMark).IsEqualTo(lightEdge).Because("the light page mark");
        await Assert.That(lightBadge).IsEqualTo(lightEdge).Because("the light instance badge");
    }

    [Test, Property("Card", "TEST-UI-PALETTE")]
    public async Task StoredColorElevenShowsNoColorWithOneWarning()
    {
        // A run with a color stored for A, then the stored value set to 11 while the run is stopped (a palette of ten).
        await using UiSample first = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(first, "widget.setColor", Invariant($"{{\"widget\":{_A},\"color\":3}}"));
        string folder = first.SettingsPath;
        _ = await first.StopAsync();
        _SetStoredColor(folder, _A, 11);

        await using UiSample second = await UiSample.StartInAsync(folder);
        await second.AcceptLicensesAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys.OpenAsync(Page, second);
        ILocator frameA = NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys.Frame(Page, _A);
        ILocator frameB = NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys.Frame(Page, _B);
        string classes = await frameA.GetAttributeAsync("class") ?? string.Empty;
        string edgeOfA = await _EdgeAsync(frameA);
        string edgeOfB = await _EdgeAsync(frameB);
        int warnings = (await Shells.MessagesAsync(second)).Count(static message =>
            string.Equals(message.Type, "warning", StringComparison.OrdinalIgnoreCase)
            && message.Text == "Widget 1: stored color 11 is not in the palette; shown without color.");

        await Assert.That(Regex.IsMatch(classes, @"\bni-widget-c\d+\b")).IsFalse();
        await Assert.That(edgeOfA).IsEqualTo(edgeOfB);
        await Assert.That(warnings).IsEqualTo(1);
    }

    [Test, Property("Card", "TEST-UI-PALETTE-MUTED")]
    public async Task GalleryListsEveryColorWithItsNumbersAndReadsAllMuted()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "gallery").AbsoluteUri);
        ILocator card = Page.Locator("[data-test=palette-card]");
        await Assertions.Expect(card.Locator("[data-test=palette-color]").First).ToBeVisibleAsync();

        // Each listed color: its number, its spread, and its contrast to the dark panel with two decimals.
        string[] listed = await card.Locator("[data-test=palette-color]").EvaluateAllAsync<string[]>(
            "all => all.map(e => [e.dataset.color, e.querySelector('[data-test=palette-spread]')?.textContent.trim() ?? '', "
            + "e.querySelector('[data-test=palette-contrast]')?.textContent.trim() ?? ''].join(' '))");
        string verdict = (await card.Locator("[data-test=palette-verdict]").InnerTextAsync()).Trim();

        _ = NetworkInspector.BaseApp.Styling.ColorMath.TryParseHex(NetworkInspector.BaseApp.Styling.PaletteColors
            .DarkPanel,
            out (byte R, byte G, byte B) panel);
        string[] expected = [.. NetworkInspector.BaseApp.Styling.PaletteColors.All.Select(color =>
        {
            _ = NetworkInspector.BaseApp.Styling.ColorMath.TryParseHex(color.Dark, out (byte R, byte G, byte B) dark);
            int spread = NetworkInspector.BaseApp.Styling.ColorMath.ChannelSpread(dark);
            double contrast = NetworkInspector.BaseApp.Styling.ColorMath.Contrast(dark, panel);
            return Invariant($"{color.Number} {spread} {contrast:F2}");
        })];

        await Assert.That(listed).IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(verdict).IsEqualTo("all muted");
    }

    /// <summary>Code test of the last palette color: the frame class, the header swatch, and the edge of color 10
    /// (olive).</summary>
    [Test]
    public async Task LastPaletteColorMarksTheFrameAndTheHeaderSwatch()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys.OpenAsync(Page, sample);
        ILocator frame = NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys.Frame(Page, _A);

        await frame.Locator("[data-test=widget-color]").ClickAsync();
        await Page.Locator(Invariant($"[data-popover='widget-color-{_A}'] [data-color='10']")).ClickAsync();
        await Assertions.Expect(frame).ToHaveClassAsync(new Regex(@"\bni-widget-c10\b"));
        string swatch = await frame.Locator("[data-test=widget-color] .ni-widget-swatch").GetAttributeAsync("class") ?? string.Empty;
        string edge = await _EdgeAsync(frame);

        await Assert.That(Regex.IsMatch(swatch, @"\bni-swatch-c10\b")).IsTrue();
        await Assert.That(edge).IsEqualTo(_Rgb(NetworkInspector.BaseApp.Styling.PaletteColors.All[9].Dark));
    }

    #region Helpers

    /// <summary>The computed top edge color of a widget frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The CSS color, for example <c>rgb(214, 192, 106)</c>.</returns>
    private static Task<string> _EdgeAsync(ILocator frame) => frame.EvaluateAsync<string>("e => getComputedStyle(e).borderTopColor");

    /// <summary>Opens the sample's Counter page in the window.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    private async Task _OpenCounterAsync(UiSample sample)
    {
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "counter").AbsoluteUri);
        await _Mark(Page).WaitForAsync();
    }

    /// <summary>Opens the Settings page in the window.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    private async Task _OpenSettingsAsync(UiSample sample)
    {
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings").AbsoluteUri);
        await _Badge(Page).WaitForAsync();
    }

    /// <summary>The value mark of the sample's Counter page.</summary>
    /// <param name="page">The window.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Mark(IPage page) => page.Locator("[data-test=counter-mark]");

    /// <summary>The pill of the instance badge on the Settings tab of counter 1.</summary>
    /// <param name="page">The window.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Badge(IPage page) => page.Locator(".ni-tab[data-scope='counter:1'] [data-test=instance-badge] .ni-badge-instance-id");

    /// <summary>Waits until a color property of an element computes to a palette value, then reads it from the element
    /// in the
    /// document.</summary>
    /// <param name="element">The element.</param>
    /// <param name="property">The CSS property, for example <c>border-top-color</c>.</param>
    /// <param name="hex">The <c>#rrggbb</c> value it must reach.</param>
    /// <returns>The computed value read after the wait (the assertions compare it).</returns>
    /// <remarks>Under load a page may render again right after the wait and replace the element; a read of the replaced
    /// element
    /// (no longer in the document) computes to an empty text. The read therefore reports a replaced element as null,
    /// and the wait
    /// and the read repeat on the new element, at most ten times; the value the assertions get is always a read of a
    /// connected
    /// element.</remarks>
    private static async Task<string> _ColorAsync(ILocator element, string property, string hex)
    {
        for (int attempt = 1; ; attempt++)
        {
            await Assertions.Expect(element).ToHaveCSSAsync(property, _Rgb(hex));
            string? value = await element.EvaluateAsync<string?>("(e, p) => e.isConnected ? getComputedStyle(e).getPropertyValue(p) : null", property);
            if (value is not null || attempt == 10)
            {
                return value
                    ?? string.Empty;
            }
        }
    }

    /// <summary>The computed-style form of a hex color.</summary>
    /// <param name="hex">The <c>#rrggbb</c> value.</param>
    /// <returns>The <c>rgb(r, g, b)</c> text a browser reports.</returns>
    private static string _Rgb(string hex)
    {
        bool parsed = NetworkInspector.BaseApp.Styling.ColorMath.TryParseHex(hex, out (byte R, byte G, byte B) color);
        return parsed
            ? Invariant($"rgb({color.R}, {color.G}, {color.B})")
            : throw new InvalidOperationException(Invariant($"The palette value {hex} is no hex color."));
    }

    /// <summary>Writes a color value into a widget's entry of the stored UI state file (the run is stopped).</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="widget">The widget.</param>
    /// <param name="color">The value to store.</param>
    private static void _SetStoredColor(string folder, long widget, int color)
    {
        string path = Path.Combine(folder, "ui-state.json");
        System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(
            path))!; // The run wrote a valid file.
        foreach (System.Text.Json.Nodes.JsonNode? entry in root["dashboard"]!.AsArray())
        {
            if (entry is not null && (long)entry["widget"]! == widget)
            {
                entry["color"] = color;
            }
        }

        File.WriteAllText(path, root.ToJsonString());
    }

    #endregion
}
