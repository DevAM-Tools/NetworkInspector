// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>The layout of the Settings page: it opens on the Profile tab with the Appearance group open and named
/// choice lists, shows
/// every setting in one column of at most 40 rem at every width and scale, and sets each group apart from its
/// neighbours and its head
/// from its rows in both themes.</summary>
/// <remarks>
/// Host effect: Contained. Each test runs the sample in the test process and drives headless Edge. Sync: the hooks of
/// Components/Pages/Settings/SettingsPage.razor (ni-tab with data-scope and aria-selected, ni-settings-group with
/// data-group,
/// ni-settings-group-head with aria-expanded, ni-settings-row with data-key, the Expand all tool), the editor's
/// ni-field-control box
/// and its select, the form width token (40 rem) of Styling/StyleValues.cs, and the choice labels of BaseTexts (Dark,
/// Light, Dunkel,
/// Hell) and of the text registry's languages (English, Deutsch).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class SettingsLayoutTests : JourneyTest
{
    #region Hooks

    /// <summary>The form width of a settings row in rem.</summary>
    private const int _FormWidthRem = 40;

    /// <summary>The smallest space between two groups in CSS px.</summary>
    private const int _MinGroupGap = 8;

    /// <summary>The twelve UI scale choices in order.</summary>
    private static readonly string[] _Scales =
        ["90 %", "100 %", "110 %", "120 %", "130 %", "140 %", "150 %", "160 %", "170 %", "180 %", "190 %", "200 %"];

    /// <summary>The boxes of every shown setting row against the one-column rules: one finding per row that starts at
    /// another left edge
    /// than the first row, overlaps the row before it in height, is wider than the form width, or whose value control
    /// ends at or past
    /// the form width from the row's start. The rem is the root font size, so the bound follows the UI scale. Half a
    /// pixel absorbs
    /// the rounding of fractional layout boxes.</summary>
    private const string _OneColumnFindings = """
        (formWidthRem) => {
          const rem = parseFloat(getComputedStyle(document.documentElement).fontSize);
          const limit = formWidthRem * rem + 0.5;
          const rows = [...document.querySelectorAll('.ni-settings-row[data-key]')].filter((row) => row.checkVisibility());
          const findings = [];
          let first = null;
          let previous = null;
          for (const row of rows) {
            const box = row.getBoundingClientRect();
            const control = row.querySelector('.ni-field-control').getBoundingClientRect();
            const key = row.dataset.key;
            first ??= box;
            if (Math.abs(box.left - first.left) > 0.5) {
              findings.push(key + ': starts at ' + box.left + ', the first row at ' + first.left);
            }
            if (previous && box.top < previous.bottom - 0.5) {
              findings.push(key + ': top ' + box.top + ' above the bottom ' + previous.bottom + ' of the row before');
            }
            if (box.width > limit) {
              findings.push(key + ': ' + box.width + ' px wide, more than ' + formWidthRem + ' rem (' + limit + ' px)');
            }
            if (control.right - box.left > limit) {
              findings.push(key + ': control ends ' + (control.right - box.left) + ' px from the row start, past ' + limit + ' px');
            }
            previous = box;
          }
          return { rows: rows.length, findings };
        }
        """;

    /// <summary>The look of two adjacent groups (the first open, the second closed): the space between them, each
    /// group's border width
    /// and color, each group's background and the page background behind it, the head's background and title weight,
    /// and the row's
    /// background and label weight. A transparent background is read through to the first ancestor that paints
    /// one.</summary>
    private const string _GroupLook = """
        () => {
          const paint = (element) => {
            for (let e = element; e; e = e.parentElement) {
              const color = getComputedStyle(e).backgroundColor;
              if (color !== 'rgba(0, 0, 0, 0)' && color !== 'transparent') {
                return color;
              }
            }
            return getComputedStyle(document.documentElement).backgroundColor;
          };
          const groups = [...document.querySelectorAll('.ni-settings-group')].slice(0, 2);
          const row = groups[0].querySelector('.ni-settings-row[data-key]');
          const describe = (group) => {
            const style = getComputedStyle(group);
            return {
              border: parseFloat(style.borderTopWidth) > 0 && style.borderTopStyle !== 'none' ? style.borderTopColor : '',
              background: paint(group),
              page: paint(group.parentElement),
              head: paint(group.querySelector('.ni-settings-group-head')),
              headWeight: getComputedStyle(group.querySelector('.ni-settings-group-title')).fontWeight,
            };
          };
          return {
            gap: groups[1].getBoundingClientRect().top - groups[0].getBoundingClientRect().bottom,
            open: groups[0].querySelector('.ni-settings-group-head').getAttribute('aria-expanded'),
            closed: groups[1].querySelector('.ni-settings-group-head').getAttribute('aria-expanded'),
            first: describe(groups[0]),
            second: describe(groups[1]),
            row: paint(row),
            rowWeight: getComputedStyle(row.querySelector('.ni-field-label')).fontWeight,
          };
        }
        """;

    /// <summary>The tab of a scope.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="scope">The scope text, for example <c>profile</c>.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Tab(IPage page, string scope) => page.Locator(Invariant($".ni-tab[data-scope='{scope}']"));

    /// <summary>The choice list of a row.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="key">The setting key.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Choice(IPage page, string key) => SettingsJourneys.Row(page, key).Locator("select");

    /// <summary>Opens every group with the Expand all tool and waits until none is closed.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>A task.</returns>
    private static async Task _ExpandAllAsync(IPage page)
    {
        await page.Locator(".ni-settings-bar button[aria-label='Expand all']").ClickAsync();
        await Assertions.Expect(page.Locator(".ni-settings-group-head[aria-expanded='false']")).ToHaveCountAsync(0);
    }

    /// <summary>Reads the one-column findings of the shown tab with every group open.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="sample">The sample.</param>
    /// <param name="tab">The scope text of the tab.</param>
    /// <param name="where">The viewport and scale, named in each finding.</param>
    /// <param name="scale">The scale the window must show, for example <c>200%</c> (the root font size the script
    /// writes).</param>
    /// <param name="findings">Collects the findings.</param>
    /// <returns>The rows read.</returns>
    private static async Task<int> _OneColumnAsync(IPage page, ISampleRun sample, string tab, string where,
        string scale, List<string> findings)
    {
        await SettingsJourneys.OpenAsync(page, sample, tab);
        await Assertions.Expect(Shells.Html(page)).ToHaveAttributeAsync("style", new Regex(@"font-size:\s*" + Regex.Escape(scale)));
        await _ExpandAllAsync(page);
        JsonElement read = await page.EvaluateAsync<JsonElement>(_OneColumnFindings, _FormWidthRem);
        foreach (JsonElement finding in read.GetProperty("findings").EnumerateArray())
        {
            findings.Add(Invariant($"{where} {tab}: {finding.GetString()}"));
        }

        return read.GetProperty("rows").GetInt32();
    }

    #endregion

    #region Appearance first

    /// <summary>On a fresh settings folder at 390 × 844 Settings opens from the drawer on the Profile tab, the first
    /// tab, with the
    /// Appearance group first and open and theme, UI scale, and language as named choice lists in view; after the
    /// language is Deutsch
    /// the theme choices read in German; the address <c>settings</c> without a tab opens the same.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-APPEARANCE-FIRST")]
    public async Task OpensOnProfileWithAppearanceOpenAndNamedChoices()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(390, 844);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // Settings from the drawer: the first tab is Profile and selected, the first group Appearance and open.
        await Shells.OpenFromRailAsync(Page, "settings");
        ILocator firstTab = Page.Locator(".ni-tab").First;
        await Assertions.Expect(firstTab).ToHaveAttributeAsync("data-scope", "profile");
        await Assertions.Expect(firstTab).ToHaveAttributeAsync("aria-selected", "true");
        ILocator firstGroup = Page.Locator(".ni-settings-group").First;
        await Assertions.Expect(firstGroup).ToHaveAttributeAsync("data-group", "appearance");
        await Assertions.Expect(firstGroup.Locator(".ni-settings-group-head")).ToHaveAttributeAsync("aria-expanded", "true");

        // Theme, UI scale, and Language are choice lists, wholly in view without scrolling or searching.
        foreach (string key in (string[])["ui.theme", "ui.scale", "ui.language"])
        {
            await Assertions.Expect(_Choice(Page, key)).ToBeInViewportAsync(new() { Ratio = 1 });
        }

        string search = await Page.Locator("[data-test=settings-search]").InputValueAsync();
        double scrolled = await Page.Locator(".ni-settings-scroll").EvaluateAsync<double>("(e) => e.scrollTop");
        string[] themes = [.. await _Choice(Page, "ui.theme").Locator("option").AllInnerTextsAsync()];
        string[] scales = [.. await _Choice(Page, "ui.scale").Locator("option").AllInnerTextsAsync()];
        string[] languages = [.. await _Choice(Page, "ui.language").Locator("option").AllInnerTextsAsync()];

        // Deutsch from the language list: after Apply the theme choices read in German.
        _ = await _Choice(Page, "ui.language").SelectOptionAsync(new SelectOptionValue { Label = "Deutsch" });
        await Page.Locator("[data-test=apply]").ClickAsync();
        await Assertions.Expect(_Choice(Page, "ui.theme").Locator("option")).ToHaveTextAsync(["Dunkel", "Hell"]);

        // The address without a tab opens the same.
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings").AbsoluteUri);
        await Assertions.Expect(_Tab(Page, "profile")).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(Page.Locator(".ni-tab").First).ToHaveAttributeAsync("data-scope", "profile");
        await Assertions.Expect(Page.Locator(".ni-settings-group").First.Locator(".ni-settings-group-head"))
            .ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(Page.Locator(".ni-settings-group").First).ToHaveAttributeAsync("data-group", "appearance");

        await Assert.That(search).IsEqualTo(string.Empty);
        await Assert.That(scrolled).IsEqualTo(0d);
        await Assert.That(themes).IsEquivalentTo(["Dark", "Light"], CollectionOrdering.Matching);
        await Assert.That(scales).IsEquivalentTo(_Scales, CollectionOrdering.Matching);
        await Assert.That(languages).IsEquivalentTo(["English", "Deutsch"], CollectionOrdering.Matching);
    }

    #endregion

    #region One column

    /// <summary>At 1920 × 1080, 1280 × 800, and 390 × 844, and at 1920 × 1080 with UI scale 200 %, the Profile and the
    /// Application tab
    /// with every group open show every row at one left edge, below the row before it, at most 40 rem wide, with its
    /// value control
    /// within 40 rem of the row's start.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-ONE-COLUMN")]
    public async Task EveryRowStacksInOneColumnOfAtMostFortyRem()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        List<string> findings = [];
        List<int> counts = [];
        foreach ((int width, int height) in ((int, int)[])[(1920, 1080), (1280, 800), (390, 844)])
        {
            await Page.SetViewportSizeAsync(width, height);
            foreach (string tab in (string[])["profile", "application"])
            {
                counts.Add(await _OneColumnAsync(Page, sample, tab, Invariant($"{width}x{height}"), "100%", findings));
            }
        }

        // UI scale 200 %: the window shows it at 1920 px, the rem doubles, and the bound follows it.
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":200}");
        await Page.SetViewportSizeAsync(1920, 1080);
        foreach (string tab in (string[])["profile", "application"])
        {
            counts.Add(await _OneColumnAsync(Page, sample, tab, "1920x1080 at 200 %", "200%", findings));
        }

        await Assert.That(findings).IsEmpty().Because(string.Join(Environment.NewLine, findings));
        await Assert.That(counts.Min()).IsGreaterThan(1);
    }

    #endregion

    #region Group look

    /// <summary>At 1920 × 1080 and 390 × 844, in dark and in light, the first two groups of the Application tab (the
    /// first open, the
    /// second closed) are at least 8 px apart, each has a border or a background that differs from the page behind it,
    /// and each head
    /// differs from a setting row in background or font weight.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-GROUP-LOOK")]
    public async Task GroupsStandApartAndHeadsDifferFromRows()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        List<string> findings = [];
        foreach (string theme in (string[])["dark", "light"])
        {
            _ = await Shells.RunAsync(sample, "ui.theme.set", Invariant($"{{\"value\":\"{theme}\"}}"));
            foreach ((int width, int height) in ((int, int)[])[(1920, 1080), (390, 844)])
            {
                await Page.SetViewportSizeAsync(width, height);
                await SettingsJourneys.OpenAsync(Page, sample);
                await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", theme);
                ILocator firstHead = Page.Locator(".ni-settings-group").First.Locator(".ni-settings-group-head");
                if (await firstHead.GetAttributeAsync("aria-expanded") != "true")
                {
                    await firstHead.ClickAsync();
                    await Assertions.Expect(firstHead).ToHaveAttributeAsync("aria-expanded", "true");
                }

                JsonElement look = await Page.EvaluateAsync<JsonElement>(_GroupLook);
                findings.AddRange(_GroupFindings(look, Invariant($"{theme} {width}x{height}")));
            }
        }

        await Assert.That(findings).IsEmpty().Because(string.Join(Environment.NewLine, findings));
    }

    /// <summary>The findings of one read of <see cref="_GroupLook"/>.</summary>
    /// <param name="look">The read.</param>
    /// <param name="where">The theme and viewport, named in each finding.</param>
    /// <returns>One finding per broken rule.</returns>
    private static List<string> _GroupFindings(JsonElement look, string where)
    {
        List<string> findings = [];
        double gap = look.GetProperty("gap").GetDouble();
        if (gap < _MinGroupGap)
        {
            findings.Add(Invariant($"{where}: {gap} px between the groups"));
        }

        if (look.GetProperty("open").GetString() != "true" || look.GetProperty("closed").GetString() != "false")
        {
            findings.Add(Invariant($"{where}: the first group is not open or the second not closed"));
        }

        string row = look.GetProperty("row").GetString() ?? string.Empty;
        string rowWeight = look.GetProperty("rowWeight").GetString() ?? string.Empty;
        foreach (string name in (string[])["first", "second"])
        {
            JsonElement group = look.GetProperty(name);
            string border = group.GetProperty("border").GetString() ?? string.Empty;
            string background = group.GetProperty("background").GetString() ?? string.Empty;
            string page = group.GetProperty("page").GetString() ?? string.Empty;
            if ((border.Length == 0 || border == page) && background == page)
            {
                findings.Add(Invariant($"{where} {name} group: neither its border nor its background ({background}) differs from the page ({page})"));
            }

            string head = group.GetProperty("head").GetString() ?? string.Empty;
            string headWeight = group.GetProperty("headWeight").GetString() ?? string.Empty;
            if (head == row && headWeight == rowWeight)
            {
                findings.Add(Invariant($"{where} {name} group: the head looks like a row ({head}, weight {headWeight})"));
            }
        }

        return findings;
    }

    #endregion

    #region Open groups and the fallback tab

    /// <summary>Without a search only the Appearance group of the Profile tab starts open (Dashboard closed, every
    /// group of the
    /// Application tab closed); the person's click closes Appearance; a shown instance tab that ends falls back to
    /// Profile.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OnlyAppearanceStartsOpenAndAnEndedTabFallsBackToProfile()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 800);
        await SettingsJourneys.OpenAsync(Page, sample, "profile");
        ILocator appearance = Page.Locator(".ni-settings-group[data-group='appearance'] .ni-settings-group-head");
        ILocator dashboard = Page.Locator(".ni-settings-group[data-group='dashboard'] .ni-settings-group-head");
        await Assertions.Expect(appearance).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(dashboard).ToHaveAttributeAsync("aria-expanded", "false");

        // The person's choice wins over the default.
        await appearance.ClickAsync();
        await Assertions.Expect(appearance).ToHaveAttributeAsync("aria-expanded", "false");

        // The Application tab has no group that starts open.
        await SettingsJourneys.TabAsync(Page, "application");
        int applicationGroups = await Page.Locator(".ni-settings-group").CountAsync();
        int applicationOpen = await Page.Locator(".ni-settings-group-head[aria-expanded='true']").CountAsync();

        // The shown tab of counter 2 ends: the page shows Profile, the first tab.
        await SettingsJourneys.TabAsync(Page, "counter:2");
        _ = await Shells.RunAsync(sample, "sample.instance.end", "{\"instance\":\"2\"}");
        await Assertions.Expect(_Tab(Page, "counter:2")).ToHaveCountAsync(0);
        await Assertions.Expect(_Tab(Page, "profile")).ToHaveAttributeAsync("aria-selected", "true");

        await Assert.That(applicationGroups).IsGreaterThan(1);
        await Assert.That(applicationOpen).IsEqualTo(0);
    }

    #endregion
}
