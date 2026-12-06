// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The names of the details fields that do not explain themselves carry a tooltip that says what the value
/// means: on hover,
/// on keyboard focus, and on a long press with a finger; a name that explains itself carries none.</summary>
/// <remarks>Host effect: Contained. Each test runs the sample in the test process and drives a headless browser; the
/// finger is a touch
/// context of that browser, its long press goes through the browser's own input protocol. Sync: the hooks of
/// Components/Shared/DetailsFields.razor (the field wrapper ni-details-field, dd[data-field], the name's data-tip) and
/// the shell's
/// single tooltip element #ni-tip (wwwroot/shell.js).</remarks>
[Category("Slow")] // Slow by design: a browser and in-process samples.
public sealed class DetailsFieldTipsTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>The part of the tooltip of <c>Count</c> in a message's details that the card names.</summary>
    private const string _CountMeaning = "arrivals of equal messages";

    /// <summary>The part of the tooltip of <c>Instance</c> in a message's details that explains it.</summary>
    private const string _InstanceMeaning = "instance the message belongs to";

    /// <summary>The details panel.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Panel(IPage page) => page.Locator("[data-test=details-panel]");

    /// <summary>The name (<c>dt</c>) of one field of the open panel.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="field">The field id, for example <c>count</c>.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Name(IPage page, string field) =>
        _Panel(page).Locator(Invariant($".ni-details-field:has(> dd[data-field={field}]) > dt"));

    /// <summary>The shell's one tooltip.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Tip(IPage page) => page.Locator("#ni-tip");

    /// <summary>The first read row of the list that shows <paramref name="text"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="text">A text of the row.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Row(IPage page, string text) => page.Locator(".ni-list-row[data-state='ready']", new() { HasText = text }).First;

    /// <summary>Opens the details of an entry of the shown page by a click on its title and Enter.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="row">The entry's row.</param>
    /// <returns>A task.</returns>
    private static async Task _OpenAsync(IPage page, ILocator row)
    {
        await row.Locator(".ni-entry-title").ClickAsync();
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(_Panel(page)).ToBeVisibleAsync();
    }

    /// <summary>The ids of the fields of the open panel whose name carries a tooltip, and of those whose name carries
    /// none.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The field ids, each with a <c>+</c> (a tooltip) or <c>-</c> (none) in front.</returns>
    private static Task<string[]> _TippedAsync(IPage page) => _Panel(page).Locator(".ni-details-field").EvaluateAllAsync<string[]>("""
        fields => fields.map((f) => {
          const name = f.querySelector(':scope > dt');
          const tipped = !!name.getAttribute('data-tip') && name.getAttribute('tabindex') === '0';
          return (tipped ? '+' : '-') + f.querySelector(':scope > dd').dataset.field;
        })
        """);

    #endregion

    #region Messages, Jobs, Commands

    [Test, Property("Card", "TEST-UI-DETAILS-FIELD-TIPS")]
    public async Task NonObviousNamesExplainThemselvesOnHoverFocusAndLongPressAndTextHasNoTip()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"note\",\"count\":3,\"distinct\":true}");
        _ = await Shells.RunAsync(sample, "sample.job.fail");
        await Page.SetViewportSizeAsync(1280, 900);

        // The pointer on the name Count of a message's details shows what it counts; away from it, the tooltip goes.
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        await _OpenAsync(Page, _Row(Page, "note 2"));
        await _Name(Page, "count").HoverAsync();
        await Assertions.Expect(_Tip(Page)).ToBeVisibleAsync();
        string hovered = (await _Tip(Page).InnerTextAsync()).Trim();
        await Page.Mouse.MoveAsync(1, 1);
        await Assertions.Expect(_Tip(Page)).ToBeHiddenAsync();

        // Keyboard focus on the name shows the same: Tab from the close tool reaches Count, the first name with a
        // tooltip.
        await _Panel(Page).Locator("[data-test=details-close]").FocusAsync();
        await Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(_Name(Page, "count")).ToBeFocusedAsync();
        await Assertions.Expect(_Tip(Page)).ToBeVisibleAsync();
        string focused = (await _Tip(Page).InnerTextAsync()).Trim();

        // The name Text explains itself: no tooltip and no stop for the keyboard.
        string? textTip = await _Name(Page, "text").GetAttributeAsync("data-tip");
        string? textStop = await _Name(Page, "text").GetAttributeAsync("tabindex");
        string[] messageNames = await _TippedAsync(Page);
        await Page.Keyboard.PressAsync("Escape");

        // Jobs and Commands explain their non-obvious names the same way.
        await ListPageJourneys.OpenAsync(Page, sample, "jobs");
        await _OpenAsync(Page, _Row(Page, "Failing demo"));
        await _Name(Page, "owner").HoverAsync();
        await Assertions.Expect(_Tip(Page)).ToBeVisibleAsync();
        string ownerTip = (await _Tip(Page).InnerTextAsync()).Trim();
        string[] jobNames = await _TippedAsync(Page);
        await Page.Mouse.MoveAsync(1, 1);
        await Page.Keyboard.PressAsync("Escape");
        await ListPageJourneys.OpenAsync(Page, sample, "commands");
        await _OpenAsync(Page, Page.Locator(".ni-list-row[data-state='ready']").First);
        await _Name(Page, "outcome").HoverAsync();
        await Assertions.Expect(_Tip(Page)).ToBeVisibleAsync();
        string outcomeTip = (await _Tip(Page).InnerTextAsync()).Trim();
        string[] commandNames = await _TippedAsync(Page);

        // At 390 × 844 with a finger a long press on Instance explains it; the tooltip shows while the finger rests.
        await using IBrowserContext touch = await Browser.NewContextAsync(new()
        {
            HasTouch = true,
            IsMobile = true,
            ViewportSize = new() { Width = 390, Height = 844 },
        });
        IPage phone = await touch.NewPageAsync();
        await ListPageJourneys.OpenAsync(phone, sample, "messages");
        await ListPageJourneys.OpenDetailsAsync(_Row(phone, "note 2"), tap: true);
        await Assertions.Expect(_Panel(phone)).ToBeVisibleAsync();
        ILocator instance = _Name(phone, "instance");
        await instance.ScrollIntoViewIfNeededAsync();
        LocatorBoundingBoxResult box = (await instance
            .BoundingBoxAsync())!; // Non-null: scrolled into the panel's view above.
        ICDPSession cdp = await touch.NewCDPSessionAsync(phone);
        Dictionary<string, object> point = new() { ["x"] = box.X + (box.Width / 2), ["y"] = box.Y + (box.Height / 2) };
        _ = await cdp.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchStart", ["touchPoints"] = new[] { point } });
        await Assertions.Expect(_Tip(phone)).ToBeVisibleAsync();
        string pressed = (await _Tip(phone).InnerTextAsync()).Trim();
        _ = await cdp.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchEnd", ["touchPoints"] = Array.Empty<object>() });

        await Assert.That(hovered).Contains(_CountMeaning);
        await Assert.That(focused).IsEqualTo(hovered);
        await Assert.That(textTip).IsNull();
        await Assert.That(textStop).IsNull();
        await Assert.That(messageNames).IsEquivalentTo(
            ["-type", "+count", "+first", "+last", "+source", "+instance", "-text", "+exception", "+stack"], CollectionOrdering.Matching);
        await Assert.That(ownerTip).Contains("started the job");
        await Assert.That(jobNames).Contains("+owner").And.Contains("+rate").And.Contains("+count").And.Contains("-name");
        await Assert.That(outcomeTip).Contains("How the call ended");
        await Assert.That(commandNames).Contains("+origin").And.Contains("+duration").And.Contains("+target").And.Contains("+outcome")
            .And.Contains("-name");
        await Assert.That(pressed).Contains(_InstanceMeaning);
    }

    #endregion
}
