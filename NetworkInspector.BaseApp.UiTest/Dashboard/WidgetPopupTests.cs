// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using CoreComposition = NetworkInspector.BaseApp.Core.CoreComposition;
using PopupAnswer = NetworkInspector.BaseApp.Core.Ui.PopupAnswer;
using PopupId = NetworkInspector.BaseApp.Core.Ui.PopupId;

namespace NetworkInspector.BaseApp.UiTest.Dashboard;

/// <summary>One open widget popup as <c>ui.state</c> lists it.</summary>
/// <param name="Id">The popup id.</param>
/// <param name="Type">The popup type id.</param>
/// <param name="Widget">The widget id as decimal text, or null for a page popup or a gate.</param>
internal sealed record ListedWidgetPopup(long Id, string Type, string? Widget);

/// <summary>Widget popups: a popup that covers one widget only, its life across detach and return, and its end with the
/// widget.</summary>
/// <remarks>The sample's counter widget opens its rename widget popup (<c>sample.widgetRename</c>) from its header
/// control. While the
/// popup covers a frame from header to status line, the frame's own controls (detach, close) are covered too, so the
/// journeys detach
/// and close a covered widget by command and return it through the dashboard placeholder, which is not
/// covered.</remarks>
[Category("Slow")] // Slow by design: a browser, sometimes with two windows, and an in-process sample.
public sealed class WidgetPopupTests : JourneyTest
{
    #region Helpers

    /// <summary>The popup type id of the counter widget's rename popup.</summary>
    private const string _RenameType = "sample.widgetRename";

    /// <summary>Starts the sample with accepted licenses and hands out its composition.</summary>
    /// <param name="arguments">More start arguments.</param>
    /// <returns>The sample and its composition.</returns>
    private static async Task<(UiSample Sample, CoreComposition Core)> _StartAsync(params string[] arguments)
    {
        TaskCompletionSource<CoreComposition> composed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        UiSample sample = await UiSample.StartAsync(builder => builder.Core.Composed += composition => composed
            .TrySetResult(composition), arguments);
        await sample.AcceptLicensesAsync();
        return (sample, await composed.Task.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    /// <summary>The widget popup layer of a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Popup(ILocator frame) => frame.Locator(".ni-widget-popups");

    /// <summary>True once two polls in a row read the same boxes of a widget popup layer and its card (left edge and
    /// width of
    /// each): the layout settled. Polled on an interval, since animation frames do not run in a background
    /// tab.</summary>
    private const string _BoxesSettled = """
        (layer) => {
          const frame = document.querySelector(layer);
          const card = frame ? frame.querySelector('.ni-popup-card') : null;
          if (!card) {
            return false;
          }
          const f = frame.getBoundingClientRect();
          const c = card.getBoundingClientRect();
          const key = [f.left, f.width, c.left, c.width].join(',');
          const same = window.__niPopupBoxes === key;
          window.__niPopupBoxes = key;
          return same;
        }
        """;

    /// <summary>The open popups as <c>ui.state</c> lists them (part <c>ui.popups</c>), bottom first, with their
    /// widget.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The popups.</returns>
    internal static async Task<IReadOnlyList<ListedWidgetPopup>> PopupsAsync(ISampleRun sample)
    {
        using JsonDocument state = JsonDocument.Parse(await Shells.RunAsync(sample, "ui.state"));
        JsonElement stack = state.RootElement.GetProperty("parts").GetProperty("ui.popups").GetProperty("value").GetProperty("stack");
        List<ListedWidgetPopup> popups = [];
        foreach (JsonElement entry in stack.EnumerateArray())
        {
            // The id is the plain number that ui.popup.answer and ui.popup.cancel take back.
            long number = entry.GetProperty("id").GetInt64();
            string? widget = entry.TryGetProperty("widgetId", out JsonElement value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
            popups.Add(new ListedWidgetPopup(number, entry.GetProperty("typeId").GetString()!,
                widget)); // ui.state always names the type.
        }

        return popups;
    }

    /// <summary>What lies at the center of an element: <c>popup</c> when it is inside a widget popup layer, else the
    /// tag and classes
    /// of the element hit.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The hit.</returns>
    private static Task<string> _HitAtCenterAsync(ILocator element) => element.EvaluateAsync<string>("""
        (e) => {
          const box = e.getBoundingClientRect();
          const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
          if (!hit) { return 'nothing'; }
          return hit.closest('.ni-widget-popups') ? 'popup' : hit.tagName.toLowerCase() + '.' + [...hit.classList].join('.');
        }
        """);

    #endregion

    #region Cover one widget

    [Test, Property("Card", "TEST-POPUP-WIDGET")]
    public async Task WidgetPopupCoversOneWidgetAndAgentsAnswerIt()
    {
        (UiSample sample, _) = await _StartAsync();
        await using UiSample owned = sample;
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        ILocator a = DashboardJourneys.Frame(Page, DashboardJourneys.A);
        ILocator b = DashboardJourneys.Frame(Page, DashboardJourneys.C);

        // The person opens the rename widget popup on counter A: it covers A's frame from header to status line.
        await a.Locator("[data-tool=counter-widget-rename]:visible").ClickAsync();
        await Assertions.Expect(_Popup(a).Locator("[data-test=rename-popup]")).ToBeVisibleAsync();
        LocatorBoundingBoxResult frameBox = (await a.BoundingBoxAsync())!; // Visible: the frame shows.
        LocatorBoundingBoxResult popupBox = (await _Popup(a).BoundingBoxAsync())!; // Visible: waited for above.
        string hit = await _HitAtCenterAsync(a);
        await ShotAsync(Page, "widget-popup-1920-rename-over-a");

        // Counter B next to it still counts, and the page rail still navigates.
        await b.Locator("[data-test=counter-widget-add]").ClickAsync();
        await Assertions.Expect(b.Locator("[data-test=counter-widget-value]")).ToHaveTextAsync("Counter 101");
        await Shells.Entry(Page, "messages").ClickAsync();
        await Shells.ExpectShownAsync(Page, "messages");

        // An agent finds the popup with A's id in ui.state and answers it; A shows the new name.
        IReadOnlyList<ListedWidgetPopup> listed = await PopupsAsync(sample);
        ListedWidgetPopup ofA = listed.Single(static popup => popup.Widget == "1");
        _ = await Shells.RunAsync(sample, "ui.popup.answer", Invariant($"{{\"id\":{ofA.Id},\"button\":\"Rename\",\"values\":{{\"name\":\"Gamma\"}}}}"));
        await Shells.Entry(Page, "dashboard").ClickAsync();
        await Page.Locator(".ni-dash[data-measured='true']").WaitForAsync();
        await Assertions.Expect(a.Locator("[data-test=counter-widget-name]")).ToHaveTextAsync("Gamma");
        int left = await Page.Locator(".ni-widget-popups").CountAsync();

        await Assert.That(Math.Abs(popupBox.X - frameBox.X)).IsLessThanOrEqualTo(1);
        await Assert.That(Math.Abs(popupBox.Y - frameBox.Y)).IsLessThanOrEqualTo(1);
        await Assert.That(Math.Abs(popupBox.Width - frameBox.Width)).IsLessThanOrEqualTo(2);
        await Assert.That(Math.Abs(popupBox.Height - frameBox.Height)).IsLessThanOrEqualTo(2);
        await Assert.That(hit).IsEqualTo("popup");
        await Assert.That(listed.Count).IsEqualTo(1);
        await Assert.That(ofA.Type).IsEqualTo(_RenameType);
        await Assert.That(left).IsEqualTo(0);
    }

    /// <summary>On a phone the one shown widget is narrower than 30rem: its popup's card fills the frame and nothing
    /// scrolls sideways;
    /// on a wide frame the card is centered and at most 30rem wide.</summary>
    [Test]
    public async Task TheCardFillsANarrowFrameAndIsCenteredInAWideOne()
    {
        (UiSample sample, _) = await _StartAsync();
        await using UiSample owned = sample;
        await Page.SetViewportSizeAsync(390, 844);
        await DashboardJourneys.OpenAsync(Page, sample);
        ILocator a = DashboardJourneys.Frame(Page, DashboardJourneys.A);

        // At 390 px the counter's own controls are in its header menu.
        await a.Locator("[data-test=widget-menu]").ClickAsync();
        await a.Locator("[data-tool=counter-widget-rename]:visible").ClickAsync();
        ILocator card = _Popup(a).Locator(".ni-popup-card");
        await Assertions.Expect(card).ToBeVisibleAsync();
        LocatorBoundingBoxResult narrowCard = (await card.BoundingBoxAsync())!; // Visible: waited above.
        LocatorBoundingBoxResult narrowFrame = (await _Popup(a).BoundingBoxAsync())!; // Visible: holds the card.
        bool sideways = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth");
        await ShotAsync(Page, "widget-popup-390-rename");

        // One widget on a wide window: the frame is wider than 30rem, the card is centered in it.
        foreach (long other in (long[])[DashboardJourneys.B, DashboardJourneys.C, DashboardJourneys.D])
        {
            using JsonDocument closed = await sample.PostCommandAsync("widget.close", Invariant($"{{\"widget\":{other}}}"), "confirm=true");
            UiSample.ThrowUnlessOk(closed);
        }

        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.A);
        await Assertions.Expect(card).ToBeVisibleAsync();

        // The phone view showed A alone already, so the columns check passes before the dashboard left the phone
        // layout: wait for
        // the wide layout, then until two reads of the card's and the frame's boxes match (the frame widens over a few
        // layouts).
        await Assertions.Expect(Page.Locator(".ni-dash")).ToHaveAttributeAsync("data-phone", "false");
        _ = await Page.WaitForFunctionAsync(_BoxesSettled, Invariant($".ni-widget[data-widget-id='{DashboardJourneys.A}'] .ni-widget-popups"),
            new() { Timeout = 15_000, PollingInterval = 100 });
        LocatorBoundingBoxResult wideCard = (await card.BoundingBoxAsync())!; // Visible: waited above.
        LocatorBoundingBoxResult wideFrame = (await _Popup(a).BoundingBoxAsync())!; // Visible: holds the card.
        double rem = await Page.EvaluateAsync<double>("() => parseFloat(getComputedStyle(document.documentElement).fontSize)");

        await Assert.That(Math.Abs(narrowCard.Width - narrowFrame.Width)).IsLessThanOrEqualTo(1);
        await Assert.That(Math.Abs(narrowCard.Height - narrowFrame.Height)).IsLessThanOrEqualTo(1);
        await Assert.That(sideways).IsFalse();
        await Assert.That((double)wideCard.Width).IsLessThanOrEqualTo((30 * rem) + 1);
        await Assert.That(Math.Abs((wideCard.X - wideFrame.X) - (wideFrame.X + wideFrame.Width - (wideCard.X + wideCard
            .Width)))).IsLessThanOrEqualTo(1);
    }

    #endregion

    #region Detach, return, close

    [Test, Property("Card", "TEST-POPUP-WIDGET-LIFECYCLE")]
    public async Task WidgetPopupFollowsDetachReturnAndClose()
    {
        (UiSample sample, CoreComposition core) = await _StartAsync();
        await using UiSample owned = sample;
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        ILocator a = DashboardJourneys.Frame(Page, DashboardJourneys.A);

        // A shows its rename widget popup with the name it was opened with.
        _ = await Shells.RunAsync(sample, "ui.popup.open", "{\"type\":\"sample.widgetRename\",\"parameters\":{\"name\":\"Typed\"},\"widget\":1,\"page\":\"dashboard\"}");
        await Assertions.Expect(_Popup(a).Locator("[data-test=rename-name]")).ToHaveValueAsync("Typed");
        long id = (await PopupsAsync(sample)).Single(static popup => popup.Widget == "1").Id;
        Task<PopupAnswer> opener = core.Popups.WaitAsync(new PopupId(id), CancellationToken.None);

        // Detach (the frame's header is covered, so by command) and Show window: the window shows the popup, the
        // placeholder none.
        _ = await Shells.RunAsync(sample, "widget.detach", "{\"widget\":1}");
        IPage window = await Context.RunAndWaitForPageAsync(() => a.Locator("[data-test=widget-show-window]").ClickAsync());
        await window.Locator(".ni-detached[data-interactive='true']").WaitForAsync();
        await Assertions.Expect(window.Locator(".ni-widget-popups [data-test=rename-name]")).ToHaveValueAsync("Typed");
        int onPlaceholder = await _Popup(a).CountAsync();

        // Return through the placeholder: the popup is back on the dashboard.
        await Assertions.Expect(a.Locator("[data-test=widget-return]")).ToBeVisibleAsync();
        await a.Locator("[data-test=widget-return]").ClickAsync();
        await Assertions.Expect(a).ToHaveAttributeAsync("data-state", "shown", new() { Timeout = 15_000 });
        await Assertions.Expect(_Popup(a).Locator("[data-test=rename-popup]")).ToBeVisibleAsync();

        // Close A: its opener receives Cancel and no popup of A is left.
        using (JsonDocument closed = await sample.PostCommandAsync("widget.close", "{\"widget\":1}", "confirm=true"))
        {
            UiSample.ThrowUnlessOk(closed);
        }

        PopupAnswer answer = await opener.WaitAsync(TimeSpan.FromSeconds(30));
        IReadOnlyList<ListedWidgetPopup> after = await PopupsAsync(sample);

        await Assert.That(onPlaceholder).IsEqualTo(0);
        await Assert.That(answer.Answered).IsFalse();
        await Assert.That(after.Where(static popup => popup.Widget == "1")).IsEmpty();
    }

    #endregion

    #region Escape

    /// <summary>Escape inside one widget popup runs its cancel and leaves the popup of another widget open.</summary>
    [Test]
    public async Task EscapeInsideOneWidgetPopupCancelsOnlyIt()
    {
        (UiSample sample, _) = await _StartAsync();
        await using UiSample owned = sample;
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        ILocator a = DashboardJourneys.Frame(Page, DashboardJourneys.A);
        ILocator b = DashboardJourneys.Frame(Page, DashboardJourneys.C);
        await a.Locator("[data-tool=counter-widget-rename]:visible").ClickAsync();
        await b.Locator("[data-tool=counter-widget-rename]:visible").ClickAsync();
        await Assertions.Expect(_Popup(b).Locator("[data-test=rename-popup]")).ToBeVisibleAsync();

        await _Popup(a).Locator("[data-test=rename-name]").ClickAsync();
        await Page.Keyboard.TypeAsync("x");
        await Assertions.Expect(_Popup(a).Locator("[data-test=rename-name]")).ToHaveValueAsync("Counterx");
        await Page.Keyboard.PressAsync("Escape");

        await Assertions.Expect(_Popup(a)).ToHaveCountAsync(0);
        IReadOnlyList<ListedWidgetPopup> left = await PopupsAsync(sample);
        await Assert.That(left.Select(static popup => popup.Widget ?? "none")).IsEquivalentTo(["3"]);
        await Assert.That(await _Popup(b).Locator("[data-test=rename-popup]").IsVisibleAsync()).IsTrue();
    }

    #endregion

    #region Close question

    [Test, Property("Card", "TEST-WIDGET-CLOSE-CONFIRM")]
    public async Task HeaderCloseAsksInsideTheWidget()
    {
        (UiSample sample, _) = await _StartAsync();
        await using UiSample owned = sample;
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        IPage other = await Context.NewPageAsync();
        await other.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(other, sample);
        ILocator a = DashboardJourneys.Frame(Page, DashboardJourneys.A);
        ILocator b = DashboardJourneys.Frame(Page, DashboardJourneys.C);

        // Close on A asks in a widget popup over A; B next to it stays usable.
        await a.Locator("[data-test=widget-close]").ClickAsync();
        ILocator question = _Popup(a).Locator("[data-test=confirm-popup]");
        await Assertions.Expect(question).ToBeVisibleAsync();
        string title = await _Popup(a).Locator(".ni-popup-title").InnerTextAsync();
        await b.Locator("[data-test=counter-widget-add]").ClickAsync();
        await Assertions.Expect(b.Locator("[data-test=counter-widget-value]")).ToHaveTextAsync("Counter 101");
        await ShotAsync(Page, "widget-popup-1920-close-question");

        // Cancel keeps A.
        await question.Locator("[data-test=confirm-cancel]").ClickAsync();
        await Assertions.Expect(_Popup(a)).ToHaveCountAsync(0);
        int keptA = await a.CountAsync();

        // Close removes A in every window.
        await a.Locator("[data-test=widget-close]").ClickAsync();
        await _Popup(a).Locator("[data-test=confirm-ok]").ClickAsync();
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.B, DashboardJourneys.C, DashboardJourneys.D);
        await DashboardJourneys.ExpectColumnsAsync(other, DashboardJourneys.B, DashboardJourneys.C, DashboardJourneys
            .D);

        // With the question turned off, close removes counter B at once.
        await sample.SetSettingAsync("widgets.confirmClose", "false");
        await b.Locator("[data-test=widget-close]").ClickAsync();
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.B, DashboardJourneys.D);
        IReadOnlyList<ListedWidgetPopup> afterOff = await PopupsAsync(sample);

        // An agent's close never asks, with the question on.
        await sample.SetSettingAsync("widgets.confirmClose", "true");
        using (JsonDocument closed = await sample.PostCommandAsync("widget.close", "{\"widget\":4}", "confirm=true"))
        {
            UiSample.ThrowUnlessOk(closed);
        }

        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.B);
        IReadOnlyList<ListedWidgetPopup> afterAgent = await PopupsAsync(sample);

        await Assert.That(title).IsEqualTo("Close Counter?");
        await Assert.That(keptA).IsEqualTo(1);
        await Assert.That(afterOff).IsEmpty();
        await Assert.That(afterAgent).IsEmpty();
    }

    #endregion

    #region Refusal

    /// <summary>The sample's rename widget popup refuses an empty name and stays open; the widget keeps its
    /// name.</summary>
    [Test]
    public async Task AnEmptyNameIsRefusedAndThePopupStays()
    {
        (UiSample sample, _) = await _StartAsync();
        await using UiSample owned = sample;
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        ILocator a = DashboardJourneys.Frame(Page, DashboardJourneys.A);
        await a.Locator("[data-tool=counter-widget-rename]:visible").ClickAsync();
        await Assertions.Expect(_Popup(a).Locator("[data-test=rename-popup]")).ToBeVisibleAsync();
        long id = (await PopupsAsync(sample)).Single(static popup => popup.Widget == "1").Id;

        using JsonDocument refused = await sample.PostCommandAsync("ui.popup.answer",
            Invariant($"{{\"id\":{id},\"button\":\"Rename\",\"values\":{{\"name\":\"\"}}}}"));

        JsonElement error = refused.RootElement.GetProperty("error");
        await Assert.That(error.GetProperty("code").GetString()).IsEqualTo("InvalidParameters");
        await Assert.That(error.GetProperty("message").GetString()).IsEqualTo("The name must be 1 to 100 characters.");
        await Assert.That((await PopupsAsync(sample)).Select(static popup => popup.Id)).IsEquivalentTo([id]);
        await Assertions.Expect(a.Locator("[data-test=counter-widget-name]")).ToHaveTextAsync("Counter");
    }

    /// <summary>A refused open (here the popup limit) shows its sentence as a toast, opens nothing, and leaves the
    /// widget usable.</summary>
    [Test]
    public async Task ARefusedOpenIsAToastAndTheWidgetStaysUsable()
    {
        (UiSample sample, _) = await _StartAsync("--set", "ui.popupsOpen=1");
        await using UiSample owned = sample;
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        ILocator a = DashboardJourneys.Frame(Page, DashboardJourneys.A);
        _ = await Shells.RunAsync(sample, "ui.popup.open", "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Alpha\"},\"page\":\"counter\"}");

        await a.Locator("[data-tool=counter-widget-rename]:visible").ClickAsync();

        await Assertions.Expect(Page.Locator("#ni-toast")).ToContainTextAsync("ui.popupsOpen");
        int shown = await _Popup(a).CountAsync();
        await a.Locator("[data-test=counter-widget-add]").ClickAsync();
        await Assertions.Expect(a.Locator("[data-test=counter-widget-value]")).ToHaveTextAsync("Counter 1");
        await Assert.That(shown).IsEqualTo(0);
        await Assert.That((await PopupsAsync(sample)).Count).IsEqualTo(1);
    }

    #endregion
}
