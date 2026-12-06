// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>The profile tools on the Profile tab of Settings: icon tools whose tooltips name the action and the
/// profile, a rename
/// field only after Rename, a refused rename that keeps the field and says why, and a long name that stays one
/// shortened line with
/// every tool in reach, shortened in the status bar and the app menu too.</summary>
/// <remarks>
/// Host effect: Contained. Each test runs the sample in the test process and drives headless Edge. Sync: the hooks of
/// Components/Pages/Settings/ProfileManager.razor (data-test=profiles, data-profile, profile-switch, profile-rename,
/// profile-delete,
/// profile-new-name, profile-problem, ni-profile-name), of Components/Shell (the tooltip #ni-tip,
/// data-status=base.profile with
/// ni-status-text, the app menu's data-menu keys with ni-menu-item-label, ni-page-area), and the texts of BaseTexts
/// named at each
/// constant.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class ProfileManagerTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>
    /// Why the switch tool of the active profile is disabled, in English. Sync: <c>BaseTexts.ProfileIsActive</c>.
    /// </summary>
    private const string _ProfileIsActive = "This profile is active";

    /// <summary>Half a pixel absorbs the rounding of fractional layout boxes.</summary>
    private const double _Slack = 0.5;

    /// <summary>The findings of one profile row against the one-line rule: every part of the row shares one band of
    /// height, the name
    /// is cut with an ellipsis, every tool lies inside the window and the page area, and nothing scrolls
    /// sideways.</summary>
    private const string _RowFindings = """
        (row) => {
          const findings = [];
          const parts = [...row.children].filter((part) => part.checkVisibility());
          const boxes = parts.map((part) => part.getBoundingClientRect());
          if (Math.max(...boxes.map((box) => box.top)) >= Math.min(...boxes.map((box) => box.bottom))) {
            findings.push('the row is more than one line: ' + boxes.map((box) => box.top + '-' + box.bottom).join(', '));
          }
          const name = row.querySelector('.ni-profile-name');
          if (!name || !(name.scrollWidth > name.clientWidth && getComputedStyle(name).textOverflow === 'ellipsis')) {
            findings.push('the name is not one line ending in an ellipsis');
          }
          const area = document.querySelector('.ni-page-area').getBoundingClientRect();
          for (const tool of row.querySelectorAll('.ni-icon-button')) {
            const box = tool.getBoundingClientRect();
            if (box.width === 0 || box.left < area.left - 0.5 || box.right > Math.min(area.right, window.innerWidth) + 0.5) {
              findings.push((tool.dataset.test || 'a tool') + ' spans ' + box.left + ' to ' + box.right + ', the page ' + area.left + ' to ' + area.right);
            }
          }
          const page = document.querySelector('.ni-page-area');
          if (document.documentElement.scrollWidth > window.innerWidth || page.scrollWidth > page.clientWidth) {
            findings.push('the page scrolls sideways');
          }
          return findings;
        }
        """;

    /// <summary>Whether an element's text is cut with an ellipsis and its box ends inside the window.</summary>
    private const string _ShortenedScript = """
        (e) => e.scrollWidth > e.clientWidth && getComputedStyle(e).textOverflow === 'ellipsis'
          && e.getBoundingClientRect().right <= window.innerWidth + 0.5
        """;

    /// <summary>Whether an element's text ends inside the window: whole where the room suffices, else cut with an
    /// ellipsis.</summary>
    private const string _InsideScript = """
        (e) => e.getBoundingClientRect().right <= window.innerWidth + 0.5
          && (e.scrollWidth <= e.clientWidth || getComputedStyle(e).textOverflow === 'ellipsis')
        """;

    /// <summary>The profile list of the Profile tab.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Profiles(IPage page) => page.Locator("[data-test=profiles]");

    /// <summary>The row of a profile.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="name">The profile.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Row(IPage page, string name) => _Profiles(page).Locator(Invariant($"[data-profile='{name}']"));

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

    /// <summary>The profile names of <c>profiles.list</c>.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The names.</returns>
    private static async Task<string[]> _NamesAsync(UiSample sample)
    {
        using JsonDocument list = JsonDocument.Parse(await Shells.RunAsync(sample, "profiles.list"));
        return [.. list.RootElement.GetProperty("names").EnumerateArray().Select(static name => name.GetString() ?? string
            .Empty)];
    }

    #endregion

    #region Tools and rename on demand

    /// <summary>With <c>default</c> active and <c>work</c>, each row shows icon tools and no text button; the tools of
    /// <c>work</c> read
    /// <c>Switch to profile work</c>, <c>Rename profile work</c>, and <c>Delete profile work</c>; the switch tool of
    /// the active row is
    /// disabled with its reason; no rename field shows until Rename; Escape closes it and keeps <c>work</c>; Rename,
    /// <c>office</c>,
    /// Enter renames.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-PROFILE-MANAGER-TOOLS")]
    public async Task IconToolsNameTheProfileAndRenameOpensOnDemand()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "profiles.create", "{\"name\":\"work\"}");
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "profile");
        ILocator work = _Row(Page, "work");
        ILocator active = _Row(Page, "default");
        await Assertions.Expect(work).ToBeVisibleAsync();

        // The tools of both rows and their tooltips; no field before Rename.
        int textButtons = await _Profiles(Page).Locator(".ni-profile-row[data-profile] button.ni-button").CountAsync();
        int[] tools = [await work.Locator(".ni-icon-button").CountAsync(), await active.Locator(".ni-icon-button").CountAsync()];
        int fieldsBefore = await _Profiles(Page).Locator("[data-test=profile-new-name]").CountAsync();
        string[] tips =
        [
            await _TipAsync(Page, work.Locator("[data-test=profile-switch]")),
            await _TipAsync(Page, work.Locator("[data-test=profile-rename]")),
            await _TipAsync(Page, work.Locator("[data-test=profile-delete]")),
        ];
        await Assertions.Expect(active.Locator("[data-test=profile-switch]")).ToHaveAttributeAsync("aria-disabled", "true");
        string activeTip = await _TipAsync(Page, active.Locator("[data-test=profile-switch]"));

        // Rename opens a focused field holding the name; Escape closes it and keeps the name.
        await work.Locator("[data-test=profile-rename]").ClickAsync();
        ILocator field = work.Locator("[data-test=profile-new-name]");
        await Assertions.Expect(field).ToHaveValueAsync("work");
        await Assertions.Expect(field).ToBeFocusedAsync();
        await field.PressAsync("Escape");
        await Assertions.Expect(field).ToHaveCountAsync(0);
        await Assertions.Expect(work).ToBeVisibleAsync();

        // Rename, office, Enter renames.
        await work.Locator("[data-test=profile-rename]").ClickAsync();
        await field.FillAsync("office");
        await field.PressAsync("Enter");
        await Assertions.Expect(_Row(Page, "office")).ToBeVisibleAsync();
        await Assertions.Expect(work).ToHaveCountAsync(0);
        string[] names = await _NamesAsync(sample);

        await Assert.That(textButtons).IsEqualTo(0);
        await Assert.That(tools).IsEquivalentTo([3, 3], CollectionOrdering.Matching);
        await Assert.That(fieldsBefore).IsEqualTo(0);
        await Assert.That(tips).IsEquivalentTo(["Switch to profile work", "Rename profile work", "Delete profile work"], CollectionOrdering.Matching);
        await Assert.That(activeTip).IsEqualTo(_ProfileIsActive);
        await Assert.That(names).IsEquivalentTo(["default", "office"]);
    }

    #endregion

    #region A refused rename

    /// <summary>Rename on <c>work</c>, then <c>con</c> and the name of an existing profile with Enter: each time the
    /// field stays open,
    /// the refusal sentence that names the typed name shows below it, and the profile is still <c>work</c>.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-PROFILE-MANAGER-RENAME-REFUSED")]
    public async Task RefusedRenameKeepsTheFieldAndSaysWhy()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "profiles.create", "{\"name\":\"work\"}");
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "profile");
        ILocator work = _Row(Page, "work");
        await work.Locator("[data-test=profile-rename]").ClickAsync();
        ILocator field = work.Locator("[data-test=profile-new-name]");
        ILocator problem = work.Locator("[data-test=profile-problem]");
        List<string> findings = [];
        foreach (string typed in (string[])["con", "default"])
        {
            await field.FillAsync(typed);
            await field.PressAsync("Enter");
            await Assertions.Expect(problem).ToContainTextAsync(Invariant($"'{typed}'"));
            LocatorBoundingBoxResult fieldBox = await field.BoundingBoxAsync() ?? new LocatorBoundingBoxResult();
            LocatorBoundingBoxResult problemBox = await problem.BoundingBoxAsync() ?? new LocatorBoundingBoxResult();
            if (fieldBox.Height == 0 || await field.InputValueAsync() != typed)
            {
                findings.Add(Invariant($"{typed}: the field closed or lost the typed name"));
            }

            if (problemBox.Y < fieldBox.Y + fieldBox.Height - _Slack)
            {
                findings.Add(Invariant($"{typed}: the sentence starts at {problemBox.Y}, above the field's end {fieldBox.Y + fieldBox.Height}"));
            }

            if (!(await _NamesAsync(sample)).Contains("work"))
            {
                findings.Add(Invariant($"{typed}: the profile work is gone"));
            }
        }

        await Assert.That(findings).IsEmpty().Because(string.Join(Environment.NewLine, findings));
    }

    /// <summary>The rename field closes and keeps the name when it loses the focus without a refusal and when Rename
    /// opens the field of
    /// another profile; after a refusal it stays open with the sentence when it loses the focus, and Escape then closes
    /// it and drops the
    /// sentence.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RenameFieldClosesOnBlurAndOnAnotherRenameButStaysAfterARefusal()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "profiles.create", "{\"name\":\"work\"}");
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "profile");
        ILocator work = _Row(Page, "work");
        ILocator fields = _Profiles(Page).Locator("[data-test=profile-new-name]");
        ILocator heading = Page.Locator(".ni-card-title", new() { HasText = "Profiles" });

        // A blur without a refusal closes the field; the name stays.
        await work.Locator("[data-test=profile-rename]").ClickAsync();
        await work.Locator("[data-test=profile-new-name]").FillAsync("typed");
        await heading.ClickAsync();
        await Assertions.Expect(fields).ToHaveCountAsync(0);
        string blurredName = await work.Locator(".ni-profile-name").InnerTextAsync();

        // Rename of another profile closes the first field.
        await work.Locator("[data-test=profile-rename]").ClickAsync();
        await _Row(Page, "default").Locator("[data-test=profile-rename]").ClickAsync();
        await Assertions.Expect(_Row(Page, "default").Locator("[data-test=profile-new-name]")).ToHaveValueAsync("default");
        int fieldsAfterSecond = await fields.CountAsync();
        await _Row(Page, "default").Locator("[data-test=profile-new-name]").PressAsync("Escape");

        // A refusal keeps the field and its sentence through a blur; Escape closes both.
        await work.Locator("[data-test=profile-rename]").ClickAsync();
        await work.Locator("[data-test=profile-new-name]").FillAsync("con");
        await work.Locator("[data-test=profile-new-name]").PressAsync("Enter");
        await Assertions.Expect(work.Locator("[data-test=profile-problem]")).ToContainTextAsync("'con'");

        // Expand all takes the focus; its groups render after the blur was handled, so the counts below follow the
        // blur.
        await Page.Locator(".ni-settings-bar button[aria-label='Expand all']").ClickAsync();
        await Assertions.Expect(Page.Locator(".ni-settings-group-head[aria-expanded='false']")).ToHaveCountAsync(0);
        int fieldsAfterBlur = await fields.CountAsync();
        int problemsAfterBlur = await work.Locator("[data-test=profile-problem]").CountAsync();
        await work.Locator("[data-test=profile-new-name]").PressAsync("Escape");
        await Assertions.Expect(fields).ToHaveCountAsync(0);
        int problemsAfterEscape = await work.Locator("[data-test=profile-problem]").CountAsync();

        await Assert.That(blurredName).IsEqualTo("work");
        await Assert.That(fieldsAfterSecond).IsEqualTo(1);
        await Assert.That(fieldsAfterBlur).IsEqualTo(1);
        await Assert.That(problemsAfterBlur).IsEqualTo(1);
        await Assert.That(problemsAfterEscape).IsEqualTo(0);
        await Assert.That(await _NamesAsync(sample)).IsEquivalentTo(["default", "work"]);
    }

    #endregion

    #region A long name

    /// <summary>A profile of 256 characters is active: at 390 × 844 and 1920 × 1080 its row is one line with the name
    /// cut by an
    /// ellipsis whose tooltip holds the whole name, all three tools lie inside the page, nothing scrolls sideways, and
    /// the status bar
    /// item and the Profiles branch of the app menu shorten the same name.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-PROFILE-MANAGER-LONG-NAME")]
    public async Task LongNameStaysOneShortenedLineWithEveryToolInReach()
    {
        string name = "long-" + new string('n', 251);
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "profiles.create", JsonSerializer.Serialize(new { name }));
        _ = await Shells.RunAsync(sample, "profiles.switch", JsonSerializer.Serialize(new { name }));
        List<string> findings = [];
        List<string> tips = [];
        foreach ((int width, int height) in ((int, int)[])[(390, 844), (1920, 1080)])
        {
            string where = Invariant($"{width}x{height}");
            await Page.SetViewportSizeAsync(width, height);
            await SettingsJourneys.OpenAsync(Page, sample, "profile");
            ILocator row = _Row(Page, name);
            await Assertions.Expect(row.Locator("[data-test=profile-current]")).ToBeVisibleAsync();
            findings.AddRange((await row.EvaluateAsync<string[]>(_RowFindings)).Select(finding => where + ": "
                + finding));
            tips.Add(await _TipAsync(Page, row.Locator(".ni-profile-name")));

            // The status bar item ends inside the window: at 390 px the name is shortened (or the item hidden by the
            // bar's own
            // priorities); at 1920 px the bar has room for all 256 characters (about 1700 px), so the item shows it
            // whole or cut.
            ILocator status = Page.Locator("[data-status='base.profile']");
            ILocator statusText = status.Locator(".ni-status-text");
            bool statusShown = await status.IsVisibleAsync();
            if (statusShown && !await statusText.EvaluateAsync<bool>(width < 1920 ? _ShortenedScript : _InsideScript))
            {
                findings.Add(where + ": the status bar item does not shorten the name or does not end inside the window");
            }

            if (!statusShown && width == 1920)
            {
                findings.Add(where + ": the status bar item is hidden");
            }

            // The Profiles branch of the app menu shortens the same name (on a phone under the drawer's Menu node).
            if (width < 744)
            {
                _ = await Shells.OpenDrawerMenuAsync(Page);
            }
            else
            {
                await Shells.AppMenuButton(Page).ClickAsync();
            }

            await Shells.AppMenuNode(Page, "profiles").ClickAsync();
            ILocator entry = Shells.AppMenuNode(Page, "profiles/" + name);
            await Assertions.Expect(entry).ToBeVisibleAsync();
            if (!await entry.Locator(".ni-menu-item-label").EvaluateAsync<bool>(_ShortenedScript))
            {
                findings.Add(where + ": the app menu entry does not shorten the name");
            }
        }

        await Assert.That(findings).IsEmpty().Because(string.Join(Environment.NewLine, findings));
        await Assert.That(tips).IsEquivalentTo([name, name], CollectionOrdering.Matching);
    }

    #endregion
}
