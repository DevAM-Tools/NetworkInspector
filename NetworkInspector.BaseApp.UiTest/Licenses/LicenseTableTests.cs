// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using LicenseEntry = NetworkInspector.Licensing.LicenseEntry;
using LicenseEntryKind = NetworkInspector.Licensing.LicenseEntryKind;
using LicenseInventory = NetworkInspector.Licensing.LicenseInventory;

namespace NetworkInspector.BaseApp.UiTest.Licenses;

/// <summary>The components on About and in the license popup: a table with one heading row and columns of one width for
/// all entries
/// where the columns fit, a card per entry with the name in full as its title below that; opening in place to required
/// by and the
/// text; the hash once; odd or absent values that stay readable; and an opened text as one box around its paragraphs at
/// the page's
/// text size.</summary>
/// <remarks>Host effect: Contained (the sample in the test process, headless Edge). Hooks:
/// <see cref="LicenseHooks"/>.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class LicenseTableTests : JourneyTest
{
    #region Expected texts and measures

    /// <summary>The longest name the inventory admits (256 characters, without spaces).</summary>
    private static readonly string _LongName = new('w', 256);

    /// <summary>A holder longer than its column at every width that shows the table.</summary>
    private static readonly string _LongHolder = "Copyright (c) " + string.Join(" ", Enumerable.Repeat("The Long Holder Project Authors and Contributors", 4));

    /// <summary>A version with a pre-release and a build part.</summary>
    private const string _OddVersion = "0.0.0-alpha.1+build.5";

    /// <summary>The name the requirement names for the card form: a component of the sample's inventory.</summary>
    private const string _WebView = "Avalonia.Controls.WebView";

    /// <summary>The column headings of the table in order.</summary>
    private static readonly string[] _Headings = ["Name", "Version", "License", "Copyright holder", "Link"];

    /// <summary>Allowed difference of a measured height, in CSS pixels (subpixel rounding).</summary>
    private const double _Tolerance = 0.5;

    /// <summary>Whether a shown element inside the entry holds exactly the text (its own leaf) and fits its box: the
    /// value shows in
    /// full, wrapped where needed. Argument: the expected text.</summary>
    private const string _ShownInFull = "(e, text) => [...e.querySelectorAll('*')].some(n => n.checkVisibility() && n.children.length === 0"
        + " && n.textContent.trim() === text && n.scrollWidth <= n.clientWidth + 1)";

    /// <summary>Whether the element shows its whole text: nothing cut sideways or below.</summary>
    private const string _WholeScript = "e => e.scrollWidth <= e.clientWidth + 1 && e.scrollHeight <= e.clientHeight + 1";

    /// <summary>For each column (name, version, license, holder, link) the left edges of its heading and of its value
    /// in every shown
    /// entry line must be equal (0.5 px): one finding per column that differs or has no shown heading. Element: the
    /// list's
    /// container.</summary>
    private const string _ColumnEdgesScript = """
        (scope) => {
          const findings = [];
          for (const field of ['name', 'version', 'license', 'holder', 'link']) {
            const cells = [...scope.querySelectorAll('[data-test=license-entry] > [role=row] > [data-field=' + field + ']')]
              .filter(e => e.checkVisibility());
            const lefts = cells.map(e => e.getBoundingClientRect().left);
            const head = scope.querySelector('[data-test=license-headrow] [data-column=' + field + ']');
            if (!head || !head.checkVisibility()) { findings.push(field + ': no heading'); continue; }
            lefts.push(head.getBoundingClientRect().left);
            const spread = Math.max(...lefts) - Math.min(...lefts);
            if (cells.length < 2 || spread > 0.5) {
              findings.push(field + ': ' + cells.length + ' values, left edges ' + Math.min(...lefts).toFixed(1) + ' to ' + Math.max(...lefts).toFixed(1));
            }
          }
          return findings;
        }
        """;

    /// <summary>Checks every shown closed entry as a card: version, license, holder, and link stand below the name in
    /// at most two more
    /// lines, and the card is no taller than its name line plus two list rows. One finding per entry that fails.
    /// Element: the list's
    /// container; argument: the height of one list row in CSS pixels.</summary>
    private const string _CardsScript = """
        (scope, row) => [...scope.querySelectorAll('[data-test=license-entry]')].filter(e => e.checkVisibility()).flatMap(e => {
          const line = e.querySelector(':scope > [role=row]');
          const name = line.querySelector('[data-field=name]').getBoundingClientRect();
          const findings = [];
          const middles = [];
          for (const field of ['version', 'license', 'holder', 'link']) {
            const cell = line.querySelector('[data-field=' + field + ']');
            if (!cell || !cell.checkVisibility()) { findings.push(e.dataset.license + ': no ' + field); continue; }
            const box = cell.getBoundingClientRect();
            if (box.top < name.bottom - 0.5) { findings.push(e.dataset.license + ': ' + field + ' beside the name'); }
            middles.push(box.top + box.height / 2);
          }
          middles.sort((a, b) => a - b);
          const lines = middles.filter((m, i) => i === 0 || m - middles[i - 1] > 2).length;
          if (lines > 2) { findings.push(e.dataset.license + ': ' + lines + ' lines below the name'); }
          const height = e.getBoundingClientRect().height;
          if (height > Math.max(name.height, row) + 2 * row + 1) { findings.push(e.dataset.license + ': ' + height.toFixed(1) + ' px high'); }
          return findings;
        })
        """;

    #endregion

    #region Table

    [Test, Property("Card", "TEST-LICENSE-PAGE-TABLE")]
    public async Task HeadingsEqualColumnEdgesAndCutHolderTooltip()
    {
        LicenseEntry longHolder = new(LicenseEntryKind.Component, "Long.Holder", "1.0.0", "MIT", _LongHolder, "MIT License text.",
            "https://example.org/holder", null);
        await using UiSample sample = await UiSample.StartAsync(builder =>
            builder.Core.ApplicationInventory = () => LicenseHooks.Stream(LicenseHooks.SampleInventoryWith(
                longHolder)));
        JsonElement avaloniaRead = (await LicenseHooks.ReadEntriesAsync(sample)).First(static entry =>
            entry.GetProperty("name").GetString() == "Avalonia" && entry.GetProperty("license").GetString() == "MIT");
        string requiredBy = avaloniaRead.TryGetProperty("requiredBy", out JsonElement read) && read.ValueKind == JsonValueKind
            .String
            ? read.GetString()! // a value of kind String never reads as null
            : LicenseHooks.None;
        List<string> findings = [];

        // The popup at the notebook size shows the same table.
        await Page.SetViewportSizeAsync(1440, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator popupList = Page.Locator("[data-test=license-popup] [data-test=license-list]");
        await Assertions.Expect(popupList.Locator("[data-test=license-headrow]")).ToBeVisibleAsync();
        findings.AddRange(await _TableFindingsAsync(popupList, "popup @ 1440×900"));
        await Page.Locator("[data-test=license-accept]").ClickAsync();

        foreach ((int width, int height) in new[] { (1440, 900), (1920, 1080) })
        {
            await Page.SetViewportSizeAsync(width, height);
            await Pages.BasePages.ShowAsync(sample, Page, "about");
            string at = Invariant($" @ {width}×{height}");
            ILocator part = LicenseHooks.Part(Page);
            await Assertions.Expect(LicenseHooks.Entries(part).First).ToBeAttachedAsync();
            findings.AddRange(await _TableFindingsAsync(part, "About" + at));

            // The hash: sha256 once on the page, before the short hash.
            string about = await Page.Locator("[data-test=about-page]").InnerTextAsync();
            if (Regex.Count(about, "sha256") != 1 || !Regex.IsMatch(about, "sha256 [0-9a-f]{4}…[0-9a-f]{4}"))
            {
                findings.Add(Invariant($"hash: {Regex.Count(about, "sha256")} × sha256{at}"));
            }

            // A long holder is cut with an ellipsis; its tooltip shows it in full.
            ILocator holder = LicenseHooks.Entry(part, "Long.Holder").First.Locator("[data-field=holder]");
            bool cut = await holder.EvaluateAsync<bool>("e => e.scrollWidth > e.clientWidth && getComputedStyle(e).textOverflow === 'ellipsis'");
            await holder.HoverAsync();
            await Assertions.Expect(Page.Locator("#ni-tip")).ToHaveTextAsync(_LongHolder);
            await Page.Mouse.MoveAsync(1, 1);
            if (!cut)
            {
                findings.Add("long holder not cut with an ellipsis" + at);
            }

            // Opened: Avalonia shows what requires it and its MIT text wrapped to the width.
            ILocator avalonia = LicenseHooks.AvaloniaMit(Page, LicenseHooks.Group(part, "components"));
            await LicenseHooks.OpenAsync(avalonia);
            string requiredByShown = (await avalonia.Locator("[data-field=requiredBy]").InnerTextAsync()).Trim();
            string opened = await avalonia.InnerTextAsync();
            ILocator text = avalonia.Locator("[data-field=text]");
            string textShown = await text.InnerTextAsync();
            bool textFits = await text.EvaluateAsync<bool>("e => e.scrollWidth <= e.clientWidth + 1 && getComputedStyle(e).whiteSpace === 'pre-wrap'");
            if (requiredByShown != requiredBy || !opened.Contains("Required by", StringComparison.Ordinal)
                || !textShown.Contains("MIT License", StringComparison.Ordinal) || !textFits)
            {
                findings.Add(Invariant($"Avalonia opened: required by '{requiredByShown}', text fits {textFits}{at}"));
            }

            if (!await Page.EvaluateAsync<bool>(LicenseHooks.PageFitsScript))
            {
                findings.Add("page scrolls sideways" + at);
            }

            await LicenseHooks.CloseAsync(avalonia);
        }

        await Assert.That(findings).IsEmpty();
    }

    /// <summary>The table findings of one list: the headings in order above the entries, and equal left edges per
    /// column.</summary>
    /// <param name="scope">The list's container.</param>
    /// <param name="where">The place and size, for the findings.</param>
    /// <returns>The findings; empty when the list is a table.</returns>
    private static async Task<IReadOnlyList<string>> _TableFindingsAsync(ILocator scope, string where)
    {
        List<string> findings = [];
        string[] headings = await scope.Locator("[data-test=license-headrow] [role=columnheader]").EvaluateAllAsync<string[]>(
            "all => all.map(h => h.innerText.trim()).filter(t => t.length > 0)");
        bool above = await scope.EvaluateAsync<bool>("s => { const h = s.querySelector('[data-test=license-headrow]');"
            + " const e = s.querySelector('[data-test=license-entry]');"
            + " return !!h && !!e && h.getBoundingClientRect().bottom <= e.getBoundingClientRect().top + 0.5; }");
        if (!headings.SequenceEqual(_Headings) || !above)
        {
            findings.Add(where + ": headings [" + string.Join(", ", headings) + "], above the entries " + above);
        }

        findings.AddRange((await scope.EvaluateAsync<string[]>(_ColumnEdgesScript)).Select(finding => where + ": "
            + finding));
        return findings;
    }

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-LICENSE-LIST-CARD")]
    public async Task FullNameCardTitlesOnPhones()
    {
        await using UiSample sample = await UiSample.StartAsync();
        List<string> findings = [];
        await Page.SetViewportSizeAsync(390, 844);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);

        // In the popup, then on About after acceptance; each at both phone sizes.
        foreach (bool popup in new[] { true, false })
        {
            if (!popup)
            {
                await Page.Locator("[data-test=license-accept]").ClickAsync();
                await Assertions.Expect(Page.Locator("[data-test=license-popup]")).ToHaveCountAsync(0);
            }

            foreach ((int width, int height) in new[] { (390, 844), (320, 568) })
            {
                await Page.SetViewportSizeAsync(width, height);
                ILocator scope = popup
                    ? Page.Locator("[data-test=license-popup] [data-test=license-list]")
                    : LicenseHooks.Part(Page);
                if (!popup)
                {
                    await Pages.BasePages.ShowAsync(sample, Page, "about");
                }

                string at = Invariant($" {(popup ? "popup" : "About")} @ {width}×{height}");
                await Assertions.Expect(LicenseHooks.Entries(scope).First).ToBeAttachedAsync();
                double rowHeight = await Page.EvaluateAsync<double>(LicenseHooks.ListRowHeightScript);

                // Avalonia.Controls.WebView: the name in full as the card's title.
                ILocator name = LicenseHooks.Entry(scope, _WebView).First.Locator("[data-field=name]");
                string shownName = (await name.InnerTextAsync()).Trim();
                bool whole = await name.EvaluateAsync<bool>(_WholeScript);
                if (shownName != _WebView || !whole)
                {
                    findings.Add(Invariant($"{_WebView}: shows '{shownName}', whole {whole}{at}"));
                }

                // Every card: the other values named below the name in at most two more lines, no card taller.
                findings.AddRange((await scope.EvaluateAsync<string[]>(_CardsScript, rowHeight)).Select(finding =>
                    finding + at));

                // The headings take no row of their own in the card form, and the page does not scroll sideways.
                double headHeight = await scope.Locator("[data-test=license-headrow]").EvaluateAsync<double>("e => e.getBoundingClientRect().height");
                if (headHeight > 1 + _Tolerance)
                {
                    findings.Add(Invariant($"heading row {headHeight} px high{at}"));
                }

                if (!await Page.EvaluateAsync<bool>(LicenseHooks.PageFitsScript))
                {
                    findings.Add("page scrolls sideways" + at);
                }
            }
        }

        await Assert.That(findings).IsEmpty();
    }

    #endregion

    #region Odd values

    [Test, Property("Card", "TEST-LICENSE-PAGE-ODD-VALUES")]
    public async Task AbsentLongOddAndHardWrappedValuesStayReadable()
    {
        LicenseInventory inventory = _OddInventory();
        await using UiSample sample = await UiSample.StartAsync(builder => builder.Core.ApplicationInventory = () =>
            LicenseHooks.Stream(inventory));
        await sample.AcceptLicensesAsync();
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        List<string> findings = [];
        foreach ((int width, int height) in new[] { (320, 568), (1920, 1080) })
        {
            await Page.SetViewportSizeAsync(width, height);
            await Pages.BasePages.ShowAsync(sample, Page, "about");
            string at = Invariant($" @ {width}×{height}");
            ILocator part = LicenseHooks.Part(Page);
            await Assertions.Expect(LicenseHooks.Entries(part).First).ToBeAttachedAsync();

            // Closed: at the phone floor the long name stands in full as the card's title; at full width it is cut in
            // its column
            // and complete in its tooltip.
            ILocator longEntry = _Entry(part, _LongName);
            ILocator longName = longEntry.Locator("[data-field=name]").First;
            if (width < 744)
            {
                bool whole = await longName.EvaluateAsync<bool>(_WholeScript);
                string shown = (await longName.InnerTextAsync()).Trim();
                if (!whole || shown != _LongName)
                {
                    findings.Add(Invariant($"long name: whole {whole}, {shown.Length} characters shown{at}"));
                }
            }
            else
            {
                bool cut = await longName.EvaluateAsync<bool>("e => e.scrollWidth > e.clientWidth");
                await longName.HoverAsync();
                await Assertions.Expect(Page.Locator("#ni-tip")).ToHaveTextAsync(_LongName);
                await Page.Mouse.MoveAsync(1, 1);
                if (!cut)
                {
                    findings.Add("long name not cut" + at);
                }
            }

            // Opened: absent values show the dash.
            ILocator absent = _Entry(part, "Odd.Absent");
            await LicenseHooks.OpenAsync(absent);
            string link = (await absent.Locator("[data-field=link]").InnerTextAsync()).Trim();
            string requiredBy = (await absent.Locator("[data-field=requiredBy]").InnerTextAsync()).Trim();
            if (link != LicenseHooks.None || requiredBy != LicenseHooks.None)
            {
                findings.Add("absent: link=" + link + " requiredBy=" + requiredBy + at);
            }

            // Opened: the odd version shows in full; the long name wraps inside its box.
            ILocator version = _Entry(part, "Odd.Version");
            await LicenseHooks.OpenAsync(version);
            bool versionInFull = await version.EvaluateAsync<bool>(_ShownInFull, _OddVersion);
            await LicenseHooks.OpenAsync(longEntry);
            bool nameWraps = await longEntry.EvaluateAsync<bool>(_ShownInFull, _LongName);
            if (!versionInFull || !nameWraps)
            {
                findings.Add(Invariant($"in full: version {versionInFull}, long name {nameWraps}{at}"));
            }

            // Opened: the hard-wrapped text shows as two paragraphs, none with a line break inside.
            ILocator wrapped = _Entry(part, "Odd.Wrapped");
            await LicenseHooks.OpenAsync(wrapped);
            string[] paragraphs = await wrapped.Locator("[data-field=text] p").EvaluateAllAsync<string[]>("all => all.map(p => p.textContent)");
            if (paragraphs.Length != 2 || paragraphs.Any(static paragraph => paragraph.Contains('\n', StringComparison
                .Ordinal)))
            {
                findings.Add(Invariant($"text: {paragraphs.Length} paragraphs [{string.Join(" | ", paragraphs)}]{at}"));
            }

            // The page never scrolls sideways, also with the entries open.
            if (!await Page.EvaluateAsync<bool>(LicenseHooks.PageFitsScript))
            {
                findings.Add("page scrolls sideways" + at);
            }

            foreach (ILocator open in new[] { absent, version, longEntry, wrapped })
            {
                await LicenseHooks.CloseAsync(open);
            }
        }

        await Assert.That(findings).IsEmpty();
    }

    #endregion

    #region Text box

    /// <summary>Measures an opened text on About: how many elements of the text (the container and its paragraphs) have
    /// the
    /// <c>--panel2</c> background (resolved on a probe, so a theme value change keeps the test valid), whether the
    /// container is one
    /// of them, how many paragraphs have a transparent background, the paragraph count, the computed font size of the
    /// first
    /// paragraph, and that of the first <c>.ni-row</c> value of the page, in CSS pixels. Argument: the
    /// <c>[data-field=text]</c>
    /// element. Sync: Styles/pages.css (<c>.ni-license-text</c>).</summary>
    private const string _TextBoxScript = """
        (text) => {
          const probe = document.createElement('div');
          probe.style.backgroundColor = 'var(--panel2)';
          document.body.append(probe);
          const panel = getComputedStyle(probe).backgroundColor;
          probe.remove();
          const paragraphs = [...text.querySelectorAll('p')];
          const boxed = [text, ...text.querySelectorAll('*')].filter(e => getComputedStyle(e).backgroundColor === panel);
          const transparent = paragraphs.filter(p => getComputedStyle(p).backgroundColor === 'rgba(0, 0, 0, 0)').length;
          const row = document.querySelector('[data-test=about-rows] .ni-row dd');
          return [boxed.length, boxed.includes(text) ? 1 : 0, transparent, paragraphs.length,
            parseFloat(getComputedStyle(paragraphs[0]).fontSize), parseFloat(getComputedStyle(row).fontSize)];
        }
        """;

    /// <summary>An opened license text on About is one box around all its paragraphs, and its paragraphs have the text
    /// size of the
    /// page: the facts of the About rows and the text read at one size.</summary>
    [Test]
    public async Task OpenedTextIsOneBoxAtPageTextSize()
    {
        LicenseInventory inventory = _OddInventory();
        await using UiSample sample = await UiSample.StartAsync(builder => builder.Core.ApplicationInventory = () =>
            LicenseHooks.Stream(inventory));
        await sample.AcceptLicensesAsync();
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Pages.BasePages.ShowAsync(sample, Page, "about");
        ILocator part = LicenseHooks.Part(Page);
        await Assertions.Expect(LicenseHooks.Entries(part).First).ToBeAttachedAsync();

        ILocator wrapped = _Entry(part, "Odd.Wrapped");
        await LicenseHooks.OpenAsync(wrapped);
        double[] measured = await wrapped.Locator("[data-field=text]").EvaluateAsync<double[]>(_TextBoxScript);

        string found = Invariant($"boxes {measured[0]}, container boxed {measured[1]}, transparent {measured[2]} of {measured[3]} paragraphs,")
            + Invariant($" paragraph {measured[4]} px, row {measured[5]} px");
        string expected = Invariant($"boxes 1, container boxed 1, transparent 2 of 2 paragraphs, paragraph {measured[5]} px, row {measured[5]} px");
        await Assert.That(found).IsEqualTo(expected);
    }

    #endregion

    #region Inventories

    /// <summary>The line of one component entry by its name.</summary>
    /// <param name="part">The About part.</param>
    /// <param name="name">The entry name.</param>
    /// <returns>The entry locator.</returns>
    private static ILocator _Entry(ILocator part, string name) => LicenseHooks.Entry(LicenseHooks.Group(part, "components"), name)
        .First;

    /// <summary>The sample's own application entry plus the four odd component entries of the card: absent link and
    /// required-by, the
    /// longest admitted name without spaces, a pre-release version with build part, and a text hard-wrapped every 40
    /// characters in
    /// two paragraphs.</summary>
    /// <returns>The inventory.</returns>
    /// <exception cref="InvalidOperationException">The sample carries no readable inventory.</exception>
    private static LicenseInventory _OddInventory()
    {
        LicenseEntry application = LicenseHooks.SampleApplicationEntry();
        string wrapped = _HardWrapped("Permission is hereby granted, free of charge, to any person obtaining a copy of this software and"
            + " associated documentation files, to deal in the software without restriction.")
            + "\n\n"
            + _HardWrapped("The above copyright notice and this permission notice shall be included in all copies or substantial"
            + " portions of the software.");
        return new LicenseInventory([
            application,
            new LicenseEntry(LicenseEntryKind.Component, "Odd.Absent", "1.0.0", "MIT", "Copyright (c) Odd", "MIT License text.", null, null),
            new LicenseEntry(LicenseEntryKind.Component, _LongName, "1.0.0", "MIT", "Copyright (c) Long", "MIT License text.",
                "https://example.org/long", "Odd.Absent"),
            new LicenseEntry(LicenseEntryKind.Component, "Odd.Version", _OddVersion, "MIT", "Copyright (c) Version", "MIT License text.",
                "https://example.org/version", "Odd.Absent"),
            new LicenseEntry(LicenseEntryKind.Component, "Odd.Wrapped", "1.0.0", "MIT", "Copyright (c) Wrapped", wrapped,
                "https://example.org/wrapped", "Odd.Absent"),
        ]);
    }

    /// <summary>Breaks a sentence into lines of at most 40 characters at spaces, as plain-text license files are
    /// written.</summary>
    /// <param name="text">The sentence.</param>
    /// <returns>The lines joined by line feeds.</returns>
    private static string _HardWrapped(string text)
    {
        StringBuilder lines = new(text.Length + 16);
        int lineLength = 0;
        foreach (string word in text.Split(' '))
        {
            if (lineLength > 0 && lineLength + 1 + word.Length > 40)
            {
                _ = lines.Append('\n');
                lineLength = 0;
            }
            else if (lineLength > 0)
            {
                _ = lines.Append(' ');
                lineLength++;
            }

            _ = lines.Append(word);
            lineLength += word.Length;
        }

        return lines.ToString();
    }

    #endregion
}
