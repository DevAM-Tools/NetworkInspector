// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>The branches of the tooltip layer in <c>shell.js</c> that the walk over the pages does not reach: the bound
/// at a
/// surrogate pair and at exactly twelve lines, the note before the window sets it and per language, the depth of the
/// cut-text
/// detection, and focus that a pointer press moves. Each test adds its own elements to the page (<c>#tip-fixture</c>)
/// and reads
/// the layer's answer through keyboard focus, which shows at once, so no tooltip delay is waited for.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class TooltipLayerTests : JourneyTest
{
    /// <summary>Adds the markup to the page in a fixed box at the top left, above the page.</summary>
    private const string _AddFixture = """
        (html) => {
          document.getElementById('tip-fixture')?.remove();
          const host = document.createElement('div');
          host.id = 'tip-fixture';
          host.style.cssText = 'position:fixed;left:200px;top:120px;z-index:2147483000;width:320px;background:#000';
          host.innerHTML = html;
          document.body.appendChild(host);
        }
        """;

    /// <summary>Focuses the element with the id (after a blur, so focusin fires) and answers what the tooltip shows;
    /// empty when
    /// it is hidden.</summary>
    private const string _FocusAndRead = """
        (id) => {
          document.activeElement?.blur?.();
          document.getElementById(id).focus();
          const tip = document.getElementById('ni-tip');
          return tip.hidden ? '' : tip.textContent;
        }
        """;

    [Test]
    public async Task BoundNeverSplitsASurrogatePairAndKeepsTwelveLinesWhole()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator tip = Page.Locator("#ni-tip");
        await Assertions.Expect(tip).ToHaveAttributeAsync("data-more", "… the text continues.");
        string pair = new string('a', 599) + "\U0001F600" + "b";
        string twelve = string.Join('\n', Enumerable.Range(1, 12).Select(static line => Invariant($"line {line}")));
        await Page.EvaluateAsync(_AddFixture,
            "<span id=\"pair\" tabindex=\"0\"></span><span id=\"twelve\" tabindex=\"0\"></span><span id=\"thirteen\" tabindex=\"0\"></span>");
        await Page.EvaluateAsync("([pair, twelve]) => { document.getElementById('pair').dataset.tip = pair; "
            + "document.getElementById('twelve').dataset.tip = twelve; document.getElementById('thirteen').dataset.tip = twelve + '\\nline 13'; }",
            new[] { pair, twelve });

        string atPair = await Page.EvaluateAsync<string>(_FocusAndRead, "pair");
        string atTwelve = await Page.EvaluateAsync<string>(_FocusAndRead, "twelve");

        // Before the window sets the note (or after it lost it) a cut text ends with the ellipsis alone.
        await Page.EvaluateAsync("() => document.getElementById('ni-tip').removeAttribute('data-more')");
        string withoutNote = await Page.EvaluateAsync<string>(_FocusAndRead, "thirteen");

        await Assert.That(atPair).IsEqualTo(new string('a', 599) + "\n… the text continues.");
        await Assert.That(atTwelve).IsEqualTo(twelve);
        await Assert.That(withoutNote).IsEqualTo(twelve + "\n…");
    }

    [Test]
    public async Task NoteFollowsTheLanguageOnly()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator tip = Page.Locator("#ni-tip");
        await Assertions.Expect(tip).ToHaveAttributeAsync("data-more", "… the text continues.");

        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        await Assertions.Expect(tip).ToHaveAttributeAsync("data-more", "… der Text geht weiter.");

        // Count every write of the note from here on (a write of the same value counts too): a theme and a UI scale
        // change write
        // none, the language change back to English writes one.
        await Page.EvaluateAsync("""
            () => {
              window.__tipNoteWrites = 0;
              window.__tipNoteWatch = new MutationObserver((records) => { window.__tipNoteWrites += records.length; });
              window.__tipNoteWatch.observe(document.getElementById('ni-tip'), { attributes: true, attributeFilter: ['data-more'] });
            }
            """);
        _ = await Shells.RunAsync(sample, "ui.theme.set", "{\"value\":\"light\"}");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", "light");
        _ = await Shells.RunAsync(sample, "ui.scale.set", "{\"value\":110}");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("style", new Regex("font-size:\\s*110%"));
        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"en\"}");
        await Assertions.Expect(tip).ToHaveAttributeAsync("data-more", "… the text continues.");
        int writes = await Page.EvaluateAsync<int>("() => window.__tipNoteWrites + window.__tipNoteWatch.takeRecords().length");

        await Assert.That(writes).IsEqualTo(1);
    }

    [Test]
    public async Task DetectionReachesThreeAncestorsAndPressedFocusShowsNoDescendant()
    {
        const string Cut = "white-space:nowrap;overflow:hidden;text-overflow:ellipsis;width:80px";
        const string Text = "a text far too long for eighty pixels";
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator tip = Page.Locator("#ni-tip");
        await Page.EvaluateAsync(_AddFixture, Invariant($"""
            <div style="{Cut}"><span><span><span id="three" tabindex="-1">{Text}</span></span></span></div>
            <div style="{Cut}"><span><span><span><span id="four" tabindex="-1">{Text}</span></span></span></span></div>
            <div id="box" tabindex="0" style="padding:8px"><span id="plain" style="display:block">plain</span><div style="{Cut}">{Text}</div></div>
            <div id="whole" tabindex="0" style="{Cut};width:auto">short</div>
            """));

        // Focus inside a cut text three levels down shows it; four levels down is beyond the detection (and holds no
        // cut text).
        string atThree = await Page.EvaluateAsync<string>(_FocusAndRead, "three");
        string atFour = await Page.EvaluateAsync<string>(_FocusAndRead, "four");
        string atWhole = await Page.EvaluateAsync<string>(_FocusAndRead, "whole");

        // A press that moves focus into the box shows nothing (the pointer, not a descendant, names the target). Focus
        // that script
        // moves after that press shows nothing either (the browser does not show it as keyboard focus); Shift+Tab from
        // the next
        // focusable element brings keyboard focus to the same box and shows its cut child.
        await Page.EvaluateAsync("() => document.activeElement?.blur?.()");
        await Page.Locator("#plain").ClickAsync();
        bool focusedByPress = await Page.EvaluateAsync<bool>("() => document.activeElement?.id === 'box'");
        bool hiddenAfterPress = await tip.EvaluateAsync<bool>("e => e.hidden");
        string byScriptAfterPress = await Page.EvaluateAsync<string>(_FocusAndRead, "box");
        _ = await Page.EvaluateAsync<string>(_FocusAndRead, "whole");
        await Page.Keyboard.PressAsync("Shift+Tab");
        bool focusedByKey = await Page.EvaluateAsync<bool>("() => document.activeElement?.id === 'box'");
        string byKeyboard = await tip.EvaluateAsync<string>("e => e.hidden ? '' : e.textContent");

        await Assert.That(atThree).IsEqualTo(Text);
        await Assert.That(atFour).IsEqualTo(string.Empty);
        await Assert.That(atWhole).IsEqualTo(string.Empty);
        await Assert.That(focusedByPress).IsTrue();
        await Assert.That(hiddenAfterPress).IsTrue();
        await Assert.That(byScriptAfterPress).IsEqualTo(string.Empty);
        await Assert.That(focusedByKey).IsTrue();
        await Assert.That(byKeyboard).IsEqualTo(Text);
    }

    [Test]
    public async Task ActiveRowTipFollowsTheArrowKeys()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);

        // A list with a row tooltip: the pointer picks row 1 (the list has registered the pick before the keys) and is
        // parked
        // outside the list; each Arrow Down shows the next row's tooltip.
        await NetworkInspector.BaseApp.UiTest.Lists.ListJourneys.OpenAsync(Page, sample);
        ILocator first = NetworkInspector.BaseApp.UiTest.Lists.ListJourneys.Row(Page, 0);
        await first.ClickAsync();
        await Assertions.Expect(first).ToHaveAttributeAsync("aria-selected", "true");
        await Page.Locator("[data-test=list-count]").HoverAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        string second = await TooltipTests.ShownAsync(Page, "Row 2 ");
        await Page.Keyboard.PressAsync("ArrowDown");
        string third = await TooltipTests.ShownAsync(Page, "Row 3 ");

        // A list without one: the active row's first cut cell.
        await OpenInteractiveAsync(Page, new Uri(sample.Root, "gallery").AbsoluteUri);
        ILocator bound = Page.Locator("[data-test=tip-bound-list]");
        ILocator boundFirst = bound.Locator(".ni-list-row[data-index='0']");
        await boundFirst.Locator(".ni-list-text").ClickAsync();
        await Assertions.Expect(boundFirst).ToHaveAttributeAsync("aria-selected", "true");
        await Page.Locator("[data-test=tip-bound-card] .ni-card-title").HoverAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        string cut = await TooltipTests.ShownAsync(Page, "A text of 601 characters");
        string? boundFlag = await bound.Locator(".ni-list").GetAttributeAsync("data-tip-rows");

        // The Gallery holds lists of two item types; each has its own id, so the active row names one row only.
        string[] ids = await Page.Locator(".ni-list").EvaluateAllAsync<string[]>("lists => lists.map((list) => list.id)");

        await Assert.That(ids.Distinct().Count()).IsEqualTo(ids.Length).Because(string.Join(", ", ids));
        await Assert.That(second).IsEqualTo("Row 2 of the synthetic list, 41 bytes");
        await Assert.That(third).IsEqualTo("Row 3 of the synthetic list, 42 bytes");
        await Assert.That(cut).EndsWith("\n… the text continues.");
        await Assert.That(boundFlag).IsNull();
    }

    [Test]
    public async Task AKeyboardTipStaysWhenTheRowUnderTheRestingPointerReRenders()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await NetworkInspector.BaseApp.UiTest.Lists.ListJourneys.OpenAsync(Page, sample);
        ILocator first = NetworkInspector.BaseApp.UiTest.Lists.ListJourneys.Row(Page, 0);
        await first.ClickAsync();
        await Assertions.Expect(first).ToHaveAttributeAsync("aria-selected", "true");

        // The pointer rests on row 7 (its own tooltip shows); then a key moves the active row and its tooltip takes
        // over.
        await NetworkInspector.BaseApp.UiTest.Lists.ListJourneys.Row(Page, 6).Locator(".ni-list-cell").First.HoverAsync();
        _ = await TooltipTests.ShownAsync(Page, "Row 7 ");
        await Page.Keyboard.PressAsync("ArrowDown");
        string keyboard = await TooltipTests.ShownAsync(Page, "Row 2 ");

        // The row under the resting pointer re-renders: its cell is replaced, as a render replaces an element. The
        // browser then
        // sends pointerover without a move; once it has, the keyboard tooltip must still show.
        _ = await Page.EvaluateAsync("""
            () => {
              window.__tipOvers = 0;
              document.addEventListener('pointerover', () => { window.__tipOvers++; }, true);
              const cell = document.querySelector(".ni-list-row[data-index='6'] .ni-list-cell");
              cell.replaceWith(cell.cloneNode(true));
            }
            """);
        _ = await Page.WaitForFunctionAsync("() => window.__tipOvers > 0");
        string afterRender = await Page.EvaluateAsync<string>(
            "() => { const tip = document.getElementById('ni-tip'); return tip.hidden ? '' : tip.textContent; }");

        // A real move onto another row still replaces it.
        await NetworkInspector.BaseApp.UiTest.Lists.ListJourneys.Row(Page, 8).Locator(".ni-list-cell").First.HoverAsync();
        string afterMove = await TooltipTests.ShownAsync(Page, "Row 9 ");

        await Assert.That(keyboard).IsEqualTo("Row 2 of the synthetic list, 41 bytes");
        await Assert.That(afterRender).IsEqualTo(keyboard);
        await Assert.That(afterMove).IsEqualTo("Row 9 of the synthetic list, 48 bytes");
    }

    [Test]
    public async Task RowTipRefusesBadRowsAndAThrowingRowTooltipWritesOneError()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await NetworkInspector.BaseApp.UiTest.Pages.BasePages.ShowAsync(sample, Page, "testtips.page");
        ILocator list = Page.Locator("[data-test=tip-throwing-list] .ni-list");
        await Assertions.Expect(list.Locator(".ni-list-row[data-state=ready]")).ToHaveCountAsync(3);

        // Rows the browser may name wrongly answer nothing: no number, negative, past the end, beyond a long.
        string?[] bad = await list.EvaluateAsync<string?[]>(
            "async l => [await l.__niRowTip('x'), await l.__niRowTip('-1'), await l.__niRowTip('3'), await l.__niRowTip('99999999999999999999')]");

        // The throwing row tooltip: hovering shows nothing and writes one Error; a second ask writes none.
        await list.Locator(".ni-list-row[data-index='0'] .ni-list-cell").HoverAsync();
        IReadOnlyList<ListedMessage> afterHover = await TooltipTests.ErrorsAsync(sample, "Tooltip of list Throwing rows failed:");
        string? direct = await list.EvaluateAsync<string?>("l => l.__niRowTip('1')");
        IReadOnlyList<ListedMessage> afterDirect = await TooltipTests.ErrorsAsync(sample, "Tooltip of list Throwing rows failed:");

        await Assert.That(bad).IsEquivalentTo(new string?[] { null, null, null, null });
        await Assert.That(direct).IsNull();
        await Assert.That(afterHover.Count).IsEqualTo(1);
        await Assert.That(afterHover[0].Text).Contains("The row tooltip of Row 1 failed on purpose.");
        await Assert.That(afterHover[0].Source).IsEqualTo("Shell");
        await Assert.That(afterDirect.Count).IsEqualTo(1);
    }

    [Test]
    public async Task AnAnswerForATargetLeftBehindShowsNothing()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await NetworkInspector.BaseApp.UiTest.Pages.BasePages.ShowAsync(sample, Page, "testtips.page");
        _ = await Page.EvaluateAsync("""
            () => {
              const tip = document.getElementById('ni-tip');
              window.__tipShown = [];
              new MutationObserver(() => { if (!tip.hidden) { window.__tipShown.push(tip.textContent); } })
                .observe(tip, { attributes: true, attributeFilter: ['hidden'], childList: true, characterData: true, subtree: true });
            }
            """);

        // Focus asks the stale source and moves on before the answer can arrive; the working source asked after it
        // shows, so the
        // stale answer (answered first: one window's calls are answered in order) has arrived and was dropped.
        _ = await Page.EvaluateAsync(
            "() => { document.querySelector('[data-test=tip-stale]').focus(); document.querySelector('[data-test=tip-plain]').focus(); }");
        await Page.Locator("[data-test=tip-working]").FocusAsync();
        string working = await TooltipTests.ShownAsync(Page, "Working tooltip");
        string[] recorded = await Page.EvaluateAsync<string[]>("() => window.__tipShown");

        await Assert.That(working).IsEqualTo("Working tooltip");
        await Assert.That(recorded).DoesNotContain("Stale tooltip");
    }
}
