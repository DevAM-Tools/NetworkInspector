// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using LocalText = NetworkInspector.BaseApp.Core.Texts.LocalText;

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>An application's own icon at every place: the sample's <c>sample.flask</c> on the rail entry of its Counter
/// page, on the
/// app menu entry New counter, and on the Gallery tool Count to 10, drawn inline in the text colour in the dark and the
/// light theme
/// with no request off the loopback address; a menu entry that names an icon no one added shows the neutral
/// icon.</summary>
/// <remarks>Contained: a headless browser whose context aborts every request to another host, and the in-process sample
/// with its own
/// settings folder (the test adds the entry that names <c>sample.nothing</c> through the builder seam).
/// Sync: the sample's icon and its
/// uses (samples/Sample.Application/Shell/SampleIcons.cs, SampleApplication.cs, Pages/GalleryPage.razor.cs), the node
/// keys of
/// NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs, and the neutral icon (Icons.File).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample, two themes.
public sealed class ApplicationIconsTests : JourneyTest
{
    #region Helpers

    /// <summary>The icon the sample adds.</summary>
    private const string _Flask = "sample.flask";

    /// <summary>The path data of the flask's last stroke, which no base icon draws.</summary>
    private const string _FlaskMark = "M7 15h10";

    /// <summary>The key of the menu entry New counter.</summary>
    private const string _NewCounter = "app/sample/new counter";

    /// <summary>The key of the test's menu entry that names an icon no one added.</summary>
    private const string _Nothing = "app/sample/nothing icon";

    /// <summary>
    /// For a control: <c>[aria-hidden of its icon, the path data of the icon's strokes, the paint (stroke, or fill when
    /// the
    /// stroke is none) of the first stroke, the icon's own text colour]</c>; <c>no icon</c> when the control draws
    /// none.</summary>
    private const string _DrawingScript = """
        (control) => {
          const svg = control.querySelector('svg');
          if (!svg) {
            return ['no icon', '', '', ''];
          }

          const paths = [...svg.querySelectorAll('path')];
          const first = paths.length > 0 ? getComputedStyle(paths[0]) : null;
          const paint = first === null ? '' : (first.stroke !== 'none' ? first.stroke : first.fill);
          return [svg.getAttribute('aria-hidden') ?? '', paths.map((path) => path.getAttribute('d')).join('|'), paint,
            getComputedStyle(svg).color];
        }
        """;

    /// <summary>The drawing of one control as <see cref="_DrawingScript"/> reads it.</summary>
    /// <param name="place">The place, for the failure text.</param>
    /// <param name="control">The control.</param>
    /// <returns>The place and the parts.</returns>
    private static async Task<(string Place, string[] Parts)> _DrawingAsync(string place, ILocator control) =>
        (place, await control.EvaluateAsync<string[]>(_DrawingScript));

    #endregion

    [Test, Property("Card", "TEST-UI-ICONS-APP")]
    public async Task FlaskShowsOnRailMenuAndToolInBothThemesOfflineAndUnknownShowsNeutral()
    {
        UiSample started = await UiSample.StartAsync(static builder => builder.Shell.AddMenuEntry(
            new AppMenuEntry("Sample/Nothing icon", LocalText.Fixed("Nothing icon"), "app.status", null, "Sample") { Icon = "sample.nothing" }));
        await using UiSample sample = started;
        await sample.AcceptLicensesAsync();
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
        await Page.SetViewportSizeAsync(1920, 1080);

        // Each theme: the rail entry of Counter, the menu entries New counter and Nothing icon, and the Gallery tool
        // Count to 10.
        List<(string Place, string[] Parts)> drawn = [];
        List<string> nothing = [];
        foreach (string theme in (string[])["dark", "light"])
        {
            _ = await Shells.RunAsync(sample, "ui.theme.set", Invariant($"{{\"value\":\"{theme}\"}}"));
            await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
            await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", theme);
            ILocator rail = Shells.Entry(Page, "counter");
            await Assertions.Expect(rail).ToBeVisibleAsync();
            await Assertions.Expect(rail).ToHaveAccessibleNameAsync("Counter");
            drawn.Add(await _DrawingAsync(theme + " rail", rail));

            await Shells.AppMenuButton(Page).ClickAsync();
            await Shells.AppMenuNode(Page, "app/sample").ClickAsync();
            ILocator newCounter = Shells.AppMenuNode(Page, _NewCounter);
            await Assertions.Expect(newCounter).ToBeVisibleAsync();
            await Assertions.Expect(newCounter).ToHaveAccessibleNameAsync("New counter");
            drawn.Add(await _DrawingAsync(theme + " menu", newCounter));
            ILocator unknown = Shells.AppMenuNode(Page, _Nothing);
            await Assertions.Expect(unknown).ToBeVisibleAsync();
            nothing.Add((await unknown.Locator(".ni-menu-icon").GetAttributeAsync("data-icon")) ?? "no icon");
            nothing.Add((await _DrawingAsync(theme + " nothing", unknown)).Parts[0]);
            await Page.Keyboard.PressAsync("Escape");

            _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"gallery\"}");
            await Shells.ExpectShownAsync(Page, "gallery");
            ILocator tool = Page.Locator(".ni-tool-row [data-tool='gallery-count']:visible");
            await Assertions.Expect(tool).ToBeVisibleAsync();
            await Assertions.Expect(tool).ToHaveAccessibleNameAsync("Count to 10");
            drawn.Add(await _DrawingAsync(theme + " tool", tool));
        }

        await ShotAsync(Page, "application-icons-1920-light");
        using JsonDocument pages = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.pages"));
        string? counterIcon = pages.RootElement.GetProperty("pages").EnumerateArray()
            .Single(static row => row.GetProperty("id").GetString() == "counter").GetProperty("icon").GetString();

        // The flask at each place: hidden from assistive technology, its strokes drawn in the icon's own text colour.
        foreach ((string place, string[] parts) in drawn)
        {
            await Assert.That(parts[1]).Contains(_FlaskMark).Because(place + ": " + string.Join(" · ", parts));
            await Assert.That(parts[0]).IsEqualTo("true").Because(place);
            await Assert.That(parts[2]).IsEqualTo(parts[3]).Because(place + ": the paint follows the text colour");
        }

        await Assert.That(drawn.Count).IsEqualTo(6);
        await Assert.That(foreign).IsEmpty();
        await Assert.That(counterIcon).IsEqualTo(_Flask);
        await Assert.That(nothing).IsEquivalentTo(["file", "true", "file", "true"]);
    }
}
