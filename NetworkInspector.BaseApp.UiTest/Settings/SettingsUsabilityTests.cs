// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using BaseApplicationBuilder = NetworkInspector.BaseApp.BaseApplicationBuilder;
using InstanceFace = NetworkInspector.BaseApp.Core.Commands.InstanceFace;
using LocalText = NetworkInspector.BaseApp.Core.Texts.LocalText;
using Setting = NetworkInspector.Settings.Setting;
using SettingActivation = NetworkInspector.Settings.SettingActivation;
using SettingScopeId = NetworkInspector.BaseApp.Core.UserSettings.SettingScopeId;
using TargetInstanceId = NetworkInspector.BaseApp.Core.Commands.TargetInstanceId;

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>The usability of the Settings page: the Apply bar stays at the lower edge of the page at every width,
/// scale, and
/// language and never covers the focused setting; a row says before any edit when its change takes effect; a long value
/// and a long
/// path keep the page whole; a disabled Restore default and a disabled Cancel in a job's menu keep their look under the
/// pointer.</summary>
/// <remarks>
/// Host effect: Contained. Each test runs the sample in the test process and drives headless Edge. Sync: the hooks of
/// Components/Pages/Settings/SettingsPage.razor (data-test=apply-bar, apply, discard, edited-in-tab, activation;
/// ni-settings-scroll,
/// ni-settings-row with data-key, ni-settings-restore, the Expand all tool), of Components/Shell (ni-page-area, the
/// tooltip #ni-tip),
/// of the entry's menu on the Jobs page (Pages.ListPageJourneys), the agent test plugin's <c>test.job.make</c>, and the
/// texts of
/// BaseTexts named at each constant.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class SettingsUsabilityTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>The form width of a settings row in rem. Sync: <c>--form-width</c> of Styling/StyleValues.cs.</summary>
    private const int _FormWidthRem = 40;

    /// <summary>
    /// The mark of a row that takes effect after a restart, in English. Sync: <c>BaseTexts.ActivationRestart</c>.
    /// </summary>
    private const string _AfterRestart = "Takes effect after a restart";

    /// <summary>
    /// The mark of the counter's reset value on the tab of counter 1, in English.
    /// Sync: <c>BaseTexts.ActivationAfter</c> and
    /// <c>BaseTexts.ResetInstance</c>.</summary>
    private const string _AfterResetCounter1 = "Takes effect after Reset counter 1";

    /// <summary>The reason of a disabled Restore default, in English. Sync: <c>BaseTexts.AlreadyDefault</c>.</summary>
    private const string _AlreadyDefault = "The value is the default";

    /// <summary>The reason of a disabled Cancel of a job, in English. Sync: <c>BaseTexts.JobEnded</c>.</summary>
    private const string _JobEnded = "The job has ended";

    /// <summary>Half a pixel absorbs the rounding of fractional layout boxes.</summary>
    private const double _Slack = 0.5;

    /// <summary>The boxes of a setting row against the one-column rule: one finding per row wider than the form width.
    /// The rem is the
    /// root font size, so the bound follows the UI scale.</summary>
    private const string _WideRows = """
        (formWidthRem) => {
          const limit = formWidthRem * parseFloat(getComputedStyle(document.documentElement).fontSize) + 0.5;
          return [...document.querySelectorAll('.ni-settings-row[data-key]')]
            .filter((row) => row.checkVisibility() && row.getBoundingClientRect().width > limit)
            .map((row) => row.dataset.key + ': ' + row.getBoundingClientRect().width + ' px wide, more than ' + limit + ' px');
        }
        """;

    /// <summary>Whether the document, the page area, or the settings scroll part is wider than its box (a sideways
    /// scroll).</summary>
    private const string _SidewaysScroll = """
        () => {
          const findings = [];
          if (document.documentElement.scrollWidth > window.innerWidth) {
            findings.push('document ' + document.documentElement.scrollWidth + ' > ' + window.innerWidth);
          }
          for (const selector of ['.ni-page-area', '.ni-settings-scroll']) {
            const element = document.querySelector(selector);
            if (element && element.scrollWidth > element.clientWidth) {
              findings.push(selector + ' ' + element.scrollWidth + ' > ' + element.clientWidth);
            }
          }
          return findings;
        }
        """;

    /// <summary>Scrolls the settings scroll part and the page area to their ends, as a person's scroll to the end of
    /// the page does.</summary>
    private const string _ScrollToEnd = """
        () => {
          for (const selector of ['.ni-settings-scroll', '.ni-page-area']) {
            const element = document.querySelector(selector);
            element.scrollTop = element.scrollHeight;
          }
        }
        """;

    /// <summary>The look of a button: its color and its background color, separated by <c>|</c>.</summary>
    private const string _LookScript = "(e) => { const s = getComputedStyle(e); return s.color + '|' + s.backgroundColor; }";

    /// <summary>Whether an element has the keyboard focus and shows its focus ring (an outline wider than
    /// zero).</summary>
    private const string _FocusRingScript = """
        (e) => {
          const style = getComputedStyle(e);
          return document.activeElement === e && style.outlineStyle !== 'none' && parseFloat(style.outlineWidth) > 0;
        }
        """;

    /// <summary>Opens every group with the Expand all tool and waits until none is closed.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>A task.</returns>
    private static async Task _ExpandAllAsync(IPage page)
    {
        await page.Locator(".ni-settings-bar button[aria-label='Expand all']").ClickAsync();
        await Assertions.Expect(page.Locator(".ni-settings-group-head[aria-expanded='false']")).ToHaveCountAsync(0);
    }

    /// <summary>The box of an element in the window (CSS px), or a box of zero size at the origin when it is not
    /// shown.</summary>
    /// <param name="locator">The element.</param>
    /// <returns>The box.</returns>
    private static async Task<LocatorBoundingBoxResult> _BoxAsync(ILocator locator) =>
        await locator.BoundingBoxAsync()
        ?? new LocatorBoundingBoxResult();

    /// <summary>A finding when a box does not lie wholly inside the window.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="box">The box.</param>
    /// <param name="what">The name of the element in the finding.</param>
    /// <returns>The finding, or null.</returns>
    private static string? _OutsideWindow(IPage page, LocatorBoundingBoxResult box, string what)
    {
        PageViewportSizeResult window = page.ViewportSize!; // Non-null: every test sets the viewport first.
        bool inside = box.Width > 0 && box.Height > 0 && box.X >= -_Slack && box.Y >= -_Slack && box.X + box.Width
            <= window.Width + _Slack
            && box.Y + box.Height <= window.Height + _Slack;
        return inside
            ? null
            : Invariant($"{what} at ({box.X}, {box.Y}) size {box.Width} x {box.Height} is not inside the window {window.Width} x {window.Height}");
    }

    /// <summary>Changes the first shown setting with its control: a switch is pressed, a choice list takes another
    /// choice.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The first row holds neither a switch nor a choice list.</exception>
    private static async Task _ChangeFirstAsync(IPage page)
    {
        ILocator row = page.Locator(".ni-settings-row[data-key]").First;
        ILocator toggle = row.Locator(".ni-field-control [role=switch]");
        if (await toggle.CountAsync() > 0)
        {
            await toggle.ClickAsync();
            return;
        }

        ILocator choice = row.Locator(".ni-field-control select");
        if (await choice.CountAsync() > 0)
        {
            string current = await choice.InputValueAsync();
            string[] values = await choice.Locator("option").EvaluateAllAsync<string[]>("(options) => options.map((option) => option.value)");
            _ = await choice.SelectOptionAsync(values.First(value => value != current));
            return;
        }

        throw new InvalidOperationException("The first row holds neither a switch nor a choice list: " + await row.GetAttributeAsync("data-key"));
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

    /// <summary>The text of a row's activation mark, or null when the row shows none.</summary>
    /// <param name="row">The setting row.</param>
    /// <returns>The text or null.</returns>
    private static async Task<string?> _ActivationAsync(ILocator row)
    {
        ILocator mark = row.Locator("[data-test=activation]");
        return await mark.CountAsync() == 0
            ? null
            : await mark.InnerTextAsync();
    }

    /// <summary>Counts the entries of one command in the command log.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The command name.</param>
    /// <returns>The count.</returns>
    private static async Task<int> _LogCountAsync(UiSample sample, string name)
    {
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}"));
        return log.RootElement.GetProperty("entries").EnumerateArray().Count(entry => entry.GetProperty("name").GetString()
            == name);
    }

    #endregion

    #region Apply bar in view

    /// <summary>At 1280 × 720 and 390 × 844 the Application tab with every group open holds more settings than fit;
    /// after the first
    /// setting changed, Apply, Discard, and <c>1 edited in this tab</c> lie inside the window without a scroll, the bar
    /// keeps its place
    /// after a scroll to the end, and Tab to the last setting leaves that setting above the bar.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-APPLY-BAR-VISIBLE")]
    public async Task ApplyBarStaysInViewAndNeverCoversTheFocusedSetting()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        List<string> findings = [];
        List<bool> overflowing = [];
        foreach ((int width, int height) in ((int, int)[])[(1280, 720), (390, 844)])
        {
            string where = Invariant($"{width}x{height}");
            await Page.SetViewportSizeAsync(width, height);
            await SettingsJourneys.OpenAsync(Page, sample);
            await _ExpandAllAsync(Page);
            overflowing.Add(await Page.Locator(".ni-settings-scroll").EvaluateAsync<bool>("(e) => e.scrollHeight > window.innerHeight"));
            await _ChangeFirstAsync(Page);
            await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("1 edited in this tab");

            // Without a scroll: Apply, Discard, and the count lie inside the window.
            foreach (string hook in (string[])["apply", "discard", "edited-in-tab"])
            {
                if (_OutsideWindow(Page, await _BoxAsync(Page.Locator(Invariant($"[data-test={hook}]"))), Invariant(
                    $"{where} {hook}")) is { } finding)
                {
                    findings.Add(finding);
                }
            }

            // A scroll to the end of every scrolling box keeps the bar at its place.
            ILocator bar = Page.Locator("[data-test=apply-bar]");
            LocatorBoundingBoxResult before = await _BoxAsync(bar);
            await Page.EvaluateAsync(_ScrollToEnd);
            LocatorBoundingBoxResult after = await _BoxAsync(bar);
            if (Math.Abs(after.Y - before.Y) > _Slack)
            {
                findings.Add(Invariant($"{where}: the bar moved from {before.Y} to {after.Y} with the scroll"));
            }

            // Tab from the row before into the last setting: its name and its control lie above the bar and inside the
            // scroll part.
            ILocator rows = Page.Locator(".ni-settings-row[data-key]");
            int count = await rows.CountAsync();
            ILocator last = rows.Nth(count - 1);
            ILocator control = last.Locator(".ni-field-control");
            await rows.Nth(count - 2).Locator("button, select, input, [tabindex='0']").Last.FocusAsync();
            for (int press = 0; press < 6 && !await control.EvaluateAsync<bool>("(e) => e.contains(document.activeElement)"); press++)
            {
                await Page.Keyboard.PressAsync("Tab");
            }

            bool focused = await control.EvaluateAsync<bool>("(e) => e.contains(document.activeElement)");
            LocatorBoundingBoxResult label = await _BoxAsync(last.Locator(".ni-field-label"));
            LocatorBoundingBoxResult shown = await _BoxAsync(control);
            LocatorBoundingBoxResult scroll = await _BoxAsync(Page.Locator(".ni-settings-scroll"));
            LocatorBoundingBoxResult barNow = await _BoxAsync(bar);
            if (!focused || label.Y < scroll.Y - _Slack || shown.Y + shown.Height > barNow.Y + _Slack)
            {
                findings.Add(Invariant($"{where}: the last setting (focused {focused}) spans {label.Y} to {shown.Y + shown.Height}, ")
                    + Invariant($"the scroll part starts at {scroll.Y}, the bar at {barNow.Y}"));
            }

            await Page.Locator("[data-test=discard]").ClickAsync();
            await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("0 edited in this tab");
        }

        await Assert.That(overflowing).IsEquivalentTo([true, true], CollectionOrdering.Matching).Because("the tab must hold more settings than fit");
        await Assert.That(findings).IsEmpty().Because(string.Join(Environment.NewLine, findings));
    }

    /// <summary>At 320 × 568 with UI scale 200 % stored (shown capped) and at 1280 × 720 with 200 %, in English and in
    /// German, the bar
    /// lies inside the window, neither button is cut, and a setting row lies wholly between the tabs and the bar; in a
    /// window 300 px
    /// high the focused editor stays visible and above the bar.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-APPLY-BAR-SCALE")]
    public async Task ApplyBarFitsAtTwiceTheScaleInBothLanguagesAndAboveAKeyboard()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":200}");
        List<string> findings = [];
        foreach ((string language, string apply) in ((string, string)[])[("en", "Apply"), ("de", "Übernehmen")])
        {
            await SettingsJourneys.SetAndApplyAsync(sample, "profile", "ui.language", language);
            foreach ((int width, int height) in ((int, int)[])[(320, 568), (1280, 720)])
            {
                string where = Invariant($"{language} {width}x{height}");
                await Page.SetViewportSizeAsync(width, height);
                await SettingsJourneys.OpenAsync(Page, sample, "profile");
                await Assertions.Expect(Page.Locator("[data-test=apply]")).ToHaveTextAsync(apply);
                ILocator bar = Page.Locator("[data-test=apply-bar]");
                LocatorBoundingBoxResult barBox = await _BoxAsync(bar);
                if (_OutsideWindow(Page, barBox, where + " bar") is { } outside)
                {
                    findings.Add(outside);
                }

                // Neither button is cut: inside the window, its text within its box.
                foreach (string hook in (string[])["apply", "discard"])
                {
                    ILocator button = Page.Locator(Invariant($"[data-test={hook}]"));
                    if (_OutsideWindow(Page, await _BoxAsync(button), Invariant($"{where} {hook}")) is { } cut)
                    {
                        findings.Add(cut);
                    }

                    if (await button.EvaluateAsync<bool>("(e) => e.scrollWidth > e.clientWidth"))
                    {
                        findings.Add(Invariant($"{where} {hook}: its text is wider than the button"));
                    }
                }

                // A setting row in view lies wholly between the top of the scroll part and the bar.
                ILocator row = SettingsJourneys.Row(Page, "ui.theme");
                await row.ScrollIntoViewIfNeededAsync();
                LocatorBoundingBoxResult rowBox = await _BoxAsync(row);
                LocatorBoundingBoxResult scroll = await _BoxAsync(Page.Locator(".ni-settings-scroll"));
                barBox = await _BoxAsync(bar);
                if (rowBox.Y < scroll.Y - _Slack || rowBox.Y + rowBox.Height > barBox.Y + _Slack || barBox.Y + barBox
                    .Height > height + _Slack)
                {
                    findings.Add(Invariant($"{where}: the theme row spans {rowBox.Y} to {rowBox.Y + rowBox.Height}, the scroll part starts at ")
                        + Invariant($"{scroll.Y}, the bar spans {barBox.Y} to {barBox.Y + barBox.Height}"));
                }
            }

            // A phone with its keyboard open: 300 px high; the focused editor stays visible above the bar.
            await Page.SetViewportSizeAsync(320, 300);
            await SettingsJourneys.OpenAsync(Page, sample, "profile");
            ILocator editor = SettingsJourneys.Row(Page, "ui.theme").Locator("select");
            await editor.FocusAsync();
            LocatorBoundingBoxResult editorBox = await _BoxAsync(editor);
            LocatorBoundingBoxResult area = await _BoxAsync(Page.Locator(".ni-page-area"));
            LocatorBoundingBoxResult low = await _BoxAsync(Page.Locator("[data-test=apply-bar]"));
            bool overlapsBar = editorBox.Y + editorBox.Height > low.Y + _Slack && editorBox.Y < low.Y + low.Height
                - _Slack;
            if (editorBox.Y < area.Y - _Slack || editorBox.Y + editorBox.Height > area.Y + area.Height + _Slack
                || overlapsBar)
            {
                findings.Add(Invariant($"{language} 320x300: the focused editor spans {editorBox.Y} to {editorBox.Y + editorBox.Height}, the page ")
                    + Invariant($"area {area.Y} to {area.Y + area.Height}, the bar {low.Y} to {low.Y + low.Height}"));
            }
        }

        await Assert.That(findings).IsEmpty().Because(string.Join(Environment.NewLine, findings));
    }

    #endregion

    #region Activation on the row

    /// <summary>Before any edit, at 1280 × 900 and 390 × 844, the row of <c>plugins.paths</c> reads
    /// <c>Takes effect after a restart</c>,
    /// the reset value on the tab of counter 1 names <c>Reset counter 1</c>, the rows of theme, UI scale, and language
    /// carry no mark, and
    /// a mark lies whole inside its row and the window.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-ACTIVATION-SHOWN")]
    public async Task RowsSayWhenAChangeTakesEffectBeforeAnyEdit()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        List<string> findings = [];
        List<string> restart = [];
        List<string> reset = [];
        int immediateMarks = 0;
        foreach ((int width, int height) in ((int, int)[])[(1280, 900), (390, 844)])
        {
            string where = Invariant($"{width}x{height}");
            await Page.SetViewportSizeAsync(width, height);
            await SettingsJourneys.OpenAsync(Page, sample, "application", "plugins.paths");
            ILocator paths = SettingsJourneys.Row(Page, "plugins.paths");
            restart.Add(await _ActivationAsync(paths) ?? "no mark");
            findings.AddRange(await _MarkFindingsAsync(paths, where + " plugins.paths"));

            await SettingsJourneys.OpenAsync(Page, sample, "counter:1", "resetValue");
            ILocator counter = SettingsJourneys.Row(Page, "sample.counter.resetValue");
            reset.Add(await _ActivationAsync(counter) ?? "no mark");
            findings.AddRange(await _MarkFindingsAsync(counter, where + " sample.counter.resetValue"));

            await SettingsJourneys.OpenAsync(Page, sample, "profile");
            foreach (string key in (string[])["ui.theme", "ui.scale", "ui.language"])
            {
                await Assertions.Expect(SettingsJourneys.Row(Page, key)).ToBeVisibleAsync();
                immediateMarks += await SettingsJourneys.Row(Page, key).Locator("[data-test=activation]").CountAsync();
            }
        }

        await Assert.That(restart).IsEquivalentTo([_AfterRestart, _AfterRestart], CollectionOrdering.Matching);
        await Assert.That(reset).IsEquivalentTo([_AfterResetCounter1, _AfterResetCounter1], CollectionOrdering
            .Matching);
        await Assert.That(immediateMarks).IsEqualTo(0);
        await Assert.That(findings).IsEmpty().Because(string.Join(Environment.NewLine, findings));
    }

    /// <summary>The findings of a row's mark: shown, inside its row and the window, its text not cut.</summary>
    /// <param name="row">The setting row.</param>
    /// <param name="where">The viewport and key, named in each finding.</param>
    /// <returns>One finding per broken rule; none when the row has no mark (the text assertion names that).</returns>
    private async Task<List<string>> _MarkFindingsAsync(ILocator row, string where)
    {
        List<string> findings = [];
        ILocator mark = row.Locator("[data-test=activation]");
        if (await mark.CountAsync() == 0)
        {
            return findings;
        }

        LocatorBoundingBoxResult markBox = await _BoxAsync(mark);
        LocatorBoundingBoxResult rowBox = await _BoxAsync(row);
        if (_OutsideWindow(Page, markBox, where + " mark") is { } outside)
        {
            findings.Add(outside);
        }

        if (markBox.X < rowBox.X - _Slack || markBox.X + markBox.Width > rowBox.X + rowBox.Width + _Slack)
        {
            findings.Add(Invariant(
                $"{where}: the mark spans {markBox.X} to {markBox.X + markBox.Width}, the row {rowBox.X} to {rowBox.X + rowBox.Width}"));
        }

        if (await mark.EvaluateAsync<bool>("(e) => e.scrollWidth > e.clientWidth"))
        {
            findings.Add(where + ": the mark's text is cut");
        }

        return findings;
    }

    /// <summary>The target kind and scope kind of the test application's box: it declares no reset.</summary>
    private const string _BoxKind = "testbox";

    /// <summary>The owner of the test application's declarations.</summary>
    private const string _TestOwner = "Activation test application";

    /// <summary>Adds what a reset mark without a reset action needs: the box (target kind and scope kind <c>testbox</c>
    /// without a
    /// reset, <c>test.box.size</c> after a reset and <c>test.box.label</c> at once, the one instance <c>testbox:1</c>)
    /// and the
    /// application setting <c>test.app.later</c>, which takes effect after a reset.</summary>
    /// <param name="builder">The builder of the sample, after the sample's own configuration.</param>
    /// <exception cref="InvalidOperationException">The instance is refused when the core is composed; the start fails
    /// with it.</exception>
    private static void _AddWaitingSettings(BaseApplicationBuilder builder)
    {
        builder.Core.Commands.AddTargetKind(_BoxKind, LocalText.Fixed("Box"), _TestOwner);
        builder.Core.Settings.AddScopeKind(_BoxKind, _TestOwner);
        builder.Core.Settings.Add(new SettingScopeId(_BoxKind, null), _TestOwner, static registrar =>
        {
            registrar.RegisterGroup("box", "Box", "The settings of one box.");
            _ = registrar.RegisterSetting(Setting.I64("test.box.size", "Size", "box", 1, 1, 100, "The size; takes effect at the next reset.",
                SettingActivation.SessionReset));
            _ = registrar.RegisterSetting(Setting.String("test.box.label", "Label", "box", "Plain", "The label; takes effect at once."));
        });
        builder.Core.Settings.Add(SettingScopeId.Application, _TestOwner, static registrar =>
        {
            registrar.RegisterGroup("later", "Later", "Settings that wait for a reset.");
            _ = registrar.RegisterSetting(Setting.String("test.app.later", "Later", "later", "a", "Takes effect at the next reset.",
                SettingActivation.SessionReset));
        });
        builder.Core.Composed += static composition =>
        {
            if (!composition.Targets.TryAdd(new TargetInstanceId(_BoxKind, "1"), new InstanceFace("Box one", 2),
                out string? problem))
            {
                throw new InvalidOperationException(problem);
            }
        };
    }

    /// <summary>A value that waits for a reset where no reset action exists, on the tab of an instance whose kind
    /// declares no reset and
    /// on the Application tab, reads <c>Takes effect at the next reset</c>; a value of the same box that takes effect
    /// at once has no
    /// mark; in German the counter's mark reads <c>Wirkt nach: counter 1 zurücksetzen</c>.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ResetMarkWithoutAResetActionNamesTheNextReset()
    {
        await using UiSample sample = await UiSample.StartAsync(_AddWaitingSettings);
        await sample.AcceptLicensesAsync();
        await Page.SetViewportSizeAsync(1280, 900);

        await SettingsJourneys.OpenAsync(Page, sample, "testbox:1", "test.box");
        string? box = await _ActivationAsync(SettingsJourneys.Row(Page, "test.box.size"));
        string? label = await _ActivationAsync(SettingsJourneys.Row(Page, "test.box.label"));
        await SettingsJourneys.OpenAsync(Page, sample, "application", "test.app.later");
        string? application = await _ActivationAsync(SettingsJourneys.Row(Page, "test.app.later"));

        // The mark follows the window language.
        await SettingsJourneys.SetAndApplyAsync(sample, "profile", "ui.language", "de");
        await SettingsJourneys.OpenAsync(Page, sample, "counter:1", "resetValue");
        await Assertions.Expect(Page.Locator("[data-test=apply]")).ToHaveTextAsync("Übernehmen");
        string? german = await _ActivationAsync(SettingsJourneys.Row(Page, "sample.counter.resetValue"));

        await Assert.That(box).IsEqualTo("Takes effect at the next reset");
        await Assert.That(label).IsNull();
        await Assert.That(application).IsEqualTo("Takes effect at the next reset");
        await Assert.That(german).IsEqualTo("Wirkt nach: counter 1 zurücksetzen");
    }

    #endregion

    #region Long values

    /// <summary>An agent sets <c>sample.greeting</c> to 10,000 characters without a space and a path of 250 characters
    /// into
    /// <c>plugins.paths</c>; at 320 × 568 and 1920 × 1080 the page does not scroll sideways, every row stays within 40
    /// rem, the path shows
    /// shortened with its full text in the tooltip, and the long value can be edited and cleared.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-LONG-VALUE")]
    public async Task LongValueAndLongPathKeepThePageWhole()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        string greeting = new('g', 10_000);
        string root = TestRunTemp.CreateFolder("ni-long-").FullName;
        string path = Path.Combine(root, new string('p', 250 - root.Length - 1));
        await SettingsJourneys.SetAndApplyAsync(sample, "application", "sample.greeting", greeting);
        await SettingsJourneys.SetAndApplyAsync(sample, "application", "plugins.paths", JsonSerializer.Serialize(new[] { path }));
        List<string> findings = [];
        List<string> tips = [];
        foreach ((int width, int height) in ((int, int)[])[(320, 568), (1920, 1080)])
        {
            string where = Invariant($"{width}x{height}");
            await Page.SetViewportSizeAsync(width, height);
            await SettingsJourneys.OpenAsync(Page, sample);
            await _ExpandAllAsync(Page);
            await Assertions.Expect(SettingsJourneys.Input(Page, "sample.greeting")).ToHaveValueAsync(greeting);
            findings.AddRange((await Page.EvaluateAsync<string[]>(_SidewaysScroll)).Select(finding => where + " "
                + finding));
            findings.AddRange((await Page.EvaluateAsync<string[]>(_WideRows, _FormWidthRem)).Select(finding => where
                + " " + finding));

            // The path is cut with an ellipsis; its tooltip holds the whole path.
            ILocator entry = SettingsJourneys.Row(Page, "plugins.paths").Locator(".ni-list-editor-text");
            await entry.ScrollIntoViewIfNeededAsync();
            if (!await entry.EvaluateAsync<bool>("(e) => e.scrollWidth > e.clientWidth && getComputedStyle(e).textOverflow === 'ellipsis'"))
            {
                findings.Add(where + ": the path is not shortened with an ellipsis");
            }

            tips.Add(await _TipAsync(Page, entry));
        }

        // The long value can be edited at its end and cleared.
        ILocator input = SettingsJourneys.Input(Page, "sample.greeting");
        await input.PressAsync("End");
        await input.PressAsync("x");
        await input.PressAsync("Tab");
        await Assertions.Expect(SettingsJourneys.EditedInTab(Page)).ToHaveTextAsync("1 edited in this tab");
        string? edited = (await SettingsJourneys.ReadRowAsync(sample, "application", "sample.greeting")).GetProperty("pendingText").GetString();
        await SettingsJourneys.TypeAsync(Page, "sample.greeting", string.Empty);
        await Assertions.Expect(input).ToHaveValueAsync(string.Empty);
        string? cleared = (await SettingsJourneys.ReadRowAsync(sample, "application", "sample.greeting")).GetProperty("pendingText").GetString();

        await Assert.That(findings).IsEmpty().Because(string.Join(Environment.NewLine, findings));
        await Assert.That(tips).IsEquivalentTo([path, path], CollectionOrdering.Matching);
        await Assert.That(edited).IsEqualTo(greeting + "x");
        await Assert.That(cleared).IsEqualTo(string.Empty);
    }

    #endregion

    #region Disabled look

    /// <summary>In the dark and in the light theme the pointer on Restore default of <c>ui.menuCollapsed</c> (at its
    /// default) and on
    /// Cancel of an ended job changes neither its color nor its background; each differs from the enabled control of
    /// its row (the
    /// row's switch, the job's Remove), its tooltip gives the reason, keyboard focus shows the focus ring, and a press
    /// and Enter add no
    /// line to the command log.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-UI-DISABLED-LOOK")]
    public async Task DisabledRestoreDefaultAndCancelDoNotLightUp()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        _ = await Shells.RunAsync(sample, "test.job.make", JsonSerializer.Serialize(new { name = "Ended import", state = "cancelled", gate =
            (string?)null }));
        await Page.SetViewportSizeAsync(1280, 900);
        List<string> findings = [];
        foreach (string theme in (string[])["dark", "light"])
        {
            _ = await Shells.RunAsync(sample, "ui.theme.set", Invariant($"{{\"value\":\"{theme}\"}}"));

            // Restore default of a setting at its default; the row's switch is the enabled control. Tab from the switch
            // reaches it.
            await SettingsJourneys.OpenAsync(Page, sample, "profile");
            await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", theme);
            ILocator row = SettingsJourneys.Row(Page, "ui.menuCollapsed");
            ILocator restore = row.Locator(".ni-settings-restore .ni-icon-button");
            findings.AddRange(await _DisabledLookAsync(sample, theme + " Restore default", restore, row.Locator("[role=switch]"), "Tab",
                _AlreadyDefault, "settings.restoreDefault"));

            // Cancel of an ended job in the entry's menu; the job's Remove below it is the enabled control. ArrowUp
            // from Remove reaches it.
            await OpenInteractiveAsync(Page, new Uri(sample.Root, "jobs").AbsoluteUri);
            ILocator entry = Page.Locator(".ni-list-row[data-state='ready']", new() { HasText = "Ended import" });
            await Assertions.Expect(entry.Locator(".ni-entry-state")).ToHaveTextAsync("cancelled");
            await Pages.ListPageJourneys.OpenMenuAsync(entry);
            findings.AddRange(await _DisabledLookAsync(sample, theme + " Cancel", Pages.ListPageJourneys.MenuItem(Page, "Cancel"),
                Pages.ListPageJourneys.MenuItem(Page, "Remove"), "ArrowUp", _JobEnded, "jobs.cancel"));
        }

        await Assert.That(findings).IsEmpty().Because(string.Join(Environment.NewLine, findings));
    }

    /// <summary>A disabled text button (Apply with nothing edited) keeps its look under the pointer, and a pressed tool
    /// (Details of the
    /// Jobs page while its panel is open) keeps its fill under the pointer: the disabled rule leaves the pressed rule
    /// in charge.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DisabledTextButtonKeepsItsLookAndAPressedToolKeepsItsFill()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        _ = await Shells.RunAsync(sample, "test.job.make", JsonSerializer.Serialize(new { name = "Ended import", state = "cancelled", gate =
            (string?)null }));
        await Page.SetViewportSizeAsync(1280, 900);

        // Apply with nothing edited.
        await SettingsJourneys.OpenAsync(Page, sample, "profile");
        ILocator apply = Page.Locator("[data-test=apply]");
        await Assertions.Expect(apply).ToHaveAttributeAsync("aria-disabled", "true");
        await Page.Mouse.MoveAsync(0, 0);
        string applyResting = await apply.EvaluateAsync<string>(_LookScript);
        await apply.HoverAsync();
        string applyPointed = await apply.EvaluateAsync<string>(_LookScript);

        // Details pressed while the panel shows the selected job.
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "jobs").AbsoluteUri);
        ILocator entry = Page.Locator(".ni-list-row[data-state='ready']", new() { HasText = "Ended import" });
        await entry.Locator(".ni-entry-title").ClickAsync();
        ILocator details = Page.Locator("[data-tool=details]");
        await details.ClickAsync();
        await Assertions.Expect(details).ToHaveAttributeAsync("aria-pressed", "true");
        await Page.Mouse.MoveAsync(0, 0);
        string pressedResting = await details.EvaluateAsync<string>(_LookScript);
        await details.HoverAsync();
        string pressedPointed = await details.EvaluateAsync<string>(_LookScript);

        await Assert.That(applyPointed).IsEqualTo(applyResting);
        await Assert.That(pressedPointed).IsEqualTo(pressedResting);
    }

    /// <summary>The findings of one disabled control: its look before and under the pointer, its look against the
    /// enabled control, its
    /// tooltip, its focus ring after a key from the enabled control, and the command log after a press and
    /// Enter.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="where">The theme and control, named in each finding.</param>
    /// <param name="disabled">The disabled control.</param>
    /// <param name="enabled">The enabled control of the same row.</param>
    /// <param name="key">The key that moves the focus from <paramref name="enabled"/> to
    /// <paramref name="disabled"/>.</param>
    /// <param name="reason">The tooltip of the disabled control.</param>
    /// <param name="command">The command the control would run.</param>
    /// <returns>One finding per broken rule.</returns>
    private async Task<List<string>> _DisabledLookAsync(UiSample sample, string where, ILocator disabled,
        ILocator enabled, string key, string reason,
        string command)
    {
        List<string> findings = [];
        await Assertions.Expect(disabled).ToHaveAttributeAsync("aria-disabled", "true");
        await Page.Mouse.MoveAsync(0, 0);
        string resting = await disabled.EvaluateAsync<string>(_LookScript);
        string enabledLook = await enabled.EvaluateAsync<string>(_LookScript);
        string tip = await _TipAsync(Page, disabled);
        string pointed = await disabled.EvaluateAsync<string>(_LookScript);
        if (pointed != resting)
        {
            findings.Add(Invariant($"{where}: under the pointer {pointed}, before {resting}"));
        }

        if (resting.Split('|')[0] == enabledLook.Split('|')[0])
        {
            findings.Add(Invariant($"{where}: the same color as the enabled control ({resting} and {enabledLook})"));
        }

        if (tip != reason)
        {
            findings.Add(Invariant($"{where}: the tooltip reads '{tip}'"));
        }

        // The keyboard reaches it and shows the ring; a press and Enter run nothing.
        int before = await _LogCountAsync(sample, command);
        await enabled.FocusAsync();
        await Page.Keyboard.PressAsync(key);
        if (!await disabled.EvaluateAsync<bool>(_FocusRingScript))
        {
            findings.Add(where + ": keyboard focus shows no focus ring");
        }

        // Force: Playwright waits for an aria-disabled control to become enabled; the person's press does not. The move
        // to Messages
        // renders after the window handled both presses, so the count below includes anything they ran.
        await Page.Keyboard.PressAsync("Enter");
        await disabled.ClickAsync(new() { Force = true });

        // A menu the control lives in stays open after both presses (a disabled entry runs nothing): Escape closes it,
        // so the press on
        // the rail below reaches the rail.
        if (await Pages.ListPageJourneys.Menu(Page).CountAsync() > 0)
        {
            await Page.Keyboard.PressAsync("Escape");
            await Assertions.Expect(Pages.ListPageJourneys.Menu(Page)).ToHaveCountAsync(0);
        }

        await Shells.OpenFromRailAsync(Page, "messages");
        int after = await _LogCountAsync(sample, command);
        if (after != before)
        {
            findings.Add(Invariant($"{where}: {after - before} lines of {command} in the command log"));
        }

        return findings;
    }

    #endregion
}
