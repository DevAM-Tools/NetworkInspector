// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The layout bands follow the UI scale: a window lays out for its width divided by the scale it shows, and a
/// window too
/// narrow for the chosen scale shows the largest step that keeps 320 layout px and says so on the Settings
/// page.</summary>
/// <remarks>
/// Host effect: Contained (headless browser, in-process samples with their own settings folders).
/// Sync: <c>html[data-band]</c>
/// and the scale cap of NetworkInspector.BaseApp/wwwroot/shell.js (<c>applyScale</c>, <c>shownScale</c>), the window
/// container
/// <c>ni-window</c> of Styles/foundation.css, and <c>[data-scale-note]</c> of
/// Components/Shared/SettingEditor.razor.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and walks over the base pages.
public sealed class ScaleBandsTests : JourneyTest
{
    /// <summary>The font size of html at a percent, as the style attribute carries it.</summary>
    /// <param name="percent">The scale in percent.</param>
    /// <returns>The pattern.</returns>
    private static Regex _FontSize(int percent) => new(Invariant($@"font-size:\s*{percent}%"));

    /// <summary>The base pages on which <see cref="Pages.BasePages.ScrollsSidewaysAsync"/> finds a sideways
    /// scroll.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="page">The window that walks the pages.</param>
    /// <returns>The page ids that scroll sideways.</returns>
    private static async Task<List<string>> _SidewaysOnBasePagesAsync(UiSample sample, IPage page)
    {
        List<string> findings = [];
        foreach (string id in Pages.BasePages.Ids)
        {
            await Pages.BasePages.ShowAsync(sample, page, id);
            if (await Pages.BasePages.ScrollsSidewaysAsync(page))
            {
                findings.Add(id);
            }
        }

        return findings;
    }

    [Test, Property("Card", "TEST-UI-SCALE-BANDS")]
    public async Task BandsFollowTheScaleWithoutReload()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 800);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Page.EvaluateAsync("() => window.__niMarker = 1");
        IPage other = await Context.NewPageAsync();
        await other.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(other, sample.Root.AbsoluteUri);

        // 1280 × 800 at 200 %: the room of a 640 px phone, so the phone app-menu button and no rail.
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":200}");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("style", _FontSize(200));
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-band", "phone");
        await Assertions.Expect(Page.Locator(".ni-rail")).ToBeHiddenAsync();
        await Assertions.Expect(Shells.AppMenuButton(Page)).ToBeVisibleAsync();
        bool buttonInRail = await Page.Locator(".ni-rail [data-test=app-menu]").IsVisibleAsync();
        float buttonLeft = (await Shells.AppMenuButton(Page).BoundingBoxAsync())!.X;
        List<string> sideways = await _SidewaysOnBasePagesAsync(sample, Page);
        await ShotAsync(Page, "scale-bands-1280-200");

        // 1920 × 1080 at 150 %: 1280 layout px, the notebook band with the rail.
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":150}");
        await Assertions.Expect(Shells.Html(other)).ToHaveAttributeAsync("style", _FontSize(150));
        await Assertions.Expect(Shells.Html(other)).ToHaveAttributeAsync("data-band", "notebook");
        await Assertions.Expect(other.Locator(".ni-rail")).ToBeVisibleAsync();

        // Back at 100 % the 1280 px window shows its tablet or notebook layout again, in the same document.
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":100}");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-band", new Regex("^(tablet|notebook)$"));
        await Assertions.Expect(Page.Locator(".ni-rail")).ToBeVisibleAsync();
        int marker = await Page.EvaluateAsync<int>("() => window.__niMarker || 0");

        await Assert.That(buttonInRail).IsFalse();
        await Assert.That(buttonLeft).IsLessThan(1280f / 4);
        await Assert.That(sideways).IsEmpty();
        await Assert.That(marker).IsEqualTo(1);
    }

    [Test, Property("Card", "TEST-UI-SCALE-BANDS-CAP")]
    public async Task NarrowWindowCapsTheShownScaleAndSaysSo()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":200}");

        // A 390 px phone with the profile at 200 %: 390 ÷ 320 = 1.22, so it shows 120 % and its Settings row says why.
        await Page.SetViewportSizeAsync(390, 844);
        await NetworkInspector.BaseApp.UiTest.Settings.SettingsJourneys.OpenAsync(Page, sample, "profile", "scale");
        ILocator row = NetworkInspector.BaseApp.UiTest.Settings.SettingsJourneys.Row(Page, "ui.scale");
        await Assertions.Expect(row.Locator("[data-scale-note]")).ToHaveTextAsync("This window shows 120 % because it is too narrow for 200 %.");
        await Assertions.Expect(row.Locator("[data-scale-note]")).ToBeVisibleAsync();
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("style", _FontSize(120));
        string shownChoice = await row.Locator("select").InputValueAsync();
        JsonElement stored = await NetworkInspector.BaseApp.UiTest.Settings.SettingsJourneys.ReadRowAsync(sample, "profile",
            "ui.scale");
        await ShotAsync(Page, "scale-bands-390-note");
        List<string> sideways = await _SidewaysOnBasePagesAsync(sample, Page);

        // The cap belongs to the narrow window: a 1920 × 1080 window shows the chosen 200 %, a 320 × 568 window 100 %.
        IPage wide = await Context.NewPageAsync();
        await wide.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(wide, sample.Root.AbsoluteUri);
        await Assertions.Expect(Shells.Html(wide)).ToHaveAttributeAsync("style", _FontSize(200));
        IPage floor = await Context.NewPageAsync();
        await floor.SetViewportSizeAsync(320, 568);
        await OpenInteractiveAsync(floor, sample.Root.AbsoluteUri);
        await Assertions.Expect(Shells.Html(floor)).ToHaveAttributeAsync("style", _FontSize(100));
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("style", _FontSize(120));

        await Assert.That(shownChoice).IsEqualTo("200 %");
        await Assert.That(stored.GetProperty("valueText").GetString()).IsEqualTo("200 %");
        await Assert.That(sideways).IsEmpty();
    }

    [Test]
    public async Task ShownScaleFloorsAt90BandsFollowTheWidthAndTheNoteFollowsResize()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(300, 568);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // At the chosen 100 %: below 320 px the window shows 90 % (the smallest step), also far below 288 px; from 320
        // px 100 %.
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("style", _FontSize(90));
        await Page.SetViewportSizeAsync(200, 400);
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("style", _FontSize(90));
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-band", "phone");

        // Each band start at 100 %, and the last width below the tablet band.
        foreach ((int width, string band) in new[] { (743, "phone"), (744, "tablet"), (1280, "notebook"), (1920, "desktop"), (2560, "ultrawide") })
        {
            await Page.SetViewportSizeAsync(width, 900);
            await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("style", _FontSize(100));
            await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-band", band);
        }

        // The note is hidden while the window shows the chosen scale, appears on a resize that caps it, and hides
        // again.
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":200}");
        await Page.SetViewportSizeAsync(1920, 1080);
        await NetworkInspector.BaseApp.UiTest.Settings.SettingsJourneys.OpenAsync(Page, sample, "profile", "scale");
        ILocator note = NetworkInspector.BaseApp.UiTest.Settings.SettingsJourneys.Row(Page, "ui.scale").Locator("[data-scale-note]");
        await Assertions.Expect(note).ToHaveCountAsync(1);
        await Assertions.Expect(note).ToBeHiddenAsync();
        await Page.SetViewportSizeAsync(500, 844);
        await Assertions.Expect(note).ToHaveTextAsync("This window shows 150 % because it is too narrow for 200 %.");
        await Page.SetViewportSizeAsync(1920, 1080);
        await Assertions.Expect(note).ToBeHiddenAsync();
        int otherNotes = await Page.Locator("[data-scale-note]").CountAsync();

        await Assert.That(otherNotes).IsEqualTo(1);
    }

    [Test]
    public async Task LeavingThePhoneBandClosesTheDrawerAndRemeasuresTheDashboard()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 800);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"dashboard\"}");
        await Shells.ExpectShownAsync(Page, "dashboard");
        ILocator dashboard = Page.Locator("[data-test=dashboard-page]");
        await Assertions.Expect(dashboard).ToHaveAttributeAsync("data-phone", "false");

        // 200 % makes the 1280 px window a phone: the dashboard measures again and shows one widget; the drawer opens.
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":200}");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-band", "phone");
        await Assertions.Expect(dashboard).ToHaveAttributeAsync("data-phone", "true");
        await Shells.AppMenuButton(Page).ClickAsync();
        await Assertions.Expect(Page.Locator("[data-test=drawer]")).ToBeVisibleAsync();

        // Back at 100 % the window leaves the phone band: the drawer closes and the dashboard shows its columns again.
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":100}");
        await Assertions.Expect(Page.Locator("[data-test=drawer]")).ToHaveCountAsync(0);
        await Assertions.Expect(dashboard).ToHaveAttributeAsync("data-phone", "false");
    }
}
