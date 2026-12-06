// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using CoreComposition = NetworkInspector.BaseApp.Core.CoreComposition;
using DashboardJourneys = NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys;
using PopupAnswer = NetworkInspector.BaseApp.Core.Ui.PopupAnswer;
using PopupId = NetworkInspector.BaseApp.Core.Ui.PopupId;

namespace NetworkInspector.BaseApp.UiTest.Popups;

/// <summary>One open popup as <c>ui.state</c> lists it.</summary>
/// <param name="Id">The popup id.</param>
/// <param name="Type">The popup type.</param>
/// <param name="Page">The page it belongs to, or null for an application-wide gate.</param>
internal sealed record ListedPopup(long Id, string Type, string? Page);

/// <summary>Page popups: the page each popup belongs to, the default page of an open without one, and the cancel of a
/// removed
/// page's popups.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class PagePopupTests : JourneyTest
{
    #region Popups without a page

    [Test, Property("Card", "TEST-POPUP-PAGE-SCOPE-AGENT")]
    public async Task PopupWithoutPageOpensOnTheStartPage()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "messages").AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "messages");

        // The agent opens one popup without a page and one on counter; the window shows Messages.
        using JsonDocument first = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.popup.open",
            "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Alpha\"}}"));
        using JsonDocument second = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.popup.open",
            "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Beta\"},\"page\":\"counter\"}"));
        long firstId = first.RootElement.GetProperty("id").GetInt64();
        long secondId = second.RootElement.GetProperty("id").GetInt64();
        IReadOnlyList<ListedPopup> agents = await PopupsAsync(sample);

        // The person on Messages opens the New counter form from the app menu: it belongs to the page that window
        // shows.
        await Shells.PickAppMenuAsync(Page, "app/sample", "app/sample/new counter");
        await Assertions.Expect(Page.Locator("[data-popup-type='sample.counter.new']")).ToBeVisibleAsync();
        IReadOnlyList<ListedPopup> all = await PopupsAsync(sample);

        await Assert.That(agents.Single(popup => popup.Id == firstId).Page).IsEqualTo("counter");
        await Assert.That(agents.Single(popup => popup.Id == secondId).Page).IsEqualTo("counter");
        await Assert.That(all.Single(static popup => popup.Type == "sample.counter.new").Page).IsEqualTo("messages");
    }

    #endregion

    #region Removed page

    [Test, Property("Card", "TEST-POPUP-PAGE-REMOVED")]
    public async Task RemovedPageCancelsItsPopups()
    {
        TaskCompletionSource<CoreComposition> composed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using UiSample sample = await UiSample.StartAsync(builder => builder.Core.Composed += composition =>
            composed.TrySetResult(composition));
        await sample.AcceptLicensesAsync();
        CoreComposition core = await composed.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await Page.SetViewportSizeAsync(1280, 900);
        _ = await Shells.RunAsync(sample, "sample.page.add", "{\"id\":\"counter-2\",\"title\":\"Counter 2\"}");
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "counter-2").AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "counter-2");

        // The person opens the rename popup on counter-2; the opener waits for its result.
        await Page.Locator("[data-test=open-rename]").ClickAsync();
        ILocator rename = Page.Locator("[data-popup-type='sample.rename']");
        await Assertions.Expect(rename).ToBeVisibleAsync();
        long id = long.Parse((await rename.GetAttributeAsync("data-popup-id"))!, CultureInfo.InvariantCulture);
        Task<PopupAnswer> opener = core.Popups.WaitAsync(new PopupId(id), CancellationToken.None);

        // The sample removes the page.
        _ = await Shells.RunAsync(sample, "sample.page.remove", "{\"id\":\"counter-2\"}");
        PopupAnswer answer = await opener.WaitAsync(TimeSpan.FromSeconds(30));
        await Shells.ExpectShownAsync(Page, "counter");
        await Assertions.Expect(Page.Locator(".ni-notice", new() { HasText = "Page Counter 2 was removed" })).ToBeVisibleAsync();
        await Assertions.Expect(rename).ToHaveCountAsync(0);
        IReadOnlyList<ListedPopup> left = await PopupsAsync(sample);

        await Assert.That(answer.Answered).IsFalse();
        await Assert.That(answer.Id.Value).IsEqualTo(id);
        await Assert.That(left.Where(static popup => popup.Page == "counter-2")).IsEmpty();
    }

    #endregion

    #region Coverage

    [Test, Property("Card", "TEST-POPUP-PAGE-SCOPE")]
    public async Task CoversThePageOnlyAndWaitsOnItsPage()
    {
        // The import starts in a folder of the test run, never in a folder of the person.
        DirectoryInfo start = TestRunTemp.CreateFolder("ni-page-scope-");
        await File.WriteAllTextAsync(Path.Combine(start.FullName, "a.json"), "{}");
        await using UiSample sample = await UiSample.StartAsync(
            builder => builder.Services.AddSingleton(new Sample.Application.Popups.SampleImportStart(start.FullName)));
        await sample.AcceptLicensesAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "counter").AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "counter");

        // The import's file browser on Counter: inside the page area; the rail, the app-menu button, and the status bar
        // stay on top.
        await Page.Locator("[data-test=open-import]").ClickAsync();
        ILocator browser = Page.Locator("[data-popup-type='base.fileBrowser']");
        await Assertions.Expect(browser.Locator("[data-test=file-list]")).ToBeVisibleAsync();
        string folder = await browser.Locator("[data-test=file-path]").InputValueAsync();
        LocatorBoundingBoxResult box = (await browser.BoundingBoxAsync())!; // Visible: waited above.
        (double Left, double Top, double Right, double Bottom) area = await PageAreaAsync(Page);
        bool railOnTop = await _HitInsideAsync(Page.Locator(".ni-rail"));
        bool menuOnTop = await _HitInsideAsync(Shells.AppMenuButton(Page));
        bool statusOnTop = await _HitInsideAsync(Page.Locator(".ni-statusbar"));
        await ShotAsync(Page, "popup-1920-file-browser-page-only");

        // Messages through the rail: the popup waits on Counter, Messages is operable.
        await Shells.Entry(Page, "messages").ClickAsync();
        await Shells.ExpectShownAsync(Page, "messages");
        await Assertions.Expect(browser).ToBeHiddenAsync();
        bool messagesInert = await Page.Locator(".ni-page-area").EvaluateAsync<bool>("e => e.inert || !!e.closest('[inert]')");
        bool messagesOnTop = await _HitInsideAsync(Page.Locator(".ni-page-area"));

        // Back on Counter: the same file browser in the same folder.
        await Shells.Entry(Page, "counter").ClickAsync();
        await Shells.ExpectShownAsync(Page, "counter");
        await Assertions.Expect(browser.Locator("[data-test=file-list]")).ToBeVisibleAsync();
        string back = await browser.Locator("[data-test=file-path]").InputValueAsync();

        // At 390 px the app-menu button stays on top of the file browser and opens the drawer.
        await Page.SetViewportSizeAsync(390, 844);
        await Assertions.Expect(Shells.AppMenuButton(Page)).ToBeVisibleAsync();
        bool phoneMenuOnTop = await _HitInsideAsync(Shells.AppMenuButton(Page));
        await Shells.AppMenuButton(Page).ClickAsync();
        await Assertions.Expect(Page.Locator("[data-test=drawer]")).ToBeVisibleAsync();
        await ShotAsync(Page, "popup-390-drawer-over-file-browser");

        await Assert.That((double)box.X).IsGreaterThanOrEqualTo(area.Left - 1);
        await Assert.That((double)box.Y).IsGreaterThanOrEqualTo(area.Top - 1);
        await Assert.That((double)(box.X + box.Width)).IsLessThanOrEqualTo(area.Right + 1);
        await Assert.That((double)(box.Y + box.Height)).IsLessThanOrEqualTo(area.Bottom + 1);
        await Assert.That(railOnTop).IsTrue();
        await Assert.That(menuOnTop).IsTrue();
        await Assert.That(statusOnTop).IsTrue();
        await Assert.That(messagesInert).IsFalse();
        await Assert.That(messagesOnTop).IsTrue();
        await Assert.That(back).IsEqualTo(folder);
        await Assert.That(phoneMenuOnTop).IsTrue();
    }

    #endregion

    #region Focus on another page

    [Test]
    public async Task HiddenPagePopupLeavesTabToTheShownPageAndTrapsAgainOnReturn()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "counter").AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "counter");
        _ = await Shells.RunAsync(sample, "ui.popup.open", "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Alpha\"},\"page\":\"counter\"}");
        ILocator name = Page.Locator("[data-test=rename-name]");
        await Assertions.Expect(name).ToBeFocusedAsync();

        // On Messages the hidden popup holds no trap: Tab moves on from the rail entry. The release is a script call
        // after the
        // render that hid the frame, so a few bounded tries wait for it; a trap that stays makes every try fail.
        ILocator messages = Shells.Entry(Page, "messages");
        await messages.ClickAsync();
        await Shells.ExpectShownAsync(Page, "messages");
        await Assertions.Expect(Page.Locator("[data-popup-type='sample.rename']")).ToBeHiddenAsync();
        bool moved = false;
        for (int attempt = 0; attempt < 20 && !moved; attempt++)
        {
            await messages.FocusAsync();
            await Page.Keyboard.PressAsync("Tab");
            moved = await messages.EvaluateAsync<bool>("e => document.activeElement !== e && document.activeElement !== document.body");
        }

        // Back on Counter the popup traps again and takes the focus.
        await Shells.Entry(Page, "counter").ClickAsync();
        await Shells.ExpectShownAsync(Page, "counter");
        await Assertions.Expect(name).ToBeFocusedAsync();
        await Assertions.Expect(name).ToHaveValueAsync("Alpha");

        await Assert.That(moved).IsTrue();
    }

    #endregion

    #region Detached window

    [Test]
    public async Task DetachedWindowShowsTheCloseQuestionButNoPagePopup()
    {
        LayerProbe probe = new();
        await using UiSample sample = await UiSample.StartAsync(probe.Register);
        await sample.AcceptLicensesAsync();
        IReadOnlyList<(long Id, string Type, double Share, string State)> widgets = await DashboardJourneys.ReadAsync(
            sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, Invariant($"detached/{widgets[0].Id}")).AbsoluteUri);

        // A page popup of the start page and the close question are open; the detached window shows no page.
        _ = await Shells.RunAsync(sample, "ui.popup.open", "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Alpha\"},\"page\":\"counter\"}");
        long question = probe.AskToClose();
        await Assertions.Expect(Page.Locator(Invariant($".ni-window-popups [data-popup-id='{question}']"))).ToBeVisibleAsync();
        int pagePopups = await Page.Locator("[data-popup-type='sample.rename']").CountAsync();
        IReadOnlyList<ListedPopup> listed = await PopupsAsync(sample);

        await Assert.That(pagePopups).IsEqualTo(0);
        await Assert.That(listed.Single(popup => popup.Id == question).Page).IsNull();
    }

    #endregion

    #region Card

    [Test, Property("Card", "TEST-POPUP-CARD")]
    public async Task ShortDialogIsACardFrom744()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);

        // The person chooses Reset layout on the Dashboard: the confirmation opens; each band is measured with the same
        // confirm open.
        await Page.Locator("[data-tool=dash-menu]").ClickAsync();
        await Page.Locator("[data-test=dash-reset]").ClickAsync();
        ILocator confirm = Page.Locator("[data-popup-type='base.confirm']");
        await Assertions.Expect(confirm).ToBeVisibleAsync();
        List<string> problems = [];
        foreach ((int width, int height, bool card) in ((int, int, bool)[])[(744, 900, true), (1920, 1080, true), (743,
            900, false), (390, 844, false)])
        {
            await Page.SetViewportSizeAsync(width, height);
            await Assertions.Expect(confirm).ToBeVisibleAsync();
            LocatorBoundingBoxResult box = (await confirm.BoundingBoxAsync())!; // Visible: waited above.
            (double Left, double Top, double Right, double Bottom) area = await PageAreaAsync(Page);
            double leftGap = box.X - area.Left;
            double rightGap = area.Right - (box.X + box.Width);
            string at = Invariant($"{width} × {height}: box {box.X:0.#},{box.Y:0.#} {box.Width:0.#}×{box.Height:0.#}, ")
                + Invariant($"area {area.Left:0.#},{area.Top:0.#}–{area.Right:0.#},{area.Bottom:0.#}");
            bool ok = card
                ? box.Width < area.Right - area.Left && Math.Abs(leftGap - rightGap) <= 1 && box.Y >= area.Top - 1
                    && box.Y <= area.Bottom
                : Math.Abs(leftGap) <= 1 && Math.Abs(rightGap) <= 1 && Math.Abs(box.Y - area.Top) <= 1 && Math.Abs(box.Y
                    + box.Height - area.Bottom) <= 1;
            if (!ok)
            {
                problems.Add(at);
            }

            await ShotAsync(Page, Invariant($"popup-{width}-confirm-card"));
        }

        await Assert.That(problems).IsEmpty();
    }

    /// <summary>At 390 px the bottom line of the app-menu button's cell is the top row's bottom line, and with a page
    /// popup open the
    /// popup header's bottom line (one seam across the window's top).</summary>
    [Test]
    public async Task PhoneButtonCellLinesUpWithTopRowAndPopupHeader()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(390, 844);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "counter").AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "counter");
        ILocator cell = Page.Locator(".ni-drawer-button");
        double cellBottom = await _BottomAsync(cell);
        double topBottom = await _BottomAsync(Page.Locator(".ni-top"));

        _ = await Shells.RunAsync(sample, "ui.popup.open", "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Alpha\"},\"page\":\"counter\"}");
        ILocator header = Page.Locator(".ni-page-popups [data-popup-type='sample.rename'] .ni-popup-header");
        await Assertions.Expect(header).ToBeVisibleAsync();
        double cellWithPopup = await _BottomAsync(cell);
        double headerBottom = await _BottomAsync(header);
        await ShotAsync(Page, "popup-390-phone-cell-line");

        await Assert.That(Math.Abs(cellBottom - topBottom)).IsLessThanOrEqualTo(1).Because(Invariant(
            $"cell {cellBottom}, top row {topBottom}"));
        await Assert.That(Math.Abs(cellWithPopup - headerBottom)).IsLessThanOrEqualTo(1).Because(Invariant(
            $"cell {cellWithPopup}, header {headerBottom}"));
    }

    /// <summary>The bottom edge of an element's box.</summary>
    /// <param name="element">The element (shown).</param>
    /// <returns>The bottom in CSS pixels.</returns>
    private static async Task<double> _BottomAsync(ILocator element)
    {
        LocatorBoundingBoxResult box = (await element.BoundingBoxAsync())!; // Shown: the shell renders it at this band.
        return box.Y + box.Height;
    }

    #endregion

    #region Reads

    /// <summary>The page's area of a window: from the top of the top row to the bottom of the page area, across the
    /// page column.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The box in CSS pixels.</returns>
    internal static async Task<(double Left, double Top, double Right, double Bottom)> PageAreaAsync(IPage page)
    {
        double[] box = await page.EvaluateAsync<double[]>("""
            () => {
              const top = document.querySelector('.ni-top').getBoundingClientRect();
              const area = document.querySelector('.ni-page-area').getBoundingClientRect();
              return [area.left, top.top, area.right, area.bottom];
            }
            """);
        return (box[0], box[1], box[2], box[3]);
    }

    /// <summary>Whether the element at the center of an element is that element or inside it.</summary>
    /// <param name="element">The element.</param>
    /// <returns><see langword="true"/> when nothing lies on top of it there.</returns>
    private static Task<bool> _HitInsideAsync(ILocator element) => element.EvaluateAsync<bool>("""
        (e) => {
          const box = e.getBoundingClientRect();
          const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
          return !!hit && e.contains(hit);
        }
        """);

    /// <summary>The open popups as <c>ui.state</c> lists them (part <c>ui.popups</c>), bottom first.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The popups.</returns>
    internal static async Task<IReadOnlyList<ListedPopup>> PopupsAsync(UiSample sample)
    {
        using JsonDocument state = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.state"));
        JsonElement stack = state.RootElement.GetProperty("parts").GetProperty("ui.popups").GetProperty("value").GetProperty("stack");
        List<ListedPopup> popups = [];
        foreach (JsonElement entry in stack.EnumerateArray())
        {
            // The id is the plain number that ui.popup.answer and ui.popup.cancel take back.
            long number = entry.GetProperty("id").GetInt64();
            string? page = entry.TryGetProperty("page", out JsonElement value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
            popups.Add(new ListedPopup(number, entry.GetProperty("typeId").GetString()!,
                page)); // ui.state always names the type.
        }

        return popups;
    }

    #endregion
}
