// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Licenses;

/// <summary>No plugin code runs before the licenses are accepted.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample with a plugin.
public sealed class NoEarlyCodeTests : JourneyTest
{
    [Test, Property("Card", "TEST-PLUGIN-NO-EARLY-CODE")]
    public async Task MarkerConstructorRunsOnlyAfterAccept()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("Marker");
        string marker = Path.Combine(plugins.Folders["Marker"], "ctor-ran.txt");
        await using UiSample sample = await UiSample.StartAsync("--set", plugins.Set);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Assertions.Expect(Page.Locator("[data-test=license-popup]")).ToBeVisibleAsync();
        bool before = File.Exists(marker);
        int entryBefore = await Shells.Entry(Page, "marker").CountAsync();

        await Page.Locator("[data-test=license-accept]").ClickAsync();
        await Assertions.Expect(Shells.Entry(Page, "marker")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        bool after = File.Exists(marker);

        await Assert.That(before).IsFalse();
        await Assert.That(entryBefore).IsEqualTo(0);
        await Assert.That(after).IsTrue();
    }
}

/// <summary>A plugin's licenses are listed before acceptance without running it, its dependencies under it; a plugin
/// without
/// inventory shows "not stated" and one Warning.</summary>
/// <remarks>Host effect: Contained (the sample in the test process, headless Edge). Hooks: <see cref="LicenseHooks"/>.
/// The list read
/// before acceptance is the license popup's: no page opens until then, and the popup shows About's list.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample with two plugins.
public sealed class PluginInventoryTests : JourneyTest
{
    [Test, Property("Card", "TEST-LICENSE-PLUGIN-INVENTORY")]
    public async Task PluginDependencyListedAndMissingInventoryWarned()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("SamplePlugin", "NoInventory");
        await using UiSample sample = await UiSample.StartAsync("--set", plugins.Set);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // Before acceptance the license popup lists the licenses in About's form.
        ILocator part = Page.Locator("[data-test=license-popup] [data-test=license-list]");
        await Assertions.Expect(part).ToBeVisibleAsync();

        // Under Plugins: the sample plugin, its private library right below it as its dependency, and the plugin
        // without inventory.
        ILocator group = LicenseHooks.Group(part, "plugins");
        IReadOnlyList<string> names = await LicenseHooks.NamesAsync(group);
        int pluginAt = names.ToList().IndexOf("Sample plugin");
        string samplePlugin = await LicenseHooks.FieldsAsync(LicenseHooks.Entry(group, "Sample plugin").First, "name", "version", "license");
        string? packageId = await LicenseHooks.Entry(group, "Sample plugin").First.Locator("[data-field=name]").First.GetAttributeAsync("data-tip");
        ILocator dependency = LicenseHooks.Entry(group, "Sample.Application.Plugin.Greeting").First;
        string dependencyFields = await LicenseHooks.FieldsAsync(dependency, "name", "version", "license");
        string? dependencyMark = await dependency.GetAttributeAsync("data-dependency");
        string notStated = await LicenseHooks.FieldsAsync(LicenseHooks.Entry(group, "License Variant Plugin").First, "name", "version", "license");

        await sample.AcceptLicensesAsync();
        IReadOnlyList<ListedMessage> warnings = [.. (await Shells.MessagesAsync(sample))
            .Where(static message => message.Type == "warning" && message.Text.Contains("states no licenses", StringComparison.Ordinal))];

        await Assert.That(pluginAt).IsGreaterThanOrEqualTo(0).Because(string.Join(", ", names));
        await Assert.That(names.ElementAtOrDefault(pluginAt + 1)).IsEqualTo("Sample.Application.Plugin.Greeting").Because(string.Join(", ", names));
        await Assert.That(samplePlugin).StartsWith("Sample plugin · 1.0.0 · ");
        await Assert.That(packageId).IsEqualTo("Sample.Application.Plugin").Because("the plugin's name shows its package id as tooltip");
        await Assert.That(dependencyFields).StartsWith("Sample.Application.Plugin.Greeting · ");
        await Assert.That(dependencyFields).Contains("MIT");
        await Assert.That(dependencyMark).IsNotNull().Because("the dependency carries data-dependency");
        await Assert.That(notStated).IsEqualTo("License Variant Plugin · 1.0.0 · not stated");
        await Assert.That(warnings.Count).IsEqualTo(1);
        await Assert.That(warnings[0].Text).IsEqualTo("Plugin License Variant Plugin (test.licensevariant) states no licenses; it is listed with license not stated.");
    }
}

/// <summary>An agent's acceptance closes every window's popup at once and starts the plugins.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample with a plugin.
[NotInParallel] // Measures a one-second bound.
public sealed class AcceptEffectTests : JourneyTest
{
    [Test, Property("Card", "TEST-LICENSE-ACCEPT-EFFECT")]
    public async Task AgentAcceptClosesBothPopupsAndStartsPlugins()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("SamplePlugin");
        await using UiSample sample = await UiSample.StartAsync("--set", plugins.Set);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);
        await Assertions.Expect(Page.Locator("[data-test=license-popup]")).ToBeVisibleAsync();
        await Assertions.Expect(other.Locator("[data-test=license-popup]")).ToBeVisibleAsync();
        await Page.EvaluateAsync("() => window.__niMarker = 1");

        await sample.AcceptLicensesAsync();
        await Assertions.Expect(Page.Locator("[data-test=license-popup]")).ToHaveCountAsync(0, new() { Timeout = 1000 });
        await Assertions.Expect(other.Locator("[data-test=license-popup]")).ToHaveCountAsync(0, new() { Timeout = 1000 });
        await Assertions.Expect(Shells.Entry(Page, "sample-plugin")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        int marker = await Page.EvaluateAsync<int>("() => window.__niMarker || 0");
        IReadOnlyList<ListedMessage> accepted = [.. (await Shells.MessagesAsync(sample))
            .Where(static message => message.Type == "info" && message.Text.StartsWith("Licenses accepted (sha256 ", StringComparison.Ordinal))];

        await Assert.That(marker).IsEqualTo(1);
        await Assert.That(accepted.Count).IsEqualTo(1);
    }
}

/// <summary>The license popup: Accept as its one button, a list that scrolls to its end, no way past it but Accept
/// (Escape, a click
/// outside, the rail), acceptance in every window; and its summary line above the entries in About's form.</summary>
/// <remarks>Host effect: Contained (the sample in the test process, headless Edge). Hooks:
/// <see cref="LicenseHooks"/>.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class LicensePopupTests : JourneyTest
{
    /// <summary>Whether an ancestor of the element up to the popup scrolls vertically and holds more than it shows: the
    /// person can
    /// scroll the list to its end.</summary>
    private const string _ScrollsScript = "e => { for (let n = e.parentElement; n; n = n.parentElement) { const s = getComputedStyle(n);"
        + " if ((s.overflowY === 'auto' || s.overflowY === 'scroll') && n.scrollHeight > n.clientHeight) { return true; }"
        + " if (n.dataset.test === 'license-popup') { break; } } return false; }";

    /// <summary>The popup's own text without its entries (title, summary, statement, hash, buttons): what it
    /// promises.</summary>
    private const string _OwnTextScript = "p => [...p.children].filter(c => c.dataset.test !== 'license-list').map(c => c.innerText).join('\\n')";

    [Test, Property("Card", "TEST-LICENSE-POPUP")]
    public async Task AcceptIsTheOnlyWayPastThePopup()
    {
        await using UiSample sample = await UiSample.StartAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator popup = Page.Locator("[data-test=license-popup]");
        ILocator accept = Page.Locator("[data-test=license-accept]");
        await Assertions.Expect(popup).ToBeVisibleAsync();
        await Assertions.Expect(accept).ToBeFocusedAsync();
        await ShotAsync(Page, "shell-1280-license-popup");

        // One button, Accept; the popup's own text promises no page before acceptance; the hash: sha256 once, before
        // the short hash.
        IReadOnlyList<string> buttons = await popup.EvaluateAsync<string[]>(
            "p => [...p.querySelectorAll('button')].filter(b => !b.closest('[data-test=license-list]')).map(b => b.innerText.trim())");
        string ownText = await popup.EvaluateAsync<string>(_OwnTextScript);
        string shownPopup = await popup.InnerTextAsync();

        // The list scrolls inside the popup to its last entry.
        ILocator last = LicenseHooks.Entries(popup).Last;
        bool scrolls = await last.EvaluateAsync<bool>(_ScrollsScript);
        await last.ScrollIntoViewIfNeededAsync();
        await Assertions.Expect(last).ToBeInViewportAsync();
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);

        // Escape, a click outside the popup (on the layer left of it), and a click on About in the rail: the popup
        // stays, no page
        // opens. The rail lies under the layer, so the click is forced past the actionability check and lands where the
        // rail is.
        await Page.Keyboard.PressAsync("Escape");
        await Page.Mouse.ClickAsync(8, 450);
        await Shells.Entry(Page, "about").ClickAsync(new() { Force = true });
        await Assertions.Expect(popup).ToBeVisibleAsync();
        int pagesBefore = await Shells.Host(Page).CountAsync();
        int aboutBefore = await Page.Locator("[data-test=about-page]").CountAsync();

        // Accept: the shell opens here and, after its next render, in the window opened before.
        await accept.ClickAsync();
        await Assertions.Expect(popup).ToHaveCountAsync(0);
        await Assertions.Expect(Shells.Host(Page)).ToHaveCountAsync(1);
        await Assertions.Expect(other.Locator("[data-test=license-popup]")).ToHaveCountAsync(0);
        await Assertions.Expect(Shells.Host(other)).ToHaveCountAsync(1);

        await Assert.That(buttons).IsEquivalentTo(["Accept"], CollectionOrdering.Matching);
        await Assert.That(ownText).DoesNotContain("About").Because(ownText);
        await Assert.That(ownText).DoesNotContain("opens").Because(ownText);
        await Assert.That(scrolls).IsTrue().Because("the entries scroll inside the popup");
        await Assert.That(pagesBefore).IsEqualTo(0).Because("no page opens before acceptance");
        await Assert.That(aboutBefore).IsEqualTo(0);
        await Assert.That(Regex.Count(shownPopup, "sha256")).IsEqualTo(1).Because(shownPopup);
        await Assert.That(shownPopup).Matches(new Regex("sha256 [0-9a-f]{4}…[0-9a-f]{4}"));
    }

    [Test, Property("Card", "TEST-LICENSE-POPUP-SUMMARY")]
    public async Task SummaryLineEntriesAsOnAboutAndAvaloniaInPlace()
    {
        await using UiSample sample = await UiSample.StartAsync();
        string expectedHolder = await LicenseHooks.AvaloniaMitHolderAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator popup = Page.Locator("[data-test=license-popup]");
        await Assertions.Expect(popup).ToBeVisibleAsync();

        // The first line: the number of entries, then each license with its count, the most frequent first.
        await Assertions.Expect(popup.Locator("[data-test=license-summary]")).ToBeVisibleAsync();
        string summary = (await popup.Locator("[data-test=license-summary]").InnerTextAsync()).Trim();
        string first = await popup.EvaluateAsync<string>("p => (p.querySelector('[data-test=license-summary]')"
            + "?.compareDocumentPosition(p.querySelector('[data-test=license-entry]')) & Node.DOCUMENT_POSITION_FOLLOWING) ? 'summary' : 'entry'");
        int entries = await LicenseHooks.Entries(popup).CountAsync();
        IReadOnlyList<string> licenses = await LicenseHooks.Entries(popup).Locator("[data-field=license]")
            .EvaluateAllAsync<string[]>("all => all.map(e => e.textContent.trim())");
        (int Entries, IReadOnlyList<(string License, int Count)> Counts) parsed = _Parse(summary);

        // The entries in About's form: the heading row of the table, and per entry a line of name, version, license,
        // holder, and link.
        await Assertions.Expect(popup.Locator("[data-test=license-headrow]")).ToBeVisibleAsync();
        string[] headings = await popup.Locator("[data-test=license-headrow] [role=columnheader]").EvaluateAllAsync<string[]>(
            "all => all.map(h => h.innerText.trim()).filter(t => t.length > 0)");
        int withoutFields = await LicenseHooks.Entries(popup).EvaluateAllAsync<int>(
            "all => all.filter(e => ['name', 'version', 'license', 'holder', 'link']"
            + ".some(f => !e.querySelector(':scope > [role=row] > [data-field=' + f + ']'))).length");

        // Avalonia names its holder in its line; it opens in place to its text and closes again.
        ILocator avalonia = LicenseHooks.AvaloniaMit(Page, popup);
        string holder = await avalonia.Locator("[data-field=holder]").InnerTextAsync();
        await LicenseHooks.OpenAsync(avalonia);
        string text = await avalonia.Locator("[data-field=text]").InnerTextAsync();
        await LicenseHooks.CloseAsync(avalonia);
        await Assertions.Expect(avalonia.Locator("[data-field=text]")).ToHaveCountAsync(0);

        // At the phone size the popup does not scroll sideways and Accept stays reachable.
        await Page.SetViewportSizeAsync(390, 844);
        bool pageFits = await Page.EvaluateAsync<bool>(LicenseHooks.PageFitsScript);
        bool popupFits = await popup.EvaluateAsync<bool>("p => p.scrollWidth <= p.clientWidth + 1");
        await Assertions.Expect(Page.Locator("[data-test=license-accept]")).ToBeInViewportAsync();
        await Page.Locator("[data-test=license-accept]").ClickAsync();
        await Assertions.Expect(popup).ToHaveCountAsync(0);

        await Assert.That(first).IsEqualTo("summary");
        await Assert.That(parsed.Entries).IsEqualTo(entries).Because(summary);
        await Assert.That(parsed.Counts.Count).IsGreaterThan(0).Because(summary);
        await Assert.That(parsed.Counts[0].License).IsEqualTo("MIT").Because(summary);
        await Assert.That(parsed.Counts[0].Count).IsEqualTo(licenses.Count(static license => license == "MIT")).Because(
            summary);
        await Assert.That(parsed.Counts.Zip(parsed.Counts.Skip(1)).All(static pair => pair.First.Count >= pair.Second
            .Count)).IsTrue().Because(summary);
        await Assert.That(headings).IsEquivalentTo(["Name", "Version", "License", "Copyright holder", "Link"], CollectionOrdering.Matching);
        await Assert.That(withoutFields).IsEqualTo(0);
        await Assert.That(holder.Trim()).IsEqualTo(expectedHolder);
        await Assert.That(text).Contains("MIT License");
        await Assert.That(pageFits).IsTrue();
        await Assert.That(popupFits).IsTrue();
    }

    /// <summary>Reads the summary line <c>{n} entries · {license} {count} · …</c>: the number of entries and each
    /// license with its
    /// count in the order shown; a closing <c>…</c> (more licenses than shown) is left out.</summary>
    /// <param name="summary">The line.</param>
    /// <returns>The number of entries (-1 when the first part is no count of entries) and the licenses with their
    /// counts.</returns>
    private static (int Entries, IReadOnlyList<(string License, int Count)> Counts) _Parse(string summary)
    {
        string[] parts = summary.Split(" · ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Match head = Regex.Match(parts.FirstOrDefault() ?? string.Empty, @"^(\d+) entr(y|ies)$");
        int entries = head.Success
            ? int.Parse(head.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture)
            : -1;
        List<(string License, int Count)> counts = [];
        foreach (string part in parts.Skip(1).Where(static part => part != "…"))
        {
            // The count is the last word: a license expression may hold spaces (MIT OR Apache-2.0).
            int space = part.LastIndexOf(' ');
            if (space > 0 && int.TryParse(part.AsSpan(space + 1), NumberStyles.Integer, CultureInfo.InvariantCulture,
                out int count))
            {
                counts.Add((part[..space], count));
            }
            else
            {
                counts.Add((part, -1));
            }
        }

        return (entries, counts);
    }
}

/// <summary>The components on About group the inventory and open each entry in place; after acceptance About lists what
/// the license
/// popup listed before it.</summary>
/// <remarks>Host effect: Contained (the sample in the test process, headless Edge). Hooks:
/// <see cref="LicenseHooks"/>.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class LicensesPageTests : JourneyTest
{
    [Test, Property("Card", "TEST-LICENSE-PAGE")]
    public async Task GroupsAndAvaloniaTextOnAboutAsInThePopup()
    {
        await using UiSample sample = await UiSample.StartAsync();
        string expectedHolder = await LicenseHooks.AvaloniaMitHolderAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // Before acceptance the popup lists the entries; the person accepts and opens About.
        ILocator popupList = Page.Locator("[data-test=license-popup] [data-test=license-list]");
        await Assertions.Expect(LicenseHooks.Entries(popupList).First).ToBeAttachedAsync();
        IReadOnlyList<string> before = await LicenseHooks.NamesAsync(popupList);
        await Page.Locator("[data-test=license-accept]").ClickAsync();
        await Shells.OpenFromRailAsync(Page, "about");
        ILocator part = LicenseHooks.Part(Page);
        await Assertions.Expect(LicenseHooks.Entries(part).First).ToBeAttachedAsync();
        IReadOnlyList<string> groups = await LicenseHooks.GroupIdsAsync(part);
        IReadOnlyList<string> after = await LicenseHooks.NamesAsync(part);

        // The sample plugin's private library stands right below the plugin, in the plugins group.
        IReadOnlyList<string> plugins = await LicenseHooks.NamesAsync(LicenseHooks.Group(part, "plugins"));
        int pluginAt = plugins.ToList().IndexOf("Sample plugin");

        // Avalonia among the components (the desktop package ships it) opens in place: its holder and its MIT text
        // wrapped to the width.
        ILocator avalonia = LicenseHooks.AvaloniaMit(Page, LicenseHooks.Group(part, "components"));
        await LicenseHooks.OpenAsync(avalonia);
        string holder = await avalonia.Locator("[data-field=holder]").InnerTextAsync();
        ILocator textField = avalonia.Locator("[data-field=text]");
        string text = await textField.InnerTextAsync();
        string wrap = await textField.EvaluateAsync<string>("e => getComputedStyle(e).whiteSpace");
        bool textFits = await textField.EvaluateAsync<bool>("e => e.scrollWidth <= e.clientWidth + 1");
        bool pageFits = await Page.EvaluateAsync<bool>(LicenseHooks.PageFitsScript);

        await Assert.That(groups).IsEquivalentTo(["application", "components", "runtime", "assets", "plugins"], CollectionOrdering.Matching);
        await Assert.That(pluginAt).IsGreaterThanOrEqualTo(0).Because(string.Join(", ", plugins));
        await Assert.That(plugins.ElementAtOrDefault(pluginAt + 1)).IsEqualTo("Sample.Application.Plugin.Greeting").Because(string.Join(", ", plugins));
        await Assert.That(holder.Trim()).IsEqualTo(expectedHolder);
        await Assert.That(text).Contains("MIT License");
        await Assert.That(wrap).IsEqualTo("pre-wrap");
        await Assert.That(textFits).IsTrue();
        await Assert.That(pageFits).IsTrue();
        await Assert.That(after).IsEquivalentTo(before, CollectionOrdering.Matching);
    }
}

/// <summary>The component filter on About and the address <c>licenses</c>, which opens About at its
/// components.</summary>
/// <remarks>Host effect: Contained (the sample in the test process, headless Edge). Hooks:
/// <see cref="LicenseHooks"/>.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class LicenseComponentsTests : JourneyTest
{
    /// <summary>A component whose name holds <c>mit</c> under another license: the filter <c>mit</c> must find it by
    /// its name.</summary>
    private static readonly NetworkInspector.Licensing.LicenseEntry _Summit = new(NetworkInspector.Licensing
        .LicenseEntryKind.Component,
        "Summit.Tools", "2.1.0", "Apache-2.0", "Copyright (c) Peak Works", "Apache License text.", "https://example.org/summit", null);

    [Test, Property("Card", "TEST-LICENSE-COMPONENTS-NARROW")]
    public async Task FilterCountsNoMatchClearsAndMatchesByLicenseAndName()
    {
        await using UiSample sample = await UiSample.StartAsync(static builder =>
            builder.Core.ApplicationInventory = static () => LicenseHooks.Stream(LicenseHooks.SampleInventoryWith(
                _Summit)));
        await sample.AcceptLicensesAsync();
        IReadOnlyList<JsonElement> inventory = await LicenseHooks.ReadEntriesAsync(sample);
        // A name none of whose entries matches mit: it must leave the list under that filter.
        string neither = inventory.Select(static entry => entry.GetProperty("name").GetString() ?? string.Empty)
            .First(name => name.Length > 0 && inventory.Where(entry => entry.GetProperty("name").GetString() == name)
                .All(static entry => !LicenseHooks.Matches(entry, "mit")));
        await Page.SetViewportSizeAsync(1920, 1080);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Pages.BasePages.ShowAsync(sample, Page, "about");
        ILocator part = LicenseHooks.Part(Page);
        ILocator filter = part.Locator("[data-test=license-filter]");
        ILocator count = part.Locator("[data-test=license-filter-count]");
        ILocator shown = part.Locator("[data-test=license-entry]:visible");
        await Assertions.Expect(LicenseHooks.Entries(part).First).ToBeAttachedAsync();
        int all = await LicenseHooks.Entries(part).CountAsync();

        // avalonia: the matching entries in their groups, and how many of all match; groups without a match leave.
        int avaloniaExpected = inventory.Count(static entry => LicenseHooks.Matches(entry, "avalonia"));
        await filter.FillAsync("avalonia");
        await Assertions.Expect(count).ToHaveTextAsync(Invariant($"{avaloniaExpected} of {all} entries match"));
        int avaloniaShown = await shown.CountAsync();
        string[] emptyGroups = await part.Locator("[data-license-group]:visible").EvaluateAllAsync<string[]>(
            "all => all.filter(g => ![...g.querySelectorAll('[data-test=license-entry]')].some(e => e.checkVisibility())).map(g => g.dataset.licenseGroup)");
        bool componentsShown = await LicenseHooks.Group(part, "components").IsVisibleAsync();
        bool pluginsShown = await LicenseHooks.Group(part, "plugins").IsVisibleAsync();

        // zzz: a sentence that no entry matches, naming the text, and a way to clear.
        await filter.FillAsync("zzz");
        ILocator none = part.Locator("[data-test=license-filter-none]");
        await Assertions.Expect(none).ToBeVisibleAsync();
        string noneText = await none.InnerTextAsync();
        int zzzShown = await shown.CountAsync();
        ILocator clear = part.Locator("[data-test=license-filter-clear]");
        await Assertions.Expect(clear).ToBeVisibleAsync();

        // mit: by license (Avalonia, MIT) as well as by name (Summit.Tools, Apache-2.0); an entry with neither leaves.
        await filter.FillAsync("mit");
        await Assertions.Expect(LicenseHooks.Entry(part, "Summit.Tools")).ToBeVisibleAsync();
        await Assertions.Expect(LicenseHooks.AvaloniaMit(Page, part)).ToBeVisibleAsync();
        await Assertions.Expect(LicenseHooks.Entry(part, neither, visibleOnly: true)).ToHaveCountAsync(0);
        int mitShown = await shown.CountAsync();
        string mitCount = (await count.InnerTextAsync()).Trim();

        // Clearing shows every entry again.
        await clear.ClickAsync();
        await Assertions.Expect(shown).ToHaveCountAsync(all);
        string afterClear = await filter.InputValueAsync();

        await Assert.That(avaloniaExpected).IsGreaterThan(0);
        await Assert.That(avaloniaShown).IsEqualTo(avaloniaExpected);
        await Assert.That(emptyGroups).IsEmpty();
        await Assert.That(componentsShown).IsTrue();
        await Assert.That(pluginsShown).IsFalse().Because("no plugin entry matches avalonia");
        await Assert.That(noneText).Contains("zzz");
        await Assert.That(zzzShown).IsEqualTo(0);
        await Assert.That(mitCount).IsEqualTo(Invariant($"{mitShown} of {all} entries match"));
        await Assert.That(afterClear).IsEmpty();
    }

    [Test, Property("Card", "TEST-LICENSE-COMPONENTS-ADDRESS")]
    public async Task AddressAndNavigateOpenAboutAtTheComponents()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 700);

        // The address /licenses: About, scrolled to the components (the program card above the window).
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "licenses").AbsoluteUri);
        await Shells.ExpectShownAsync(Page, "about");
        await Assertions.Expect(LicenseHooks.Part(Page)).ToBeInViewportAsync();
        await Assertions.Expect(Page.Locator("[data-test=about-rows]")).Not.ToBeInViewportAsync();
        // The rail follows the shared page, which the deep link sets by command after its first render: wait for it.
        await Assertions.Expect(Shells.Entry(Page, "about")).ToHaveAttributeAsync("aria-current", "page");
        string? addressCurrent = await Shells.Entry(Page, "about").GetAttributeAsync("aria-current");
        int addressLicensesEntries = await Shells.Entry(Page, "licenses").CountAsync();

        // ui.navigate to licenses over REST: the same.
        await Pages.BasePages.ShowAsync(sample, Page, "welcome");
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"licenses\"}");
        await Shells.ExpectShownAsync(Page, "about");
        await Assertions.Expect(LicenseHooks.Part(Page)).ToBeInViewportAsync();
        await Assertions.Expect(Page.Locator("[data-test=about-rows]")).Not.ToBeInViewportAsync();
        await Assertions.Expect(Shells.Entry(Page, "about")).ToHaveAttributeAsync("aria-current", "page");
        IReadOnlyList<string> rail = await Shells.MenuIdsAsync(Page);

        await Assert.That(addressCurrent).IsEqualTo("page");
        await Assert.That(addressLicensesEntries).IsEqualTo(0);
        await Assert.That(rail).DoesNotContain("licenses");
    }
}

/// <summary>A damaged inventory disables Accept with its reason and refuses an agent's acceptance.</summary>
[Category("Slow")] // Slow by design: a browser and a test application process.
// Process test: the broken inventory is embedded in another application's executable.
[ParallelLimiter<ProcessTestLimit>]
public sealed class BrokenInventoryTests : JourneyTest
{
    [Test, Property("Card", "TEST-LICENSE-INVENTORY-BROKEN")]
    public async Task BrokenInventoryDisablesAcceptAndRefusesAgent()
    {
        await using RunningSample app = await RunningSample.StartAppAsync("BrokenInventoryApplicationPath", []);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, app.Root.AbsoluteUri);
        string problem = await Page.Locator("[data-test=license-broken]").InnerTextAsync();
        ILocator accept = Page.Locator("[data-test=license-accept]");
        string? disabled = await accept.GetAttributeAsync("aria-disabled");
        string? tip = await accept.GetAttributeAsync("data-tip");
        // aria-disabled keeps the button focusable with its reason; a click (forced past the actionability check) does
        // nothing.
        await accept.ClickAsync(new() { Force = true });
        bool stillAsks = await Page.Locator("[data-test=license-popup]").IsVisibleAsync();

        using JsonDocument read = JsonDocument.Parse(await Shells.RunAsync(app, "license.read"));
        string hash = read.RootElement.GetProperty("hash").GetString()!;
        using JsonDocument refused = await app.PostCommandAsync("license.accept", JsonSerializer.Serialize(new Dictionary<string,
            string> { ["hash"] = hash }));

        // The Messages list opens only after acceptance, which a broken inventory prevents: its one Error is read from
        // the log file
        // the hub writes every message to.
        IReadOnlyList<string> errors = await _ErrorLinesAsync(Path.Combine(app.SettingsPath, "logs"), problem);

        await Assert.That(problem).IsNotEmpty();
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0]).Contains("rror");
        await Assert.That(disabled).IsEqualTo("true");
        await Assert.That(tip).IsEqualTo(problem);
        await Assert.That(stillAsks).IsTrue();
        await Assert.That(refused.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
        await Assert.That(refused.RootElement.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("InvalidState");
    }

    /// <summary>The log lines that hold <paramref name="text"/>; waits (bounded, 10 s) until at least one was
    /// written.</summary>
    /// <param name="folder">The log folder.</param>
    /// <param name="text">The text.</param>
    /// <returns>The lines.</returns>
    private static async Task<IReadOnlyList<string>> _ErrorLinesAsync(string folder, string text)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (true)
        {
            List<string> lines = [];
            foreach (string file in Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*.log", SearchOption.AllDirectories)
                : [])
            {
                using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare
                    .Delete);
                using StreamReader reader = new(stream, Encoding.UTF8);
                while (await reader.ReadLineAsync() is { } line)
                {
                    if (line.Contains(text, StringComparison.Ordinal))
                    {
                        lines.Add(line);
                    }
                }
            }

            if (lines.Count > 0 || watch.Elapsed > TimeSpan.FromSeconds(10))
            {
                return lines;
            }

            // A bounded wait for another process's log writer: no event crosses the process boundary.
            await Task.Delay(50);
        }
    }
}
