// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The Plugins page: the rows <c>plugins.list</c> answers; each plugin as an entry with name and version over
/// its path, its
/// kinds, its state as stripe and word, its license, a contribution summary in words, and its load time; the reason of
/// a failed or
/// skipped plugin as a line of its own; the details panel with the contributions in one closable group per kind and the
/// remaining
/// fields; long and hostile contribution texts shown complete as characters; many contributions shown fast; the head
/// with the
/// pre-scan summary and the Plugin paths tool; the card form on a phone.</summary>
/// <remarks>Host effect: Contained. Each test runs the sample in the test process and drives headless Edge; plugin
/// files are fresh
/// copies in the test's own temporary folders.
/// Sync: the hooks of Components/Pages/PluginsPage.razor (plugins-page, prescan-summary,
/// data-tool plugin-paths, plugin-reason), of Components/Pages/PluginDetails.razor (plugin-details, contribution-group
/// with data-kind,
/// contribution-kind-toggle, contribution-kind, ni-plugin-item-name, ni-plugin-item-description), of
/// Components/Shared/DetailsPanel.razor
/// (details-panel, ni-details-body), Details in the entry's menu (ListPageJourneys), of Lists/EntryList.razor
/// (ni-entry, data-tone,
/// ni-entry-stripe, ni-entry-state, ni-entry-title, ni-entry-detail, ni-entry-fact), of Shared/DetailsFields.razor (dd
/// with data-field
/// name and requiresHost in the details), of the Settings page (ni-tab with data-scope, ni-settings-group,
/// ni-settings-row with
/// data-key), the test plugins of samples/Sample.Application.TestPlugins.PluginsPage, the sample plugin
/// (samples/Sample.Application.Plugin), and the texts named at each constant.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample with test plugins.
public sealed class PluginsPageTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>
    /// The note at the end of a bounded tooltip, in English. Sync: <c>BaseTexts.TooltipContinues</c>.
    /// </summary>
    private const string _TipContinues = "… the text continues.";

    /// <summary>The most characters a tooltip shows before the note. Sync: <c>tipChars</c> of shell.js.</summary>
    private const int _TipChars = 600;

    /// <summary>
    /// The description of the Hostile Text Plugin's action: markup and 5,000 letters.
    /// Sync: <c>HostileTextPlugin.Description</c>.
    /// </summary>
    private static readonly string _HostileDescription = "<script>alert(1)</script>" + new string('x', 5_000);

    /// <summary>
    /// The message the start of the Long Reason Plugin throws, 2,000 characters.
    /// Sync: <c>LongReasonPlugin.Message</c>.
    /// </summary>
    private static readonly string _LongMessage = "long reason: " + new string('r', 1_987);

    /// <summary>
    /// The description of <c>sampleplugin.greet</c>. Sync: <c>SamplePlugin.Greet</c>
    /// (samples/Sample.Application.Plugin).
    /// </summary>
    private const string _GreetDescription = "Greets the target counter: emits the Info message Hello, counter {counter} of the sample plugin and "
        + "answers the same text; counter names the target's instance (run it with the target counter:{counter}).";

    /// <summary>
    /// The reason of a file without a plugin entry, in English. Sync: PluginScanner (the row of a directly named
    /// file).
    /// </summary>
    private const string _NotAPlugin = "not a plugin assembly";

    /// <summary>
    /// The English heading words of each kind id of <c>plugins.list</c>, singular and plural. Sync: the kind words of
    /// <c>BaseTexts</c> and the kind ids the base records (BasePluginBuilder, WebPluginBuilder).</summary>
    private static readonly Dictionary<string, (string One, string Many)> _KindWords = new(StringComparer.Ordinal)
    {
        ["command"] = ("command", "commands"),
        ["page"] = ("page", "pages"),
        ["popup"] = ("popup", "popups"),
        ["widget"] = ("widget", "widgets"),
        ["settings"] = ("setting group", "setting groups"),
        ["status"] = ("status field", "status fields"),
        ["statusitem"] = ("status item", "status items"),
        ["menuentry"] = ("menu entry", "menu entries"),
        ["menusubmenu"] = ("submenu", "submenus"),
        ["action"] = ("action", "actions"),
        ["subjectkind"] = ("subject kind", "subject kinds"),
        ["closeimpact"] = ("close line", "close lines"),
        ["closingwork"] = ("piece of closing work", "pieces of closing work"),
        ["welcome"] = ("Welcome content", "Welcome content"),
        ["texts"] = ("text set", "text sets"),
    };

    /// <summary>The parts of one entry row, separated by <c>|</c>: tone, state word, title, detail, and whether the
    /// stripe and the state
    /// word have the tone's color; <c>no entry</c> for a row without entry. The colors are computed from the tokens on
    /// a probe, so a
    /// theme value change keeps the test valid. Sync: the tone tokens of EntryTone (Lists/EntryView.cs).</summary>
    private const string _PartsScript = """
        (row) => {
          const color = (token) => {
            const probe = document.createElement('div');
            probe.style.color = `var(${token})`;
            document.body.append(probe);
            const value = getComputedStyle(probe).color;
            probe.remove();
            return value;
          };
          const tokens = { info: '--accent-text', idle: '--muted', running: '--busy', done: '--ok-line', warning: '--busy', failed: '--bad-line' };
          const entry = row.querySelector('.ni-entry');
          if (!entry) {
            return 'no entry';
          }

          const text = (selector) => entry.querySelector(selector)?.textContent.trim() ?? '';
          const tone = color(tokens[entry.dataset.tone] ?? '--none');
          const stripe = getComputedStyle(entry.querySelector('.ni-entry-stripe')).borderLeftColor;
          const word = entry.querySelector('.ni-entry-state');
          return [entry.dataset.tone, text('.ni-entry-state'), text('.ni-entry-title'), text('.ni-entry-detail'),
            stripe === tone && word !== null && getComputedStyle(word).color === tone].join('|');
        }
        """;

    /// <summary>The groups of an expanded entry in document order, each <c>heading\ttext</c>: the heading's text and
    /// every text after
    /// it up to the next heading (the last group also holds the remaining fields).</summary>
    private const string _GroupsScript = """
        (more) => {
          const headings = [...more.querySelectorAll('[data-test=contribution-kind]')];
          const groups = headings.map((heading) => ({ heading: heading.textContent.trim(), text: '' }));
          const walk = document.createTreeWalker(more, NodeFilter.SHOW_TEXT);
          let current = -1;
          while (walk.nextNode()) {
            const node = walk.currentNode;
            const inHeading = headings.findIndex((heading) => heading.contains(node));
            if (inHeading >= 0) {
              current = inHeading;
            } else if (current >= 0) {
              groups[current].text += node.nodeValue + '\n';
            }
          }

          return groups.map((group) => group.heading + '\t' + group.text);
        }
        """;

    /// <summary>The ready rows of the list.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Rows(IPage page) => page.Locator(".ni-list-row[data-state='ready']");

    /// <summary>The ready rows whose entry title starts with <paramref name="uiName"/> followed by a space or the
    /// end.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="uiName">The UI name, or the file name of a file without a plugin entry.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Entry(IPage page, string uiName) => _Rows(page)
        .Filter(new() { Has = page.Locator(".ni-entry-title", new() { HasTextRegex = new Regex("^\\s*" + Regex.Escape(uiName) + "(\\s|$)") }) });

    /// <summary>The parts of one entry row (<see cref="_PartsScript"/>), split.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The parts.</returns>
    private static async Task<string[]> _PartsAsync(ILocator row) => (await row.EvaluateAsync<string>(_PartsScript))
        .Split('|');

    /// <summary>The value of a fact: its text without the fact's name (<c>.ni-entry-fact-name</c>, which a card shows
    /// before the value
    /// and the table form hides).</summary>
    private const string _FactValueScript = """
        (fact) => [...fact.childNodes].filter((node) => !(node.classList && node.classList.contains('ni-entry-fact-name')))
          .map((node) => node.textContent).join('').trim()
        """;

    /// <summary>The fact values of one entry row in order, each without its name
    /// (<see cref="_FactValueScript"/>).</summary>
    /// <param name="row">The row.</param>
    /// <returns>The values, trimmed.</returns>
    private static async Task<string[]> _FactsAsync(ILocator row) =>
        await row.Locator(".ni-entry-fact").EvaluateAllAsync<string[]>("(facts) => facts.map(" + _FactValueScript + ")");

    /// <summary>The text of the first element a selector finds inside a scope.</summary>
    /// <param name="scope">The scope (an entry row or its expanded part).</param>
    /// <param name="selector">The selector.</param>
    /// <returns>The text, trimmed; empty when the scope holds no such element.</returns>
    private static async Task<string> _TextOfAsync(ILocator scope, string selector)
    {
        ILocator found = scope.Locator(selector);
        return await found.CountAsync() == 0
            ? string.Empty
            : (await found.First.TextContentAsync() ?? string.Empty).Trim();
    }

    /// <summary>Hovers an element and returns the text of the shared tooltip once it shows.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="target">The element.</param>
    /// <returns>The tooltip text.</returns>
    private static async Task<string> _TipAsync(IPage page, ILocator target)
    {
        await page.Mouse.MoveAsync(0, 0);
        await target.HoverAsync();
        ILocator tip = page.Locator("#ni-tip");
        await Assertions.Expect(tip).ToBeVisibleAsync();
        return await tip.InnerTextAsync();
    }

    /// <summary>Opens the details of a plugin with Details in its entry's menu and returns the panel once it shows that
    /// plugin.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The details panel.</returns>
    private static async Task<ILocator> _OpenDetailsAsync(ILocator row)
    {
        string title = (await row.Locator(".ni-entry-title").InnerTextAsync()).Trim();
        await ListPageJourneys.OpenDetailsAsync(row);
        ILocator panel = row.Page.Locator("[data-test=details-panel]");
        await Assertions.Expect(panel).ToHaveAttributeAsync("aria-label", title);
        await Assertions.Expect(panel.Locator("[data-test=plugin-details]")).ToBeVisibleAsync();
        return panel;
    }

    /// <summary>The head button of a kind's group in the open details.</summary>
    /// <param name="panel">The details panel.</param>
    /// <param name="kind">The kind id.</param>
    /// <returns>The locator.</returns>
    private static ILocator _GroupHead(ILocator panel, string kind) =>
        panel.Locator(Invariant($"[data-test=contribution-group][data-kind='{kind}'] [data-test=contribution-kind-toggle]"));

    /// <summary>The groups of the open details (<see cref="_GroupsScript"/>) as heading words, count, and
    /// text.</summary>
    /// <param name="more">The details panel.</param>
    /// <returns>The groups; the count is -1 when a heading does not end in <c> · {n}</c>.</returns>
    private static async Task<(string Words, int Count, string Text)[]> _GroupsAsync(ILocator more)
    {
        string[] raw = await more.EvaluateAsync<string[]>(_GroupsScript);
        List<(string Words, int Count, string Text)> groups = new(raw.Length);
        foreach (string group in raw)
        {
            int tab = group.IndexOf('\t', StringComparison.Ordinal);
            string heading = group[..tab];
            Match match = Regex.Match(heading, "^(?<words>.+) · (?<count>\\d+)$");
            groups.Add(match.Success
                ? (match.Groups["words"].Value, int.Parse(match.Groups["count"].Value, CultureInfo.InvariantCulture), group[(tab
                    + 1)..])
                : (heading, -1, group[(tab + 1)..]));
        }

        return [.. groups];
    }

    /// <summary>The group of a kind with its count in the heading: the words of the kind in the right number, compared
    /// ignoring case.</summary>
    /// <param name="groups">The groups.</param>
    /// <param name="kind">The kind id.</param>
    /// <param name="count">The count.</param>
    /// <returns>The group's text, or null when no heading names the kind with that count.</returns>
    private static string? _GroupText((string Words, int Count, string Text)[] groups, string kind, int count)
    {
        string words = count == 1
            ? _KindWords[kind].One
            : _KindWords[kind].Many;
        foreach ((string Words, int Count, string Text) group in groups)
        {
            if (group.Count == count && string.Equals(group.Words, words, StringComparison.OrdinalIgnoreCase))
            {
                return group.Text;
            }
        }

        return null;
    }

    /// <summary>The <c>plugins.list</c> entries.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The entries, cloned.</returns>
    private static async Task<JsonElement[]> _ListAsync(UiSample sample)
    {
        using JsonDocument list = JsonDocument.Parse(await Shells.RunAsync(sample, "plugins.list", "{\"pageSize\":100}"));
        return [.. list.RootElement.GetProperty("entries").EnumerateArray().Select(static entry => entry.Clone())];
    }

    /// <summary>The <c>plugins.list</c> entry of one plugin.</summary>
    /// <param name="entries">The entries.</param>
    /// <param name="name">The unique plugin name.</param>
    /// <returns>The entry.</returns>
    private static JsonElement _Named(JsonElement[] entries, string name) => entries.Single(entry => entry.GetProperty(
        "name").GetString() == name);

    /// <summary>Throws unless every named plugin of <c>plugins.list</c> has its expected state and its reason holds the
    /// expected part,
    /// so a test plugin that did not load as the seed needs fails as setup, not as a missing part of the
    /// page.</summary>
    /// <param name="entries">The entries.</param>
    /// <param name="expected">Per plugin (its unique name, or the path of a file without a plugin entry): the state and
    /// a part of the
    /// reason, empty for any.</param>
    /// <exception cref="InvalidOperationException">A plugin is missing or differs; the message names each.</exception>
    private static void _ThrowUnlessSeeded(JsonElement[] entries, params (string NameOrPath, string State,
        string Reason)[] expected)
    {
        List<string> problems = [];
        foreach ((string nameOrPath, string state, string reason) in expected)
        {
            JsonElement[] found = [.. entries.Where(entry => entry.GetProperty("name").GetString() == nameOrPath
                || entry.GetProperty("path").GetString() == nameOrPath)];
            string shownState = found.Length == 1
                ? found[0].GetProperty("state").GetString() ?? string.Empty
                : Invariant($"{found.Length} rows");
            string shownReason = found.Length == 1
                ? found[0].GetProperty("reason").GetString() ?? string.Empty
                : string.Empty;
            if (shownState != state || !shownReason.Contains(reason, StringComparison.Ordinal))
            {
                problems.Add(Invariant($"{nameOrPath}: {shownState} {shownReason}"));
            }
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException("The test plugins are not as the seed needs: " + string.Join("; ", problems));
        }
    }

    #endregion

    #region Rows equal plugins.list

    [Test, Property("Card", "TEST-PLUGIN-PAGE")]
    public async Task RowsEqualRestPluginsList()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("SamplePlugin", "Marker", "AgentTestPlugin");
        string[] paths = [.. plugins.Folders.Values, Path.Combine(TestRunTemp.Root, "ni-missing-plugins")];
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", "plugins.paths=" + JsonSerializer.Serialize(paths));
        await Shells.WaitSettledAsync(sample);
        await Page.SetViewportSizeAsync(2560, 1440);
        await ListPageJourneys.OpenAsync(Page, sample, "plugins");
        using JsonDocument list = JsonDocument.Parse(await Shells.RunAsync(sample, "plugins.list", "{\"pageSize\":100}"));
        JsonElement[] rows = [.. list.RootElement.GetProperty("entries").EnumerateArray()];
        await ListPageJourneys.CountAsync(Page, rows.Length);
        List<string> differences = [];
        for (int index = 0; index < rows.Length; index++)
        {
            // Each entry in load order, its details opened: the title, state word, second line, and facts, then the
            // fields of the details.
            ILocator entry = Page.Locator(Invariant($".ni-list-row[data-index='{index}']"));
            await entry.ScrollIntoViewIfNeededAsync();
            ILocator more = await _OpenDetailsAsync(entry);
            JsonElement row = rows[index];
            string uiName = row.GetProperty("uiName").GetString()!;
            string version = row.GetProperty("version").GetString()!;
            string requiresHost = row.GetProperty("requiresHost").GetString()!;
            string kinds = string.Join(", ", row.GetProperty("kinds").EnumerateArray().Select(static kind => kind
                .GetString()));
            string path = row.GetProperty("path").GetString()!;
            string title = await _TextOfAsync(entry, ".ni-entry-title");
            string detail = await _TextOfAsync(entry, ".ni-entry-detail");
            string[] facts = await _FactsAsync(entry);
            string name = await _TextOfAsync(more, "dd[data-field=name]");
            string host = await _TextOfAsync(more, "dd[data-field=requiresHost]");
            string state = await _TextOfAsync(entry, ".ni-entry-state");

            // The UI name with the version; a file the scan could not read (no version) by its file name, which starts
            // with it. An
            // absent host shows a dash; the path is the second line.
            bool titleMatches = version.Length > 0
                ? title == uiName + " " + version
                : title.StartsWith(uiName, StringComparison.Ordinal);
            string expectedHost = requiresHost.Length == 0
                ? "—"
                : requiresHost;
            (string Field, string Shown, bool Equal)[] checks =
            [
                ("uiName and version", title, titleMatches),
                ("name", name, name == row.GetProperty("name").GetString()),
                ("requiresHost", host, host == expectedHost),
                ("kinds", string.Join(" | ", facts), kinds.Length == 0 || facts.Contains(kinds)),
                ("path", detail, detail == path),
                ("state", state, state.StartsWith(row.GetProperty("state").GetString()!, StringComparison.Ordinal)),
            ];
            differences.AddRange(checks.Where(static check => !check.Equal).Select(check => Invariant(
                $"row {index} {check.Field}: {check.Shown}")));
        }

        string[] states = [.. rows.Select(static row => row.GetProperty("name").GetString() + "=" + row.GetProperty("state")
            .GetString())];

        await Assert.That(differences).IsEmpty();
        await Assert.That(states).Contains("sample.plugin=loaded");
        await Assert.That(states).Contains("testplugins.marker=loaded");
        await Assert.That(states).Contains("testplugins.otherkind=skipped");
        await Assert.That(states.Any(static state => state.EndsWith("=failed", StringComparison.Ordinal))).IsTrue().Because(
            string.Join(',', states));
    }

    #endregion

    #region Entry parts, details in groups, Plugin paths, phone

    /// <summary>The description of the first command of the Many Contributions Plugin: exactly 300 characters. Sync:
    /// <c>ManyContributionsPlugin.LongDescription</c> (samples/Sample.Application.TestPlugins.PluginsPage).</summary>
    private static readonly string _LongDescription = string.Concat(Enumerable.Repeat(
        "Answers done; the first command of the Many Contributions Plugin, whose description is long on purpose "
        + "so the details of the plugin must show it complete and wrapped over several lines rather than cut at the end of one line. ", 3))[..300];

    /// <summary>The name of the last command of the Many Contributions Plugin: 128 characters without a space, the
    /// longest a command name
    /// may have. Sync: <c>ManyContributionsPlugin.LongName</c>.</summary>
    private static readonly string _LongName = "pluginspage.many.l" + new string('o', 110);

    /// <summary>The script that reads one element's box in lines: its text length, its height in lines of its own line
    /// height, and whether
    /// it overflows sideways, separated by <c>|</c>.</summary>
    private const string _WrapScript = """
        (e) => {
          const style = getComputedStyle(e);
          const line = parseFloat(style.lineHeight) || parseFloat(style.fontSize) * 1.2;
          return [e.textContent.length, (e.getBoundingClientRect().height / line).toFixed(1), e.scrollWidth > e.clientWidth + 1].join('|');
        }
        """;

    [Test, Property("Card", "TEST-PLUGIN-PAGE-ROWS")]
    public async Task SamplePluginDetailsShowClosableGroupsAndFullTextsAndTheEntryKeepsItsParts()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("PluginsPage");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        JsonElement[] entries = await _ListAsync(sample);
        _ThrowUnlessSeeded(entries, ("sample.plugin", "loaded", string.Empty), ("testplugins.pluginspage.startfail", "failed", string.Empty),
            ("testplugins.pluginspage.many", "loaded", string.Empty));
        JsonElement listed = _Named(entries, "sample.plugin");
        string version = listed.GetProperty("version").GetString() ?? string.Empty;
        string path = listed.GetProperty("path").GetString() ?? string.Empty;
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "plugins");

        // The entry: name and version over its path, loaded, and 1 page in its summary.
        ILocator entry = _Entry(Page, "Sample plugin");
        await Assertions.Expect(entry).ToHaveCountAsync(1);
        string[] parts = await _PartsAsync(entry);
        string[] summaryParts = (await _FactsAsync(entry)).Select(static fact => fact.Split(" · ")).FirstOrDefault(
            static split => split.Contains("1 page")) ?? [];

        // A command of 300 characters of description (the Many Contributions Plugin's first): its name, and below it
        // the whole
        // description on several lines.
        ILocator many = await _OpenDetailsAsync(_Entry(Page, "Many Contributions Plugin"));
        ILocator longItem = many.Locator(".ni-plugin-item", new() { Has = Page.Locator(".ni-plugin-item-name", new() { HasTextRegex = new Regex("^pluginspage\\.many\\.c000$") }) });
        await Assertions.Expect(longItem).ToHaveCountAsync(1);
        string description = (await longItem.Locator(".ni-plugin-item-description").TextContentAsync() ?? string.Empty).Trim();
        string[] wrap = (await longItem.Locator(".ni-plugin-item-description").EvaluateAsync<string>(_WrapScript)).Split('|');
        bool below = await longItem.EvaluateAsync<bool>(
            "i => i.querySelector('.ni-plugin-item-name').getBoundingClientRect().bottom <= i.querySelector('.ni-plugin-item-description').getBoundingClientRect().top + 1");

        // The user selects the sample plugin and opens its details: one group per kind, each set apart from the one
        // before, headed by its
        // kind and count; the remaining fields follow the groups.
        await entry.Locator(".ni-entry-title").ClickAsync();
        await Page.Keyboard.PressAsync("Enter");
        ILocator panel = Page.Locator("[data-test=details-panel]");
        await Assertions.Expect(panel).ToHaveAttributeAsync("aria-label", "Sample plugin " + version);
        (string Words, int Count, string Text)[] groups = await _GroupsAsync(panel);
        string headings = string.Join(" | ", groups.Select(static group => Invariant($"{group.Words} · {group.Count}")));
        string[] setApart = await panel.Locator("[data-test=contribution-group]").EvaluateAllAsync<string[]>(
            "groups => groups.slice(1).filter((g) => { const s = getComputedStyle(g); return s.borderTopStyle === 'none' || parseFloat(s.borderTopWidth) === 0"
            + " || parseFloat(s.paddingTop) === 0; }).map((g) => g.dataset.kind)");
        bool fieldsAfter = await panel.EvaluateAsync<bool>(
            "p => { const groups = p.querySelectorAll('[data-test=contribution-group]'); const fields = p.querySelector('.ni-details-fields');"
            + " return groups.length > 0 && fields !== null && (groups[groups.length - 1].compareDocumentPosition(fields) & Node.DOCUMENT_POSITION_FOLLOWING) !== 0; }");

        // Closing the group Commands leaves the other groups open.
        await _GroupHead(panel, "command").ClickAsync();
        await Assertions.Expect(_GroupHead(panel, "command")).ToHaveAttributeAsync("aria-expanded", "false");
        int greetShown = await panel.Locator(".ni-plugin-item-name", new() { HasTextRegex = new Regex("^sampleplugin\\.greet$") }).CountAsync();
        string[] otherStates = await panel.Locator("[data-test=contribution-group]:not([data-kind=command]) [data-test=contribution-kind-toggle]")
            .EvaluateAllAsync<string[]>("buttons => buttons.map((b) => b.getAttribute('aria-expanded'))");

        // A failing test plugin: failed, with its reason on a line of its own.
        ILocator failed = _Entry(Page, "Start Fail Plugin");
        await Assertions.Expect(failed).ToHaveCountAsync(1);
        string failedState = (await failed.Locator(".ni-entry-state").InnerTextAsync()).Trim();
        string failedReason = (await failed.Locator("[data-test=plugin-reason]").TextContentAsync() ?? string.Empty).Trim();

        // Plugin paths opens Settings on the Application tab with the plugin group open and plugins.paths in view.
        await Page.Locator("[data-tool=plugin-paths]").ClickAsync();
        await Shells.ExpectShownAsync(Page, "settings");
        await Assertions.Expect(Page.Locator(".ni-tab[data-scope='application']")).ToHaveAttributeAsync("aria-selected", "true");
        ILocator pathsRow = Settings.SettingsJourneys.Row(Page, "plugins.paths");
        await Assertions.Expect(pathsRow).ToBeInViewportAsync();

        await Assert.That(parts.Length).IsEqualTo(5).Because(string.Join('|', parts));
        await Assert.That(parts[..4]).IsEquivalentTo(["done", "loaded", "Sample plugin " + version, path], CollectionOrdering.Matching);
        await Assert.That(parts[4]).IsEqualTo("true").Because("stripe and state word in the loaded color");
        await Assert.That(summaryParts).Contains("1 page");
        await Assert.That(description).IsEqualTo(_LongDescription);
        await Assert.That(double.Parse(wrap[1], CultureInfo.InvariantCulture)).IsGreaterThanOrEqualTo(1.9).Because("several lines: "
            + string.Join('|', wrap));
        await Assert.That(wrap[2]).IsEqualTo("false").Because("wrapped, not cut");
        await Assert.That(below).IsTrue().Because("the description stands below the name");
        await Assert.That(_GroupText(groups, "command", 4)).IsNotNull().Because(headings);
        await Assert.That(groups.Length).IsGreaterThanOrEqualTo(3).Because(headings);
        await Assert.That(groups.Select(static group => group.Words).Distinct(StringComparer.OrdinalIgnoreCase).Count())
            .IsEqualTo(groups.Length)
            .Because("one group per kind: " + headings);
        await Assert.That(setApart).IsEmpty().Because("each group set apart by a line and space: " + string.Join(',', setApart));
        await Assert.That(fieldsAfter).IsTrue().Because("the remaining fields follow the groups");
        await Assert.That(greetShown).IsEqualTo(0);
        await Assert.That(otherStates).IsNotEmpty();
        await Assert.That(otherStates).DoesNotContain("false").Because(string.Join(',', otherStates));
        await Assert.That(failedState).IsEqualTo("failed");
        await Assert.That(failedReason).Contains("missing setting x");
    }

    [Test, Property("Card", "TEST-PLUGIN-PAGE-MANY")]
    public async Task FiveHundredCommandsOpenWithinOneSecondAndClosingThemBringsTheNextGroupIntoView()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("PluginsPage");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        _ThrowUnlessSeeded(await _ListAsync(sample), ("testplugins.pluginspage.many", "loaded", string.Empty));
        List<string> problems = [];
        foreach ((int width, int height, bool touch) in new[] { (1280, 900, false), (390, 844, true) })
        {
            await using IBrowserContext context = await Browser.NewContextAsync(new()
            {
                HasTouch = touch,
                ViewportSize = new() { Width = width, Height = height },
            });
            IPage page = await context.NewPageAsync();
            await ListPageJourneys.OpenAsync(page, sample, "plugins");
            ILocator entry = _Entry(page, "Many Contributions Plugin");
            await Assertions.Expect(entry).ToHaveCountAsync(1);

            // The list owns its scrolling: the arrow keys walk to the plugin's entry and show it whole (a browser
            // scroll does not reach a
            // row the list keeps out of its view).
            int index = int.Parse(await entry.GetAttributeAsync("data-index") ?? "-1", CultureInfo.InvariantCulture);
            await page.Locator(".ni-list").First.FocusAsync();
            await page.Keyboard.PressAsync("Home");
            await Assertions.Expect(page.Locator(".ni-list-row[data-index='0']")).ToHaveAttributeAsync("aria-selected", "true");
            for (int step = 0; step < index; step++)
            {
                await page.Keyboard.PressAsync("ArrowDown");
                await Assertions.Expect(page.Locator(Invariant($".ni-list-row[data-index='{step + 1}']"))).ToHaveAttributeAsync("aria-selected", "true");
            }

            // The details open within one second of Details in the entry's menu, with both groups and their counts.
            ILocator panel = page.Locator("[data-test=details-panel]");
            await ListPageJourneys.OpenMenuAsync(entry);
            Stopwatch watch = Stopwatch.StartNew();
            await ListPageJourneys.MenuItem(page, "Details").ClickAsync();
            await Assertions.Expect(_GroupHead(panel, "settings")).ToBeAttachedAsync(new() { Timeout = 5_000 });
            TimeSpan opened = watch.Elapsed;
            string commands = (await _GroupHead(panel, "command").InnerTextAsync()).Trim();
            string settings = (await _GroupHead(panel, "settings").InnerTextAsync()).Trim();

            // The panel scrolls up and down only; the long name wraps inside it.
            string[] body = (await panel.Locator(".ni-details-body").EvaluateAsync<string>(
                "b => [b.scrollHeight > b.clientHeight, b.scrollWidth <= b.clientWidth + 1].join('|')")).Split('|');
            ILocator longName = panel.Locator(".ni-plugin-item-name", new() { HasTextRegex = new Regex("^" + Regex.Escape(_LongName)
                + "$") });
            await longName.ScrollIntoViewIfNeededAsync();
            string[] wrap = (await longName.EvaluateAsync<string>(_WrapScript)).Split('|');
            int sideways = await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");

            // Closing Commands brings Settings into view without a scroll through 500 lines.
            await panel.Locator(".ni-details-body").EvaluateAsync("b => { b.scrollTop = 0; }");
            await _GroupHead(panel, "command").ClickAsync();
            await Assertions.Expect(_GroupHead(panel, "command")).ToHaveAttributeAsync("aria-expanded", "false");
            await Assertions.Expect(_GroupHead(panel, "settings")).ToBeInViewportAsync();
            bool settingsInPanel = await panel.EvaluateAsync<bool>(
                "p => { const body = p.querySelector('.ni-details-body').getBoundingClientRect();"
                + " const head = p.querySelector('[data-test=contribution-group][data-kind=settings] [data-test=contribution-kind-toggle]').getBoundingClientRect();"
                + " return head.top >= body.top - 1 && head.bottom <= body.bottom + 1; }");

            string size = Invariant($"{width} × {height}");
            if (opened > TimeSpan.FromSeconds(1))
            {
                problems.Add(Invariant($"{size}: the details opened after {opened.TotalMilliseconds:F0} ms"));
            }

            if (!Regex.IsMatch(commands, "^Commands · 500$") || !Regex.IsMatch(settings, "^Setting groups · 50$"))
            {
                problems.Add(Invariant($"{size}: the heads read {commands} and {settings}"));
            }

            if (body[0] != "true" || body[1] != "true" || sideways > 0)
            {
                problems.Add(Invariant($"{size}: the panel scrolls {string.Join('|', body)}, the page {sideways} px sideways"));
            }

            if (wrap[0] != "128" || wrap[2] != "false" || (width == 390 && double.Parse(wrap[1], CultureInfo.InvariantCulture)
                < 1.9))
            {
                problems.Add(Invariant($"{size}: the long name reads {string.Join('|', wrap)}"));
            }

            if (!settingsInPanel)
            {
                problems.Add(Invariant($"{size}: Settings is not in view after closing Commands"));
            }
        }

        await Assert.That(problems).IsEmpty().Because(string.Join('\n', problems));
    }

    #endregion

    #region Failed and skipped with their reason

    [Test, Property("Card", "TEST-PLUGIN-PAGE-REASON")]
    public async Task FailedAndSkippedShowTheirReasonAsALineOfItsOwn()
    {
        // The test plugins, and a .dll without a plugin entry named directly: a non-plugin assembly of the copied
        // folder, in a folder of
        // its own so only the file entry finds it.
        TestPluginCopy plugins = UiSample.CopyTestPlugins("PluginsPage");
        string noEntryFolder = TestRunTemp.CreateFolder("ni-plugin-noentry-").FullName;
        string noEntry = Path.Combine(noEntryFolder, "NetworkInspector.Jobs.dll");
        File.Copy(Path.Combine(plugins.Folders["PluginsPage"], "NetworkInspector.Jobs.dll"), noEntry);
        string[] paths = [plugins.Folders["PluginsPage"], noEntry];
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", "plugins.paths=" + JsonSerializer.Serialize(paths));
        await Shells.WaitSettledAsync(sample);
        JsonElement[] listed = await _ListAsync(sample);
        _ThrowUnlessSeeded(listed, ("testplugins.pluginspage.startfail", "failed", string.Empty),
            ("testplugins.pluginspage.longreason", "failed", string.Empty), (noEntry, "skipped", _NotAPlugin));
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "plugins");

        // The plugin whose start threw: failed in the failure color, the reason on a line of its own.
        ILocator failed = _Entry(Page, "Start Fail Plugin");
        await Assertions.Expect(failed).ToHaveCountAsync(1);
        string[] failedParts = await _PartsAsync(failed);
        ILocator failedReason = failed.Locator("[data-test=plugin-reason]");
        await Assertions.Expect(failedReason).ToBeVisibleAsync();
        string failedReasonText = (await failedReason.TextContentAsync() ?? string.Empty).Trim();

        // The file without a plugin entry: skipped, and why.
        ILocator skipped = _Entry(Page, "NetworkInspector.Jobs.dll");
        await Assertions.Expect(skipped).ToHaveCountAsync(1);
        string[] skippedParts = await _PartsAsync(skipped);
        string skippedReason = (await skipped.Locator("[data-test=plugin-reason]").TextContentAsync() ?? string.Empty).Trim();

        // The reason of 2,000 characters: one cut line, a bounded tooltip with the note, the full text in the details.
        ILocator longEntry = _Entry(Page, "Long Reason Plugin");
        await Assertions.Expect(longEntry).ToHaveCountAsync(1);
        ILocator longLine = longEntry.Locator("[data-test=plugin-reason]");
        await Assertions.Expect(longLine).ToBeVisibleAsync();
        string longLineText = (await longLine.TextContentAsync() ?? string.Empty).Trim();
        bool oneCutLine = await longLine.EvaluateAsync<bool>(
            "(t) => t.scrollWidth > t.clientWidth && t.getBoundingClientRect().height <= parseFloat(getComputedStyle(t).lineHeight) * 1.5");
        string tip = await _TipAsync(Page, longLine);
        string expanded = await (await _OpenDetailsAsync(longEntry)).TextContentAsync() ?? string.Empty;

        await Assert.That(failedParts.Length).IsEqualTo(5).Because(string.Join('|', failedParts));
        await Assert.That(failedParts[..2]).IsEquivalentTo(["failed", "failed"], CollectionOrdering.Matching).Because("the state word alone");
        await Assert.That(failedParts[4]).IsEqualTo("true").Because("stripe and state word in the failure color");
        await Assert.That(failedReasonText).Contains("missing setting x");
        await Assert.That(failedReasonText.Contains("start", StringComparison.OrdinalIgnoreCase)).IsTrue().Because("the line names the failed start: "
            + failedReasonText);
        await Assert.That(skippedParts.Length).IsEqualTo(5).Because(string.Join('|', skippedParts));
        await Assert.That(skippedParts[1]).IsEqualTo("skipped");
        await Assert.That(skippedReason).Contains(_NotAPlugin);
        await Assert.That(longLineText).Contains(_LongMessage[..100]);
        await Assert.That(oneCutLine).IsTrue();
        await Assert.That(tip).StartsWith(longLineText[..Math.Min(100, longLineText.Length)]);
        await Assert.That(tip).Contains(_LongMessage[..100]);
        await Assert.That(tip).EndsWith("\n" + _TipContinues);
        await Assert.That(tip.Length).IsLessThanOrEqualTo(_TipChars + 1 + _TipContinues.Length);
        await Assert.That(expanded).Contains(_LongMessage);
    }

    #endregion

    #region Summary singular, plural, German

    [Test, Property("Card", "TEST-PLUGIN-PAGE-PLURAL")]
    public async Task SummaryUsesSingularAndPluralInEnglishAndGerman()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("PluginsPage");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        _ThrowUnlessSeeded(await _ListAsync(sample), ("testplugins.pluginspage.none", "loaded", string.Empty),
            ("testplugins.pluginspage.onepage", "loaded", string.Empty), ("testplugins.pluginspage.twopages", "loaded", string.Empty));
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "plugins");

        // English: no contributions, 1 page, 2 pages · 1 command.
        (string UiName, string English)[] cases = [("No Contributions Plugin", "no contributions"), ("One Page Plugin", "1 page"),
            ("Two Pages Plugin", "2 pages · 1 command")];
        List<string> english = [];
        int[] positions = new int[cases.Length];
        for (int index = 0; index < cases.Length; index++)
        {
            ILocator entry = _Entry(Page, cases[index].UiName);
            await Assertions.Expect(entry).ToHaveCountAsync(1);
            string[] facts = await _FactsAsync(entry);
            positions[index] = Array.IndexOf(facts, cases[index].English);
            english.Add(cases[index].UiName + ": " + string.Join(" | ", facts));
        }

        // German: the same facts in the German singular and plural.
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("lang", "de");
        string[] german = new string[cases.Length];
        for (int index = 0; index < cases.Length; index++)
        {
            ILocator fact = _Entry(Page, cases[index].UiName).Locator(Invariant($".ni-entry-fact[data-fact-index='{Math.Max(positions[index], 0)}']"));
            if (positions[index] >= 0)
            {
                await Assertions.Expect(fact).Not.ToHaveTextAsync(cases[index].English);
            }

            german[index] = await fact.CountAsync() == 0
                ? string.Empty
                : await fact.EvaluateAsync<string>(_FactValueScript);
        }

        Match one = Regex.Match(german[1], "^1 (?<word>\\S.*)$");
        Match two = Regex.Match(german[2], "^2 (?<many>\\S.*) · 1 (?<one>\\S.*)$");

        await Assert.That(positions).DoesNotContain(-1).Because(string.Join('\n', english));
        await Assert.That(german[0]).IsNotEmpty();
        await Assert.That(german[0]).IsNotEqualTo("no contributions");
        await Assert.That(one.Success).IsTrue().Because(german[1]);
        await Assert.That(two.Success).IsTrue().Because(german[2]);
        await Assert.That(one.Groups["word"].Value).IsNotEqualTo("page");
        await Assert.That(two.Groups["many"].Value).IsNotEqualTo("pages");
        await Assert.That(two.Groups["one"].Value).IsNotEqualTo("command");
        await Assert.That(two.Groups["many"].Value).IsNotEqualTo(one.Groups["word"].Value).Because("the German plural differs from the singular");
    }

    #endregion

    #region Hostile description

    [Test, Property("Card", "TEST-PLUGIN-CONTRIBUTIONS-HOSTILE")]
    public async Task HostileActionDescriptionShowsCompleteAsCharactersAndWrapped()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("PluginsPage");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        _ThrowUnlessSeeded(await _ListAsync(sample), ("testplugins.pluginspage.hostile", "loaded", string.Empty));
        int dialogs = 0;
        Page.Dialog += (_, dialog) =>
        {
            _ = Interlocked.Increment(ref dialogs);
            _ = dialog.DismissAsync();
        };
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "plugins");

        // The plugin's details: the description as characters, complete and wrapped; the page does not scroll sideways.
        ILocator entry = _Entry(Page, "Hostile Text Plugin");
        await Assertions.Expect(entry).ToHaveCountAsync(1);
        ILocator panel = await _OpenDetailsAsync(entry);
        ILocator description = panel.Locator(".ni-plugin-item-description", new() { HasTextRegex = new Regex("^\\s*<script>alert\\(1\\)</script>x") }).First;
        await Assertions.Expect(description).ToBeVisibleAsync();
        string shown = (await description.TextContentAsync() ?? string.Empty).Trim();
        string[] wrap = (await description.EvaluateAsync<string>(_WrapScript)).Split('|');
        int sideways = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
        int added = await Page.EvaluateAsync<int>("() => document.querySelectorAll('[data-test=details-panel] script, .ni-entry script').length");

        await Assert.That(shown).IsEqualTo(_HostileDescription);
        await Assert.That(double.Parse(wrap[1], CultureInfo.InvariantCulture)).IsGreaterThanOrEqualTo(2).Because("wrapped: "
            + string.Join('|', wrap));
        await Assert.That(wrap[2]).IsEqualTo("false").Because("no sideways overflow");
        await Assert.That(sideways).IsLessThanOrEqualTo(0);
        await Assert.That(added).IsEqualTo(0);
        await Assert.That(Volatile.Read(ref dialogs)).IsEqualTo(0);
    }

    #endregion

    #region Contributions named on the page and over REST

    [Test, Property("Card", "TEST-PLUGIN-CONTRIBUTIONS-NAMED")]
    public async Task SamplePluginDetailsNameItsContributionsAsAgentsReadThem()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        JsonElement[] entries = await _ListAsync(sample);
        _ThrowUnlessSeeded(entries, ("sample.plugin", "loaded", string.Empty));
        JsonElement listed = _Named(entries, "sample.plugin");
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListPageJourneys.OpenAsync(Page, sample, "plugins");

        // The user opens the sample plugin's details: one heading per kind with its count, the names and descriptions
        // below.
        ILocator entry = _Entry(Page, "Sample plugin");
        await Assertions.Expect(entry).ToHaveCountAsync(1);
        (string Words, int Count, string Text)[] groups = await _GroupsAsync(await _OpenDetailsAsync(entry));
        string headings = string.Join(" | ", groups.Select(static group => Invariant($"{group.Words} · {group.Count}")));
        string? commands = _GroupText(groups, "command", 4);
        string? actions = _GroupText(groups, "action", 1);
        string? menu = _GroupText(groups, "menuentry", 2);
        string? pages = _GroupText(groups, "page", 1);
        string? welcome = _GroupText(groups, "welcome", 1);

        // The agent reads the same contributions: each item under the heading of its kind, with its name and its
        // description, and
        // each heading's count equal to the items of its kind.
        List<string> differences = [];
        (string Kind, string Name, string Description)[] items = listed.TryGetProperty("items", out JsonElement found)
            ? [.. found.EnumerateArray().Select(static item => (item.GetProperty("kind").GetString() ?? string.Empty,
                item.GetProperty("name").GetString() ?? string.Empty, item.GetProperty("description").GetString() ?? string.Empty))]
            : [];
        foreach (IGrouping<string, (string Kind, string Name, string Description)> kind in items.GroupBy(static item =>
            item.Kind))
        {
            string? text = _KindWords.ContainsKey(kind.Key)
                ? _GroupText(groups, kind.Key, kind.Count())
                : null;
            foreach ((string _, string name, string description) in kind)
            {
                if (text is null || !text.Contains(name, StringComparison.Ordinal) || !text.Contains(description,
                    StringComparison.Ordinal))
                {
                    differences.Add(Invariant($"{kind.Key} {kind.Count()}: {name} | {description}"));
                }
            }
        }

        await Assert.That(commands).IsNotNull().Because(headings);
        await Assert.That(commands ?? string.Empty).Contains("sampleplugin.greet");
        await Assert.That(commands ?? string.Empty).Contains(_GreetDescription);
        await Assert.That(commands ?? string.Empty).Contains("sampleplugin.hello");
        await Assert.That(commands ?? string.Empty).Contains("sampleplugin.fail");
        await Assert.That(commands ?? string.Empty).Contains("sampleplugin.emit");
        await Assert.That(actions).IsNotNull().Because(headings);
        await Assert.That(actions ?? string.Empty).Contains("Say hello to this counter");
        await Assert.That(menu).IsNotNull().Because(headings);
        await Assert.That(menu ?? string.Empty).Contains("Say hello");
        await Assert.That(pages).IsNotNull().Because(headings);
        await Assert.That(pages ?? string.Empty).Contains("Plugin page");
        await Assert.That(welcome).IsNotNull().Because(headings);
        await Assert.That(items).IsNotEmpty().Because("plugins.list lists the items of the sample plugin");
        await Assert.That(differences).IsEmpty().Because(string.Join('\n', differences));
    }

    #endregion
}
