// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The app menu tree: branch order (the application's, the plugins', Profiles, Help), no page entries and no
/// Exit, the base branches,
/// the reserved names, and the parts of an entry (check mark, enabled state with its reason, icon, tooltip, groups with
/// separators,
/// a disabled plugin's entries, and the containment of a throwing check).</summary>
public sealed class AppMenuTreeTests
{
    /// <summary>The guides of the sample: a tour that opens a page and one without parameters.</summary>
    private static readonly ImmutableArray<GuideContribution> _Guides =
    [
        new("tour", LocalText.Fixed("Tour"), "ui.navigate", "{\"page\":\"gallery\"}", "Sample"),
        new("start", LocalText.Fixed("Getting started"), "ui.navigate", null, "Sample"),
    ];

    [Test]
    public async Task OrderIsOwnBranchesPluginBranchesProfilesHelp()
    {
        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input([_App("Sample/New counter"), _Plugin("Say hello", "Sample plugin"), _App("Other/Entry")])
            with { Guides = _Guides });

        await Assert.That(top.Select(static node => node.Key)).IsEquivalentTo(["app/sample", "app/other", "plugin/sample.plugin", "profiles", "help"],
            CollectionOrdering.Matching);
        await Assert.That(top.Select(static node => node.Label)).IsEquivalentTo(["Sample", "Other", "Sample plugin", "Profiles", "Help"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task WithoutEntriesAndGuidesOnlyProfilesShows()
    {
        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input([]));

        await Assert.That(top.Select(static node => node.Key)).IsEquivalentTo(["profiles"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task NoNodeOfTheTreeIsABasePage()
    {
        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input([_App("Sample/New counter"), _Plugin("Say hello", "Sample plugin")]) with { Guides = _Guides });
        List<MenuNode> all = [];
        _Collect(top, all);
        BaseTexts t = new();
        string[] titles = [t.WelcomeTitle, t.MessagesTitle, t.JobsTitle, t.CommandsTitle, t.LicensesTitle, t
            .PluginsTitle, t.SettingsTitle, t.AboutTitle];

        await Assert.That(all.Select(static node => node.Label).Intersect(titles, StringComparer.Ordinal)).IsEmpty();
        await Assert.That(all.Where(static node => node.ParametersJson is { } json && json.StartsWith("{\"page\":",
            StringComparison.Ordinal)
            && !node.Key.StartsWith("help/guide/", StringComparison.Ordinal) && node.Key != "profiles/:manage")).IsEmpty();
    }

    [Test]
    public async Task EntriesOfOneBranchMergeAndNestedSegmentsBecomeSubmenus()
    {
        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input([_App("Sample/Sample counter"), _App("Sample/More/Deep/Leaf"), _App("Sample/New counter")]));
        MenuNode sample = top.Single(static node => node.Key == "app/sample");
        MenuNode more = sample.Children.Single(static node => node.Key == "app/sample/more");
        MenuNode deep = more.Children.Single();

        await Assert.That(sample.Children.Select(static node => node.Key)).IsEquivalentTo(
            ["app/sample/sample counter", "app/sample/new counter", "app/sample/more"], CollectionOrdering.Matching);
        await Assert.That(more.Role).IsEqualTo(MenuItemRole.Submenu);
        await Assert.That(deep.Key).IsEqualTo("app/sample/more/deep");
        await Assert.That(deep.Children.Single().Key).IsEqualTo("app/sample/more/deep/leaf");
        await Assert.That(sample.PluginMark).IsNull();
    }

    [Test]
    public async Task PluginBranchCarriesBadgeAndStaysApartFromAnApplicationBranchOfTheSameName()
    {
        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input([_App("Sample/Entry"), _Plugin("Say hello", "Sample"), _Plugin("Tools/Deep/Wave", "Sample")]));
        MenuNode plugin = top.Single(static node => node.Key == "plugin/sample.plugin");
        MenuNode application = top.Single(static node => node.Key == "app/sample");
        MenuNode hello = plugin.Children[0];
        MenuNode wave = plugin.Children[1].Children.Single().Children.Single();

        await Assert.That(plugin.Label).IsEqualTo("Sample");
        await Assert.That(plugin.PluginMark).IsEqualTo("Sample");
        await Assert.That(application.PluginMark).IsNull();
        await Assert.That(hello.Key).IsEqualTo("plugin/sample.plugin/say hello");
        await Assert.That(hello.CommandName).IsEqualTo("plugin.run");
        await Assert.That(hello.PluginMark).IsNull();
        await Assert.That(wave.Key).IsEqualTo("plugin/sample.plugin/tools/deep/wave");
    }

    [Test]
    public async Task TwoPluginsWithOneUiNameGetTwoBranches()
    {
        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input([_Plugin("Hello", "Tools", "A.Tools"), _Plugin("Hello", "Tools", "B.Tools")]));
        MenuNode[] branches = [.. top.Where(static node => node.Key.StartsWith("plugin/", StringComparison.Ordinal))];

        await Assert.That(branches.Select(static node => node.Key)).IsEquivalentTo(["plugin/a.tools", "plugin/b.tools"], CollectionOrdering
            .Matching);
        await Assert.That(branches.All(static node => node.Label == "Tools" && node.PluginMark == "Tools")).IsTrue();
        await Assert.That(branches.Select(static node => node.Children.Single().Key)).IsEquivalentTo(["plugin/a.tools/hello", "plugin/b.tools/hello"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task ProfilesThatDifferInCaseGetTwoKeys()
    {
        MenuNode profiles = _Profiles(AppMenuTree.Build(_Input([]) with { Profiles = ["Work", "work", "a b/c"], ActiveProfile =
            "Work" }));

        await Assert.That(profiles.Children.Take(3).Select(static node => node.Key)).IsEquivalentTo(
            ["profiles/Work", "profiles/work", "profiles/a%20b%2Fc"], CollectionOrdering.Matching);
        await Assert.That(profiles.Children.Take(3).Select(static node => node.Label)).IsEquivalentTo(["Work", "work", "a b/c"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task ProfileNamedManageDoesNotCollide()
    {
        MenuNode profiles = _Profiles(AppMenuTree.Build(_Input([]) with { Profiles = ["default", "manage", ":manage"], ActiveProfile =
            "default" }));
        IReadOnlyList<string> keys = [.. profiles.Children.Select(static node => node.Key)];

        await Assert.That(keys).IsEquivalentTo(["profiles/default", "profiles/manage", "profiles/%3Amanage", "profiles/:manage"], CollectionOrdering.Matching);
        await Assert.That(keys.Distinct(StringComparer.Ordinal).Count()).IsEqualTo(4);
        await Assert.That(profiles.Children[^1].Label).IsEqualTo("Manage profiles");
    }

    [Test]
    public async Task ProfilesIsATopLevelSubmenuBeforeHelp()
    {
        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input([_App("Sample/Entry")]) with { Guides = _Guides });
        MenuNode profiles = _Profiles(top);

        await Assert.That(profiles.Role).IsEqualTo(MenuItemRole.Submenu);
        await Assert.That(profiles.Label).IsEqualTo("Profiles");
        await Assert.That(profiles.CommandName).IsNull();
        await Assert.That(top.IndexOf(profiles)).IsEqualTo(top.Length - 2);
    }

    [Test]
    public async Task ProfilesAreRadiosMarkingTheActiveOneThenManageProfiles()
    {
        MenuNode profiles = _Profiles(AppMenuTree.Build(_Input([]) with { Profiles = ["default", "Work"], ActiveProfile = "default" }));
        MenuNode active = profiles.Children[0];
        MenuNode work = profiles.Children[1];
        MenuNode manage = profiles.Children[2];

        await Assert.That(profiles.Children.Count(static node => node.Role == MenuItemRole.Radio)).IsEqualTo(2);
        await Assert.That(active.Checked).IsTrue();
        await Assert.That(active.CommandName).IsNull();
        await Assert.That(work.Key).IsEqualTo("profiles/Work");
        await Assert.That(work.Label).IsEqualTo("Work");
        await Assert.That(work.Checked).IsFalse();
        await Assert.That(work.CommandName).IsEqualTo("profiles.switch");
        await Assert.That(work.ParametersJson).IsEqualTo("{\"name\":\"Work\"}");
        await Assert.That(manage.Key).IsEqualTo("profiles/:manage");
        await Assert.That(manage.ParametersJson).IsEqualTo("{\"page\":\"settings\",\"parameters\":{\"tab\":\"profile\"}}");
    }

    [Test]
    public async Task WithoutProfilesOnlyManageProfilesShows()
    {
        MenuNode profiles = _Profiles(AppMenuTree.Build(_Input([]) with { Profiles = [], ActiveProfile = "default" }));

        await Assert.That(profiles.Children.Select(static node => node.Key)).IsEquivalentTo(["profiles/:manage"], CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task HelpHoldsTheGuidesInAddOrder()
    {
        MenuNode help = AppMenuTree.Build(_Input([]) with { Guides = _Guides })[^1];

        await Assert.That(help.Key).IsEqualTo("help");
        await Assert.That(help.Role).IsEqualTo(MenuItemRole.Submenu);
        await Assert.That(help.Children.Select(static node => node.Key)).IsEquivalentTo(["help/guide/tour", "help/guide/start"], CollectionOrdering
            .Matching);
        await Assert.That(help.Children[0].Label).IsEqualTo("Tour");
        await Assert.That(help.Children[0].ParametersJson).IsEqualTo("{\"page\":\"gallery\"}");
        await Assert.That(help.Children[1].ParametersJson).IsNull();
    }

    [Test]
    public async Task OneGuideMakesHelpShow()
    {
        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input([]) with { Guides = [_Guides[0]] });

        await Assert.That(top.Select(static node => node.Key)).IsEquivalentTo(["profiles", "help"], CollectionOrdering.Matching);
        await Assert.That(top[1].Children.Select(static node => node.Key)).IsEquivalentTo(["help/guide/tour"], CollectionOrdering
            .Matching);
    }

    [Test]
    public async Task DefaultGuidesCountAsNoGuides()
    {
        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input([]) with { Guides = default });

        await Assert.That(top.Select(static node => node.Key)).IsEquivalentTo(["profiles"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task WithoutGuidesHelpIsLeftOut()
    {
        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input([_App("Sample/Entry")]));

        await Assert.That(top.Any(static node => node.Key == "help")).IsFalse();
        await Assert.That(top.Select(static node => node.Key)).IsEquivalentTo(["app/sample", "profiles"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task NoNodeOfTheTreeEndsTheApplication()
    {
        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input([_App("Sample/New counter"), _Plugin("Say hello", "Sample plugin")]) with { Guides = _Guides });
        List<MenuNode> all = [];
        _Collect(top, all);

        await Assert.That(all.Where(static node => node.CommandName == "app.exit" || node.Key == "exit")).IsEmpty();
        await Assert.That(all.Where(static node => node.Confirm)).IsEmpty();
    }

    [Test]
    public async Task BaseBranchLabelsFollowTheWindowLanguage()
    {
        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input([]) with { Texts = new BaseTextsGerman(), Guides =
            _Guides });

        await Assert.That(top.Select(static node => node.Label)).IsEquivalentTo(["Benutzerprofile", "Hilfe"], CollectionOrdering.Matching);
        await Assert.That(top[0].Children[^1].Label).IsEqualTo("Profile verwalten");
    }

    [Test]
    public async Task BuildWithoutInputThrows() =>
        await Assert.That(static () => AppMenuTree.Build(null!)).Throws<ArgumentNullException>();

    [Test]
    [Arguments("Sample/Entry")]
    [Arguments("Sample/a/b/Entry")]
    [Arguments("Sample/1/2/3/4/5/6/7/8/Entry")]
    [Arguments("Helpers/Entry")]
    [Arguments("Application/Entry")]
    [Arguments("Profile/Entry")]
    [Arguments("Exit/Entry")]
    public async Task ApplicationPathsWithinTheRuleAreAccepted(string path) =>
        await Assert.That(AppMenuTree.CheckApplicationPath(path)).IsNull();

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("Sample")]
    [Arguments("Sample/")]
    [Arguments("Sample/ ")]
    [Arguments("Sample/1/2/3/4/5/6/7/8/9/Entry")]
    public async Task ApplicationPathsBreakingTheSegmentRuleAreRefused(string? path) =>
        await Assert.That(AppMenuTree.CheckApplicationPath(path)).IsNotNull();

    [Test]
    public async Task ApplicationSegmentOfSixtyFourIsAcceptedAndSixtyFiveRefused()
    {
        await Assert.That(AppMenuTree.CheckApplicationPath("Sample/" + new string('a', 64))).IsNull();
        await Assert.That(AppMenuTree.CheckApplicationPath("Sample/" + new string('a', 65))).IsEqualTo(
            Invariant($"The app menu path 'Sample/{new string('a', 57)}…' needs a branch and an entry, each segment 1 to 64 characters."));
    }

    [Test]
    [Arguments("Help/Extra", "Help")]
    [Arguments("help/Extra", "help")]
    [Arguments("HELP/Extra", "HELP")]
    [Arguments("Profiles/Extra", "Profiles")]
    [Arguments("PROFILES/a/Extra", "PROFILES")]
    public async Task ApplicationPathInABaseBranchIsRefusedNamingItsOwnBranch(string path, string branch) =>
        await Assert.That(AppMenuTree.CheckApplicationPath(path)).IsEqualTo(
            Invariant($"The app menu path '{path}' starts with the reserved branch {branch}; an application adds entries under its own branch, ")
            + "for example Sample/Extra.");

    [Test]
    [Arguments("Help/Extra")]
    [Arguments("Profiles/Extra")]
    public async Task ShellBuilderRefusesABaseBranch(string path)
    {
        ShellBuilder builder = new(new WebRegistrations(), "Sample");

        await Assert.That(() => builder.AddMenuEntry(new AppMenuEntry(path, LocalText.Fixed("Extra"), null, null, "Sample")))
            .Throws<ArgumentException>().WithMessageContaining("its own branch");
    }

    [Test]
    public async Task ShellBuilderRefusesANullEntry()
    {
        ShellBuilder builder = new(new WebRegistrations(), "Sample");

        await Assert.That(() => builder.AddMenuEntry(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    [Arguments("Say hello")]
    [Arguments("Tools/Deep/Wave")]
    [Arguments("1/2/3/4/5/6/7/8/Wave")]
    public async Task PluginPathsOfOneToNineSegmentsAreAccepted(string path) =>
        await Assert.That(AppMenuTree.CheckPluginPath(path)).IsNull();

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("1/2/3/4/5/6/7/8/9/Wave")]
    [Arguments("Tools/")]
    [Arguments(" ")]
    public async Task PluginPathsOfNoneOrTenSegmentsOrABlankOneAreRefused(string? path) =>
        await Assert.That(AppMenuTree.CheckPluginPath(path)).IsNotNull();

    [Test]
    public async Task PluginPathMayUseANameTheApplicationMayNot() =>
        await Assert.That(AppMenuTree.CheckPluginPath("Help/Extra")).IsNull();

    [Test]
    public async Task GuidesArePublishedInAddOrderAtCommit()
    {
        WebRegistrations web = new();
        ShellBuilder builder = new(web, "Sample");
        builder.AddGuide("tour", LocalText.Fixed("Tour"), "ui.navigate", "{\"page\":\"gallery\"}");
        builder.AddGuide("start", LocalText.Fixed("Start"), "ui.navigate");
        ImmutableArray<GuideContribution> before = web.Shell.Guides;

        builder.Commit();

        await Assert.That(before).IsEmpty();
        await Assert.That(web.Shell.Guides.Select(static guide => guide.Key)).IsEquivalentTo(["tour", "start"],
            CollectionOrdering.Matching);
        await Assert.That(web.Shell.Guides[1].ParametersJson).IsNull();
    }

    [Test]
    public async Task GuideWithATakenKeyIsRefused()
    {
        ShellBuilder builder = new(new WebRegistrations(), "Sample");
        builder.AddGuide("tour", LocalText.Fixed("Tour"), "ui.navigate");

        await Assert.That(() => builder.AddGuide("tour", LocalText.Fixed("Again"), "ui.navigate")).Throws<ArgumentException>()
            .WithMessageContaining("The guide key tour is taken.");
    }

    [Test]
    public async Task GuideKeyOfSixtyFourIsAcceptedAndSixtyFiveRefused()
    {
        ShellBuilder builder = new(new WebRegistrations(), "Sample");
        builder.AddGuide(new string('k', 64), LocalText.Fixed("Long"), "ui.navigate");

        await Assert.That(() => builder.AddGuide(new string('k', 65), LocalText.Fixed("Longer"), "ui.navigate"))
            .Throws<ArgumentException>()
            .WithMessageContaining("A guide key has 1 to 64 characters");
    }

    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("a\tb")]
    public async Task GuideKeyThatIsBlankOrHasAControlCharacterIsRefused(string key)
    {
        ShellBuilder builder = new(new WebRegistrations(), "Sample");

        await Assert.That(() => builder.AddGuide(key, LocalText.Fixed("Guide"), "ui.navigate")).Throws<ArgumentException>();
    }

    [Test]
    public async Task GuideWithoutLabelOrCommandIsRefused()
    {
        ShellBuilder builder = new(new WebRegistrations(), "Sample");

        await Assert.That(() => builder.AddGuide("a", null!, "ui.navigate")).Throws<ArgumentNullException>();
        await Assert.That(() => builder.AddGuide("b", LocalText.Fixed("Guide"), " ")).Throws<ArgumentException>();
    }

    [Test]
    public async Task GuideAfterBuildIsRefused()
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--no-browser"], SampleApplication.CreateIdentity());
        _ = builder.Build();

        await Assert.That(() => builder.Shell.AddGuide("late", LocalText.Fixed("Late"), "ui.navigate"))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task EntryStateDefaultsAreEnabledAndTheZeroStateIsDisabledWithoutAReason()
    {
        MenuEntryState created = new();
        MenuEntryState zero = default;
        MenuEntryState off = new(false, "Why");

        await Assert.That(created.Enabled).IsTrue();
        await Assert.That(created.Reason).IsNull();
        await Assert.That(zero.Enabled).IsFalse();
        await Assert.That(zero.Reason).IsNull();
        await Assert.That(off).IsEqualTo(new MenuEntryState(false, "Why"));
    }

    [Test]
    public async Task EntryWithoutPartsIsAPlainEnabledItemWithoutIconOrTooltip()
    {
        MenuNode leaf = _Sample(AppMenuTree.Build(_Input([_App("Sample/Plain")]))).Children.Single();

        await Assert.That(leaf.Role).IsEqualTo(MenuItemRole.Item);
        await Assert.That(leaf.Checked).IsFalse();
        await Assert.That(leaf.Enabled).IsTrue();
        await Assert.That(leaf.Reason).IsNull();
        await Assert.That(leaf.Icon).IsNull();
        await Assert.That(leaf.Tooltip).IsNull();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EntryWithACheckMarkIsACheckboxThatReadsItsCheckOnEachBuild(bool on)
    {
        bool value = !on;
        MenuContribution entry = _App("Sample/Option") with
        {
            Entry = _App("Sample/Option").Entry with { Checked = () => value, Tooltip = LocalText.Fixed("Switches the option") },
        };
        MenuNode first = _Sample(AppMenuTree.Build(_Input([entry]))).Children.Single();
        value = on;

        MenuNode second = _Sample(AppMenuTree.Build(_Input([entry]))).Children.Single();

        await Assert.That(first.Role).IsEqualTo(MenuItemRole.Checkbox);
        await Assert.That(first.Checked).IsEqualTo(!on);
        await Assert.That(second.Checked).IsEqualTo(on);
        await Assert.That(second.Tooltip).IsEqualTo("Switches the option");
    }

    [Test]
    public async Task DisabledEntryKeepsItsReasonAndAnEnabledOneDropsAStrayReason()
    {
        MenuContribution off = _WithState(_App("Sample/Off"), static () => new MenuEntryState(false, "Already 0"));
        MenuContribution on = _WithState(_App("Sample/On"), static () => new MenuEntryState(true, "ignored"));

        ImmutableArray<MenuNode> children = _Sample(AppMenuTree.Build(_Input([off, on]))).Children;

        await Assert.That(children[0].Enabled).IsFalse();
        await Assert.That(children[0].Reason).IsEqualTo("Already 0");
        await Assert.That(children[1].Enabled).IsTrue();
        await Assert.That(children[1].Reason).IsNull();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(" ")]
    public async Task DisabledEntryWithoutAReasonIsLeftOutWithOneError(string? reason)
    {
        ShellContributions failures = new();
        RecordingSink messages = new();
        MenuContribution silent = _WithState(_App("Sample/Silent"), () => new MenuEntryState(false, reason));
        AppMenuInput input = _Input([silent, _App("Sample/Other")]) with { Failures = failures, Messages = messages };

        MenuNode sample = _Sample(AppMenuTree.Build(input));
        _ = AppMenuTree.Build(input);

        await Assert.That(sample.Children.Select(static node => node.Key)).IsEquivalentTo(["app/sample/other"]);
        await Assert.That(messages.Entries.Single()).IsEqualTo((MessageType.Error, "Sample Application",
            "App menu entry Sample/Silent failed: it is disabled without a reason."));
    }

    [Test]
    public async Task ThrowingCheckIsLeftOutWithOneErrorAndNotCalledAgain()
    {
        ShellContributions failures = new();
        RecordingSink messages = new();
        int calls = 0;
        MenuContribution throwing = _App("Sample/Broken") with
        {
            Entry = _App("Sample/Broken").Entry with
            {
                Checked = () =>
                {
                    calls++;
                    throw new InvalidOperationException("check failed");
                },
            },
        };
        AppMenuInput input = _Input([throwing, _App("Sample/Fine")]) with { Failures = failures, Messages = messages };

        MenuNode first = _Sample(AppMenuTree.Build(input));
        MenuNode second = _Sample(AppMenuTree.Build(input));

        await Assert.That(first.Children.Select(static node => node.Key)).IsEquivalentTo(["app/sample/fine"]);
        await Assert.That(second.Children.Select(static node => node.Key)).IsEquivalentTo(["app/sample/fine"]);
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(messages.Entries.Single()).IsEqualTo((MessageType.Error, "Sample Application", "App menu entry Sample/Broken failed: check failed"));
    }

    [Test]
    public async Task ThrowingStateOfAPluginNamesThePluginAndWithoutAFailedSetEveryBuildReports()
    {
        RecordingSink messages = new();
        MenuContribution throwing = _WithState(_Plugin("Wave", "Tools"), static () => throw new InvalidOperationException("state failed"));
        AppMenuInput input = _Input([throwing]) with { Messages = messages };

        ImmutableArray<MenuNode> top = AppMenuTree.Build(input);
        _ = AppMenuTree.Build(input);

        await Assert.That(top.Any(static node => node.Key.StartsWith("plugin/", StringComparison.Ordinal))).IsFalse();
        await Assert.That(messages.Entries.Count).IsEqualTo(2);
        await Assert.That(messages.Entries.First()).IsEqualTo((MessageType.Error, "Tools", "App menu entry Wave failed: state failed"));
    }

    [Test]
    public async Task EntriesOfADisabledPluginStayDisabledWithItsTextAndItsChecksAreNotCalled()
    {
        int calls = 0;
        MenuContribution plugin = _Plugin("Wave", "Tools") with
        {
            Entry = _Plugin("Wave", "Tools").Entry with
            {
                Checked = () => ++calls > 0,
                State = () => new MenuEntryState(calls++ < 0),
            },
        };
        MenuContribution application = _App("Sample/Entry") with { Entry = _App("Sample/Entry").Entry with { Owner = "sample.plugin" } };
        AppMenuInput input = _Input([plugin, application]) with
        {
            PluginDisabled = static name => name == "sample.plugin"
                ? "plugin Tools is disabled: plugin sample.plugin failed to start"
                : null,
        };

        ImmutableArray<MenuNode> top = AppMenuTree.Build(input);
        MenuNode wave = top.Single(static node => node.Key == "plugin/sample.plugin").Children.Single();
        MenuNode entry = _Sample(top).Children.Single();

        await Assert.That(wave.Enabled).IsFalse();
        await Assert.That(wave.Reason).IsEqualTo("plugin Tools is disabled: plugin sample.plugin failed to start");
        await Assert.That(wave.Role).IsEqualTo(MenuItemRole.Checkbox);
        await Assert.That(wave.Checked).IsFalse();
        await Assert.That(calls).IsEqualTo(0);
        await Assert.That(entry.Enabled).IsTrue();
    }

    [Test]
    public async Task BranchWhoseEntriesAreAllLeftOutIsLeftOut()
    {
        MenuContribution broken = _WithState(_App("Other/Broken"), static () => throw new InvalidOperationException("no"));

        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input([broken, _App("Sample/Entry")]));

        await Assert.That(top.Select(static node => node.Key)).IsEquivalentTo(["app/sample", "profiles"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task GroupsSortStablyWithASeparatorWhereTheGroupChangesAndSubmenusFollow()
    {
        ImmutableArray<MenuContribution> entries =
        [
            _InGroup("Sample/B1", 1), _InGroup("Sample/A1", 0), _InGroup("Sample/More/Deep", 5), _InGroup("Sample/B2", 1),
            _InGroup("Sample/First", -1), _InGroup("Sample/A2", 0),
        ];

        MenuNode sample = _Sample(AppMenuTree.Build(_Input(entries)));

        await Assert.That(sample.Children.Select(static node => node.Key)).IsEquivalentTo(
            ["app/sample/first", "app/sample//0", "app/sample/a1", "app/sample/a2", "app/sample//1", "app/sample/b1", "app/sample/b2", "app/sample/more"],
            CollectionOrdering.Matching);
        await Assert.That(sample.Children.Count(static node => node.Role == MenuItemRole.Separator)).IsEqualTo(2);
        await Assert.That(sample.Children[1].Label).IsEqualTo(string.Empty);
        await Assert.That(sample.Children[1].CommandName).IsNull();
    }

    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task OneGroupHasNoSeparator(int count)
    {
        ImmutableArray<MenuContribution> entries = [.. Enumerable.Range(0, count).Select(static index => _InGroup(
            Invariant($"Sample/E{index}"), 3))];

        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input(entries));

        await Assert.That(top.Where(static node => node.Key == "app/sample").SelectMany(static node => node.Children)
            .Count(static node => node.Role == MenuItemRole.Separator)).IsEqualTo(0);
        await Assert.That(top.Where(static node => node.Key == "app/sample").Sum(static node => node.Children.Length)).IsEqualTo(
            count);
    }

    [Test]
    public async Task KnownIconIsKeptAndAnUnknownOneShowsTheNeutralIconWithOneWarningPerName()
    {
        ShellContributions failures = new();
        RecordingSink messages = new();
        AppMenuInput input = _Input([_WithIcon("Sample/Known", Icons.Add), _WithIcon("Sample/Odd", "no-such-icon"), _WithIcon("Sample/Odder", "no-such-icon"),
            _App("Sample/None")]) with { Failures = failures, Messages = messages };

        ImmutableArray<MenuNode> children = _Sample(AppMenuTree.Build(input)).Children;
        _ = AppMenuTree.Build(input);

        await Assert.That(children.Select(static node => node.Icon)).IsEquivalentTo([Icons.Add, Icons.File, Icons.File,
            null], CollectionOrdering.Matching);
        await Assert.That(messages.Entries.Single()).IsEqualTo((MessageType.Warning, "Sample Application",
            "App menu entry Sample/Odd: unknown icon 'no-such-icon'; the neutral icon is shown."));
    }

    [Test]
    [Arguments("Sample/More", "Sample/More/Deep", "The app menu path 'Sample/More' is an entry, and the path 'Sample/More/Deep' makes it a submenu; "
        + "give one of them another name. (Parameter 'entry')")]
    [Arguments("Sample/A/B/C", "Sample/a/b", "The app menu path 'Sample/a/b' is an entry, and the path 'Sample/A/B/C' makes it a submenu; "
        + "give one of them another name. (Parameter 'entry')")]
    [Arguments("Sample/Entry", "SAMPLE/entry", "The app menu path 'SAMPLE/entry' names the same entry as the path 'Sample/Entry'. (Parameter 'entry')")]
    public async Task ShellBuilderRefusesAPathOnTheNodeOfAnEarlierEntryNamingBoth(string first, string second,
        string message)
    {
        ShellBuilder builder = new(new WebRegistrations(), "Sample");
        builder.AddMenuEntry(new AppMenuEntry(first, LocalText.Fixed("First"), null, null, "Sample"));

        await Assert.That(() => builder.AddMenuEntry(new AppMenuEntry(second, LocalText.Fixed("Second"), null, null, "Sample")))
            .Throws<ArgumentException>().WithMessage(message);
    }

    [Test]
    public async Task ShellBuilderAcceptsSiblingsAndASharedSubmenu()
    {
        WebRegistrations web = new();
        ShellBuilder builder = new(web, "Sample");
        builder.AddMenuEntry(new AppMenuEntry("Sample/More/A", LocalText.Fixed("A"), null, null, "Sample"));
        builder.AddMenuEntry(new AppMenuEntry("Sample/More/B", LocalText.Fixed("B"), null, null, "Sample"));
        builder.AddMenuEntry(new AppMenuEntry("Sample/Morex", LocalText.Fixed("Morex"), null, null, "Sample"));

        builder.Commit();

        await Assert.That(web.Shell.Menu.Length).IsEqualTo(3);
    }

    [Test]
    public async Task KeysOfAPluginCollideOnlyWithinThatPlugin()
    {
        MenuContribution leaf = _Plugin("Tools", "Tools");
        MenuContribution deeper = _Plugin("Tools/Wave", "Tools");
        MenuContribution otherPlugin = _Plugin("Tools/Wave", "Tools", "other.plugin");
        MenuContribution application = _App("Sample/Tools");

        string? same = AppMenuTree.CheckKeys([leaf], deeper);
        string? apart = AppMenuTree.CheckKeys([leaf, application], otherPlugin);

        await Assert.That(same).IsEqualTo("The app menu path 'Tools' is an entry, and the path 'Tools/Wave' makes it a submenu; give one of them another name.");
        await Assert.That(apart).IsNull();
        await Assert.That(AppMenuTree.CheckKeys([], leaf)).IsNull();
        await Assert.That(() => AppMenuTree.CheckKeys(null!, leaf)).Throws<ArgumentNullException>();
        await Assert.That(() => AppMenuTree.CheckKeys([], null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ApplicationPathNineLevelsDeepIsRefusedWithTheDepthSentence() =>
        await Assert.That(AppMenuTree.CheckApplicationPath("Sample/1/2/3/4/5/6/7/8/9/Entry")).IsEqualTo(
            "The app menu path 'Sample/1/2/3/4/5/6/7/8/9/Entry' is 9 submenu levels deep; at most 8 are allowed below its branch.");

    [Test]
    public async Task PluginPathShapeAndDepthSentences()
    {
        await Assert.That(AppMenuTree.CheckPluginPath("1/2/3/4/5/6/7/8/9/Wave")).IsEqualTo(
            "The app menu path '1/2/3/4/5/6/7/8/9/Wave' is 9 submenu levels deep; at most 8 are allowed below its branch.");
        await Assert.That(AppMenuTree.CheckPluginPath("Tools//Wave")).IsEqualTo(
            "The app menu path 'Tools//Wave' of a plugin needs an entry, each segment 1 to 64 characters, inside the plugin's branch.");
        await Assert.That(AppMenuTree.CheckPluginPath("")).IsEqualTo("A plugin's app menu entry needs a path such as Name.");
    }

    [Test]
    [Arguments("Sample", null)]
    [Arguments("Sample/Counters", null)]
    [Arguments("SAMPLE/1/2/3/4/5/6/7/8", null)]
    [Arguments("Sample/1/2/3/4/5/6/7/8/9",
        "The app menu path 'Sample/1/2/3/4/5/6/7/8/9' is 9 submenu levels deep; at most 8 are allowed below its branch.")]
    [Arguments("Sample//Counters", "The app menu submenu path 'Sample//Counters' needs segments of 1 to 64 characters.")]
    [Arguments(" ", "The app menu submenu path ' ' needs segments of 1 to 64 characters.")]
    [Arguments("", "An app menu submenu needs a path such as Sample/Name.")]
    [Arguments(null, "An app menu submenu needs a path such as Sample/Name.")]
    [Arguments("Help/More", "The app menu path 'Help/More' starts with the reserved branch Help; an application adds entries under its own branch, "
        + "for example Sample/More.")]
    public async Task ApplicationSubmenuPathCountsItsOwnSegmentAsALevel(string? path, string? problem) =>
        await Assert.That(AppMenuTree.CheckApplicationSubmenuPath(path)).IsEqualTo(problem);

    [Test]
    [Arguments("Tools", null)]
    [Arguments("1/2/3/4/5/6/7/8", null)]
    [Arguments("1/2/3/4/5/6/7/8/9", "The app menu path '1/2/3/4/5/6/7/8/9' is 9 submenu levels deep; at most 8 are allowed below its branch.")]
    [Arguments("Tools/", "The app menu submenu path 'Tools/' of a plugin needs segments of 1 to 64 characters inside the plugin's branch.")]
    [Arguments("", "A plugin's app menu submenu needs a path such as Name.")]
    [Arguments(null, "A plugin's app menu submenu needs a path such as Name.")]
    public async Task PluginSubmenuPathCountsItsOwnSegmentAsALevel(string? path, string? problem) =>
        await Assert.That(AppMenuTree.CheckPluginSubmenuPath(path)).IsEqualTo(problem);

    [Test]
    public async Task DepthProblemNamesTheClippedPathTheDepthAndTheBound()
    {
        string longPath = "Sample/" + new string('a', 70);

        string sentence = AppMenuTree.DepthProblem(longPath, 12);

        await Assert.That(sentence).IsEqualTo(Invariant($"The app menu path 'Sample/{new string('a', 57)}…' is 12 submenu levels deep; ")
            + "at most 8 are allowed below its branch.");
        await Assert.That(static () => AppMenuTree.DepthProblem(null!, 9)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task IsDepthProblemTellsTheDepthSentenceApartFromTheOthers()
    {
        await Assert.That(AppMenuTree.IsDepthProblem(AppMenuTree.CheckPluginPath("1/2/3/4/5/6/7/8/9/Wave")!)).IsTrue();
        await Assert.That(AppMenuTree.IsDepthProblem(AppMenuTree.CheckPluginPath("Tools//Wave")!)).IsFalse();
        await Assert.That(AppMenuTree.IsDepthProblem(AppMenuTree.CheckPluginPath("")!)).IsFalse();
        await Assert.That(static () => AppMenuTree.IsDepthProblem(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task SubmenuIconNameHasOneToSixtyFourCharacters()
    {
        await Assert.That(AppMenuTree.CheckSubmenuIcon(_Submenu("Sample/More"))).IsNull();
        await Assert.That(AppMenuTree.CheckSubmenuIcon(_Submenu("Sample/More") with { Icon = new string('i', 64) })).IsNull();
        await Assert.That(AppMenuTree.CheckSubmenuIcon(_Submenu("Sample/More") with { Icon = string.Empty })).IsEqualTo(
            "The icon name of the app menu submenu 'Sample/More' has 1 to 64 characters.");
        await Assert.That(AppMenuTree.CheckSubmenuIcon(_Submenu("Sample/More") with { Icon = new string('i', 65) })).IsEqualTo(
            "The icon name of the app menu submenu 'Sample/More' has 1 to 64 characters.");
        await Assert.That(static () => AppMenuTree.CheckSubmenuIcon(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task DeclaredSubmenuTakesItsLabelIconAndTooltipInAnyCase()
    {
        AppMenuSubmenu more = _Submenu("sample/MORE") with { Icon = Icons.Hash, Tooltip = LocalText.Fixed("More things") };
        AppMenuSubmenu deep = _Submenu("Sample/More/Deep");
        AppMenuInput input = _Input([_App("Sample/More/Deep/Leaf"), _App("Sample/Entry")]) with { Submenus = [_AppSubmenu(more), _AppSubmenu(deep)] };

        MenuNode sample = _Sample(AppMenuTree.Build(input));
        MenuNode moreNode = sample.Children.Single(static node => node.Key == "app/sample/more");
        MenuNode deepNode = moreNode.Children.Single();

        await Assert.That(moreNode.Label).IsEqualTo("Label of sample/MORE");
        await Assert.That(moreNode.Icon).IsEqualTo(Icons.Hash);
        await Assert.That(moreNode.Tooltip).IsEqualTo("More things");
        await Assert.That(deepNode.Label).IsEqualTo("Label of Sample/More/Deep");
        await Assert.That(deepNode.Icon).IsNull();
        await Assert.That(deepNode.Tooltip).IsNull();
        await Assert.That(sample.Label).IsEqualTo("Sample");
        await Assert.That(sample.Icon).IsNull();
    }

    [Test]
    public async Task DeclarationWithoutAnEntryUnderItCreatesNoNode()
    {
        AppMenuInput input = _Input([_App("Sample/Entry")]) with
        {
            Submenus = [_AppSubmenu(_Submenu("Sample/Counters")), _AppSubmenu(_Submenu("Other/More")), _AppSubmenu(_Submenu("Sample/Entry"))],
        };

        ImmutableArray<MenuNode> top = AppMenuTree.Build(input);
        MenuNode sample = _Sample(top);

        await Assert.That(top.Select(static node => node.Key)).IsEquivalentTo(["app/sample", "profiles"], CollectionOrdering.Matching);
        await Assert.That(sample.Children.Select(static node => node.Key)).IsEquivalentTo(["app/sample/entry"]);
        await Assert.That(sample.Children[0].Label).IsEqualTo("Entry");
        await Assert.That(sample.Children[0].Role).IsEqualTo(MenuItemRole.Item);
    }

    [Test]
    public async Task DeclarationOfTheBranchItselfGivesTheBranchItsParts()
    {
        AppMenuInput input = _Input([_App("Sample/Entry")]) with { Submenus = [_AppSubmenu(_Submenu("Sample") with { Icon = Icons
            .Add })] };

        MenuNode sample = _Sample(AppMenuTree.Build(input));

        await Assert.That(sample.Label).IsEqualTo("Label of Sample");
        await Assert.That(sample.Icon).IsEqualTo(Icons.Add);
    }

    [Test]
    public async Task PluginDeclarationFindsItsSubmenuOnlyInsideItsOwnBranch()
    {
        SubmenuContribution tools = new(_Submenu("Tools") with { Tooltip = LocalText.Fixed("Tools tip") }, "Sample plugin", FromPlugin: true, "sample.plugin");
        SubmenuContribution other = new(_Submenu("Tools") with { Icon = Icons.Add }, "Other", FromPlugin: true, "other.plugin");
        AppMenuInput input = _Input([_Plugin("Tools/Wave", "Sample plugin"), _App("Tools/Entry")]) with { Submenus = [tools, other] };

        ImmutableArray<MenuNode> top = AppMenuTree.Build(input);
        MenuNode pluginTools = top.Single(static node => node.Key == "plugin/sample.plugin").Children.Single();
        MenuNode applicationBranch = top.Single(static node => node.Key == "app/tools");

        await Assert.That(pluginTools.Key).IsEqualTo("plugin/sample.plugin/tools");
        await Assert.That(pluginTools.Label).IsEqualTo("Label of Tools");
        await Assert.That(pluginTools.Tooltip).IsEqualTo("Tools tip");
        await Assert.That(pluginTools.Icon).IsNull();
        await Assert.That(applicationBranch.Label).IsEqualTo("Tools");
        await Assert.That(top.Any(static node => node.Key == "plugin/other.plugin")).IsFalse();
    }

    [Test]
    public async Task UnknownSubmenuIconShowsTheNeutralIconWithOneWarningNamingTheSubmenu()
    {
        ShellContributions failures = new();
        RecordingSink messages = new();
        AppMenuInput input = _Input([_App("Sample/More/Leaf")]) with
        {
            Submenus = [_AppSubmenu(_Submenu("Sample/More") with { Icon = "no-such-submenu-icon" })],
            Failures = failures,
            Messages = messages,
        };

        MenuNode more = _Sample(AppMenuTree.Build(input)).Children.Single();
        _ = AppMenuTree.Build(input);

        await Assert.That(more.Icon).IsEqualTo(Icons.File);
        await Assert.That(messages.Entries.Single()).IsEqualTo((MessageType.Warning, "Sample Application",
            "App menu submenu Sample/More: unknown icon 'no-such-submenu-icon'; the neutral icon is shown."));
    }

    [Test]
    public async Task AnApplicationIconOfTheRunsCatalogIsKeptOnEntriesAndSubmenusWithoutAWarning()
    {
        RecordingSink messages = new();
        IconCatalog icons = new(new Dictionary<string, IconDrawing>(StringComparer.Ordinal)
        {
            ["test.mark"] = new(IconCatalog.DefaultViewBox, "<path d=\"M4 12h16\"/>"),
        });
        AppMenuInput input = _Input([_WithIcon("Sample/More/Leaf", "test.mark")]) with
        {
            Submenus = [_AppSubmenu(_Submenu("Sample/More") with { Icon = "test.mark" })],
            Messages = messages,
        };

        MenuNode withCatalog = _Sample(AppMenuTree.Build(input with { Icons = icons })).Children.Single();
        MenuNode bundledOnly = _Sample(AppMenuTree.Build(input)).Children.Single();

        await Assert.That(withCatalog.Icon).IsEqualTo("test.mark");
        await Assert.That(withCatalog.Children.Single().Icon).IsEqualTo("test.mark");
        await Assert.That(bundledOnly.Icon).IsEqualTo(Icons.File);
        await Assert.That(bundledOnly.Children.Single().Icon).IsEqualTo(Icons.File);
        await Assert.That(messages.Entries.Count).IsEqualTo(2);
    }

    [Test]
    [Arguments(null, null)]
    [Arguments(Icons.Rotate, Icons.Rotate)]
    [Arguments("test.mark", "test.mark")]
    [Arguments("no-such-icon", Icons.File)]
    public async Task AnEntryOfAnActionShowsTheActionsIconOrTheNeutralIconForAnUnknownName(string? icon, string? shown)
    {
        IconCatalog icons = new(new Dictionary<string, IconDrawing>(StringComparer.Ordinal)
        {
            ["test.mark"] = new(IconCatalog.DefaultViewBox, "<path d=\"M4 12h16\"/>"),
        });
        MenuContribution named = new(new AppMenuEntry("Sample/Reset", LocalText.Fixed("Reset"), null, null, "Sample") { Action = "test.reset" },
            "Sample Application", FromPlugin: false);
        SubjectAction action = new(new ActionDefinition("test.reset", LocalText.Fixed("Reset to 0"), icon, LocalText.Fixed("Reset it"), null,
            "test.reset", static _ => "{}"), "App", null, new ActionState(), "{}", null);
        AppMenuInput input = _Input([named]) with { Icons = icons, Actions = (_, _) => action };

        MenuNode entry = _Sample(AppMenuTree.Build(input)).Children.Single();

        await Assert.That(entry.Icon).IsEqualTo(shown);
    }

    [Test]
    public async Task ShellBuilderPublishesItsSubmenuDeclarationsAtCommit()
    {
        WebRegistrations web = new();
        ShellBuilder builder = new(web, "Sample");
        AppMenuSubmenu counters = _Submenu("Sample/Counters") with { Icon = Icons.Hash };
        builder.AddMenuSubmenu(counters);
        builder.AddMenuSubmenu(_Submenu("Sample"));
        ImmutableArray<SubmenuContribution> before = web.Shell.Submenus;

        builder.Commit();

        await Assert.That(before).IsEmpty();
        await Assert.That(web.Shell.Submenus.Select(static declared => declared.Submenu.Path)).IsEquivalentTo(["Sample/Counters", "Sample"],
            CollectionOrdering.Matching);
        await Assert.That(web.Shell.Submenus[0]).IsEqualTo(new SubmenuContribution(counters, "Sample", FromPlugin: false,
            WebMessages.ApplicationOwner));
    }

    [Test]
    [Arguments("Sample/1/2/3/4/5/6/7/8/9",
        "The app menu path 'Sample/1/2/3/4/5/6/7/8/9' is 9 submenu levels deep; at most 8 are allowed below its branch. (Parameter 'submenu')")]
    [Arguments("Help/More", "The app menu path 'Help/More' starts with the reserved branch Help; an application adds entries under its own branch, "
        + "for example Sample/More. (Parameter 'submenu')")]
    [Arguments("Sample/", "The app menu submenu path 'Sample/' needs segments of 1 to 64 characters. (Parameter 'submenu')")]
    public async Task ShellBuilderRefusesASubmenuPathBreakingTheRule(string path, string message)
    {
        ShellBuilder builder = new(new WebRegistrations(), "Sample");

        await Assert.That(() => builder.AddMenuSubmenu(_Submenu(path))).Throws<ArgumentException>().WithMessage(
            message);
    }

    [Test]
    public async Task ShellBuilderRefusesASubmenuDeclaredTwiceInAnyCaseAndAnEmptyIconName()
    {
        ShellBuilder builder = new(new WebRegistrations(), "Sample");
        builder.AddMenuSubmenu(_Submenu("Sample/Counters"));

        await Assert.That(() => builder.AddMenuSubmenu(_Submenu("SAMPLE/counters"))).Throws<ArgumentException>()
            .WithMessage("The app menu submenu 'SAMPLE/counters' is declared twice. (Parameter 'submenu')");
        await Assert.That(() => builder.AddMenuSubmenu(_Submenu("Sample/Other") with { Icon = string.Empty }))
            .Throws<ArgumentException>()
            .WithMessage("The icon name of the app menu submenu 'Sample/Other' has 1 to 64 characters. (Parameter 'submenu')");
    }

    [Test]
    public async Task ShellBuilderRefusesANullSubmenuOrLabel()
    {
        ShellBuilder builder = new(new WebRegistrations(), "Sample");

        await Assert.That(() => builder.AddMenuSubmenu(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => builder.AddMenuSubmenu(new AppMenuSubmenu("Sample/More", null!))).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task SubmenuAfterBuildIsRefused()
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--no-browser"], SampleApplication.CreateIdentity());
        _ = builder.Build();

        await Assert.That(() => builder.Shell.AddMenuSubmenu(_Submenu("Sample/Late"))).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task ContributionsWithSubmenusOnlyAddThemAndRaiseChanged()
    {
        ShellContributions shell = new();
        int raised = 0;
        shell.Changed += (_, _) => raised++;
        SubmenuContribution declared = _AppSubmenu(_Submenu("Sample/More"));

        shell.Add([], [], [], raise: true, [declared]);
        shell.Add([], [], [], raise: true);

        await Assert.That(shell.Submenus).IsEquivalentTo([declared]);
        await Assert.That(raised).IsEqualTo(1);
    }

    /// <summary>A submenu declaration whose label reads <c>Label of {path}</c>.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The declaration.</returns>
    private static AppMenuSubmenu _Submenu(string path) => new(path, LocalText.Fixed("Label of " + path));

    /// <summary>A submenu declaration of the application.</summary>
    /// <param name="submenu">The declaration.</param>
    /// <returns>The contribution.</returns>
    private static SubmenuContribution _AppSubmenu(AppMenuSubmenu submenu) => new(submenu, "Sample Application", FromPlugin: false, "Sample");

    /// <summary>The top-level branch Sample of a tree.</summary>
    /// <param name="top">The top-level nodes.</param>
    /// <returns>The branch.</returns>
    private static MenuNode _Sample(ImmutableArray<MenuNode> top) => top.Single(static node => node.Key == "app/sample");

    /// <summary>A contribution with an enabled state check.</summary>
    /// <param name="contribution">The contribution.</param>
    /// <param name="state">The check.</param>
    /// <returns>The contribution with the check.</returns>
    private static MenuContribution _WithState(MenuContribution contribution, Func<MenuEntryState> state) =>
        contribution with { Entry = contribution.Entry with { State = state } };

    /// <summary>An application entry in a group.</summary>
    /// <param name="path">The path.</param>
    /// <param name="group">The group.</param>
    /// <returns>The contribution.</returns>
    private static MenuContribution _InGroup(string path, int group)
    {
        MenuContribution entry = _App(path);
        return entry with { Entry = entry.Entry with { Group = group } };
    }

    /// <summary>An application entry with an icon.</summary>
    /// <param name="path">The path.</param>
    /// <param name="icon">The icon name.</param>
    /// <returns>The contribution.</returns>
    private static MenuContribution _WithIcon(string path, string icon)
    {
        MenuContribution entry = _App(path);
        return entry with { Entry = entry.Entry with { Icon = icon } };
    }

    /// <summary>An application entry under <paramref name="path"/>.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The contribution.</returns>
    private static MenuContribution _App(string path) =>
        new(new AppMenuEntry(path, LocalText.Fixed(path.Split('/')[^1]), "app.run", null, "Sample"), "Sample Application", FromPlugin: false);

    /// <summary>A plugin entry under <paramref name="path"/> inside the branch of the plugin
    /// <paramref name="name"/>.</summary>
    /// <param name="path">The path inside the plugin's branch.</param>
    /// <param name="uiName">The plugin's UI name.</param>
    /// <param name="name">The plugin's unique name (the entry's owner).</param>
    /// <returns>The contribution.</returns>
    private static MenuContribution _Plugin(string path, string uiName, string name = "sample.plugin") =>
        new(new AppMenuEntry(path, LocalText.Fixed(path.Split('/')[^1]), "plugin.run", null, name), uiName, FromPlugin: true);

    /// <summary>The input with English texts, the profile <c>default</c>, and every base page visible.</summary>
    /// <param name="contributions">The entries.</param>
    /// <returns>The input.</returns>
    private static AppMenuInput _Input(ImmutableArray<MenuContribution> contributions) =>
        new(new BaseTexts(), ["default"], "default", contributions, [], static text => text.Resolve(_Registry, "en"));

    /// <summary>The top-level Profiles branch of a tree.</summary>
    /// <param name="top">The top-level nodes.</param>
    /// <returns>The branch.</returns>
    private static MenuNode _Profiles(ImmutableArray<MenuNode> top) => top.Single(static node => node.Key == "profiles");

    /// <summary>Collects every node of a tree, depth first.</summary>
    /// <param name="nodes">The nodes of one level.</param>
    /// <param name="all">Receives the nodes.</param>
    private static void _Collect(ImmutableArray<MenuNode> nodes, List<MenuNode> all)
    {
        foreach (MenuNode node in nodes)
        {
            all.Add(node);
            _Collect(node.Children, all);
        }
    }

    /// <summary>An empty registry: the test labels are fixed texts.</summary>
    private static readonly TextRegistry _Registry = new();
}
