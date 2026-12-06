// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using BaseApplicationBuilder = NetworkInspector.BaseApp.BaseApplicationBuilder;
using CommandDefinitionOfNone = NetworkInspector.BaseApp.Core.Commands.CommandDefinition<
    NetworkInspector.BaseApp.Core.Commands.Base.NoParameters, NetworkInspector.BaseApp.Core.Commands.Base.Done>;
using CommandKind = NetworkInspector.BaseApp.Core.Commands.CommandKind;
using CommandResult = NetworkInspector.BaseApp.Core.Commands.CommandResult;
using Done = NetworkInspector.BaseApp.Core.Commands.Base.Done;
using PaletteColors = NetworkInspector.BaseApp.Styling.PaletteColors;

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The instance badge: the Settings tab of an instance scope and the target cell of the Commands page show the
/// id in the
/// instance color, the display name beside it where room allows, and a tooltip naming kind, id, and name; a rename
/// shows within one
/// second.</summary>
/// <remarks>Host effect: contained. The sample runs in this process on a loopback port; the browser is
/// headless.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class InstanceBadgeTests : JourneyTest
{
    #region Helpers

    /// <summary>A command of the target kind counter that this test adds to the sample: the sample's own commands take
    /// no target.</summary>
    private static readonly CommandDefinitionOfNone _Touch = new("test.counter.touch", "Touches a counter (a test command: answers done).",
        CommandKind.Change, targetKind: "counter");

    /// <summary>Adds <see cref="_Touch"/> to the sample.</summary>
    /// <param name="builder">The builder.</param>
    private static void _AddTouch(BaseApplicationBuilder builder) =>
        builder.Core.Commands.Add(_Touch, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())), "Instance Badge Test");

    /// <summary>The Settings tab of counter 1.</summary>
    /// <param name="page">The window.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Tab(IPage page) => page.Locator(".ni-tab[data-scope='counter:1']");

    /// <summary>Renames counter 1 over REST.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The new name.</param>
    /// <returns>The result JSON of the rename.</returns>
    private static Task<string> _RenameAsync(UiSample sample, string name) => Shells.RunAsync(sample, "instances.rename",
        JsonSerializer.Serialize(new Dictionary<string, string> { ["target"] = "counter:1", ["name"] = name }));

    /// <summary>The computed-style form of a hex color.</summary>
    /// <param name="hex">The <c>#rrggbb</c> value.</param>
    /// <returns>The <c>rgb(r, g, b)</c> text a browser reports.</returns>
    private static string _Rgb(string hex) => Invariant(
        $"rgb({Convert.ToInt32(hex[1..3], 16)}, {Convert.ToInt32(hex[3..5], 16)}, {Convert.ToInt32(hex[5..7], 16)})");

    /// <summary>Moves the pointer away, closes a shown tooltip, and takes the focus off the focused element, so the
    /// next hover or
    /// focus raises a fresh tooltip (focusing the element that holds the focus already raises no focus
    /// event).</summary>
    /// <returns>A task.</returns>
    private async Task _ResetTipAsync()
    {
        await Page.Mouse.MoveAsync(1, 1);
        await Page.Keyboard.PressAsync("Escape");
        await Page.EvaluateAsync("() => document.activeElement instanceof HTMLElement && document.activeElement.blur()");
    }

    #endregion

    [Test, Property("Card", "TEST-INSTANCE-BADGE")]
    public async Task SettingsTabAndCommandTargetShowOneBadgeFollowARenameAndFitAPhone()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);

        // The user greets counter 1 from its context menu on the Counter page: the sample plugin's targeted command
        // sampleplugin.greet.
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator menu = Page.Locator("[data-test=context-menu]");
        await Page.Locator("[data-test=counter-row][data-counter='1']").ClickAsync(new() { Button = MouseButton.Right });
        await menu.Locator(".ni-context-group > [role=menuitem]", new() { HasText = "Sample plugin" }).ClickAsync();
        await menu.Locator(".ni-context-submenu[aria-label='Sample plugin'] [role=menuitem]", new() { HasText = "Say hello to this counter" })
            .ClickAsync();
        await Assertions.Expect(Page.Locator("#ni-toast")).ToHaveTextAsync("Hello, counter 1");

        // Settings: counter 1, Front door, color 4: the id in the color's pill, the name beside it; the raw id
        // counter:1 is not shown.
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings").AbsoluteUri);
        ILocator tab = _Tab(Page);
        ILocator badge = tab.Locator("[data-test=instance-badge]");
        ILocator pill = badge.Locator(".ni-badge-instance-id");
        ILocator name = badge.Locator(".ni-badge-instance-name");
        ILocator tip = Page.Locator("#ni-tip");
        await Assertions.Expect(pill).ToHaveTextAsync("1");
        await Assertions.Expect(pill).ToHaveCSSAsync("background-color", _Rgb(PaletteColors.All[3].Dark));
        await Assertions.Expect(name).ToHaveTextAsync("Front door");
        await Assertions.Expect(tab).ToHaveTextAsync("1 Front door");
        await Assertions.Expect(badge).ToHaveAttributeAsync("data-color", "4");

        // The tooltip on hover and on keyboard focus: line 1 names kind, id, and name; line 2 names the scope.
        await badge.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync(new Regex("^Counter 1 · Front door\n"));
        await _ResetTipAsync();
        await tab.FocusAsync();
        await Assertions.Expect(tip).ToHaveTextAsync(new Regex("^Counter 1 · Front door\n"));
        await _ResetTipAsync();

        // Commands: the greeting's entry shows the same badge as its target, with the same tooltip; a rename shows
        // within one second.
        // One window visits both places in turn: a second window of the same browser context did not keep the Commands
        // page while
        // this one navigated.
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "commands");
        ILocator target = Page.Locator(".ni-list-row", new() { HasText = "sampleplugin.greet" }).Locator("[data-test=instance-badge]");
        await Assertions.Expect(target).ToHaveTextAsync("1 Front door");
        await Assertions.Expect(target).ToHaveAttributeAsync("data-instance", "counter:1");
        await Assertions.Expect(target).ToHaveAttributeAsync("data-color", "4");
        await Assertions.Expect(target.Locator(".ni-badge-instance-id")).ToHaveCSSAsync("background-color", _Rgb(PaletteColors.All[3].Dark));
        await target.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync("Counter 1 · Front door");
        await _ResetTipAsync();
        _ = await _RenameAsync(sample, "Back door");
        await Assertions.Expect(target).ToHaveTextAsync("1 Back door", new() { Timeout = 1_000 });

        // Settings shows the new name with the tooltip; its own live update is the 64-character rename below.
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings").AbsoluteUri);
        await Assertions.Expect(name).ToHaveTextAsync("Back door");
        await tab.FocusAsync();
        await Assertions.Expect(tip).ToHaveTextAsync(new Regex("^Counter 1 · Back door\n"));
        await _ResetTipAsync();

        // A name of 64 characters is cut with an ellipsis beside the badge and complete in the tooltip.
        string longName = "Long " + new string('m', 59);
        _ = await _RenameAsync(sample, longName);
        await Assertions.Expect(name).ToHaveTextAsync(longName, new() { Timeout = 1_000 });
        bool cut = await name.EvaluateAsync<bool>("e => e.scrollWidth > e.clientWidth && getComputedStyle(e).textOverflow === 'ellipsis'");
        await badge.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync(new Regex("^" + Regex.Escape("Counter 1 · " + longName) + "\n"));
        await _ResetTipAsync();

        // At 390 × 844 the tab shows the badge without the name; the tooltip still names the counter, and the page does
        // not scroll
        // sideways.
        await Page.SetViewportSizeAsync(390, 844);
        await Assertions.Expect(name).ToBeHiddenAsync();
        await Assertions.Expect(pill).ToBeVisibleAsync();
        await tab.FocusAsync();
        await Assertions.Expect(tip).ToHaveTextAsync(new Regex("^" + Regex.Escape("Counter 1 · " + longName) + "\n"));
        bool fits = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth");

        await Assert.That(cut).IsTrue();
        await Assert.That(fits).IsTrue();
    }

    /// <summary>Code test of the Commands page target cell: a targeted entry shows its target's badge with the tooltip
    /// and follows a
    /// rename; an entry whose instance ended shows the id in the neutral pill with kind and id in the tooltip; an entry
    /// without a
    /// target stays text.</summary>
    [Test]
    public async Task CommandsPageShowsTheTargetAsItsBadge()
    {
        await using UiSample sample = await UiSample.StartAsync(_AddTouch);
        await sample.AcceptLicensesAsync();
        foreach (string target in (string[])["counter:1", "counter:2"])
        {
            using JsonDocument touched = await sample.PostCommandAsync("test.counter.touch", "{}", "target=" + target);
            UiSample.ThrowUnlessOk(touched);
        }

        _ = await Shells.RunAsync(sample, "sample.instance.end", "{\"instance\":\"2\"}");
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "commands");
        ILocator first = Page.Locator(".ni-list-row [data-test=instance-badge][data-instance='counter:1']");
        ILocator ended = Page.Locator(".ni-list-row [data-test=instance-badge][data-instance='counter:2']");
        ILocator tip = Page.Locator("#ni-tip");

        await Assertions.Expect(first).ToHaveTextAsync("1 Front door");
        await Assertions.Expect(first).ToHaveAttributeAsync("data-color", "4");
        await Assertions.Expect(first.Locator(".ni-badge-instance-id")).ToHaveCSSAsync("background-color", _Rgb(PaletteColors.All[3].Dark));
        await first.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync("Counter 1 · Front door");
        await _ResetTipAsync();
        await Assertions.Expect(ended).ToHaveTextAsync("2");
        await Assertions.Expect(ended).ToHaveAttributeAsync("data-color", "none");
        await ended.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync("Counter 2");
        await _ResetTipAsync();

        _ = await _RenameAsync(sample, "Back door");
        await Assertions.Expect(first).ToHaveTextAsync("1 Back door", new() { Timeout = 1_000 });
        int untargetedBadges = await Page.Locator(".ni-list-row", new() { HasText = "sample.instance.end" }).Locator("[data-test=instance-badge]")
            .CountAsync();

        await Assert.That(untargetedBadges).IsEqualTo(0);
    }
}
