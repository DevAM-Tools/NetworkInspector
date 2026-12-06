// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The grip and the Maximize tool of the details panel: the grip on the panel's upper edge shows without
/// hover, with a finger
/// and with a mouse, and a drag of it sets the share; Maximize gives the panel the whole list area and turns into
/// Restore, which gives
/// the list its share back; the maximized state stays with the window over a reload; a UI state file without it opens
/// the panel at its
/// stored share.</summary>
/// <remarks>Host effect: Contained. Each test runs the sample in the test process and drives a headless browser; the
/// finger is a touch
/// context of that browser, its drags and presses go through the browser's own input protocol, and the UI state file
/// lives in the
/// test's own folder under <see cref="TestRunTemp"/>.
/// Sync: the data-test hooks of Components/Shared/DetailsPanel.razor (details-split,
/// details-panel, details-divider, details-maximize) and its root attribute data-maximized.</remarks>
[Category("Slow")] // Slow by design: a browser and in-process samples.
public sealed class DetailsPanelGripTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>The name and tooltip of Maximize.</summary>
    private const string _MaximizeLabel = "Use the whole height for the details";

    /// <summary>The name and tooltip of Maximize while the panel is maximized: Restore.</summary>
    private const string _RestoreLabel = "Give the list its space back";

    /// <summary>The root of the list and its details panel.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Split(IPage page) => page.Locator("[data-test=details-split]");

    /// <summary>The details panel.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Panel(IPage page) => page.Locator("[data-test=details-panel]");

    /// <summary>The grip on the panel's upper edge; <c>aria-valuenow</c> is the panel's share in percent.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Grip(IPage page) => page.Locator("[data-test=details-divider]");

    /// <summary>The Maximize tool in the panel's head (Restore while maximized).</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Maximize(IPage page) => _Panel(page).Locator("[data-test=details-maximize]");

    /// <summary>The first read row of the list that shows <paramref name="text"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="text">A text of the row.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Row(IPage page, string text) => page.Locator(".ni-list-row[data-state='ready']", new() { HasText = text }).First;

    /// <summary>Starts a sample with accepted licenses whose messages are the distinct Infos <c>note 1</c> to
    /// <c>note 10</c>.</summary>
    /// <returns>The sample.</returns>
    private static async Task<UiSample> _StartAsync()
    {
        UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        using (JsonDocument cleared = await sample.PostCommandAsync("messages.clear", "{}", "confirm=true"))
        {
            UiSample.ThrowUnlessOk(cleared);
        }

        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"note\",\"count\":10,\"distinct\":true}");
        return sample;
    }

    /// <summary>The box of a shown element.</summary>
    /// <param name="locator">The element.</param>
    /// <returns>The box in CSS px of the viewport.</returns>
    /// <exception cref="InvalidOperationException">The element is not shown.</exception>
    private static async Task<LocatorBoundingBoxResult> _BoxAsync(ILocator locator) =>
        await locator.BoundingBoxAsync()
            ?? throw new InvalidOperationException("The element has no box: it is not shown.");

    /// <summary>The drawn grip of the open panel without hover or focus: its color and size as the browser computes
    /// them for the
    /// divider's bar (<c>::after</c>).</summary>
    /// <param name="page">The browser page.</param>
    /// <returns><c>color width×height</c>, for example <c>rgb(157, 157, 157) 40×4</c>.</returns>
    private static Task<string> _GripLookAsync(IPage page) => _Grip(page).EvaluateAsync<string>("""
        (grip) => {
          const bar = getComputedStyle(grip, '::after');
          return `${bar.backgroundColor} ${Math.round(parseFloat(bar.width) || 0)}×${Math.round(parseFloat(bar.height) || 0)}`;
        }
        """);

    /// <summary>Whether a drawn grip is visible: a color that is not transparent, at least 16 px wide and 2 px
    /// high.</summary>
    /// <param name="look">The look of <see cref="_GripLookAsync"/>.</param>
    /// <returns><see langword="true"/> when the grip shows.</returns>
    private static bool _Shows(string look)
    {
        Match match = Regex.Match(look, @"^(?<color>.+) (?<width>\d+)×(?<height>\d+)$");
        if (!match.Success)
        {
            return false;
        }

        string color = match.Groups["color"].Value;
        bool transparent = color is "transparent" or "rgba(0, 0, 0, 0)" || color.EndsWith(", 0)", StringComparison.Ordinal);
        return !transparent
            && int.Parse(match.Groups["width"].Value, CultureInfo.InvariantCulture) >= 16
            && int.Parse(match.Groups["height"].Value, CultureInfo.InvariantCulture) >= 2;
    }

    /// <summary>Drags the grip with a finger from its middle by <paramref name="dy"/> CSS px (negative: up), through
    /// the browser's
    /// touch input: ten moves over half a second, then the finger rests at the end before it lifts.</summary>
    /// <param name="cdp">The input session of the touch page.</param>
    /// <param name="phone">The touch page.</param>
    /// <param name="dy">The travel in CSS px.</param>
    /// <returns>A task.</returns>
    /// <remarks>The events carry their own time stamps instead of real waits. The rest at the end matters: a finger
    /// that lifts while
    /// it moves fast starts a fling, and the browser then spends the next tap on stopping the fling, as a phone
    /// does.</remarks>
    private static async Task _DragGripAsync(ICDPSession cdp, IPage phone, float dy)
    {
        LocatorBoundingBoxResult grip = await _BoxAsync(_Grip(phone));
        float x = grip.X + (grip.Width / 2);
        float y = grip.Y + (grip.Height / 2);
        double start = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        await _TouchAsync(cdp, "touchStart", x, y, start);
        for (int step = 1; step <= 10; step++)
        {
            await _TouchAsync(cdp, "touchMove", x, y + (dy * step / 10), start + (step * 0.05));
        }

        await _TouchAsync(cdp, "touchMove", x, y + dy, start + 0.8);
        _ = await cdp.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object>
        {
            ["type"] = "touchEnd",
            ["touchPoints"] = Array.Empty<object>(),
            ["timestamp"] = start + 0.85,
        });
    }

    /// <summary>Sends one touch event of one finger.</summary>
    /// <param name="cdp">The input session of the touch page.</param>
    /// <param name="type"><c>touchStart</c> or <c>touchMove</c>.</param>
    /// <param name="x">The finger's x in CSS px of the viewport.</param>
    /// <param name="y">The finger's y in CSS px of the viewport.</param>
    /// <param name="timestamp">The event's time in seconds since 1970.</param>
    /// <returns>A task.</returns>
    private static async Task _TouchAsync(ICDPSession cdp, string type, float x, float y, double timestamp) =>
        _ = await cdp.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object>
        {
            ["type"] = type,
            ["touchPoints"] = new[] { new Dictionary<string, object> { ["x"] = x, ["y"] = y } },
            ["timestamp"] = timestamp,
        });

    /// <summary>The panel's share in percent as the grip names it.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The share.</returns>
    private static async Task<int> _ShareAsync(IPage page) =>
        int.Parse(await _Grip(page).GetAttributeAsync("aria-valuenow") ?? "-1", CultureInfo.InvariantCulture);

    #endregion

    #region Grip, Maximize, Restore, reload

    [Test, Property("Card", "TEST-UI-DETAILS-SPLIT-GRIP")]
    public async Task GripShowsWithoutHoverDragsAndMaximizeFillsTheListAreaUntilRestoreAlsoAfterAReload()
    {
        await using UiSample sample = await _StartAsync();

        // A finger at 390 × 844: the pointer is coarse, so the sizes and the look are the touch ones.
        await using IBrowserContext touch = await Browser.NewContextAsync(new()
        {
            HasTouch = true,
            IsMobile = true,
            ViewportSize = new() { Width = 390, Height = 844 },
        });
        IPage phone = await touch.NewPageAsync();
        await ListPageJourneys.OpenAsync(phone, sample, "messages");
        bool coarse = await phone.EvaluateAsync<bool>("() => matchMedia('(pointer: coarse)').matches");

        // Details from the entry's menu: the open panel shows its grip, never hovered and never focused.
        await ListPageJourneys.OpenDetailsAsync(_Row(phone, "note 2"), tap: true);
        await Assertions.Expect(_Panel(phone)).ToBeVisibleAsync();
        string touchGrip = await _GripLookAsync(phone);
        int before = await _ShareAsync(phone);

        // A drag of the grip upwards raises the share, and the stored share follows it.
        ICDPSession cdp = await touch.NewCDPSessionAsync(phone);
        await _DragGripAsync(cdp, phone, -200);
        _ = await phone.WaitForFunctionAsync("(before) => Number(document.querySelector('[data-test=details-divider]').getAttribute('aria-valuenow')) > before",
            before, new() { Timeout = 5_000 });
        int raised = await _ShareAsync(phone);
        LocatorBoundingBoxResult shared = await _BoxAsync(_Panel(phone));

        // Maximize gives the panel the whole list area and then reads Restore; the grip goes while the list has no
        // room.
        await _Maximize(phone).TapAsync();
        await Assertions.Expect(_Split(phone)).ToHaveAttributeAsync("data-maximized", "true");
        await Assertions.Expect(_Maximize(phone)).ToHaveAttributeAsync("aria-label", _RestoreLabel);
        await Assertions.Expect(_Maximize(phone)).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(_Grip(phone)).ToBeHiddenAsync();
        LocatorBoundingBoxResult split = await _BoxAsync(_Split(phone));
        LocatorBoundingBoxResult whole = await _BoxAsync(_Panel(phone));

        // Restore returns to the share before.
        await _Maximize(phone).TapAsync();
        await Assertions.Expect(_Split(phone)).Not.ToHaveAttributeAsync("data-maximized", "true");
        await Assertions.Expect(_Maximize(phone)).ToHaveAttributeAsync("aria-label", _MaximizeLabel);
        await Assertions.Expect(_Grip(phone)).ToBeVisibleAsync();
        int restored = await _ShareAsync(phone);
        LocatorBoundingBoxResult back = await _BoxAsync(_Panel(phone));

        // Left maximized, after a reload Enter opens the panel maximized again.
        await _Maximize(phone).TapAsync();
        await Assertions.Expect(_Split(phone)).ToHaveAttributeAsync("data-maximized", "true");
        _ = await phone.ReloadAsync();
        await phone.Locator(InteractiveShell).First.WaitForAsync();
        await phone.Locator("[data-test=messages-page]").WaitForAsync();
        await Assertions.Expect(_Panel(phone)).ToHaveCountAsync(0);
        await _Row(phone, "note 2").Locator(".ni-entry-title").TapAsync();
        await phone.Locator(".ni-list").First.FocusAsync();
        await phone.Keyboard.PressAsync("Enter");
        await Assertions.Expect(_Panel(phone)).ToBeVisibleAsync();
        await Assertions.Expect(_Split(phone)).ToHaveAttributeAsync("data-maximized", "true");
        await Assertions.Expect(_Maximize(phone)).ToHaveAttributeAsync("aria-label", _RestoreLabel);

        // With a mouse at 1920 × 1080 the grip shows without hover too: the pointer rests away from it.
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        await _Row(Page, "note 3").ClickAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(_Panel(Page)).ToBeVisibleAsync();
        await Page.Mouse.MoveAsync(1, 1);
        string mouseGrip = await _GripLookAsync(Page);

        await Assert.That(coarse).IsTrue().Because("touch emulation did not make (pointer: coarse) match");
        await Assert.That(_Shows(touchGrip)).IsTrue().Because(Invariant($"the grip at 390 with touch: {touchGrip}"));
        await Assert.That(raised).IsGreaterThan(before);
        await Assert.That(whole.Y).IsLessThanOrEqualTo(split.Y + 1).Because(Invariant(
            $"split {split.Y}+{split.Height}, panel {whole.Y}+{whole.Height}"));
        await Assert.That(whole.Height).IsGreaterThanOrEqualTo(split.Height - 1).Because(Invariant(
            $"split {split.Height}, panel {whole.Height}"));
        await Assert.That(restored).IsEqualTo(raised);
        await Assert.That(Math.Abs(back.Height - shared.Height)).IsLessThanOrEqualTo(2).Because(Invariant(
            $"before {shared.Height}, restored {back.Height}"));
        await Assert.That(_Shows(mouseGrip)).IsTrue().Because(Invariant($"the grip at 1920 with a mouse: {mouseGrip}"));
    }

    #endregion

    #region A UI state file without the maximized state

    [Test, Property("Card", "TEST-UI-DETAILS-SPLIT-GRIP")]
    public async Task AStateFileWithoutTheMaximizedStateLoadsWithoutAWarningAtItsStoredShare()
    {
        string folder = TestRunTemp.CreateFolder("ni-details-grip-").FullName;
        try
        {
            // A UI state file as a version before the Maximize tool wrote it: the share of Messages, nothing about a
            // maximized panel.
            await using (UiSample first = await UiSample.StartInAsync(folder))
            {
                await first.AcceptLicensesAsync();
                await ListPageJourneys.OpenAsync(Page, first, "messages");
            }

            string file = Path.Combine(folder, "ui-state.json");
            System.Text.Json.Nodes.JsonObject root = File.Exists(file)
                ? System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(file))!
                    .AsObject() // The run wrote a valid file.
                : new System.Text.Json.Nodes.JsonObject { ["formatVersion"] = 1 };
            root["detailsShares"] = System.Text.Json.Nodes.JsonNode.Parse("{\"messages\":0.3}");
            await File.WriteAllTextAsync(file, root.ToJsonString());

            // The start reads the file; its Warnings are read before the notes arrive, so no later message hides one.
            await using UiSample sample = await UiSample.StartInAsync(folder);
            await sample.AcceptLicensesAsync();
            await Shells.WaitSamplePluginStartedAsync(sample);
            IReadOnlyList<ListedMessage> messages = await Shells.MessagesAsync(sample);
            string[] warnings = [.. messages.Where(static message => message.Type is "warning" or "error").Select(static message =>
                message.Text)
                .Where(static text => text.Contains("UI state", StringComparison.OrdinalIgnoreCase)
                    || text.Contains("ui-state", StringComparison.OrdinalIgnoreCase) || text.Contains("details share", StringComparison
                        .OrdinalIgnoreCase))];
            _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"note\",\"count\":3,\"distinct\":true}");
            await Page.SetViewportSizeAsync(1280, 900);
            await ListPageJourneys.OpenAsync(Page, sample, "messages");
            await _Row(Page, "note 2").ClickAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Assertions.Expect(_Panel(Page)).ToBeVisibleAsync();
            await Assertions.Expect(_Grip(Page)).ToHaveAttributeAsync("aria-valuenow", "30");
            string? maximized = await _Split(Page).GetAttributeAsync("data-maximized");
            string? label = await _Maximize(Page).GetAttributeAsync("aria-label");

            await Assert.That(maximized).IsNull();
            await Assert.That(label).IsEqualTo(_MaximizeLabel);
            await Assert.That(warnings).IsEmpty().Because(string.Join('\n', warnings));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    #endregion
}
