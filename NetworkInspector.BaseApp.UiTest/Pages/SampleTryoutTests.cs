// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using JsonNode = System.Text.Json.Nodes.JsonNode;

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The sample as the place to try every base feature: its own plugin loads without configuration, the one Demo
/// page creates
/// messages, runs jobs, and stacks popups, also on a phone, the Gallery shows every base component, and the developer
/// page shows what
/// an agent reads.</summary>
/// <remarks>The in-process sample finds its application folder <c>plugins/sample</c> next to this test assembly: the
/// test project's
/// build copies the sample plugin there, as the sample's build does next to its executable.</remarks>
[Category("Slow")] // Slow by design: a browser and in-process samples with plugins.
public sealed class SampleTryoutTests : JourneyTest
{
    #region Application plugin folder

    [Test, Property("Card", "TEST-PLUGIN-APP-FOLDER")]
    public async Task FreshStartLoadsTheApplicationPlugin()
    {
        // A fresh settings folder: plugins.paths is empty.
        await using UiSample sample = await UiSample.StartAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Assertions.Expect(Page.Locator("[data-test=license-popup]")).ToBeVisibleAsync();
        // Each popup entry as "{package or name} {version} ": a plugin line shows its UI name with its package id as
        // the name's tooltip.
        IReadOnlyList<string> licenses = await Page.Locator("[data-test=license-popup] [data-test=license-entry]").EvaluateAllAsync<string[]>(
            "all => all.map(e => { const n = e.querySelector('[data-field=name]'); return (n.dataset.tip || n.textContent.trim()) + ' '"
            + " + e.querySelector('[data-field=version]').textContent.trim() + ' '; })");
        using JsonDocument read = JsonDocument.Parse(await Shells.RunAsync(sample, "settings.read",
            "{\"scope\":\"application\",\"group\":\"plugins\",\"key\":\"plugins.paths\"}"));
        string paths = read.RootElement.GetProperty("rows")[0].GetProperty("valueText").GetString()!;
        PluginListRow waiting = (await _PluginRowsAsync(sample)).Single(static row => row.Name == "sample.plugin");
        int railBefore = await Shells.Entry(Page, "sample-plugin").CountAsync();

        // Accept: the plugin loads; its page joins the rail and its branch the app menu.
        await Page.Locator("[data-test=license-accept]").ClickAsync();
        await Assertions.Expect(Shells.Entry(Page, "sample-plugin")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Shells.WaitSettledAsync(sample);
        await Shells.AppMenuButton(Page).ClickAsync();
        await Assertions.Expect(Shells.AppMenuNode(Page, "plugin/sample.plugin")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Shells.OpenFromRailAsync(Page, "plugins");
        ILocator row = Page.Locator(".ni-list-row", new() { HasText = "Sample plugin" });
        await Assertions.Expect(row.Locator(".ni-entry-state")).ToHaveTextAsync("loaded");

        // The origin is a field of the plugin's details.
        await ListPageJourneys.OpenDetailsAsync(row);
        string originText = (await Page.Locator("[data-test=details-panel] dd[data-field=origin]").InnerTextAsync()).Trim();
        PluginListRow loaded = (await _PluginRowsAsync(sample)).Single(static row => row.Name == "sample.plugin");

        await Assert.That(paths).IsEqualTo("[]");
        await Assert.That(licenses.Any(static text => text.StartsWith("Sample.Application.Plugin.Greeting ", StringComparison.Ordinal))).IsTrue()
            .Because(string.Join(" | ", licenses));
        await Assert.That(licenses.Any(static text => text.StartsWith("Sample.Application.Plugin 1.0.0 ", StringComparison.Ordinal))).IsTrue()
            .Because(string.Join(" | ", licenses));
        await Assert.That(waiting.State).IsEqualTo("waiting");
        await Assert.That(railBefore).IsEqualTo(0);
        await Assert.That(loaded).IsEqualTo(new PluginListRow("sample.plugin", "loaded", "application"));
        await Assert.That(originText).IsEqualTo("Application");
    }

    [Test, Property("Card", "TEST-PLUGIN-APP-FOLDER")]
    public async Task ApplicationAndSettingPluginsLoadSideBySide()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("GuardedBystanderPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);

        // Both plugins reach an end state of their start (loaded, failed, or skipped) before anything is read.
        IReadOnlyList<PluginListRow> rows = await _EndedRowsAsync(sample, "sample.plugin", "test.bystander");
        await Page.SetViewportSizeAsync(1280, 900);
        await ListPageJourneys.OpenAsync(Page, sample, "plugins");
        ILocator bystander = Page.Locator(".ni-list-row", new() { HasText = "Guarded Bystander Plugin" });
        await ListPageJourneys.OpenDetailsAsync(bystander);
        string bystanderText = (await Page.Locator("[data-test=details-panel] dd[data-field=origin]").InnerTextAsync()).Trim();
        string shown = string.Join(", ", rows);

        await Assert.That(rows).Contains(new PluginListRow("sample.plugin", "loaded", "application")).Because(shown);
        await Assert.That(rows).Contains(new PluginListRow("test.bystander", "loaded", "setting")).Because(shown);
        await Assert.That(bystanderText).IsEqualTo("Setting");
    }

    #endregion

    #region Demo page and Gallery

    /// <summary>The base components the Gallery shows, one card each, titled with the type name.</summary>
    internal static readonly string[] GalleryComponents = ["IconButton", "Badge", "Card", "Toolbar", "ToolRow", "MenuBar", "Popover", "Tooltip",
        "BusyPulse", "PasteButton", "VirtualList", "DetailsPanel", "EntryList", "ContextMenu", "ConfirmPopup", "OptionForm", "FileBrowser"];

    /// <summary>
    /// For a section of the Demo page: <c>[whether the page scrolls sideways, the widest right edge of its buttons,
    /// the
    /// viewport width]</c>, in CSS pixels.</summary>
    private const string _SectionFitScript = """
        (section) => [document.documentElement.scrollWidth > window.innerWidth ? 1 : 0,
          Math.max(...[...section.querySelectorAll('button')].map((b) => b.getBoundingClientRect().right)), window.innerWidth]
        """;

    [Test, Property("Card", "TEST-BASE-SAMPLE-DEMO-PAGE")]
    public async Task OneDemoPageLetsAPersonTryEverything()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        await Page.SetViewportSizeAsync(1440, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Assertions.Expect(Shells.Entry(Page, "sample-plugin")).ToBeVisibleAsync();
        await Shells.ExpandRailAsync(sample, Page);
        string[] rail = await Page.Locator(".ni-rail .ni-menu-entries > *").EvaluateAllAsync<string[]>(
            "all => all.map(e => e.classList.contains('ni-rail-group') ? '#' + e.textContent.trim() : e.dataset.page)");

        // The Demo page on a phone (390 px): its three sections in this order, each one's buttons inside the viewport.
        await Page.SetViewportSizeAsync(390, 844);
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"demo\"}");
        await Shells.ExpectShownAsync(Page, "demo");
        string[] headings = [.. (await Page.Locator("[data-test=demo-page] h2").AllInnerTextsAsync()).Select(static text => text.Trim())];
        List<(string Section, double[] Fit)> fits = [];
        foreach (string section in (string[])["messages", "jobs", "popups"])
        {
            ILocator part = Page.Locator(Invariant($"[data-test=demo-page] section#{section}"));
            await part.ScrollIntoViewIfNeededAsync();
            await Assertions.Expect(part).ToBeVisibleAsync();
            fits.Add((section, await part.EvaluateAsync<double[]>(_SectionFitScript)));
        }

        // Messages: one Info, one Warning, one Error, and one Error with an exception.
        foreach (string type in new[] { "info", "warning", "error", "exception" })
        {
            await Page.Locator(Invariant($"[data-test=demo-message-{type}]")).ClickAsync();
        }

        IReadOnlyList<ListedMessage> messages = await _MessagesAsync(sample, 4);

        // Jobs: start a job and stop it, start one that fails, and start the job with the very long status.
        await Page.Locator("[data-test=demo-job-start]").ClickAsync();
        _ = await _JobsAsync(sample, static jobs => jobs.Any(static job => job.GetProperty("uiName").GetString() == "Count to 100"
            && job.GetProperty("state").GetString() is "pending" or "running"));
        await Page.Locator("[data-test=demo-job-stop-all]").ClickAsync();
        _ = await _JobsAsync(sample, static jobs => jobs.Any(static job => job.GetProperty("state").GetString() == "cancelled"));
        await Page.Locator("[data-test=demo-job-fail]").ClickAsync();
        await Page.Locator("[data-test=demo-job-long]").ClickAsync();
        IReadOnlyList<JsonElement> jobs = await _JobsAsync(sample, static jobs =>
            jobs.Any(static job => job.GetProperty("uiName").GetString() == "Failing demo" && job.GetProperty("state").GetString() == "failed")
            && jobs.Any(static job => job.GetProperty("uiName").GetString() == "Very long status"
                && job.TryGetProperty("statusShortened", out JsonElement mark) && mark.ValueKind == JsonValueKind.String));

        // Popups: three stacked page popups on the Demo page, the trail names all three; then a widget popup on the
        // dashboard.
        await Page.Locator("[data-test=demo-popup-stack]").ClickAsync();
        ILocator popups = Page.Locator("[data-test=popup-layer] .ni-popup");
        await Assertions.Expect(popups).ToHaveCountAsync(3);
        IReadOnlyList<string> titles = await popups.Locator(".ni-popup-title").AllInnerTextsAsync();
        string[] types = await popups.EvaluateAllAsync<string[]>("all => all.map(e => e.dataset.popupType)");
        string trail = await popups.Last.Locator("[data-test=popup-trail]").InnerTextAsync();
        for (int open = 3; open > 0; open--)
        {
            await Page.Keyboard.PressAsync("Escape");
            await Assertions.Expect(popups).ToHaveCountAsync(open - 1);
        }

        await Page.Locator("[data-test=demo-popup-widget]").ClickAsync();
        await Shells.ExpectShownAsync(Page, "dashboard");
        ILocator widgetPopup = Page.Locator(".ni-widget[data-type='sample.counter'] .ni-widget-popups [data-popup-type='sample.widgetRename']");
        await Assertions.Expect(widgetPopup).ToBeVisibleAsync();

        // The Gallery stays a page of its own: one card per base component, titled with its name.
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"gallery\"}");
        await Shells.ExpectShownAsync(Page, "gallery");
        IReadOnlyList<string> cards = await Page.Locator("[data-test=gallery-page] [data-component]").EvaluateAllAsync<string[]>(
            "all => all.map(e => e.dataset.component + '=' + (e.querySelector('.ni-card-title')?.textContent.trim() ?? ''))");

        // One Demo page in the rail, outside the Demo group; the old try-out pages are gone.
        int group = Array.IndexOf(rail, "#Demo");
        await Assert.That(rail.Count(static page => page == "demo")).IsEqualTo(1).Because(string.Join(',', rail));
        await Assert.That(group).IsGreaterThan(Array.IndexOf(rail, "demo")).Because(string.Join(',', rail));
        await Assert.That(rail).DoesNotContain("messages-demo").And.DoesNotContain("jobs-demo").And.DoesNotContain("popups-demo");
        await Assert.That(rail[(group + 1)..]).Contains("gallery").And.Contains("lists");
        await Assert.That(rail).Contains("sample-plugin");
        await Assert.That(headings).IsEquivalentTo(["Messages", "Jobs", "Popups"], CollectionOrdering.Matching);
        foreach ((string section, double[] fit) in fits)
        {
            await Assert.That(fit[0]).IsEqualTo(0d).Because(section + ": the page scrolls sideways");
            await Assert.That(fit[1]).IsLessThanOrEqualTo(fit[2]).Because(section + ": a button ends outside the viewport");
        }

        foreach ((string type, string text) in new[] { ("info", "Info from the Messages demo"), ("warning", "Warning from the Messages demo"),
            ("error", "Error from the Messages demo"), ("error", "Error with an exception from the Messages demo") })
        {
            await Assert.That(messages.Count(message => message.Type == type && message.Text == text)).IsEqualTo(1)
                .Because(text);
        }

        await Assert.That(jobs.Any(static job => job.GetProperty("uiName").GetString() == "Count to 100"
            && job.GetProperty("state").GetString() == "cancelled")).IsTrue();
        await Assert.That(jobs.Any(static job => job.GetProperty("uiName").GetString() == "Failing demo"
            && job.GetProperty("state").GetString() == "failed")).IsTrue();
        await Assert.That(jobs.Any(static job => job.GetProperty("uiName").GetString() == "Very long status"
            && job.TryGetProperty("statusShortened", out JsonElement mark) && mark.GetString()!.Contains("characters kept", StringComparison
                .Ordinal)))
            .IsTrue().Because(string.Join(" | ", jobs.Select(static job => job.GetProperty("uiName").GetString())));
        await Assert.That(types).IsEquivalentTo(["sample.rename", "base.confirm", "base.fileBrowser"], CollectionOrdering.Matching);
        await Assert.That(trail).IsEqualTo(string.Join(" › ", titles));
        await Assert.That(cards).IsEquivalentTo(GalleryComponents.Select(static name => name + "=" + name),
            CollectionOrdering.Matching);
    }

    /// <summary>The messages of <c>messages.list</c> once at least <paramref name="count"/> came from the Messages
    /// section; bounded,
    /// 10 s.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="count">How many messages whose text names the Messages demo the test waits for.</param>
    /// <returns>The messages.</returns>
    /// <remarks>Polls: the commands run in the application; REST has no event of a new message.</remarks>
    private static async Task<IReadOnlyList<ListedMessage>> _MessagesAsync(ISampleRun sample, int count)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (true)
        {
            IReadOnlyList<ListedMessage> messages = await Shells.MessagesAsync(sample);
            if (messages.Count(static message => message.Text.EndsWith("from the Messages demo", StringComparison.Ordinal)) >= count
                || watch.Elapsed > TimeSpan.FromSeconds(10))
            {
                return messages;
            }

            // A short wait between two reads of the list.
            await Task.Delay(50);
        }
    }

    /// <summary>The entries of <c>jobs.list</c> once <paramref name="done"/> holds for them; bounded, 15 s (the failing
    /// job fails after
    /// three steps of 100 ms; the long-status job reports at its start).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="done">Whether the entries show what the test waits for.</param>
    /// <returns>The entries, cloned out of the answer.</returns>
    /// <remarks>Polls: the jobs run in the application; REST has no event of a job's change.</remarks>
    private static async Task<IReadOnlyList<JsonElement>> _JobsAsync(ISampleRun sample, Func<IReadOnlyList<JsonElement>,
        bool> done)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (true)
        {
            using JsonDocument list = JsonDocument.Parse(await Shells.RunAsync(sample, "jobs.list", "{\"pageSize\":100}"));
            JsonElement[] jobs = [.. list.RootElement.GetProperty("entries").EnumerateArray().Select(static job => job
                .Clone())];
            if (done(jobs) || watch.Elapsed > TimeSpan.FromSeconds(15))
            {
                return jobs;
            }

            // A short wait between two reads of the list.
            await Task.Delay(50);
        }
    }

    #endregion

    #region Developer page

    /// <remarks>The link to the debugging guide is checked by its address and its new-tab form, not followed: following
    /// it would open
    /// a tab of the repository on the web.</remarks>
    [Test, Property("Card", "TEST-BASE-SAMPLE-DEVPAGE")]
    public async Task DeveloperPageShowsTheFacts()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSamplePluginStartedAsync(sample);
        await Page.SetViewportSizeAsync(1440, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // The developer page: the UI state as ui.state returns it, the log file path, and the log level.
        await Shells.Entry(Page, "developer").ClickAsync();
        await Shells.ExpectShownAsync(Page, "developer");
        ILocator state = Page.Locator("[data-test=dev-ui-state-json]");
        await Assertions.Expect(state).ToContainTextAsync("\"developer\"");
        string shownState = await state.TextContentAsync() ?? string.Empty;
        string restState = await Shells.RunAsync(sample, "ui.state");
        string logPath = (await Page.Locator("[data-test=dev-log-path]").TextContentAsync() ?? string.Empty).Trim();
        string? levelBefore = await Page.Locator("[data-test=dev-log-level]").InputValueAsync();
        ILocator guide = Page.Locator("[data-test=dev-guide-link]");
        string? guideAddress = await guide.GetAttributeAsync("href");
        string? guideTarget = await guide.GetAttributeAsync("target");

        // Raise the level to diagnostic (debug), open the failing page, and return.
        _ = await Page.Locator("[data-test=dev-log-level]").SelectOptionAsync("debug");
        await Assertions.Expect(Page.Locator("[data-test=dev-log-level-applied]")).ToHaveTextAsync("debug");
        await Shells.Entry(Page, "faulty.page").ClickAsync();
        await Assertions.Expect(Shells.Host(Page).Locator("[data-test=page-fault]")).ToBeVisibleAsync();
        await Shells.Entry(Page, "developer").ClickAsync();
        await Shells.ExpectShownAsync(Page, "developer");
        ILocator error = Page.Locator("[data-test=dev-error]", new() { HasText = "faulty page" });
        await Assertions.Expect(error).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        string exception = await error.Locator("[data-test=dev-error-exception]").TextContentAsync() ?? string.Empty;
        await Assertions.Expect(Page.Locator("[data-test=dev-command]", new() { HasText = "faulty.page" }).First).ToBeVisibleAsync();
        // The plugin behind that Error is named under Plugin faults, with the Error's text.
        ILocator fault = Page.Locator("[data-test=dev-fault][data-plugin='Faulty Parts Plugin']");
        await Assertions.Expect(fault).ToHaveCountAsync(1);
        string faultLine = await fault.TextContentAsync() ?? string.Empty;
        string[] replayable = await Page.Locator("[data-test=dev-command]").EvaluateAllAsync<string[]>(
            "all => all.slice(0, 3).map(e => e.dataset.command)");
        using JsonDocument level = JsonDocument.Parse(await Shells.RunAsync(sample, "settings.read",
            "{\"scope\":\"application\",\"key\":\"log.level\"}"));

        // Replay the journal of the last three commands: they run again, with origin replay.
        await Page.Locator("[data-test=dev-replay]").ClickAsync();
        await Shells.ExpectShownAsync(Page, "developer");
        IReadOnlyList<string> replayed = await _ReplayedAsync(sample, replayable.Length);

        await Assert.That(JsonNode.DeepEquals(JsonNode.Parse(shownState), JsonNode.Parse(restState))).IsTrue().Because(
            shownState + " ≠ " + restState);
        await Assert.That(logPath).StartsWith(Path.Combine(sample.SettingsPath, "logs") + Path.DirectorySeparatorChar);
        await Assert.That(logPath).EndsWith(".log");
        await Assert.That(levelBefore).IsEqualTo("warning");
        await Assert.That(level.RootElement.GetProperty("rows")[0].GetProperty("valueText").GetString()).IsEqualTo("debug");
        await Assert.That(exception).Contains("The faulty page failed on purpose.");
        await Assert.That(replayable.Length).IsEqualTo(3);
        await Assert.That(replayed).IsEquivalentTo(replayable.Reverse(), CollectionOrdering.Matching);
        await Assert.That(faultLine).Contains("faulty.page failed to show");
        await Assert.That(guideAddress).IsEqualTo(_DebuggingGuideAddress);
        await Assert.That(guideTarget).IsEqualTo("_blank");
    }

    /// <summary>
    /// The address of the debugging guide in the repository. Sync: <c>DeveloperPage.GuideLink</c> of the sample
    /// (internal
    /// there) and the path of docs/guides/debugging.md.</summary>
    private const string _DebuggingGuideAddress = "https://github.com/DevAM-Tools/NetworkInspector/blob/main/docs/guides/debugging.md";

    [Test]
    public async Task HelpDebuggingGuideOpensTheDeveloperPageWithTheGuideLink()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1440, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "counter");

        // Help ▸ Debugging guide, after the Gallery tour, runs its command (ui.navigate to the developer page) with
        // origin ui.
        await Shells.AppMenuButton(Page).ClickAsync();
        await Shells.AppMenuNode(Page, "help").ClickAsync();
        ILocator entry = Shells.AppMenuNode(Page, "help/guide/debugging");
        string label = (await entry.TextContentAsync() ?? string.Empty).Trim();
        string[] help = await Page.Locator("[data-menu^='help/']:visible").EvaluateAllAsync<string[]>("all => all.map(e => e.dataset.menu)");
        await entry.ClickAsync();
        await Shells.ExpectShownAsync(Page, "developer");
        ILocator guide = Page.Locator("[data-test=dev-guide-link]");
        string? address = await guide.GetAttributeAsync("href");
        string? target = await guide.GetAttributeAsync("target");
        string? rel = await guide.GetAttributeAsync("rel");
        string text = (await guide.TextContentAsync() ?? string.Empty).Trim();
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":100}"));
        JsonElement navigate = log.RootElement.GetProperty("entries").EnumerateArray()
            .First(static entry => entry.GetProperty("name").GetString() == "ui.navigate");

        await Assert.That(navigate.GetProperty("origin").GetString()).IsEqualTo("ui");
        await Assert.That(navigate.GetProperty("parametersJson").GetString()).IsEqualTo("{\"page\":\"developer\",\"parameters\":null}");
        await Assert.That(label).IsEqualTo("Debugging guide");
        await Assert.That(help).IsEquivalentTo(["help/guide/tour", "help/guide/debugging"],
            CollectionOrdering.Matching);
        await Assert.That(address).IsEqualTo(_DebuggingGuideAddress);
        await Assert.That(target).IsEqualTo("_blank");
        await Assert.That(rel).IsEqualTo("noopener");
        await Assert.That(text).IsEqualTo("Debugging guide: how to find the cause of a fault");
    }

    /// <summary>The names of the newest <paramref name="count"/> entries of <c>commands.log</c> with origin replay,
    /// oldest first, once
    /// that many exist; bounded, 20 s.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="count">How many replayed entries the test waits for.</param>
    /// <returns>The names.</returns>
    /// <remarks>Polls: the replay runs in the application; REST has no event of its end.</remarks>
    private static async Task<IReadOnlyList<string>> _ReplayedAsync(ISampleRun sample, int count)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (true)
        {
            using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":100}"));
            string[] replayed = [.. log.RootElement.GetProperty("entries").EnumerateArray()
                .Where(static entry => entry.GetProperty("origin").GetString() == "replay")
                .Select(static entry => entry.GetProperty("name").GetString()!)];
            if (replayed.Length >= count || watch.Elapsed > TimeSpan.FromSeconds(20))
            {
                return [.. replayed.Take(count).Reverse()];
            }

            // A bounded wait for the replay in the application.
            await Task.Delay(50);
        }
    }

    #endregion

    #region Helpers

    /// <summary>The rows of <c>plugins.list</c> as name, state, and origin.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The rows in load order.</returns>
    private static async Task<IReadOnlyList<PluginListRow>> _PluginRowsAsync(ISampleRun sample)
    {
        using JsonDocument list = JsonDocument.Parse(await Shells.RunAsync(sample, "plugins.list", "{\"pageSize\":100}"));
        return [.. list.RootElement.GetProperty("entries").EnumerateArray().Select(static row => new PluginListRow(row
            .GetProperty("name").GetString()!,
            row.GetProperty("state").GetString()!, row.TryGetProperty("origin", out JsonElement origin)
                ? origin.GetString()!
                : string.Empty))];
    }

    /// <summary>The rows of <c>plugins.list</c> once every named plugin has a row in an end state (not waiting, not
    /// starting) and the
    /// plugins settled; bounded, 30 s, as a guard against a hang.</summary>
    /// <param name="sample">The sample, licenses accepted.</param>
    /// <param name="names">The unique plugin names to wait for.</param>
    /// <returns>The rows.</returns>
    /// <exception cref="TimeoutException">A named plugin did not end its start within 30 s; the message lists the
    /// rows.</exception>
    /// <remarks>Polls the state: REST has no change event of the plugin rows.</remarks>
    private static async Task<IReadOnlyList<PluginListRow>> _EndedRowsAsync(ISampleRun sample, params string[] names)
    {
        await Shells.WaitSamplePluginStartedAsync(sample);
        Stopwatch watch = Stopwatch.StartNew();
        while (true)
        {
            IReadOnlyList<PluginListRow> rows = await _PluginRowsAsync(sample);
            bool ended = names.All(name => rows.Any(row => row.Name == name && row.State is not ("waiting" or "starting")));
            if (ended)
            {
                return rows;
            }

            if (watch.Elapsed > TimeSpan.FromSeconds(30))
            {
                throw new TimeoutException("The plugins did not end their start: " + string.Join(", ", rows));
            }

            // A short wait between two reads of the state.
            await Task.Delay(50);
        }
    }

    /// <summary>One row of <c>plugins.list</c>, reduced to what the tryout checks.</summary>
    /// <param name="Name">The unique plugin name.</param>
    /// <param name="State">The state word.</param>
    /// <param name="Origin">The origin word; empty when the answer has none.</param>
    private sealed record PluginListRow(string Name, string State, string Origin);

    #endregion
}
