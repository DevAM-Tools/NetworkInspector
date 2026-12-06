// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Dashboard;

/// <summary>A plugin's failing page, status item, and hanging command take down neither the shell nor the commands of
/// others.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample with test plugins.
public sealed class FaultContainedJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-BASE-FAULT-CONTAINED")]
    public async Task FaultCardOtherStatusItemsAndCommandsKeepWorking()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        // agent.requestTime bounds the hanging request, so the end of the run waits at most 10 s for it (the default is
        // 30 s).
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set, "--set", "agent.requestTime=10s");
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Shells.Entry(Page, "faulty.page").ClickAsync();
        await Assertions.Expect(Shells.Host(Page).Locator("[data-test=page-fault]")).ToBeVisibleAsync();
        await Assertions.Expect(Page.Locator("[data-status='sample.counter']")).ToBeVisibleAsync();
        int faultyItems = await Page.Locator("[data-status='faulty.status']").CountAsync();

        // A command that never answers holds no queue of others.
        Task<JsonDocument> hang = sample.PostCommandAsync("faulty.hang", "{}");

        // The hanging request ends with the run (agent.requestTime); its failure then is expected and observed here.
        _ = hang.ContinueWith(static task => task.Exception, CancellationToken.None, TaskContinuationOptions
            .OnlyOnFaulted, TaskScheduler.Default);
        Task<JsonDocument> add = sample.PostCommandAsync("sample.counter.add", "{\"amount\":1}");
        Task first = await Task.WhenAny(add, Task.Delay(TimeSpan.FromSeconds(5)));
        using JsonDocument added = await add;
        IReadOnlyList<ListedMessage> messages = await Shells.MessagesAsync(sample);
        ListedMessage[] faults = [.. messages.Where(static message => message.Type == "error"
            && (message.Source.Contains("Faulty Parts Plugin", StringComparison.Ordinal) || message.Text.Contains("Faulty Parts Plugin", StringComparison
                .Ordinal)))];
        string report = string.Join(" | ", faults.Select(static fault => fault.Source + ": " + fault.Text));

        await Assert.That(first).IsSameReferenceAs(add);
        await Assert.That(added.RootElement.GetProperty("ok").GetBoolean()).IsTrue();
        await Assert.That(hang.IsCompleted).IsFalse();
        await Assert.That(faultyItems).IsEqualTo(0);
        await Assert.That(faults.Any(static fault => fault.Text.Contains("faulty page", StringComparison.OrdinalIgnoreCase)))
            .IsTrue().Because(report);
        await Assert.That(faults.Any(static fault => fault.Text.Contains("faulty status item", StringComparison.OrdinalIgnoreCase)))
            .IsTrue().Because(report);
        await Assert.That(faults.Select(static fault => fault.Text).Distinct(StringComparer.Ordinal).Count()).IsEqualTo(
            faults.Length).Because(report);
    }
}
