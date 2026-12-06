// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The subject menus the base builds: a counter row and the header of a counter widget declare
/// <c>counter:1</c> and open the
/// same counter actions by every way in; a row of Messages declares <c>message:{id}</c> and shows a test plugin's
/// message action; the
/// menu shows the owner's entries, the sample's action, and the plugin's submenu in that order; a plugin action runs
/// for its counter
/// with origin <c>ui</c>; a disabled action shows its reason and runs nothing; a throwing check is left out with one
/// Error.</summary>
/// <remarks>
/// Contained: an in-process sample and headless Edge. Sync: data-test=counter-row and data-counter of the sample's
/// CounterPage.razor, the counter widget's state member <c>counter</c>, the classes of ContextMenu.razor, and the test
/// plugins of
/// samples/Sample.Application.TestPlugins/ActionTestPlugins.cs.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and a held touch.
public sealed class ActionMenuTests : JourneyTest
{
    #region Helpers

    /// <summary>The window's context menu.</summary>
    private ILocator _Menu => Page.Locator("[data-test=context-menu]");

    /// <summary>The counter row of an instance on the Counter page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="instance">The instance text.</param>
    /// <returns>The row.</returns>
    private static ILocator _Row(IPage page, string instance) =>
        page.Locator(Invariant($"[data-test=counter-row][data-counter='{instance}']"));

    /// <summary>Waits for a menu and reads the labels of its top-level entries (items and submenu openers, not the
    /// header line).</summary>
    /// <param name="menu">The menu.</param>
    /// <returns>The labels in order.</returns>
    private static async Task<string[]> _LabelsAsync(ILocator menu)
    {
        await Assertions.Expect(menu).ToBeVisibleAsync();
        return await menu.EvaluateAsync<string[]>("(menu) => [...menu.querySelectorAll(':scope > .ni-context-entry .ni-context-label, "
            + ":scope > .ni-context-group > .ni-context-entry .ni-context-label')].map((label) => label.textContent.trim())");
    }

    /// <summary>Creates a counter widget of counter 1 and answers its id.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The widget id.</returns>
    private static async Task<long> _CreateCounterWidgetAsync(UiSample sample)
    {
        using JsonDocument created = JsonDocument.Parse(await Shells.RunAsync(sample, "widget.create",
            "{\"type\":\"sample.counter\",\"state\":{\"value\":0,\"counter\":\"1\"}}"));
        return created.RootElement.GetProperty("widget").GetInt64();
    }

    /// <summary>The newest command log entry of a command.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The command name.</param>
    /// <returns>Origin and target of the newest entry, or nulls when none.</returns>
    private static async Task<(string? Origin, string? Target)> _NewestAsync(UiSample sample, string name)
    {
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}"));
        JsonElement[] entries = [.. log.RootElement.GetProperty("entries").EnumerateArray().Where(entry => entry.GetProperty(
            "name").GetString() == name)];
        if (entries.Length == 0)
        {
            return (null, null);
        }

        JsonElement newest = entries.MaxBy(static entry => entry.GetProperty("sequence").GetInt64());
        return (newest.GetProperty("origin").GetString(), newest.TryGetProperty("target", out JsonElement target)
            ? target.GetString()
            : null);
    }

    /// <summary>The newest command log entry of a command with its parameters.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The command name.</param>
    /// <returns>Origin and parameters (compact JSON) of the newest entry, or nulls when none.</returns>
    private static async Task<(string? Origin, string? Parameters)> _NewestWithParametersAsync(UiSample sample,
        string name)
    {
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}"));
        JsonElement[] entries = [.. log.RootElement.GetProperty("entries").EnumerateArray().Where(entry => entry.GetProperty(
            "name").GetString() == name)];
        if (entries.Length == 0)
        {
            return (null, null);
        }

        JsonElement newest = entries.MaxBy(static entry => entry.GetProperty("sequence").GetInt64());
        return (newest.GetProperty("origin").GetString(), newest.GetProperty("parametersJson").GetString());
    }

    /// <summary>The id of the newest message with a text, as <c>messages.list</c> names it.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="text">The full text.</param>
    /// <returns>The id as invariant text.</returns>
    /// <exception cref="InvalidOperationException">No message has the text.</exception>
    private static async Task<string> _MessageIdAsync(UiSample sample, string text)
    {
        using JsonDocument list = JsonDocument.Parse(await Shells.RunAsync(sample, "messages.list", "{\"pageSize\":1000}"));
        return list.RootElement.GetProperty("entries").EnumerateArray().Where(entry => entry.GetProperty("text").GetString()
            == text)
            .Select(static entry => entry.GetProperty("id").GetInt64()).Max().ToString(CultureInfo.InvariantCulture);
    }

    #endregion

    [Test, Property("Card", "TEST-ACTION-SUBJECT")]
    public async Task RowAndWidgetHeaderOpenTheSameCounterActionsByEveryWayIn()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        await Dashboard.DashboardJourneys.CloseAllAsync(sample);
        long widget = await _CreateCounterWidgetAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "counter");

        // The row: a right click, then the menu key on the focused row.
        await _Row(Page, "1").ClickAsync(new() { Button = MouseButton.Right });
        string[] byRightClick = await _LabelsAsync(_Menu);
        await Page.Keyboard.PressAsync("Escape");
        await _Row(Page, "1").FocusAsync();
        await Page.Keyboard.PressAsync("ContextMenu");
        string[] byMenuKey = await _LabelsAsync(_Menu);
        await Page.Keyboard.PressAsync("Escape");

        // An element without a subject: only its owner's entries.
        await Page.Locator(".counter-title").ClickAsync(new() { Button = MouseButton.Right });
        string[] withoutSubject = await _LabelsAsync(_Menu);
        await Page.Keyboard.PressAsync("Escape");

        // The header of the widget of counter 1 (its owner adds no entries).
        await Dashboard.DashboardJourneys.OpenAsync(Page, sample);
        await Dashboard.DashboardJourneys.Frame(Page, widget).Locator(".ni-widget-title").ClickAsync(new() { Button = MouseButton
            .Right });
        string[] byHeader = await _LabelsAsync(_Menu);
        await Page.Keyboard.PressAsync("Escape");

        // A long press on the row at 390 × 844 with touch, in a second window of its own (a touch screen). The open
        // page is shared: it
        // is the Counter page first, so the second window shows it once and the row it presses is the one that stays.
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"counter\"}");
        await Shells.ExpectShownAsync(Page, "counter");
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 390, Height = 844 } });
        IPage phone = await touch.NewPageAsync();
        await OpenInteractiveAsync(phone, new Uri(sample.Root, "counter").AbsoluteUri);
        await _Row(phone, "1").EvaluateAsync("(row) => row.scrollIntoView({ block: 'center' })"); // Clear of the fixed bars.
        LocatorBoundingBoxResult box = (await _Row(phone, "1")
            .BoundingBoxAsync())!; // Non-null: the row is rendered and in view.
        ICDPSession cdp = await touch.NewCDPSessionAsync(phone);
        Dictionary<string, object> point = new() { ["x"] = box.X + 20, ["y"] = box.Y + (box.Height / 2) };
        _ = await cdp.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchStart", ["touchPoints"] = new[] { point } });

        // Real-time wait the card demands: a long press is a touch held past --long-press (500 ms).
        await Task.Delay(700);
        _ = await cdp.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchEnd", ["touchPoints"] = Array.Empty<object>() });
        string[] byLongPress = await _LabelsAsync(phone.Locator("[data-test=context-menu]"));

        string[] actions = ["Reset to 0", "Sample plugin"];
        await Assert.That(byRightClick).IsEquivalentTo(["Copy", .. actions], CollectionOrdering.Matching);
        await Assert.That(byMenuKey).IsEquivalentTo(byRightClick, CollectionOrdering.Matching);
        await Assert.That(byLongPress).IsEquivalentTo(byRightClick, CollectionOrdering.Matching);
        await Assert.That(byHeader).IsEquivalentTo(actions, CollectionOrdering.Matching);
        await Assert.That(withoutSubject).IsEquivalentTo(["Copy value", "Reset counter"], CollectionOrdering.Matching);
    }

    [Test, Property("Card", "TEST-ACTION-SUBJECT")]
    public async Task MessageRowDeclaresTheMessageSubjectAndShowsThePluginsMessageAction()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"mark me\",\"count\":1}");
        string id = await _MessageIdAsync(sample, "mark me");
        await Page.SetViewportSizeAsync(1280, 900);
        await Pages.ListPageJourneys.OpenAsync(Page, sample, "messages");

        // A right click on the row of the message: the list's Copy and the page's Delete, the plugin's submenu, then
        // Details last.
        await Page.Locator(".ni-list-row[data-state='ready']", new() { HasText = "mark me" }).ClickAsync(new() { Button = MouseButton.Right });
        string[] labels = await _LabelsAsync(_Menu);

        // The plugin's action runs for that message with origin ui and names it in its parameters and its toast.
        await _Menu.Locator(".ni-context-group > [role=menuitem]", new() { HasText = "Message Action Plugin" }).ClickAsync();
        await _Menu.Locator(".ni-context-submenu[aria-label='Message Action Plugin'] [role=menuitem]", new() { HasText = "Mark this message" }).ClickAsync();
        await Assertions.Expect(Page.Locator("#ni-toast")).ToHaveTextAsync("Marked message " + id);
        (string? origin, string? parameters) = await _NewestWithParametersAsync(sample, "testplugins.messageaction.mark");

        await Assert.That(labels).IsEquivalentTo(["Copy", "Delete", "Message Action Plugin", "Details"], CollectionOrdering.Matching);
        await Assert.That(origin).IsEqualTo("ui");
        await Assert.That(parameters).IsEqualTo("{\"message\":\"" + id + "\"}");
    }

    [Test, Property("Card", "TEST-ACTION-MENU")]
    [Property("Card", "TEST-ACTION-DEFINE")]
    public async Task MenuShowsOwnerEntriesTheSampleActionAndThePluginSubmenuAndRunsForItsCounter()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Assertions.Expect(Page.Locator("[data-counter-value]")).ToHaveTextAsync("5");

        // Counter 1 at 5: header, Copy, Reset to 0 with its icon and tooltip, then the submenu Sample plugin with the
        // greeting.
        await _Row(Page, "1").ClickAsync(new() { Button = MouseButton.Right });
        string[] labels = await _LabelsAsync(_Menu);
        string header = await _Menu.Locator(".ni-context-header").InnerTextAsync();
        ILocator reset = _Menu.Locator(":scope > [role=menuitem]", new() { HasText = "Reset to 0" });
        string? resetTip = await reset.GetAttributeAsync("data-tip");
        int resetIcons = await reset.Locator(".ni-context-icon svg").CountAsync();
        ILocator plugin = _Menu.Locator(".ni-context-group > [role=menuitem]", new() { HasText = "Sample plugin" });
        await plugin.FocusAsync();
        await Page.Keyboard.PressAsync("ArrowRight");
        ILocator greet = _Menu.Locator(".ni-context-submenu[aria-label='Sample plugin'] [role=menuitem]", new() { HasText = "Say hello to this counter" });
        await Assertions.Expect(greet).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(Page.Locator("#ni-toast")).ToHaveTextAsync("Hello, counter 1");
        (string? firstOrigin, string? firstTarget) = await _NewestAsync(sample, "sampleplugin.greet");

        // The same menu on counter 2 runs the command for counter 2.
        await _Row(Page, "2").ClickAsync(new() { Button = MouseButton.Right });
        await Assertions.Expect(_Menu).ToBeVisibleAsync();
        await _Menu.Locator(".ni-context-group > [role=menuitem]", new() { HasText = "Sample plugin" }).ClickAsync();
        await _Menu.Locator(".ni-context-submenu[aria-label='Sample plugin'] [role=menuitem]", new() { HasText = "Say hello to this counter" }).ClickAsync();
        await Assertions.Expect(Page.Locator("#ni-toast")).ToHaveTextAsync("Hello, counter 2");
        (string? secondOrigin, string? secondTarget) = await _NewestAsync(sample, "sampleplugin.greet");

        await Assert.That(header).IsEqualTo("Counter 1 · Front door");
        await Assert.That(labels).IsEquivalentTo(["Copy", "Reset to 0", "Sample plugin"], CollectionOrdering.Matching);
        await Assert.That(resetTip).IsEqualTo("Reset this counter to 0");
        await Assert.That(resetIcons).IsEqualTo(1);
        await Assert.That(firstOrigin).IsEqualTo("ui");
        await Assert.That(firstTarget).IsEqualTo("counter:1");
        await Assert.That(secondOrigin).IsEqualTo("ui");
        await Assert.That(secondTarget).IsEqualTo("counter:2");
    }

    [Test, Property("Card", "TEST-ACTION-MENU-DISABLED")]
    public async Task DisabledActionShowsItsReasonRunsNothingAndAThrowingCheckIsLeftOutWithOneError()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.counter.reset");
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Assertions.Expect(Page.Locator("[data-counter-value]")).ToHaveTextAsync("0");

        // Three openings: Reset to 0 is disabled with its reason; a click and Enter run nothing; the throwing check
        // never shows.
        List<string[]> openings = [];
        string? reason = null;
        for (int opening = 0; opening < 3; opening++)
        {
            await _Row(Page, "1").ClickAsync(new() { Button = MouseButton.Right });
            openings.Add(await _LabelsAsync(_Menu));
            ILocator reset = _Menu.Locator(":scope > [role=menuitem]", new() { HasText = "Reset to 0" });
            await Assertions.Expect(reset).ToHaveAttributeAsync("aria-disabled", "true");
            reason = await reset.GetAttributeAsync("data-tip");
            await reset.ClickAsync(new() { Force =
                true }); // Force: Playwright refuses to click an element with aria-disabled.
            await reset.FocusAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Page.Keyboard.PressAsync("Escape");
            await Assertions.Expect(_Menu).ToHaveCountAsync(0);
        }

        // The add after the openings: once it shows, a reset the click or Enter had run would be in the log too.
        await Page.Locator("[data-counter-add]").ClickAsync();
        await Assertions.Expect(Page.Locator("[data-counter-value]")).ToHaveTextAsync("1");
        (string? origin, _) = await _NewestAsync(sample, "sample.counter.reset");
        ListedMessage[] errors = [.. (await Shells.MessagesAsync(sample))
            .Where(static message => message.Type == "error" && message.Text.Contains("testplugins.throwingaction.check", StringComparison.Ordinal))];

        await Assert.That(reason).IsEqualTo("Already 0");
        await Assert.That(origin).IsNotEqualTo("ui");
        await Assert.That(openings.All(static labels => !labels.Contains("Throwing check"))).IsTrue();
        await Assert.That(openings[2]).Contains("Reset to 0");
        await Assert.That(errors.Length).IsEqualTo(1).Because(string.Join(Environment.NewLine, errors.Select(static m =>
            m.Source + ": " + m.Text)));
    }
}
