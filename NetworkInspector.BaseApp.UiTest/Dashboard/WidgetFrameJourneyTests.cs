// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Dashboard;

/// <summary>The widget frame contains a failing widget, a widget with a failing tool, and a blocked widget; the rest
/// keeps working.</summary>
/// <remarks>Sync: the tools of samples/Sample.Application.TestPlugins/FailingHeaderWidget.razor (ids faulty-tool-ok and
/// faulty-tool-throwing) and the Error text of NetworkInspector.BaseApp/Components/Shared/ToolRow.razor.cs
/// (Check).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample with test plugins.
public sealed class WidgetFrameJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-WIDGET-FRAME")]
    public async Task FailurePanelRetryBlockAndFailingToolAreContained()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await DashboardJourneys.CloseAllAsync(sample);
        foreach (string type in (string[])["sample.counter", "faulty.failing", "faulty.blocked", "faulty.failingheader"])
        {
            using JsonDocument created = await sample.PostCommandAsync("widget.create", Invariant($"{{\"type\":\"{type}\"}}"));
            UiSample.ThrowUnlessOk(created);
        }

        await Page.SetViewportSizeAsync(2560, 1440);
        await DashboardJourneys.OpenAsync(Page, sample);
        await Assertions.Expect(Page.Locator(".ni-dash-cols > .ni-widget")).ToHaveCountAsync(4);
        ILocator failing = DashboardJourneys.FrameOfType(Page, "faulty.failing");
        ILocator blocked = DashboardJourneys.FrameOfType(Page, "faulty.blocked");
        ILocator tooled = DashboardJourneys.FrameOfType(Page, "faulty.failingheader");
        ILocator counter = DashboardJourneys.FrameOfType(Page, "sample.counter");

        // Every frame: title, plugin badge (the plugin's widgets), move, detach, close.
        List<string> missing = [];
        foreach (ILocator frame in new[] { failing, blocked, tooled, counter })
        {
            string[] parts = [".ni-widget-title", "[data-test=widget-move-left]", "[data-test=widget-move-right]", "[data-test=widget-detach]",
                "[data-test=widget-close]"];
            foreach (string part in frame == counter ? parts : [.. parts, ".ni-badge"])
            {
                if (await frame.Locator(part).CountAsync() != 1)
                {
                    missing.Add(await frame.GetAttributeAsync("data-type") + " " + part);
                }
            }
        }

        // The declared tools are icon buttons with a tooltip in the header; the tool whose check throws is left out.
        await Assertions.Expect(tooled.Locator("[data-test=failing-header-widget]")).ToBeVisibleAsync();
        ILocator ok = tooled.Locator(".ni-widget-head .ni-tool-row > [data-tool=faulty-tool-ok]");
        await Assertions.Expect(ok).ToBeVisibleAsync();
        string?[] okParts = [await ok.GetAttributeAsync("class"), await ok.GetAttributeAsync("data-tip")];
        int throwingTools = await tooled.Locator("[data-tool=faulty-tool-throwing]").CountAsync();
        string toolState = (await tooled.GetAttributeAsync("data-state"))!;
        int counterTools = await counter.Locator(".ni-widget-head .ni-tool-row > .ni-icon-button[data-tool][data-tip]").CountAsync();
        string badge = await failing.Locator(".ni-badge").InnerTextAsync();

        // The failing widget: the failure panel with Retry and one Error; Retry renders it.
        await Assertions.Expect(failing.Locator(".ni-widget-failed")).ToBeVisibleAsync();
        await failing.Locator("[data-test=widget-retry]").ClickAsync();
        await Assertions.Expect(failing.Locator("[data-test=failing-widget]")).ToBeVisibleAsync();

        // The counter still counts, and the good tool still runs.
        await counter.Locator("[data-test=counter-widget-add]").ClickAsync();
        await Assertions.Expect(counter.Locator("[data-test=counter-widget-value]")).ToHaveTextAsync("Counter 1");
        await ok.ClickAsync();
        await Assertions.Expect(tooled.Locator(".ni-widget-status")).ToHaveTextAsync("The tool ran.");

        // The blocked widget: its reason and Close.
        await Assertions.Expect(blocked.Locator(".ni-widget-block")).ToContainTextAsync("Waiting for a source that never comes.");
        await blocked.Locator("[data-test=widget-block-close]").ClickAsync();
        await Assertions.Expect(blocked).ToHaveCountAsync(0);
        IReadOnlyList<ListedMessage> messages = await Shells.MessagesAsync(sample);
        int failingErrors = messages.Count(static message => message.Type == "error" && message.Text.StartsWith("Widget Failing widget failed",
            StringComparison.Ordinal));
        int toolErrors = messages.Count(static message => message.Type == "error"
            && message.Text.StartsWith("Tool faulty-tool-throwing of Faulty Parts Plugin failed", StringComparison.Ordinal));
        using JsonDocument list = await sample.PostCommandAsync("messages.list", "{\"pageSize\":1000}");
        long failingCount = list.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray()
            .Where(static entry => entry.GetProperty("text").GetString()!.StartsWith("Widget Failing widget failed", StringComparison.Ordinal))
            .Sum(static entry => entry.GetProperty("count").GetInt64());
        long toolCount = list.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray()
            .Where(static entry => entry.GetProperty("text").GetString()!.StartsWith("Tool faulty-tool-throwing", StringComparison.Ordinal))
            .Sum(static entry => entry.GetProperty("count").GetInt64());

        await Assert.That(missing).IsEmpty();
        await Assert.That(badge).IsEqualTo("Faulty Parts Plugin");
        await Assert.That(okParts[0]).Contains("ni-icon-button");
        await Assert.That(okParts[1]).IsEqualTo("Write a status line");
        await Assert.That(throwingTools).IsEqualTo(0);
        await Assert.That(toolState).IsEqualTo("shown");
        await Assert.That(counterTools).IsEqualTo(2);
        await Assert.That(failingErrors).IsEqualTo(1);
        await Assert.That(failingCount).IsEqualTo(1);
        await Assert.That(toolErrors).IsEqualTo(1);
        await Assert.That(toolCount).IsEqualTo(1);
    }
}
