// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>The page registry: hide rules, removal rules, concurrent changes.</summary>
public sealed class PageRegistryTests
{
    /// <summary>A plain page.</summary>
    /// <param name="id">The id.</param>
    /// <param name="owner">The owner.</param>
    /// <returns>The declaration.</returns>
    private static PageDeclaration _Page(string id, string owner) => new(id, LocalText.Fixed(id), "file", MenuPlace
        .Application, 0, false, null, owner);

    [Test]
    [Arguments("sample.flask")]
    [Arguments("trash-2")]
    [Arguments("a.b-c.d0")]
    public async Task AnIconNameWithDotsBetweenPartsIsAccepted(string icon)
    {
        PageRegistry pages = new(new UiStateStore(TimeProvider.System));

        bool added = pages.TryAdd(_Page("gauge", SampleUi.Owner) with { Icon = icon }, out string? problem);

        await Assert.That(added).IsTrue().Because(problem ?? string.Empty);
        await Assert.That(pages.Visible.Single(static page => page.Id == "gauge").Icon).IsEqualTo(icon);
    }

    [Test]
    [Arguments("sample..flask")]
    [Arguments(".flask")]
    [Arguments("flask.")]
    [Arguments("Sample.flask")]
    [Arguments("")]
    public async Task AMalformedIconNameIsRefusedWithTheRule(string icon)
    {
        PageRegistry pages = new(new UiStateStore(TimeProvider.System));

        bool added = pages.TryAdd(_Page("gauge", SampleUi.Owner) with { Icon = icon }, out string? problem);

        await Assert.That(added).IsFalse();
        await Assert.That(problem).IsEqualTo("The icon of page gauge is not lower-case letters, digits, dashes, and dots (at most 64 characters).");
    }

    [Test, Property("Card", "TEST-PAGE-CONTRACT-REFUSED")]
    [Category("Slow")] // Slow by design: composes the whole core once.
    public async Task AboutCannotBeHiddenAndDisabledPageRefuses()
    {
        // Hiding About is refused with a sentence naming it; licenses is About's alias, so its hide names About as
        // well.
        PageRegistry pages = new(new UiStateStore(TimeProvider.System));
        ArgumentException? about = Assert.Throws<ArgumentException>(() => pages.Hide(BasePages.AboutId));
        ArgumentException? alias = Assert.Throws<ArgumentException>(() => pages.Hide(BasePages.LicensesId));

        await Assert.That(about?.Message).StartsWith("The page about cannot be hidden: it must stay reachable.");
        await Assert.That(alias?.Message).StartsWith("The page about cannot be hidden: it must stay reachable.");
        await Assert.That(pages.Visible.Select(static page => page.Id)).Contains(BasePages.AboutId);

        // A disabled page: ui.pages says why, ui.navigate refuses with that reason.
        using TempFolder folder = new();
        SampleUi sample = new() { CounterEnabled = false };
        await using CoreComposition core = await sample.OpenAsync(folder.Path);
        PageListResult list = Expect.NotNull(JsonSerializer.Deserialize<PageListResult>(Expect.NotNull((await core
            .Commands.Run("ui.pages")).ResultJson),
            BaseJson.Options));
        PageItem counter = list.Pages.Single(static page => page.Id == "counter");
        await Assert.That(counter.Enabled).IsFalse();
        await Assert.That(counter.DisabledReason).IsEqualTo("Counter stopped");
        CommandError navigate = Expect.Error(await core.Commands.Run("ui.navigate", "{\"page\":\"counter\"}"));
        await Assert.That(navigate.Code).IsEqualTo(CommandErrorCode.InvalidState);
        await Assert.That(navigate.Message).IsEqualTo("Page 'counter' is disabled: Counter stopped.");
    }

    [Test, Property("Card", "TEST-PAGE-DYNAMIC-REFUSED")]
    public async Task StartPageAndForeignPagesCannotBeRemoved()
    {
        PageRegistry pages = new(new UiStateStore(TimeProvider.System));
        _ = pages.TryAdd(_Page("counter", SampleUi.Owner), out _);
        _ = pages.TryAdd(_Page("gauge", "Test.Plugin"), out _);
        pages.StartPage = "counter";
        int changes = 0;
        pages.PagesChanged += (_, _) => changes++;
        string[] before = [.. pages.Visible.Select(static page => page.Id)];

        await Assert.That(pages.TryRemove("counter", SampleUi.Owner, out string? start)).IsFalse();
        await Assert.That(start).IsEqualTo("Page 'counter' is the start page and cannot be removed.");
        await Assert.That(pages.TryRemove("gauge", SampleUi.Owner, out string? foreign)).IsFalse();
        await Assert.That(foreign).IsEqualTo("Page 'gauge' belongs to Test.Plugin; Sample Application cannot remove it.");
        await Assert.That(pages.TryRemove("settings", SampleUi.Owner, out string? baseOwned)).IsFalse();
        await Assert.That(baseOwned).IsEqualTo("Page 'settings' belongs to Base; Sample Application cannot remove it.");
        await Assert.That(pages.Visible.Select(static page => page.Id)).IsEquivalentTo(before, CollectionOrdering
            .Matching);
        await Assert.That(changes).IsEqualTo(0);
    }

    [Test, Property("Card", "TEST-PAGE-DYNAMIC-CONCURRENT")]
    public async Task ConcurrentAddRemoveKeepsConsistentSnapshots()
    {
        PageRegistry pages = new(new UiStateStore(TimeProvider.System));
        int changes = 0;
        pages.PagesChanged += (_, _) => Interlocked.Increment(ref changes);
        int broken = 0;
        using CancellationTokenSource stop = new();
        Task Reader() => Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                IReadOnlyList<PageDeclaration> snapshot = pages.Visible;
                bool ordered = true;
                for (int i = 1; i < snapshot.Count; i++)
                {
                    PageDeclaration left = snapshot[i - 1];
                    PageDeclaration right = snapshot[i];
                    ordered &= left.Place < right.Place || (left.Place == right.Place
                        && (left.Order < right.Order || (left.Order == right.Order && string.CompareOrdinal(left.Id,
                            right.Id) < 0)));
                }

                if (!ordered || snapshot.Select(static page => page.Id).Distinct(StringComparer.Ordinal).Count()
                    != snapshot.Count)
                {
                    _ = Interlocked.Increment(ref broken);
                }
            }
        });

        // Four writers add 1,000 pages each and remove every second one.
        Task[] writers = [.. Enumerable.Range(0, 4).Select(writer => Task.Run(() =>
        {
            for (int i = 0; i < 1_000; i++)
            {
                string id = Invariant($"w{writer}-p{i}");
                _ = pages.TryAdd(_Page(id, "Test"), out _);
                if (i % 2 == 1)
                {
                    _ = pages.TryRemove(id, "Test", out _);
                }
            }
        }))];
        Task first = Reader();
        Task second = Reader();
        await Task.WhenAll(writers);
        await stop.CancelAsync();
        await Task.WhenAll(first, second);

        await Assert.That(broken).IsEqualTo(0);
        await Assert.That(pages.Visible.Count(static page => page.Owner == "Test")).IsEqualTo(2_000);
        await Assert.That(changes).IsEqualTo(6_000);
    }

    [Test]
    public async Task InvalidIdRefused()
    {
        PageRegistry pages = new(new UiStateStore(TimeProvider.System));
        foreach (string id in new[] { "Counter", "_blazor", "a--b", "a-", string.Empty, new string('a', 65) })
        {
            await Assert.That(pages.TryAdd(_Page(id, "Test"), out string? problem)).IsFalse();
            await Assert.That(problem).StartsWith("Page id ");
        }

        await Assert.That(pages.TryAdd(_Page("welcome", "Test"), out string? taken)).IsFalse();
        await Assert.That(taken).IsEqualTo("Page 'welcome' exists already (owner Base).");
    }

    [Test]
    public async Task HideUnknownThrows()
    {
        PageRegistry pages = new(new UiStateStore(TimeProvider.System));
        _ = Assert.Throws<ArgumentException>(() => pages.Hide("counter"));
        pages.Hide("commands");
        await Assert.That(pages.Visible.Any(static page => page.Id == "commands")).IsFalse();
    }

    [Test]
    public async Task HideOfNoBasePageListsTheSevenBasePages()
    {
        PageRegistry pages = new(new UiStateStore(TimeProvider.System));

        ArgumentException? unknown = Assert.Throws<ArgumentException>(() => pages.Hide("counter"));

        await Assert.That(unknown?.Message).StartsWith("The page counter is no base page; base pages: welcome, messages, jobs, commands, plugins, settings, about.");
    }

    [Test]
    public async Task OnlyLicensesIsAnAliasAndItLeadsToAboutAtItsLicensesPart()
    {
        bool licenses = PageRegistry.TryResolveAlias(BasePages.LicensesId, out PageRef? target);
        bool about = PageRegistry.TryResolveAlias(BasePages.AboutId, out PageRef? none);
        bool cased = PageRegistry.TryResolveAlias("Licenses", out _);

        await Assert.That(licenses).IsTrue();
        await Assert.That(target).IsEqualTo(new PageRef("about", "{\"part\":\"licenses\"}"));
        await Assert.That(about).IsFalse();
        await Assert.That(none).IsNull();
        await Assert.That(cased).IsFalse().Because("page ids compare ordinal");
        await Assert.That(() => PageRegistry.TryResolveAlias(null!, out _)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task AnAddedPageCannotTakeTheAliasId()
    {
        PageRegistry pages = new(new UiStateStore(TimeProvider.System));
        int changes = 0;
        pages.PagesChanged += (_, _) => changes++;

        bool added = pages.TryAdd(_Page(BasePages.LicensesId, "Test.Plugin"), out string? problem);

        await Assert.That(added).IsFalse();
        await Assert.That(problem).IsEqualTo("Page 'licenses' exists already (owner Base): it opens the page about.");
        await Assert.That(pages.Visible.Select(static page => page.Id)).DoesNotContain(BasePages.LicensesId);
        await Assert.That(changes).IsEqualTo(0);
    }

    [Test]
    [Category("Slow")] // Slow by design: composes the whole core once.
    public async Task RemovingOpenPageNavigatesToStart()
    {
        using TempFolder folder = new();
        SampleUi sample = new();
        await using CoreComposition core = await sample.OpenAsync(folder.Path);
        PageDeclaration extra = _Page("extra", SampleUi.Owner);
        await Assert.That(core.Pages.TryAdd(extra, out _)).IsTrue();
        await Assert.That((await core.Commands.Run("ui.navigate", "{\"page\":\"extra\"}")).Ok).IsTrue();

        // The message follows the navigation by design, so the test waits for the message, not for the page change.
        TaskCompletionSource returned = new(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler onMessage = (_, _) =>
        {
            if (core.Messages.Read().Any(static entry => entry.Source == "ui" && entry.Text.Contains("The page extra was removed", StringComparison
                .Ordinal)))
            {
                _ = returned.TrySetResult();
            }
        };
        core.Messages.Changed += onMessage;
        await Assert.That(core.Pages.TryRemove("extra", SampleUi.Owner, out _)).IsTrue();
        await returned.Task.WaitAsync(TimeSpan.FromSeconds(30));
        core.Messages.Changed -= onMessage;
        await Assert.That(core.Pages.OpenPage.Value.Id).IsEqualTo(BasePages.WelcomeId);
        await Assert.That(core.Messages.Read().Any(static entry => entry.Source == "ui" && entry.Text.Contains("The page extra was removed",
            StringComparison.Ordinal))).IsTrue();
    }
}

/// <summary>A removed open page while the license gate is closed.</summary>
[Category("Slow")] // Slow by design: composes the whole core once.
public sealed class PageReturnTests
{
    [Test]
    public async Task RemovedOpenPageBeforeAcceptanceGivesAWarning()
    {
        using TempFolder folder = new();
        PageDeclaration early = new("early", LocalText.Fixed("Early"), "file", MenuPlace.Application, 0, true, null, SampleUi.Owner);
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path, builder => builder.Pages
            .TryAdd(early, out _));
        await Assert.That((await core.Commands.Run("ui.navigate", "{\"page\":\"early\"}", CommandOrigin.Ui)).Ok).IsTrue();
        TaskCompletionSource warned = new(TaskCreationOptions.RunContinuationsAsynchronously);
        core.Messages.Changed += (_, _) =>
        {
            if (core.Messages.Read().Any(static entry => entry.Type == MessageType.Warning && entry.Text.StartsWith("The page early was removed",
                StringComparison.Ordinal)))
            {
                _ = warned.TrySetResult();
            }
        };
        await Assert.That(core.Pages.TryRemove("early", SampleUi.Owner, out _)).IsTrue();
        await warned.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await Assert.That(core.Messages.Read().Any(static entry => entry.Type == MessageType.Info && entry.Source
            == "ui")).IsFalse();
    }
}

/// <summary>The commands <c>ui.pages</c>, <c>ui.navigate</c>, and the appearance.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core.
public sealed class UiCommandTests
{
    [Test, Property("Card", "TEST-PAGE-CONTRACT-GATE")]
    public async Task PagesBeforeAcceptance()
    {
        using TempFolder folder = new();
        SampleUi sample = new();
        await using CoreComposition core = await sample.BuildAsync(folder.Path);
        JsonCommandAnswer pagesAnswer = await core.Commands.Run("ui.pages", "{}", CommandOrigin.Rest);
        PageListResult list = Expect.NotNull(JsonSerializer.Deserialize<PageListResult>(Expect.NotNull(pagesAnswer
            .ResultJson),
            BaseJson.Options));
        await Assert.That(list.Pages.All(static page => page.ReachableBeforeAcceptance)).IsTrue();
        await Assert.That(list.Pages.Select(static page => page.Id)).IsEquivalentTo([BasePages.AboutId]);
        CommandError closed = Expect.Error(await core.Commands.Run("ui.navigate", "{\"page\":\"counter\"}", CommandOrigin.Rest));
        await Assert.That(closed.Code).IsEqualTo(CommandErrorCode.LicenseNotAccepted);

        // The alias licenses opens About at its licenses part, also before acceptance.
        JsonCommandAnswer licenses = await core.Commands.Run("ui.navigate", "{\"page\":\"licenses\"}", CommandOrigin.Rest);
        await Assert.That(licenses.Ok).IsTrue().Because(licenses.Error?.Message ?? string.Empty);
        PageRef shown = Expect.NotNull(JsonSerializer.Deserialize<PageRef>(Expect.NotNull(licenses.ResultJson), BaseJson
            .Options));
        await Assert.That(shown).IsEqualTo(new PageRef(BasePages.AboutId, "{\"part\":\"licenses\"}"));
        await Assert.That(core.Pages.OpenPage.Value).IsEqualTo(shown);

        CommandResult<LicenseAcceptResult> accepted = await core.Licenses.AcceptAsync(core.Licenses.Hash, CommandOrigin
            .Rest);
        await Assert.That(accepted.IsOk).IsTrue();
        await Assert.That((await core.Commands.Run("ui.navigate", "{\"page\":\"counter\"}", CommandOrigin.Rest)).Ok).IsTrue();
    }

    [Test, Property("Card", "TEST-PAGE-NAVIGATE-PARAMS")]
    public async Task NavigateReadsTypedParameters()
    {
        using TempFolder folder = new();
        SampleUi sample = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path, builder =>
        {
            sample.Declare(builder);
            builder.Pages.Hide("commands");
        });
        await TestComposition.AcceptAndLoadAsync(core);
        PageRef open = core.Pages.OpenPage.Value;
        long version = core.Pages.OpenPage.Version;

        CommandError instance = Expect.Error(await core.Commands.Run("ui.navigate", "{\"page\":\"counter\",\"parameters\":{\"instance\":\"two\"}}"));
        await Assert.That(instance.Parameter).IsEqualTo("instance");
        CommandError unknown = Expect.Error(await core.Commands.Run("ui.navigate", "{\"page\":\"counter\",\"parameters\":{\"x\":1}}"));
        await Assert.That(unknown.Parameter).IsEqualTo("x");
        CommandError hidden = Expect.Error(await core.Commands.Run("ui.navigate", "{\"page\":\"commands\"}"));
        await Assert.That(hidden.Parameter).IsEqualTo("page");
        await Assert.That(hidden.Message).StartsWith("Unknown page 'commands'. Pages: ");
        await Assert.That(core.Pages.OpenPage.Value).IsEqualTo(open);
        await Assert.That(core.Pages.OpenPage.Version).IsEqualTo(version);

        PageRef counter = Expect.NotNull(JsonSerializer.Deserialize<PageRef>(Expect.NotNull(
            (await core.Commands.Run("ui.navigate", "{\"page\":\"counter\",\"parameters\":{\"instance\":2}}")).ResultJson), BaseJson.Options));
        await Assert.That(counter.ParametersJson).IsEqualTo("{\"instance\":2}");
    }

    [Test]
    public async Task ThemeSetAppliesProfileSetting()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        await Assert.That((await core.Commands.Run("ui.theme.set", "{\"value\":\"light\"}")).Ok).IsTrue();
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Theme).ValueText).IsEqualTo("light");
        CommandError blue = Expect.Error(await core.Commands.Run("ui.theme.set", "{\"value\":\"blue\"}"));
        await Assert.That(blue.Message).Contains("dark, light");
    }

    [Test]
    public async Task MenuCollapsedSetChangesOnlyThatKey()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        _ = core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Scale, "120 %", out _);
        await Assert.That((await core.Commands.Run("ui.menuCollapsed.set", "{\"value\":false}")).Ok).IsTrue();
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.MenuCollapsed).ValueText)
            .IsEqualTo("false");
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Scale).PendingText).IsEqualTo(
            "120 %");
    }

    [Test]
    public async Task UnsetMenuCollapsedReadsCollapsedInUiState()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);

        UiStateResult state = Expect.NotNull(JsonSerializer.Deserialize<UiStateResult>(Expect.NotNull((await core
            .Commands.Run("ui.state")).ResultJson),
            BaseJson.Options));

        await Assert.That(state.MenuCollapsed).IsTrue();
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.MenuCollapsed).ValueText)
            .IsEqualTo("true");
    }

    [Test]
    public async Task MenuCollapsedSetAnswersAndUiStateFollowTheNewValue()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);

        MenuCollapsedResult expanded = Expect.NotNull(JsonSerializer.Deserialize<MenuCollapsedResult>(
            Expect.NotNull((await core.Commands.Run("ui.menuCollapsed.set", "{\"value\":false}")).ResultJson), BaseJson.Options));
        UiStateResult afterExpand = Expect.NotNull(JsonSerializer.Deserialize<UiStateResult>(Expect.NotNull((await core
            .Commands.Run("ui.state")).ResultJson),
            BaseJson.Options));
        MenuCollapsedResult collapsed = Expect.NotNull(JsonSerializer.Deserialize<MenuCollapsedResult>(
            Expect.NotNull((await core.Commands.Run("ui.menuCollapsed.set", "{\"value\":true}")).ResultJson), BaseJson.Options));
        UiStateResult afterCollapse = Expect.NotNull(JsonSerializer.Deserialize<UiStateResult>(Expect.NotNull(
            (await core.Commands.Run("ui.state")).ResultJson),
            BaseJson.Options));

        await Assert.That(expanded.MenuCollapsed).IsFalse();
        await Assert.That(afterExpand.MenuCollapsed).IsFalse();
        await Assert.That(collapsed.MenuCollapsed).IsTrue();
        await Assert.That(afterCollapse.MenuCollapsed).IsTrue();
    }

    [Test]
    public async Task BasePagesAreInRailOrderEndingWithPluginsSettingsAbout()
    {
        IReadOnlyList<string> ids = [.. BasePages.All.Select(static page => page.Id)];
        IReadOnlyList<string> byOrder = [.. BasePages.All.OrderBy(static page => page.Order).Select(static page => page
            .Id)];
        PageDeclaration about = BasePages.All.Single(static page => page.Id == BasePages.AboutId);

        await Assert.That(ids).IsEquivalentTo(["welcome", "messages", "jobs", "commands", "plugins", "settings", "about"], CollectionOrdering.Matching);
        await Assert.That(byOrder).IsEquivalentTo(ids, CollectionOrdering.Matching);
        await Assert.That(ids.TakeLast(3)).IsEquivalentTo(["plugins", "settings", "about"], CollectionOrdering.Matching);
        await Assert.That(BasePages.AllIds).IsEquivalentTo(ids, CollectionOrdering.Matching);
        await Assert.That(BasePages.All.Where(static page => page.ReachableBeforeAcceptance).Select(static page => page
            .Id)).IsEquivalentTo(["about"]);
        await Assert.That(about.ParametersType).IsEqualTo(typeof(AboutPageParameters));
    }

    [Test]
    public async Task NavigateToTheAliasAfterAcceptanceOpensAboutAtItsLicensesPart()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        PageListResult list = Expect.NotNull(JsonSerializer.Deserialize<PageListResult>(Expect.NotNull((await core
            .Commands.Run("ui.pages")).ResultJson),
            BaseJson.Options));

        PageRef alias = Expect.NotNull(JsonSerializer.Deserialize<PageRef>(Expect.NotNull(
            (await core.Commands.Run("ui.navigate", "{\"page\":\"licenses\"}", CommandOrigin.Rest)).ResultJson), BaseJson.Options));
        PageRef top = Expect.NotNull(JsonSerializer.Deserialize<PageRef>(Expect.NotNull(
            (await core.Commands.Run("ui.navigate", "{\"page\":\"about\"}", CommandOrigin.Rest)).ResultJson), BaseJson.Options));
        PageRef part = Expect.NotNull(JsonSerializer.Deserialize<PageRef>(Expect.NotNull(
            (await core.Commands.Run("ui.navigate", "{\"page\":\"about\",\"parameters\":{\"part\":\"licenses\"}}", CommandOrigin.Rest)).ResultJson),
            BaseJson.Options));

        await Assert.That(alias).IsEqualTo(new PageRef("about", "{\"part\":\"licenses\"}"));
        await Assert.That(part).IsEqualTo(alias).Because("the alias opens exactly what About with the part opens");
        await Assert.That(top.Id).IsEqualTo("about");
        await Assert.That(JsonSerializer.Deserialize<AboutPageParameters>(top.ParametersJson ?? "{}", BaseJson.Options)
            ?.Part).IsNull();
        await Assert.That(list.Pages.Select(static page => page.Id)).DoesNotContain("licenses");
        await Assert.That(list.Pages.Single(static page => page.Id == "about").Parameters).IsEquivalentTo(["part"]);
    }

    [Test]
    public async Task NavigateToTheAliasWithParametersIsRefusedAndKeepsTheOpenPage()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        PageRef open = core.Pages.OpenPage.Value;
        long version = core.Pages.OpenPage.Version;

        CommandError refused = Expect.Error(await core.Commands.Run("ui.navigate", "{\"page\":\"licenses\",\"parameters\":{\"part\":\"licenses\"}}"));
        PageRef afterRefusal = core.Pages.OpenPage.Value;
        long versionAfterRefusal = core.Pages.OpenPage.Version;
        JsonCommandAnswer nulled = await core.Commands.Run("ui.navigate", "{\"page\":\"licenses\",\"parameters\":null}");

        await Assert.That(refused.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(refused.Parameter).IsEqualTo("parameters");
        await Assert.That(refused.Message).IsEqualTo("Page 'licenses' takes no parameters.");
        await Assert.That(afterRefusal).IsEqualTo(open);
        await Assert.That(versionAfterRefusal).IsEqualTo(version);
        await Assert.That(nulled.Ok).IsTrue().Because("null parameters are no parameters");
        await Assert.That(core.Pages.OpenPage.Value).IsEqualTo(new PageRef("about", "{\"part\":\"licenses\"}"));
    }

    [Test]
    public async Task DisabledPageInvalidState()
    {
        using TempFolder folder = new();
        SampleUi sample = new();
        await using CoreComposition core = await sample.OpenAsync(folder.Path);
        await Assert.That((await core.Commands.Run("ui.navigate", "{\"page\":\"counter\"}")).Ok).IsTrue();
        sample.CounterEnabled = false;
        await Assert.That(Expect.Error(await core.Commands.Run("ui.navigate", "{\"page\":\"counter\"}")).Code).IsEqualTo(CommandErrorCode.InvalidState);
    }

    /// <summary>Composes the sample settings, accepts the licenses, and starts <c>counter:1</c>.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <returns>The composition.</returns>
    private static async Task<CoreComposition> _SettingsSampleAsync(string folder)
    {
        CoreComposition core = await SampleSettings.BuildAsync(folder);
        await TestComposition.AcceptAndLoadAsync(core);
        _ = SampleSettings.AddCounter(core, "1");
        return core;
    }

    /// <summary>Runs <c>ui.navigate</c> to the Settings page with the given parameters object.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="parameters">The parameters as a JSON object text.</param>
    /// <returns>The answer.</returns>
    private static Task<JsonCommandAnswer> _ToSettingsAsync(CoreComposition core, string parameters) =>
        core.Commands.Run("ui.navigate", "{\"page\":\"settings\",\"parameters\":" + parameters + "}", CommandOrigin.Rest);

    [Test]
    public async Task NavigateToSettingsRefusesAnUnknownTabAndKeepsTheOpenPage()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _SettingsSampleAsync(folder.Path);
        TargetInstanceId two = SampleSettings.AddCounter(core, "2");
        _ = core.Targets.Remove(two);
        PageRef open = core.Pages.OpenPage.Value;
        long version = core.Pages.OpenPage.Version;

        CommandError unknown = Expect.Error(await _ToSettingsAsync(core, "{\"tab\":\"nope\"}"));
        CommandError ended = Expect.Error(await _ToSettingsAsync(core, "{\"tab\":\"counter:2\"}"));
        CommandError cased = Expect.Error(await _ToSettingsAsync(core, "{\"tab\":\"Profile\"}"));

        await Assert.That(unknown.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(unknown.Parameter).IsEqualTo("tab");
        await Assert.That(unknown.Message).IsEqualTo("There is no settings tab \"nope\".");
        await Assert.That(ended.Message).IsEqualTo("There is no settings tab \"counter:2\".").Because("the instance has ended, so has its tab");
        await Assert.That(cased.Message).IsEqualTo("There is no settings tab \"Profile\".").Because("tabs compare ordinal, as the page does");
        await Assert.That(core.Pages.OpenPage.Value).IsEqualTo(open);
        await Assert.That(core.Pages.OpenPage.Version).IsEqualTo(version);
    }

    [Test]
    public async Task NavigateToSettingsCutsALongUnknownTabInItsRefusal()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _SettingsSampleAsync(folder.Path);
        string script = "<script>window.niHostile=1</script>";
        string hostile = script + new string('x', 2_000 - script.Length);
        string atCut = new('y', 64);
        string aboveCut = new('z', 65);

        CommandError cut = Expect.Error(await _ToSettingsAsync(core, "{\"tab\":\"" + hostile + "\"}"));
        CommandError whole = Expect.Error(await _ToSettingsAsync(core, "{\"tab\":\"" + atCut + "\"}"));
        CommandError above = Expect.Error(await _ToSettingsAsync(core, "{\"tab\":\"" + aboveCut + "\"}"));

        await Assert.That(cut.Message).IsEqualTo(Invariant($"There is no settings tab \"{hostile[..64]}…\"."));
        await Assert.That(whole.Message).IsEqualTo(Invariant($"There is no settings tab \"{atCut}\"."));
        await Assert.That(above.Message).IsEqualTo(Invariant($"There is no settings tab \"{aboveCut[..64]}…\"."));
    }

    [Test]
    public async Task NavigateToSettingsTakesEveryTabThatExistsAndAnyGroup()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _SettingsSampleAsync(folder.Path);

        JsonCommandAnswer none = await _ToSettingsAsync(core, "{}");
        JsonCommandAnswer application = await _ToSettingsAsync(core, "{\"tab\":\"application\"}");
        JsonCommandAnswer profile = await _ToSettingsAsync(core, "{\"tab\":\"profile\",\"search\":\"theme\"}");
        JsonCommandAnswer counter = await _ToSettingsAsync(core, "{\"tab\":\"counter:1\",\"group\":\"counter\"}");
        JsonCommandAnswer unknownGroup = await _ToSettingsAsync(core, "{\"tab\":\"application\",\"group\":\"nothing\"}");
        SettingsPageParameters shown = Expect.NotNull(JsonSerializer.Deserialize<SettingsPageParameters>(
            Expect.NotNull(core.Pages.OpenPage.Value.ParametersJson), BaseJson.Options));

        await Assert.That(none.Ok).IsTrue().Because(none.Error?.Message ?? string.Empty);
        await Assert.That(application.Ok).IsTrue();
        await Assert.That(profile.Ok).IsTrue();
        await Assert.That(counter.Ok).IsTrue().Because(counter.Error?.Message ?? string.Empty);
        await Assert.That(unknownGroup.Ok).IsTrue().Because("the page names an unknown group itself");
        await Assert.That(shown).IsEqualTo(new SettingsPageParameters("application", null, "nothing"));
    }

    [Test]
    public async Task SettingsParametersCheckGuardsItsArgumentsAndCutsOnlyAboveTheDisplayCut()
    {
        IReadOnlyList<SettingScopeId> tabs = [SettingScopeId.Application];

        CommandError? known = PageRegistry.CheckSettingsParameters(new SettingsPageParameters("application"), tabs);
        CommandError? empty = PageRegistry.CheckSettingsParameters(new SettingsPageParameters(string.Empty), tabs);

        await Assert.That(known).IsNull();
        await Assert.That(empty?.Message).IsEqualTo("There is no settings tab \"\".");
        await Assert.That(empty?.Parameter).IsEqualTo("tab");
        await Assert.That(PageRegistry.CutForDisplay(string.Empty)).IsEqualTo(string.Empty);
        await Assert.That(() => PageRegistry.CheckSettingsParameters(null!, tabs)).Throws<ArgumentNullException>();
        await Assert.That(() => PageRegistry.CheckSettingsParameters(new(), null!)).Throws<ArgumentNullException>();
        await Assert.That(() => PageRegistry.CutForDisplay(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task NavigateToAboutRefusesAnUnknownPartNamingTheAllowedOneAndKeepsTheOpenPage()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        PageRef open = core.Pages.OpenPage.Value;
        long version = core.Pages.OpenPage.Version;
        string aboveCut = new('z', 65);

        CommandError unknown = Expect.Error(await core.Commands.Run("ui.navigate", "{\"page\":\"about\",\"parameters\":{\"part\":\"x\"}}", CommandOrigin.Rest));
        CommandError cased = Expect.Error(await core.Commands.Run("ui.navigate", "{\"page\":\"about\",\"parameters\":{\"part\":\"Licenses\"}}"));
        CommandError cut = Expect.Error(await core.Commands.Run("ui.navigate", "{\"page\":\"about\",\"parameters\":{\"part\":\"" + aboveCut + "\"}}"));
        PageRef afterRefusals = core.Pages.OpenPage.Value;
        long versionAfterRefusals = core.Pages.OpenPage.Version;
        JsonCommandAnswer top = await core.Commands.Run("ui.navigate", "{\"page\":\"about\",\"parameters\":{}}");

        await Assert.That(unknown.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(unknown.Parameter).IsEqualTo("part");
        await Assert.That(unknown.Message).IsEqualTo("The About page has no part \"x\"; the allowed part is \"licenses\".");
        await Assert.That(cased.Message).IsEqualTo("The About page has no part \"Licenses\"; the allowed part is \"licenses\".")
            .Because("parts compare ordinal");
        await Assert.That(cut.Message).IsEqualTo(Invariant($"The About page has no part \"{aboveCut[..64]}…\"; the allowed part is \"licenses\"."));
        await Assert.That(afterRefusals).IsEqualTo(open);
        await Assert.That(versionAfterRefusals).IsEqualTo(version);
        await Assert.That(top.Ok).IsTrue().Because(top.Error?.Message ?? string.Empty);
    }

    [Test]
    public async Task AboutParametersCheckTakesNoPartAndTheLicensesPartAndGuardsItsArgument()
    {
        CommandError? none = PageRegistry.CheckAboutParameters(new());
        CommandError? licenses = PageRegistry.CheckAboutParameters(new("licenses"));
        CommandError? empty = PageRegistry.CheckAboutParameters(new(string.Empty));

        await Assert.That(none).IsNull();
        await Assert.That(licenses).IsNull();
        await Assert.That(empty?.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(empty?.Parameter).IsEqualTo("part");
        await Assert.That(empty?.Message).IsEqualTo("The About page has no part \"\"; the allowed part is \"licenses\".");
        await Assert.That(() => PageRegistry.CheckAboutParameters(null!)).Throws<ArgumentNullException>();
    }
}

/// <summary>The guard of a plugin page's availability.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core and loads a plugin.
[NotInParallel("HangingGate")]
public sealed class PageAvailabilityGuardTests
{
    [Test]
    public async Task ThrowingAvailabilityMakesThePageNotAvailable()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.ComposeWithAsync(folder.Path, static kinds => kinds
            .AddBuiltIn<ThrowingContributionsPlugin>());
        await TestComposition.AcceptAndLoadAsync(core);
        PageDeclaration page = core.Pages.Visible.Single(static page => page.Id == "throwing.page");

        // The availability runs bounded in the background: the first read shows the last answer (available) and starts
        // the call;
        // its failed answer turns the page off and raises PagesChanged, after which every read shows it.
        TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        core.Pages.PagesChanged += (_, _) => changed.TrySetResult();
        PageAvailability before = PageRegistry.AvailabilityOf(page);
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        PageAvailability first = PageRegistry.AvailabilityOf(page);
        _ = PageRegistry.AvailabilityOf(page);
        await Assert.That(before.Enabled).IsTrue();
        await Assert.That(first.Enabled).IsFalse();
        await Assert.That(first.Reason?.Resolve(core.Texts, "en")).IsEqualTo("The page throwing.page could not check its availability: see the Messages page");
        await Assert.That(core.Messages.Read().Count(static entry => entry.Type == MessageType.Error && entry.Text
            .Contains("availability boom", StringComparison.Ordinal)))
            .IsEqualTo(1);
    }

    [Test]
    public async Task DisabledPluginPageShowsTheDisabledReasonAndRaisesPagesChanged()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.ComposeWithAsync(folder.Path, static kinds => kinds
            .AddBuiltIn<ThrowingContributionsPlugin>());
        await TestComposition.AcceptAndLoadAsync(core);
        int changes = 0;
        core.Pages.PagesChanged += (_, _) => Interlocked.Increment(ref changes);
        core.Parts.Runtime.Containment.MarkDisabled("Test.ThrowingContributions", "the test disabled it");
        PageDeclaration page = core.Pages.Visible.Single(static page => page.Id == "throwing.page");
        PageAvailability availability = PageRegistry.AvailabilityOf(page);
        await Assert.That(availability.Enabled).IsFalse();
        await Assert.That(availability.Reason?.Resolve(core.Texts, "en")).IsEqualTo("plugin Throwing Contributions Plugin is disabled: the test disabled it");
        await Assert.That(changes).IsEqualTo(1);
        await Assert.That(page.Owner).IsEqualTo("Test.ThrowingContributions");
    }
}
