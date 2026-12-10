// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The base pages and the walks over them: by the shared state (<c>ui.navigate</c>), so a hidden menu panel at
/// 320 px
/// does not matter.</summary>
/// <remarks>Stateless; thread-safe.</remarks>
internal static class BasePages
{
    /// <summary>The base pages in menu order.</summary>
    internal static readonly string[] Ids = ["welcome", "messages", "jobs", "commands", "plugins", "settings", "about"];

    /// <summary>Shows a page in every window of the sample through the shared state.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="page">A window to wait in.</param>
    /// <param name="id">The page id.</param>
    /// <returns>A task.</returns>
    internal static async Task ShowAsync(UiSample sample, IPage page, string id)
    {
        _ = await Shells.RunAsync(sample, "ui.navigate", Invariant($"{{\"page\":\"{id}\"}}"));
        await Shells.ExpectShownAsync(page, id);
    }

    /// <summary>Whether the page scrolls sideways: the document, or the page area that the shell scrolls in its
    /// place.</summary>
    /// <param name="page">The page.</param>
    /// <returns>True when the document is wider than the window or the page area is wider than its box.</returns>
    /// <remarks>The shell keeps the document one viewport high with <c>overflow: hidden</c> on <c>html</c> and
    /// <c>body</c>, so the
    /// document's width never grows; a box that is too wide makes <c>.ni-page-area</c> (<c>overflow: auto</c>) scroll
    /// sideways
    /// instead, which a check of the document alone cannot see.
    /// Sync: Styles/shell.css (<c>html, body</c>, <c>.ni-page-area</c>).
    /// </remarks>
    internal static Task<bool> ScrollsSidewaysAsync(IPage page) =>
        page.EvaluateAsync<bool>("""
            () => {
              const area = document.querySelector('.ni-page-area');
              return document.documentElement.scrollWidth > window.innerWidth || (area !== null && area.scrollWidth > area.clientWidth);
            }
            """);
}

/// <summary>A late window paints the stored theme, UI scale, and page in its first HTML.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class StateLateWindowTests : JourneyTest
{
    [Test, Property("Card", "TEST-STATE-LATE-WINDOW")]
    public async Task HtmlWithoutScriptCarriesThemeSizeAndPage()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "ui.theme.set", "{\"value\":\"light\"}");
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":120}");
        _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"jobs\"}");
        await using IBrowserContext late = await Browser.NewContextAsync(new() { JavaScriptEnabled = false });
        IPage page = await late.NewPageAsync();
        _ = await page.GotoAsync(sample.Root.AbsoluteUri);
        string? theme = await page.Locator("html").GetAttributeAsync("data-theme");
        string? style = await page.Locator("html").GetAttributeAsync("style");
        int jobs = await page.Locator("[data-test=jobs-page]").CountAsync();
        string toolbar = await page.Locator("[data-test=top-row]").First.InnerTextAsync();

        await Assert.That(theme).IsEqualTo("light");
        await Assert.That(style).Matches("font-size:\\s*120%");
        await Assert.That(jobs).IsEqualTo(1);
        await Assert.That(toolbar).Contains("Jobs");
    }
}

/// <summary>The application state is one for every window; view details stay per window.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class StateSharedTests : JourneyTest
{
    [Test, Property("Card", "TEST-STATE-SHARED")]
    public async Task PageSharedScrollAndPopoverPerWindow()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 360);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);
        await other.SetViewportSizeAsync(1280, 360);
        await Shells.OpenFromRailAsync(Page, "about");
        await Shells.ExpectShownAsync(other, "about");
        string state = await Shells.RunAsync(sample, "ui.state");

        // About (with its licenses) is longer than the window, so its page area scrolls: a wheel over it scrolls A's
        // page area; B keeps its own place.
        await Page.Locator(".ni-page-area").HoverAsync();
        await Page.Mouse.WheelAsync(0, 500);
        _ = await Page.WaitForFunctionAsync("() => document.querySelector('.ni-page-area').scrollTop > 0");
        double otherTop = await other.Locator(".ni-page-area").EvaluateAsync<double>("e => e.scrollTop");

        // A popover is the window's own: the add-widget menu opened in A on the shared Dashboard does not open in B.
        await Shells.OpenFromRailAsync(Page, "dashboard");
        await Shells.ExpectShownAsync(other, "dashboard");
        await Page.Locator("[data-test=top-row] [data-tool=dash-add]").ClickAsync();
        await Assertions.Expect(Page.Locator("[data-popover='dash-add']")).ToBeVisibleAsync();
        bool otherOpen = await other.Locator("[data-popover='dash-add']").IsVisibleAsync();

        await Assert.That(state).Contains("\"about\"");
        await Assert.That(state).Contains("sample.view");
        await Assert.That(otherTop).IsEqualTo(0);
        await Assert.That(otherOpen).IsFalse();
    }
}

/// <summary>Disabled controls say why, toasts stay in their window, and list rows carry no handler or tooltip of their
/// own.</summary>
/// <remarks>Host effect: Contained. The clipboard is the in-page stand-in (<see cref="PageClipboard"/>), so the
/// person's clipboard
/// stays untouched.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class UiFeedbackTests : JourneyTest
{
    [Test, Property("Card", "TEST-UI-FEEDBACK")]
    public async Task DisabledReasonToastInOneWindowNoRowHandlers()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await PageClipboard.InstallAsync(Context);
        await Page.SetViewportSizeAsync(1280, 900);
        await Settings.SettingsJourneys.OpenAsync(Page, sample, "profile");
        ILocator apply = Page.Locator("[data-test=apply]");
        ILocator tip = Page.Locator("#ni-tip");
        await apply.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync("Nothing edited in this tab");
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(tip).ToBeHiddenAsync();
        await Page.Mouse.MoveAsync(0, 0);
        await apply.FocusAsync();
        await Assertions.Expect(tip).ToHaveTextAsync("Nothing edited in this tab");
        await Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(tip).ToBeHiddenAsync();

        // The toast of a copy shows in the copying window only.
        IPage other = await OpenWindowAsync(new Uri(sample.Root, "messages").AbsoluteUri);
        await ListPageJourneys.OpenAsync(Page, sample, "messages");
        await ListPageJourneys.CopyFromMenuAsync(Page.Locator(".ni-list-row[data-index='0'][data-state='ready']"));
        await Assertions.Expect(Page.Locator(".ni-toast")).ToHaveTextAsync("Copied 1 row.");
        int otherToasts = await other.Locator("#ni-toast:visible").CountAsync();

        // The sample list of 100,000 rows, scrolled through: rows hold no tooltip element and no listener of their own.
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "lists").AbsoluteUri);
        _ = await Page.Locator("[data-test=list-count]").SelectOptionAsync("100000");
        ILocator list = Page.Locator("[data-test=lists-page] .ni-list").First;
        await Assertions.Expect(list).ToHaveAttributeAsync("data-count", "100000");
        await list.Locator(".ni-list-viewport").HoverAsync();
        for (int step = 0; step < 20; step++)
        {
            await Page.Mouse.WheelAsync(0, 4000);
        }

        await Assertions.Expect(list.Locator(".ni-list-row[data-state=ready]").First).ToBeVisibleAsync();
        int rowTips = await list.Locator(".ni-list-row [data-tip], .ni-list-row .ni-tip, .ni-list-row[data-tip]").CountAsync();
        ICDPSession cdp = await Context.NewCDPSessionAsync(Page);
        int rowListeners = await _ListenersAsync(cdp, "[data-test=lists-page] .ni-list-row");
        int listListeners = await _ListenersAsync(cdp, "[data-test=lists-page] .ni-list");

        await Assert.That(otherToasts).IsEqualTo(0).Because("toasts in the other window");
        await Assert.That(rowTips).IsEqualTo(0).Because("tooltip elements in rows");
        await Assert.That(rowListeners).IsEqualTo(0).Because("listeners on rows");
        await Assert.That(listListeners).IsGreaterThan(0);
    }

    /// <summary>The event listeners on every element of <paramref name="selector"/> and their descendants, through the
    /// DevTools
    /// protocol (the page itself cannot read them).</summary>
    /// <param name="cdp">The DevTools session.</param>
    /// <param name="selector">The elements.</param>
    /// <returns>The listener count.</returns>
    private static async Task<int> _ListenersAsync(ICDPSession cdp, string selector)
    {
        // The elements as one array object; each element's listeners are read by its own object id.
        JsonElement? array = await cdp.SendAsync("Runtime.evaluate", new Dictionary<string, object>
        {
            ["expression"] = Invariant($"[...document.querySelectorAll(\"{selector}\")].flatMap(e => [e, ...e.querySelectorAll('*')])"),
        });
        string arrayId = array!.Value.GetProperty("result").GetProperty("objectId").GetString()!;
        JsonElement? properties = await cdp.SendAsync("Runtime.getProperties", new Dictionary<string, object> { ["objectId"] = arrayId, ["ownProperties"] =
            true });
        int count = 0;
        foreach (JsonElement property in properties!.Value.GetProperty("result").EnumerateArray())
        {
            if (!int.TryParse(property.GetProperty("name").GetString(), CultureInfo.InvariantCulture, out _)
                || !property.GetProperty("value").TryGetProperty("objectId", out JsonElement id))
            {
                continue;
            }

            JsonElement? listeners = await cdp.SendAsync("DOMDebugger.getEventListeners", new Dictionary<string, object> { ["objectId"] = id.GetString()! });
            count += listeners!.Value.GetProperty("listeners").GetArrayLength();
        }

        return count;
    }
}

/// <summary>Every base page passes the accessibility checks in both themes and is fully reachable by
/// keyboard.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class KeyboardA11yTests : JourneyTest
{
    /// <summary>Visits the focusable controls by Tab: each step names the control and whether its focus ring
    /// shows.</summary>
    private const string _Step = "() => { const e = document.activeElement; if (!e || e === document.body) { return null; }"
        + " if (!e.dataset.niTab) { e.dataset.niTab = String(window.__niTab = (window.__niTab || 0) + 1); }"
        + " const s = getComputedStyle(e); const ring = (s.outlineStyle !== 'none' && parseFloat(s.outlineWidth) > 0) || s.boxShadow !== 'none';"
        + " return e.dataset.niTab + '|' + ring + '|' + (e.getAttribute('aria-label') || e.textContent.trim().slice(0, 30)); }";

    /// <summary>The visible keyboard controls of the page, marked for the comparison.</summary>
    private const string _Controls = "() => [...document.querySelectorAll('button, a[href], input, select, textarea, [tabindex]')]"
        + ".filter(e => e.tabIndex >= 0 && !e.disabled && !e.closest('[inert]') && e.checkVisibility({ checkVisibilityCSS: true }))"
        + ".map(e => (e.getAttribute('aria-label') || e.textContent.trim().slice(0, 30)) + '#' + (e.dataset.niTab || ''))";

    [Test, Property("Card", "TEST-UI-KEYBOARD-A11Y")]
    public async Task ScansPassAndTabReachesEveryControl()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        List<string> findings = [];
        findings.AddRange(await _ScanPagesAsync(sample, "dark"));
        _ = await Shells.RunAsync(sample, "ui.theme.set", "{\"value\":\"light\"}");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", "light");
        findings.AddRange(await _ScanPagesAsync(sample, "light"));

        foreach (string id in BasePages.Ids)
        {
            await BasePages.ShowAsync(sample, Page, id);
            findings.AddRange(await _TabWalkAsync(id));
        }

        // Enter and Space operate the focused button (the rail's collapse button; the rail starts collapsed, Enter
        // expands it).
        ILocator collapse = Page.Locator("[data-test=menu-collapse]");
        await collapse.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(Page.Locator(".ni-shell")).ToHaveAttributeAsync("data-menu-collapsed", "false");
        await Page.Keyboard.PressAsync("Space");
        await Assertions.Expect(Page.Locator(".ni-shell")).ToHaveAttributeAsync("data-menu-collapsed", "true");

        await Assert.That(findings).IsEmpty();
    }

    /// <summary>The scans of every base page in one theme.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="theme">The theme name for the findings.</param>
    /// <returns>The findings.</returns>
    private async Task<IReadOnlyList<string>> _ScanPagesAsync(UiSample sample, string theme)
    {
        List<string> findings = [];
        foreach (string id in BasePages.Ids)
        {
            await BasePages.ShowAsync(sample, Page, id);
            string where = theme + " " + id + ": ";
            findings.AddRange((await A11yScan.NamesAsync(Page)).Select(finding => where + finding));
            findings.AddRange((await A11yScan.IconOnlyAsync(Page)).Select(finding => where + finding));
            findings.AddRange((await A11yScan.LabelInNameAsync(Page)).Select(finding => where + finding));
            findings.AddRange((await A11yScan.ContrastAsync(Page)).Select(finding => where + finding));
        }

        return findings;
    }

    /// <summary>Tabs from the page start until the focus returns to the first control.</summary>
    /// <param name="id">The page id.</param>
    /// <returns>The findings: a control without a ring, a control never reached, or no return.</returns>
    private async Task<IReadOnlyList<string>> _TabWalkAsync(string id)
    {
        List<string> findings = [];
        _ = await Page.EvaluateAsync("() => { document.activeElement?.blur(); window.scrollTo(0, 0); }");
        string? first = null;
        bool returned = false;
        for (int press = 0; press < 400 && !returned; press++)
        {
            await Page.Keyboard.PressAsync("Tab");
            string? step = await Page.EvaluateAsync<string?>(_Step);
            if (step is null)
            {
                continue;
            }

            string[] parts = step.Split('|', 3);
            if (first is null)
            {
                first = parts[0];
            }
            else if (parts[0] == first)
            {
                returned = true;
            }

            if (parts[1] != "true")
            {
                findings.Add(Invariant($"{id}: no focus ring on {parts[2]}"));
            }
        }

        string[] controls = await Page.EvaluateAsync<string[]>(_Controls);
        findings.AddRange(controls.Where(static control => control.EndsWith('#')).Select(control => Invariant(
            $"{id}: not reached {control}")));
        if (!returned)
        {
            findings.Add(Invariant($"{id}: Tab never returned to the first control"));
        }

        return [.. findings.Distinct(StringComparer.Ordinal)];
    }
}

/// <summary>Reduced motion stops the busy pulse; nothing else animates.</summary>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and a running job.
public sealed class ReducedMotionTests : JourneyTest
{
    /// <summary>The running animations of the first pulse.</summary>
    private const string _PulseAnimations = "() => document.querySelector('.ni-pulse').getAnimations({ subtree: true }).length";

    /// <summary>The animations of the document that do not belong to a pulse.</summary>
    private const string _Foreign = "() => document.getAnimations().filter(a => !(a.effect && a.effect.target && a.effect.target.closest('.ni-pulse')))"
        + ".map(a => (a.animationName || a.transitionProperty || 'animation') + ' on ' + (a.effect && a.effect.target ? a.effect.target.className : '?'))";

    [Test, Property("Card", "TEST-UI-REDUCED-MOTION")]
    public async Task PulseStopsWhenReducedAndNothingElseMoves()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        _ = await Shells.RunAsync(sample, "sample.job.count", "{\"to\":0,\"stepMilliseconds\":50}");
        await BasePages.ShowAsync(sample, Page, "jobs");
        await Page.Locator(".ni-pulse").First.WaitForAsync();
        await Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
        int reduced = await Page.EvaluateAsync<int>(_PulseAnimations);
        await Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.NoPreference });
        _ = await Page.WaitForFunctionAsync(_PulseAnimations.Replace(".length", ".length > 0", StringComparison.Ordinal));
        List<string> foreign = [];
        foreach (string id in BasePages.Ids)
        {
            await BasePages.ShowAsync(sample, Page, id);
            await Page.Mouse.MoveAsync(0, 0);
            foreign.AddRange((await Page.EvaluateAsync<string[]>(_Foreign)).Select(animation => id + ": " + animation));
        }

        await Assert.That(reduced).IsEqualTo(0);
        await Assert.That(foreign).IsEmpty();
    }
}

/// <summary>Every base page and the sample's Counter page fit five window sizes with touch and with a mouse.</summary>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and 90 page views.
public sealed class ResponsiveTests : JourneyTest
{
    /// <summary>The window sizes.</summary>
    private static readonly (int Width, int Height)[] _Sizes = [(320, 568), (744, 1133), (1280, 900), (1920, 1080), (
        2560, 1440)];

    /// <summary>The visible interactive controls smaller than the floor given as argument.</summary>
    private const string _Small = "(floor) => [...document.querySelectorAll('button, a[href], input:not([type=hidden]), select, textarea, [role=button]')]"
        + ".filter(e => e.checkVisibility({ checkVisibilityCSS: true, checkOpacity: true }) && !e.closest('[inert]'))"
        + ".map(e => [e, e.getBoundingClientRect()]).filter(([e, r]) => r.width > 0 && (r.width < floor - 0.5 || r.height < floor - 0.5))"
        + ".map(([e, r]) => (e.getAttribute('aria-label') || e.textContent.trim().slice(0, 30) || e.tagName) + ' ' + Math.round(r.width) + '×' + Math.round(r.height))";

    /// <summary>The visible read list rows lower than the row floor given as argument.</summary>
    private const string _LowRows = "(floor) => [...document.querySelectorAll('.ni-list-row[data-state=ready]')]"
        + ".filter(e => e.checkVisibility({ checkVisibilityCSS: true }) && !e.closest('[inert]'))"
        + ".map(e => e.getBoundingClientRect().height).filter(h => h > 0 && h < floor - 0.5).map(h => 'list row ' + Math.round(h * 10) / 10 + ' px')";

    [Test, Property("Card", "TEST-UI-RESPONSIVE")]
    public async Task NoSidewaysScrollAndTargetsAtTheFloor()
    {
        // The sample plugin gives the Plugins list an entry for the card check at 320 px.
        TestPluginCopy plugins = UiSample.CopyTestPlugins("SamplePlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        string[] pages = [.. BasePages.Ids, "counter"];
        List<string> findings = [];
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true });
        IPage touchPage = await touch.NewPageAsync();
        foreach ((IPage page, int floor, string kind) in new[] { (touchPage, 40, "touch"), (Page, 24, "mouse") })
        {
            await OpenInteractiveAsync(page, sample.Root.AbsoluteUri);
            foreach ((int width, int height) in _Sizes)
            {
                await page.SetViewportSizeAsync(width, height);
                foreach (string id in pages)
                {
                    await BasePages.ShowAsync(sample, page, id);
                    string where = Invariant($"{width}×{height} {id}");
                    if (await BasePages.ScrollsSidewaysAsync(page))
                    {
                        findings.Add(kind + ": scrolls sideways @ " + where);
                    }

                    findings.AddRange((await page.EvaluateAsync<string[]>(_Small, floor)).Select(small => kind + ": "
                        + small + " @ " + where));

                    // With touch a list row is at least the coarse row height.
                    if (page == touchPage)
                    {
                        findings.AddRange((await page.EvaluateAsync<string[]>(_LowRows, 36)).Select(low => kind + ": "
                            + low + " @ " + where));
                    }
                }
            }
        }

        // At 320 px each Plugins entry is a card: the entry list's card form shows the card's More button, and no
        // column header shows.
        await Page.SetViewportSizeAsync(320, 568);
        await BasePages.ShowAsync(sample, Page, "plugins");
        await Page.Locator(".ni-list-row[data-index='0'] .ni-entry").WaitForAsync();
        bool card = await Page.Locator(".ni-list-row[data-index='0'] .ni-entry-menu").IsVisibleAsync();
        bool table = await Page.Locator(".ni-list-header").First.IsVisibleAsync();

        // One line per control and size with the places it was found: readable where a flat list would repeat it 90
        // times.
        string report = string.Join('\n', findings
            .GroupBy(static finding => finding[..finding.IndexOf(" @ ", StringComparison.Ordinal)], StringComparer.Ordinal)
            .Select(static group => group.Key + " @ "
                + string.Join(", ", group.Select(static finding => finding[(finding.IndexOf(" @ ", StringComparison.Ordinal)
                    + 3)..]))));
        await Assert.That(findings).IsEmpty().Because(report);
        await Assert.That(card).IsTrue();
        await Assert.That(table).IsFalse();
    }
}

/// <summary>German on every base page at 320 px: no untranslated base text and no sideways scroll.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class BaseLanguagesTests : JourneyTest
{
    /// <summary>The visible own texts of the page, trimmed; without the texts of the settings register (group titles,
    /// setting and
    /// limit names, descriptions), which the requirement leaves to the settings and limits packages.</summary>
    private const string _Texts = "() => { const out = []; const walk = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);"
        + " while (walk.nextNode()) { const t = walk.currentNode.nodeValue.trim(); const p = walk.currentNode.parentElement;"
        + " if (t && p && !p.closest('.ni-settings-group-title, .ni-field-label, .ni-field-description, .ni-license-name')"
        + " && p.checkVisibility({ checkVisibilityCSS: true })) { out.push(t); } } return out; }";

    [Test, Property("Card", "TEST-I18N-BASE-LANGUAGES")]
    public async Task GermanHasNoEnglishBaseTextAndFits()
    {
        IReadOnlySet<string> english = _EnglishOnlyTexts();
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(320, 568);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("lang", "de");
        List<string> findings = [];
        foreach (string id in BasePages.Ids)
        {
            await BasePages.ShowAsync(sample, Page, id);
            if (await BasePages.ScrollsSidewaysAsync(Page))
            {
                findings.Add(id + ": scrolls sideways");
            }

            findings.AddRange((await Page.EvaluateAsync<string[]>(_Texts)).Where(english.Contains).Select(text => id
                + ": " + text));
        }

        await Shells.AppMenuButton(Page).ClickAsync();
        await Assertions.Expect(Page.Locator("[data-test=drawer]")).ToBeVisibleAsync();
        findings.AddRange((await Page.EvaluateAsync<string[]>(_Texts)).Where(english.Contains).Select(static text => "drawer: "
            + text));
        if (await BasePages.ScrollsSidewaysAsync(Page))
        {
            findings.Add("drawer: scrolls sideways");
        }

        await Assert.That(findings).IsEmpty();
    }

    /// <summary>The English values of the base text set whose German value differs and that no German text uses: read
    /// from the sample's own assemblies in a
    /// collectible load context (this project references no NetworkInspector assembly).</summary>
    /// <returns>The texts.</returns>
    private static HashSet<string> _EnglishOnlyTexts()
    {
        string dll = typeof(BaseLanguagesTests).Assembly.GetCustomAttributes(
            typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(static attribute => attribute.Key == "SampleApplicationPath").Value!;
        string folder = Path.GetDirectoryName(dll)!;
        System.Runtime.Loader.AssemblyLoadContext context = new("base-texts", isCollectible: true);
        context.Resolving += (loader, name) =>
        {
            string path = Path.Combine(folder, name.Name + ".dll");
            return File.Exists(path)
                ? loader.LoadFromAssemblyPath(path)
                : null;
        };
        try
        {
            System.Reflection.Assembly core = context.LoadFromAssemblyPath(Path.Combine(folder, "NetworkInspector.BaseApp.Core.dll"));
            Type englishType = core.GetType("NetworkInspector.BaseApp.Core.Texts.BaseTexts", throwOnError: true)!;
            Type germanType = core.GetType("NetworkInspector.BaseApp.Core.Texts.BaseTextsGerman", throwOnError: true)!;
            object en = Activator.CreateInstance(englishType)!;
            object de = Activator.CreateInstance(germanType)!;
            System.Reflection.PropertyInfo[] properties = [.. englishType.GetProperties()
                .Where(static property => property.PropertyType == typeof(string) && property.GetIndexParameters()
                    .Length == 0)];

            // A German text that reads like an English one (the German plural "Profile" of the Profiles card on the
            // Profile tab, the
            // English "Profile" of the tab) is German, not an untranslated text: such words are left out.
            HashSet<string> german = new(StringComparer.Ordinal);
            foreach (System.Reflection.PropertyInfo property in properties)
            {
                if (property.GetValue(de) is string value)
                {
                    _ = german.Add(value.Trim());
                }
            }

            HashSet<string> texts = new(StringComparer.Ordinal);
            foreach (System.Reflection.PropertyInfo property in properties)
            {
                if (property.GetValue(en) is string { Length: > 1 } value
                    && !string.Equals(value, property.GetValue(de) as string, StringComparison.Ordinal)
                    && !german.Contains(value.Trim()))
                {
                    _ = texts.Add(value.Trim());
                }
            }

            return texts;
        }
        finally
        {
            context.Unload();
        }
    }
}

/// <summary>Counts and times in the display format: plain-space thousands, the display zone, ISO and raw numbers for
/// agents.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class FormatsTests : JourneyTest
{
    [Test, Property("Card", "TEST-I18N-FORMATS")]
    public async Task CountAndTimeInEnglishGermanAndRest()
    {
        await using UiSample sample = await UiSample.StartAsync(static builder =>
        {
            builder.Time = new FixedClock(DateTimeOffset.Parse("2026-11-16T13:05:09Z", CultureInfo.InvariantCulture, DateTimeStyles
                .AssumeUniversal));
            builder.DisplayTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        });
        await sample.AcceptLicensesAsync();
        await Shells.WaitSettledAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"tick\",\"count\":12345,\"distinct\":false}");
        await using IBrowserContext berlin = await Browser.NewContextAsync(new() { TimezoneId = "Europe/Berlin", ViewportSize =
            new() { Width = 1920, Height = 1080 } });
        IPage page = await berlin.NewPageAsync();
        await ListPageJourneys.OpenAsync(page, sample, "messages");
        ILocator row = page.Locator(".ni-list-row[data-state='ready']", new() { HasText = "tick" });
        await Assertions.Expect(row).ToHaveCountAsync(1);
        string[] english = await _FactsAsync(row);
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("lang", "de");

        // The language change renders the page again: read the entry once the hint line is German and the entry shows
        // its type
        // word again (Info in both languages).
        await Assertions.Expect(page.Locator("[data-test=messages-hint]")).ToContainTextAsync("Neueste zuerst");
        await Assertions.Expect(row.Locator(".ni-entry-state")).ToHaveTextAsync("Info");
        string[] german = await _FactsAsync(row);
        using JsonDocument list = JsonDocument.Parse(await Shells.RunAsync(sample, "messages.list", "{\"pageSize\":100}"));
        JsonElement entry = list.RootElement.GetProperty("entries").EnumerateArray().Single(static entry => entry.GetProperty(
            "text").GetString() == "tick");

        // The fixed clock makes first and latest arrival equal, so the arrival fact shows the one time in the display
        // zone.
        foreach (string[] facts in new[] { english, german })
        {
            await Assert.That(facts).IsEquivalentTo(["12 345", "2026-11-16 14:05:09"], CollectionOrdering.Matching);
        }

        await Assert.That(entry.GetProperty("count").GetInt64()).IsEqualTo(12_345);
        await Assert.That(entry.GetProperty("first").GetString()).IsEqualTo("2026-11-16T13:05:09Z");
    }

    /// <summary>The facts of a Messages entry in their order: the count, then the arrivals.</summary>
    /// <param name="row">The entry's row.</param>
    /// <returns>The trimmed texts.</returns>
    private static async Task<string[]> _FactsAsync(ILocator row) =>
        [.. (await row.Locator(".ni-entry-fact[data-fact-index]").AllInnerTextsAsync()).Select(static text => text.Trim())];
}
