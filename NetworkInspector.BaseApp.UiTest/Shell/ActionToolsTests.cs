// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>An app menu entry and a tool that name one action share its label, icon, tooltip, and state: the sample's
/// <c>Reset counter 1</c> and the Reset tool of the widget of counter 1 both name
/// <c>sample.counter.reset</c>.</summary>
/// <remarks>
/// Contained: an in-process sample and headless Edge. Sync: the app menu key <c>app/sample/reset counter 1</c> of the
/// sample's
/// SampleMenu, the tool id of <c>Tool.ForAction</c> (the action id), and the counter widget's state member
/// <c>counter</c>.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class ActionToolsTests : JourneyTest
{
    /// <summary>The app menu key of the entry Reset counter 1.</summary>
    private const string _ResetCounter = "app/sample/reset counter 1";

    /// <summary>The parts of a control as a person meets them.</summary>
    /// <param name="Label">The label (the entry's text or the tool's accessible name).</param>
    /// <param name="Icon">The icon name shown.</param>
    /// <param name="Tip">The tooltip (<c>data-tip</c>).</param>
    /// <param name="Disabled">Whether it is disabled.</param>
    private sealed record Parts(string? Label, string? Icon, string? Tip, bool Disabled);

    /// <summary>Opens the app menu's branch Sample.</summary>
    /// <returns>A task.</returns>
    private async Task _OpenSampleAsync()
    {
        await Shells.AppMenuButton(Page).ClickAsync();
        await Shells.AppMenuNode(Page, "app/sample").ClickAsync();
        await Assertions.Expect(Shells.AppMenuNode(Page, _ResetCounter)).ToBeVisibleAsync();
    }

    /// <summary>The parts of the app menu entry, read with the menu open, then the menu closes.</summary>
    /// <returns>The parts.</returns>
    private async Task<Parts> _EntryAsync()
    {
        await _OpenSampleAsync();
        ILocator entry = Shells.AppMenuNode(Page, _ResetCounter);
        Parts parts = new((await entry.InnerTextAsync()).Trim(), await entry.Locator(".ni-menu-icon").GetAttributeAsync("data-icon"),
            await entry.GetAttributeAsync("data-tip"), await entry.GetAttributeAsync("aria-disabled") == "true");
        await Shells.AppMenuButton(Page).ClickAsync();
        return parts;
    }

    /// <summary>The parts of the Reset tool of a widget.</summary>
    /// <param name="tool">The tool.</param>
    /// <returns>The parts.</returns>
    private static async Task<Parts> _ToolAsync(ILocator tool) => new(await tool.GetAttributeAsync("aria-label"),
        await tool.EvaluateAsync<string?>("(e) => e.querySelector('svg') ? 'svg' : null"), await tool.GetAttributeAsync("data-tip"),
        await tool.GetAttributeAsync("aria-disabled") == "true");

    /// <summary>The runs of <c>sample.counter.reset</c> with origin <c>ui</c> and their parameters.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The parameters text of each run.</returns>
    private static async Task<string[]> _UiResetsAsync(UiSample sample)
    {
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}"));
        return [.. log.RootElement.GetProperty("entries").EnumerateArray()
            .Where(static entry => entry.GetProperty("name").GetString() == "sample.counter.reset" && entry.GetProperty("origin").GetString() == "ui")
            .Select(static entry => entry.TryGetProperty("target", out JsonElement target)
                ? target.GetString() ?? string.Empty
                : string.Empty)];
    }

    [Test, Property("Card", "TEST-ACTION-TOOLS")]
    public async Task MenuEntryAndToolShareTheActionsPartsAndStateAndRunTheSameCommand()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.counter.reset");
        await Dashboard.DashboardJourneys.CloseAllAsync(sample);
        _ = await Shells.RunAsync(sample, "widget.create", "{\"type\":\"sample.counter\",\"state\":{\"value\":0,\"counter\":\"1\"}}");
        await Page.SetViewportSizeAsync(1920, 1080);
        await Dashboard.DashboardJourneys.OpenAsync(Page, sample);
        ILocator frame = Dashboard.DashboardJourneys.FrameOfType(Page, "sample.counter");
        ILocator tool = frame.Locator(".ni-widget-head .ni-tool-row > [data-tool='sample.counter.reset']");
        ILocator value = frame.Locator("[data-test=counter-widget-value]");
        await Assertions.Expect(value).ToHaveTextAsync("Counter 0");

        // At 0: both disabled with Already 0.
        await Assertions.Expect(tool).ToHaveAttributeAsync("aria-disabled", "true");
        Parts entryAtZero = await _EntryAsync();
        Parts toolAtZero = await _ToolAsync(tool);

        // After Add one: both enabled with the action's label, icon, and tooltip.
        await frame.Locator("[data-test=counter-widget-add]").ClickAsync();
        await Assertions.Expect(value).ToHaveTextAsync("Counter 1");
        await Assertions.Expect(tool).Not.ToHaveAttributeAsync("aria-disabled", "true");
        Parts entryEnabled = await _EntryAsync();
        Parts toolEnabled = await _ToolAsync(tool);

        // Picking either sets the counter to 0.
        await _OpenSampleAsync();
        await Shells.AppMenuNode(Page, _ResetCounter).ClickAsync();
        await Assertions.Expect(value).ToHaveTextAsync("Counter 0");
        await frame.Locator("[data-test=counter-widget-add]").ClickAsync();
        await Assertions.Expect(value).ToHaveTextAsync("Counter 1");
        await tool.ClickAsync();
        await Assertions.Expect(value).ToHaveTextAsync("Counter 0");
        string[] resets = await _UiResetsAsync(sample);

        await Assert.That(entryAtZero with { Icon = null }).IsEqualTo(new Parts("Reset to 0", null, "Already 0", true));
        await Assert.That(toolAtZero).IsEqualTo(new Parts("Reset to 0", "svg", "Already 0", true));
        await Assert.That(entryEnabled).IsEqualTo(new Parts("Reset to 0", "refresh-cw", "Reset this counter to 0", false));
        await Assert.That(toolEnabled).IsEqualTo(new Parts("Reset to 0", "svg", "Reset this counter to 0", false));
        await Assert.That(resets.Length).IsEqualTo(2);
        await Assert.That(resets.Distinct().Count()).IsEqualTo(1);
    }
}
