// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application;

/// <summary>The sample application: one item for each extension point of the base, so a developer sees each in a
/// running
/// application and the UI tests find each.</summary>
/// <remarks>The registrations live in one public method so the in-process tests configure the same application.
/// Stateless.
/// Sync: docs/guides/base-app.md § Extension points (one row per extension point below);
/// NetworkInspector.BaseApp.UiTest SampleExtensionPointsTests.SampleExtensionPointsShowUp (one assert per extension
/// point below).</remarks>
public static class SampleApplication
{
    /// <summary>The sample's application plugin folder, relative to its base directory.</summary>
    internal const string SamplePluginFolder = "plugins/sample";

    /// <summary>The web address of the repository that holds the sample and its documents; a document's address is this
    /// plus
    /// <c>/blob/main/</c> and its path.</summary>
    /// <remarks>Sync: <c>RepositoryUrl</c> of Directory.Build.props (the same repository).</remarks>
    internal const string RepositoryLink = "https://github.com/DevAM-Tools/NetworkInspector";

    /// <summary>The sample's identity: name Sample.Application, display name Sample Application, folder
    /// SampleApplication.</summary>
    /// <returns>The identity.</returns>
    public static ApplicationIdentity CreateIdentity() =>
        ApplicationIdentity.FromEntryAssembly("Sample.Application", "Sample Application", "SampleApplication");

    /// <summary>Adds the sample's texts, settings, commands, actions, pages, services, plugin kind, and plugin folder
    /// to
    /// <paramref name="builder"/>.</summary>
    /// <param name="builder">The builder.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    public static void Configure(BaseApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // --desktop shows the UI in a desktop window (NetworkInspector.BaseApp.Desktop).
        builder.UseDesktop();
        SampleCounter counter = new();
        SampleTexts english = new();
        SampleTextsGerman german = new();
        builder.Services.AddSingleton(counter);
        builder.Services.AddHostedService<SampleCounterLogging>();
        builder.Core.Texts.Add(english, SampleOwner.Name);
        builder.Core.Texts.AddTranslation<SampleTexts>("de", german, SampleOwner.Name);

        // The sample adopts the base look, changes one token, and adds its own unlayered sheet: the base look is
        // optional.
        builder.Shell.Style.Override("accent", "#2e7d32", "#1b5e20");
        builder.Shell.Style.AddStylesheet("sample.css");

        // The sample's own icon, the flask of its counters: the Counter page, New counter, the Counters submenu, and a
        // Gallery tool
        // name it like a bundled icon.
        builder.Shell.AddIcon(SampleIcons.FlaskName, SampleIcons.Flask);
        builder.Core.Settings.Add(SettingScopeId.Application, SampleOwner.Name, SampleSettings.Register);
        builder.Core.Commands.Add(SampleCommands.CounterAdd, counter.AddAsync, SampleOwner.Name);
        builder.Core.Commands.Add(SampleCommands.CounterFail, SampleCounter.FailAsync, SampleOwner.Name);
        SampleDemo demo = new();
        builder.Core.Composed += demo.Attach;
        builder.Core.Commands.Add(SampleCommands.DemoStart, demo.StartAsync, SampleOwner.Name);
        builder.Core.Commands.Add(SampleExtraCommands.JobFail, demo.FailAsync, SampleOwner.Name);
        builder.Core.Status.AddField("sampleCounter", counter.Read, SampleOwner.Name);

        // The log file of this run as a status field: no base command names it, and the debugging guide reads it from
        // app.status.
        SampleLogFile logFile = new();
        builder.Core.Composed += logFile.Attach;
        builder.Core.Status.AddField("sampleLogFile", logFile.Read, SampleOwner.Name);

        // The close-confirmation line: what closing the application loses (the close question and app.exit list it).
        builder.Core.CloseImpact.Add(counter.CloseImpact, SampleOwner.Name);

        // Closing work: runs first on every exit (Exit, app.exit, the window's close, Ctrl+C), while the jobs and the
        // UI state are still
        // there, and writes "closed cleanly" to the log.
        SampleClosing closing = new();
        builder.Core.Composed += closing.Attach;
        builder.Core.Closing.Add(SampleClosing.Name, closing.FlushAsync, SampleOwner.Name);
        builder.Core.Commands.Add(SampleCommands.CounterReset, counter.ResetAsync, SampleOwner.Name);
        builder.Core.Composed += counter.Attach;

        // The action Reset to 0 of the subject kind counter (a target kind, declared below): the reset above for the
        // counter of the
        // subject, disabled at 0 with its reason. The sample plugin adds its own action for counters.
        builder.Actions.AddAction(counter.ResetAction());
        builder.Core.Commands.Add(SampleCommands.CounterBurst, counter.BurstAsync, SampleOwner.Name);
        PluginSetup plugins = builder.EnablePlugins();
        plugins.AddKind<ISamplePlugin, SamplePluginBuilder>("sample", SamplePluginBuilder.Create);

        // The sample's own plugin folder next to the executable: its demo plugin loads by default, before
        // plugins.paths.
        // Sync: the target _CopySamplePluginFolder of Sample.Application.csproj
        // (and the copies of the test project files).
        plugins.AddApplicationFolder(SamplePluginFolder);
        builder.Pages.Add<CounterPage>(SamplePages.Counter);
        builder.Pages.Add<ListsPage>(SamplePages.Lists);
        builder.Pages.Add<TenListsPage>(SamplePages.TenLists);
        builder.Pages.StartPage = SamplePages.Counter.Id;
        builder.Services.AddSingleton<GrowingFeed>();
        builder.Services.AddSingleton<TenFeeds>();

        // Run-time pages: their views exist from the start; sample.page.add and sample.page.remove add and remove the
        // pages.
        SampleRuntimePages runtimePages = new(builder.Core.Pages);
        foreach (string id in SampleRuntimePages.Ids)
        {
            builder.Pages.AddView<CounterPage>(id);
        }

        builder.Core.Commands.Add(SampleCommands.PageAdd, runtimePages.AddAsync, SampleOwner.Name);
        builder.Core.Commands.Add(SampleCommands.PageRemove, runtimePages.RemoveAsync, SampleOwner.Name);

        // Popups: the view state part, the rename popup, the New counter form, the import, and a counting job.
        SamplePopups popups = new(builder);
        builder.Services.AddSingleton(popups);

        // Where the import's file browser starts: its own start folder (null) unless a test registers another record
        // after this one.
        builder.Services.AddSingleton(new SampleImportStart(null));
        builder.Core.Composed += popups.Attach;
        builder.Popups.Add<RenamePopup, RenameParameters, RenameResult>(SamplePopups.Rename);
        builder.Popups.AddOptionForm(SamplePopups.NewCounter);

        // The dashboard: counter and clock widgets, the counter's creation popup, and the default layout A, B, C, D.
        SampleWidgets.Configure(builder);
        builder.Core.Commands.Add(SamplePopupCommands.CounterRename, popups.RenameAsync, SampleOwner.Name);
        builder.Core.Commands.Add(SamplePopupCommands.CounterCreate, popups.CreateAsync, SampleOwner.Name);
        builder.Core.Commands.Add(SamplePopupCommands.CounterRemove, popups.RemoveAsync, SampleOwner.Name);

        // The live app menu branch Sample ▸ Counters: one entry per named counter, added and removed with the counters.
        builder.Services.AddHostedService(provider => new SampleCountersMenu(provider
            .GetRequiredService<AppMenuEntries>(), builder.Core.UiState,
            popups.View));
        builder.Core.Commands.Add(SamplePopupCommands.Import, popups.ImportAsync, SampleOwner.Name);
        builder.Core.Commands.Add(SamplePopupCommands.JobCount, popups.CountAsync, SampleOwner.Name);

        // Messages and a secret.
        SampleExtras extras = new();
        builder.Core.Composed += extras.Attach;
        builder.Core.Commands.Add(SampleExtraCommands.MessagesEmit, extras.EmitAsync, SampleOwner.Name);
        builder.Core.Commands.Add(SampleExtraCommands.SecretSet, SampleExtras.SecretAsync, SampleOwner.Name);

        // Instances: target kind and scope kind counter (UI name Counter), instances counter:1 and counter:2 with
        // display names
        // and colors, each with sample.counter.step and sample.counter.resetValue (counter 2 in a manager of the
        // sample's own). The
        // kind's reset is sample.counter.restart: after it answers ok, the counter's values that wait for a reset take
        // effect.
        // Sync: SampleCounter.Restart (the command must stay targeted at counter, or the start is refused).
        SampleInstances instances = new();
        builder.Core.Commands.AddTargetKind(SampleInstances.Kind, LocalText.Of<SampleTexts>(static t => t.CounterKind),
            SampleOwner.Name,
            resetCommand: SampleCounter.Restart.Name);
        builder.Core.Commands.Add(SampleCounter.Restart, counter.RestartAsync, SampleOwner.Name);
        builder.Core.Settings.AddScopeKind(SampleInstances.Kind, SampleOwner.Name);
        builder.Core.Settings.Add(new SettingScopeId(SampleInstances.Kind, null), SampleOwner.Name, SampleInstances
            .RegisterCounterScope);
        builder.Core.Composed += instances.Attach;
        builder.Services.AddHostedService(_ => instances);
        builder.Core.Commands.Add(SampleCommands.InstanceEnd, instances.EndAsync, SampleOwner.Name);
        builder.Core.Commands.Add(SampleCommands.InstanceStep, instances.StepAsync, SampleOwner.Name);

        // The Gallery's entry list: target kind entry; the tools of an entry run these demo commands on entry:<number>.
        builder.Core.Commands.AddTargetKind(SampleEntryCommands.Kind, LocalText.Of<SampleTexts>(static t => t
            .EntryKind), SampleOwner.Name);
        builder.Core.Commands.Add(SampleEntryCommands.Restart, static (_, _) => ValueTask.FromResult(CommandResult
            .Ok<Done>(new())), SampleOwner.Name);
        builder.Core.Commands.Add(SampleEntryCommands.Remove, static (_, _) => ValueTask.FromResult(CommandResult
            .Ok<Done>(new())), SampleOwner.Name);

        // The shell: a status item, app menu entries in the branch Sample, and the sample's parts of Welcome and About.
        new SampleCounterStatus(counter).Declare(builder);
        builder.Shell.AddMenuEntry(new AppMenuEntry("Sample/Sample counter", LocalText.Of<SampleTexts>(static t => t.SampleCounterEntry),
            SampleCommands.CounterAdd.Name, "{\"amount\":1}", SampleOwner.Name));

        // The New counter form from any page (the dashboard has no button of its own): ui.popup.open with the declared
        // defaults.
        builder.Shell.AddMenuEntry(new AppMenuEntry("Sample/New counter", LocalText.Of<SampleTexts>(static t => t.NewCounter), "ui.popup.open",
            NewCounterParametersJson(), SampleOwner.Name)
        {
            Icon = SampleIcons.FlaskName,
        });

        // An entry four submenu levels below the branch: the nesting a person walks level by level in the menu and in
        // the drawer.
        builder.Shell.AddMenuEntry(new AppMenuEntry("Sample/Demo/Level 2/Level 3/Level 4/Deep entry", LocalText.Of<SampleTexts>(static t => t.DeepEntry),
            SampleCommands.CounterAdd.Name, "{\"amount\":1}", SampleOwner.Name));

        // The parts of the live submenu Sample ▸ Counters (SampleCountersMenu adds its entries): an icon and a tooltip.
        // It shows only
        // while a named counter exists.
        builder.Shell.AddMenuSubmenu(new AppMenuSubmenu("Sample/Counters", LocalText.Of<SampleTexts>(static t => t.Counters))
        {
            Icon = SampleIcons.FlaskName,
            Tooltip = LocalText.Of<SampleTexts>(static t => t.CountersTip),
        });

        // Entries with parts read at each opening: Reset counter 1 (disabled at 0 with its reason) and, in a second
        // group, Count on
        // start (an icon, a tooltip, and a check mark that follows the setting sample.countOnStart).
        new SampleMenu(counter).Declare(builder);
        builder.Shell.SetWelcomeContent<SampleWelcome>();
        builder.Shell.SetAboutContent<SampleAbout>();

        // The Demo page: one page whose sections let a person try messages, jobs, and popups from the UI (each runs
        // commands with
        // origin ui), and the job with a very long status it starts.
        builder.Pages.Add<DemoPage>(SamplePages.Demo);
        builder.Core.Commands.Add(SamplePopupCommands.JobLongStatus, popups.LongStatusAsync, SampleOwner.Name);

        // The Gallery: a page that draws its own top row with a classic menu bar, one card per base component, and the
        // guide under
        // Help that opens it.
        builder.Pages.Add<GalleryPage>(SamplePages.Gallery);

        // The developer page: what an agent reads (UI state, log, Errors, command log with replay, plugin faults), only
        // in the sample.
        builder.Pages.Add<DeveloperPage>(SamplePages.Developer);
        builder.Shell.AddGuide("tour", LocalText.Of<SampleTexts>(static t => t.GalleryTour), "ui.navigate", "{\"page\":\"gallery\"}");

        // Help ▸ Debugging guide opens the developer page, which links the guide: the base has no command that opens an
        // external
        // address, and the page's link leaves through a new tab (web) or the external opener (desktop).
        builder.Shell.AddGuide("debugging", LocalText.Of<SampleTexts>(static t => t.DebuggingGuide), "ui.navigate", "{\"page\":\"developer\"}");
    }

    /// <summary>The parameters of <c>ui.popup.open</c> that open the New counter form with its declared
    /// defaults.</summary>
    /// <returns>The JSON text.</returns>
    /// <remarks>One home for the app menu entry and the Gallery's File ▸ New counter.</remarks>
    internal static string NewCounterParametersJson()
    {
        JsonObject newCounter = new()
        {
            ["type"] = SamplePopups.NewCounter.Popup.Id,
            ["parameters"] = JsonSerializer.SerializeToNode<OptionFormParameters>(new(), BaseJson.Options),
        };
        return newCounter.ToJsonString();
    }
}

/// <summary>The sample's status field <c>sampleLogFile</c>: the newest log file of the settings folder, which is the
/// file of this run.</summary>
/// <remarks>Why the newest file: the base writes one file per start and names it by start time and process id, but no
/// command answers
/// its path; the developer page finds it the same way (<see cref="DeveloperPage.NewestLog"/>). Thread safety: the
/// composition is
/// published once with <see cref="Volatile"/>; <see cref="Read"/> runs on any thread.
/// Sync: docs/guides/debugging.md § Steps, A page fails (the field name).</remarks>
internal sealed class SampleLogFile
{
    /// <summary>The composition, once composed; null before.</summary>
    private CoreComposition? _Composition;

    /// <summary>Keeps the composition for <see cref="Read"/> (a <see cref="CoreBuilder.Composed"/> handler).</summary>
    /// <param name="composition">The composition.</param>
    public void Attach(CoreComposition composition) => Volatile.Write(ref _Composition, composition);

    /// <summary>The full path of the newest <c>*.log</c> file in the log folder of the settings folder.</summary>
    /// <returns>The path; empty before the composition exists or while the folder holds no log file (for example with
    /// <c>log.fileEnabled</c> off from the start).</returns>
    /// <remarks>Cost: one listing of the log folder, which holds at most <c>log.files</c> files of the
    /// application.</remarks>
    public string Read()
    {
        if (Volatile.Read(ref _Composition) is not { } composition)
        {
            return string.Empty;
        }

        string? newest = DeveloperPage.NewestLog(Path.Combine(composition.SettingsFolder, DeveloperPage.LogFolder));
        return newest
            ?? string.Empty;
    }
}

/// <summary>The sample's page declarations. Immutable.</summary>
internal static class SamplePages
{
    /// <summary>The counter page.</summary>
    internal static PageDeclaration Counter { get; } = new("counter", LocalText.Of<SampleTexts>(static t => t.CounterTitle),
        SampleIcons.FlaskName,
        MenuPlace.Application, 100, ReachableBeforeAcceptance: false, ParametersType: typeof(CounterPageParameters),
            SampleOwner.Name)
    {
        Description = LocalText.Of<SampleTexts>(static t => t.CounterDescription),
    };

    /// <summary>The rail group of the pages that show the base's lists, components, and agent facts; Counter, the Demo
    /// page (and the
    /// dashboard) stay above it, ungrouped.</summary>
    internal static LocalText DemoGroup { get; } = LocalText.Of<SampleTexts>(static t => t.DemoGroup);

    /// <summary>The Demo page: messages, jobs, and popups in one page, after Counter and above the Demo
    /// group.</summary>
    /// <remarks>Every icon of the sample's pages is a Lucide name no base page uses and no other sample page uses, so a
    /// person tells
    /// the pages apart in the collapsed rail.
    /// Sync: SampleIconsTests (the UI test that reads every rail entry's icon).
    /// </remarks>
    internal static PageDeclaration Demo { get; } = new("demo", LocalText.Of<SampleTexts>(static t => t.DemoTitle), "flask-conical",
        MenuPlace.Application, 200, ReachableBeforeAcceptance: false, ParametersType: null, SampleOwner.Name);

    /// <summary>The lists page, first of the Demo group.</summary>
    internal static PageDeclaration Lists { get; } = new("lists", LocalText.Of<SampleTexts>(static t => t.ListsTitle), "rows-3",
        MenuPlace.Application, 250, ReachableBeforeAcceptance: false, ParametersType: null, SampleOwner.Name,
            Group: DemoGroup);

    /// <summary>The Ten lists page.</summary>
    internal static PageDeclaration TenLists { get; } = new("ten-lists", LocalText.Of<SampleTexts>(static t => t.TenListsTitle),
        "layout-list",
        MenuPlace.Application, 260, ReachableBeforeAcceptance: false, ParametersType: null, SampleOwner.Name,
            Group: DemoGroup);

    /// <summary>The Gallery page, after Ten lists.</summary>
    internal static PageDeclaration Gallery { get; } = new("gallery", LocalText.Of<SampleTexts>(static t => t.GalleryTitle),
        "layout-grid",
        MenuPlace.Application, 270, ReachableBeforeAcceptance: false, ParametersType: null, SampleOwner.Name,
            Group: DemoGroup);

    /// <summary>The developer page, last of the Demo group.</summary>
    internal static PageDeclaration Developer { get; } = new("developer", LocalText.Of<SampleTexts>(static t => t
        .DeveloperTitle), "bug",
        MenuPlace.Application, 290, ReachableBeforeAcceptance: false, ParametersType: null, SampleOwner.Name,
            Group: DemoGroup);
}

/// <summary>The sample's settings.</summary>
internal static class SampleSettings
{
    /// <summary>A 300-character English group description for the Settings group-description demonstration.</summary>
    internal const string LongGroupDescription =
        "This sample settings group carries a deliberately long English description of three hundred characters so a "
        + "person can see it truncated to a single line inside the group header with an ellipsis, read the entire text "
        + "in its tooltip, and verify that setting texts stay English in every single language.";

    /// <summary>Registers <c>sample.greeting</c>, <c>sample.countOnStart</c>, <c>sample.counter.startValue</c>, and
    /// demonstration groups for long and absent group descriptions.</summary>
    /// <param name="registrar">The registrar of the application scope.</param>
    public static void Register(SettingsRegistrar registrar)
    {
        registrar.RegisterGroup("sample", "Sample", "The settings of the sample application.");
        _ = registrar.RegisterStringSetting("sample.greeting", "Greeting", "sample", "Hello",
            "The greeting the sample shows.", placeholder: "e.g. Hello, world");

        // The setting behind the app menu entry Count on start (SampleMenu): off by default, so a run starts at 0.
        _ = registrar.RegisterSetting(Setting.Bool(SampleMenu.CountOnStartKey, "Count on start", "sample", false,
            "Adds one to the counter each time the sample starts."));
        DeclareStartValue(registrar);
        _ = registrar.RegisterSetting(Setting.Path("sample.importFile", "Import file", "sample", string.Empty,
            SettingPathKind.ExistingFile, ["*.json"], allowRelative: true,
            description: "Optional JSON file the sample imports.",
            placeholder: OperatingSystem.IsWindows()
                ? @"e.g. C:\data\import.json"
                : "e.g. /data/import.json"));
        _ = registrar.RegisterSetting(Setting.PathArray("sample.exportFolders", "Export folders", "sample", [],
            SettingPathKind.Folder,
            description: "Folders where the sample writes exports.",
            placeholder: OperatingSystem.IsWindows()
                ? @"e.g. C:\data\exports"
                : "e.g. /data/exports"));

        registrar.RegisterGroup("sample.longdesc", "Long description", LongGroupDescription);
        _ = registrar.RegisterBoolSetting("sample.longdesc.flag", "Example flag", "sample.longdesc", false,
            "An example flag inside the group with a 300-character description.");

        registrar.RegisterGroup("sample.nodesc", "No description", null);
        _ = registrar.RegisterBoolSetting("sample.nodesc.flag", "Example flag", "sample.nodesc", false,
            "An example flag inside a group without a description.");
    }

    /// <summary>Declares the fields of the <c>New counter</c> form: <c>sample.counter.name</c> and
    /// <c>sample.counter.startValue</c>.
    /// Sync: the properties of <see cref="NewCounterResult"/> (a key's last segment is the property).</summary>
    /// <param name="registrar">The registrar of the form's in-memory manager.</param>
    public static void DeclareNewCounter(SettingsRegistrar registrar)
    {
        registrar.RegisterGroup("sample", "Sample", "The new counter.");
        _ = registrar.RegisterStringSetting("sample.counter.name", "Name", "sample", string.Empty,
            "The name of the new counter.", placeholder: "e.g. Front door");
        DeclareStartValue(registrar);
    }

    /// <summary>Declares <c>sample.counter.startValue</c> (0 to 1,000,000): the form and the application settings share
    /// this one
    /// declaration, so the Settings page and the form give the same sentence.</summary>
    /// <param name="registrar">The registrar.</param>
    public static void DeclareStartValue(SettingsRegistrar registrar)
    {
        _ = registrar.RegisterSetting(Setting.I64("sample.counter.startValue", "Start value", "sample", 0, 0, 1_000_000,
            "The value a new counter starts with.", placeholder: "e.g. 0"));
    }
}

/// <summary>The English texts of the sample. Immutable.</summary>
public class SampleTexts : TextSet
{
    /// <summary>The title of the counter page.</summary>
    public virtual string CounterTitle => "Counter";

    /// <summary>Short description of the counter page.</summary>
    public virtual string CounterDescription => "Increment, reset, and manage the sample counter";

    /// <summary>The add button.</summary>
    public virtual string AddOne => "Add one";

    /// <summary>The counter value line (the status item); the German set leaves it untranslated on purpose (the
    /// fallback demo).</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    public virtual string CounterValue(long value) => Invariant($"Counter {value}");

    /// <summary>The tooltip of the status item <c>sample.counter</c>.</summary>
    public virtual string CounterStatusTip => "The sample counter's value";

    /// <summary>The heading of a counter view.</summary>
    /// <param name="instance">The instance number.</param>
    /// <returns>The text.</returns>
    public virtual string CounterHeading(int instance) => Invariant($"Counter {instance}");

    /// <summary>The UI name of the instance kind <c>counter</c>: the kind a person reads next to an instance's
    /// id.</summary>
    public virtual string CounterKind => "Counter";

    /// <summary>A row of the counter list and the header line of its menu.</summary>
    /// <param name="instance">The instance text.</param>
    /// <param name="name">The display name.</param>
    /// <returns>The text.</returns>
    public virtual string CounterRow(string instance, string name) => Invariant($"Counter {instance} · {name}");

    /// <summary>The UI name of the instance kind <c>entry</c> (an entry of the Gallery's entry list).</summary>
    public virtual string EntryKind => "Entry";

    /// <summary>The label of the note field.</summary>
    public virtual string Note => "Note";

    /// <summary>The context menu entry that copies the value.</summary>
    public virtual string CopyValue => "Copy value";

    /// <summary>The context menu and popover entry that resets the counter.</summary>
    public virtual string ResetCounter => "Reset counter";

    /// <summary>The toast after a copy.</summary>
    public virtual string Copied => "Copied";

    /// <summary>The toast when the browser refused the copy.</summary>
    public virtual string CopyRefused => "The browser refused to copy.";

    /// <summary>The title of the Gallery page.</summary>
    public virtual string GalleryTitle => "Gallery";

    /// <summary>The paragraph of the Gallery page.</summary>
    public virtual string GalleryIntro => "A tour of the base components.";

    /// <summary>The accessible name of the Gallery's menu bar.</summary>
    public virtual string GalleryMenu => "Gallery menu";

    /// <summary>The guide under Help that opens the Gallery.</summary>
    public virtual string GalleryTour => "Gallery tour";

    /// <summary>The guide under Help that opens the developer page with the link to the debugging guide.</summary>
    public virtual string DebuggingGuide => "Debugging guide";

    /// <summary>The developer page's link to the debugging guide in the repository.</summary>
    public virtual string DebuggingGuideLink => "Debugging guide: how to find the cause of a fault";

    /// <summary>The Gallery's menu File.</summary>
    public virtual string MenuFile => "File";

    /// <summary>The tooltip of Gallery's File ▸ New counter entry.</summary>
    public virtual string NewCounterTip => "Open a form to create a new named counter";

    /// <summary>Label of the disabled export entry in Gallery's File menu.</summary>
    public virtual string ExportCounters => "Export counters";

    /// <summary>Why Gallery's File ▸ Export counters entry is disabled.</summary>
    public virtual string ExportDisabledReason => "Nothing to export in the gallery demo";

    /// <summary>The Gallery's menu View.</summary>
    public virtual string MenuView => "View";

    /// <summary>The app menu entry that adds one.</summary>
    public virtual string SampleCounterEntry => "Sample counter";

    /// <summary>The sample's part of the Welcome page.</summary>
    public virtual string WelcomeText =>
        "The sample shows every extension point of the base: a page with a counter, a status item, and app menu entries.";

    /// <summary>The rename popup and button.</summary>
    public virtual string Rename => "Rename";

    /// <summary>The New counter form and button.</summary>
    public virtual string NewCounter => "New counter";

    /// <summary>The import button.</summary>
    public virtual string Import => "Import";

    /// <summary>The button that starts the counting job.</summary>
    public virtual string StartCounting => "Start counting";

    /// <summary>The import result.</summary>
    /// <param name="count">The imported files.</param>
    /// <returns>The text.</returns>
    public virtual string Imported(int count) => count == 1
        ? "1 file imported"
        : Invariant($"{count} files imported");

    /// <summary>The title of the lists page.</summary>
    public virtual string ListsTitle => "Lists";

    /// <summary>The label of the list choice.</summary>
    public virtual string ListKind => "List";

    /// <summary>The synthetic list.</summary>
    public virtual string Synthetic => "Synthetic";

    /// <summary>The growing list.</summary>
    public virtual string Growing => "Growing";

    /// <summary>The label of the synthetic row count.</summary>
    public virtual string RowsInList => "Rows in the list";

    /// <summary>The fault switch.</summary>
    public virtual string FailRows => "Fail rows 100 to 109";

    /// <summary>The label of the growing list's prefill.</summary>
    public virtual string StartRows => "Start rows";

    /// <summary>The label of the growing list's rate.</summary>
    public virtual string RowsPerSecond => "Rows per second";

    /// <summary>The button that reverses the growing list.</summary>
    public virtual string ReverseOrder => "Reverse order";

    /// <summary>The button that restores the growing list.</summary>
    public virtual string RestoreOrder => "Restore order";

    /// <summary>The native reference list.</summary>
    public virtual string NativeReference => "Native reference list";

    /// <summary>The selection line.</summary>
    /// <param name="count">The selected rows.</param>
    /// <returns>The text.</returns>
    public virtual string SelectedRows(long count) => Invariant($"Selected: {count:N0}");

    /// <summary>The pasted byte count.</summary>
    /// <param name="count">The bytes.</param>
    /// <returns>The text.</returns>
    public virtual string PastedBytes(long count) => Invariant($"Pasted {count:N0} bytes");

    /// <summary>The row menu entry that shows the row number.</summary>
    public virtual string ShowRowNumber => "Show row number";

    /// <summary>The disabled row menu entry.</summary>
    public virtual string Mark => "Mark";

    /// <summary>Why <see cref="Mark"/> is disabled.</summary>
    public virtual string MarkNeedsWritable => "Marking needs a writable source.";

    /// <summary>The row submenu.</summary>
    public virtual string More => "More";

    /// <summary>The submenu entry that copies the row number.</summary>
    public virtual string CopyRowNumber => "Copy row number";

    /// <summary>The toast of a row number.</summary>
    /// <param name="row">The 1-based row.</param>
    /// <returns>The text.</returns>
    public virtual string RowNumber(long row) => Invariant($"Row {row:N0}");

    /// <summary>The mixed-height list.</summary>
    public virtual string MixedHeights => "Mixed heights";

    /// <summary>The styled-rows switch.</summary>
    public virtual string StyledRows => "Styled rows";

    /// <summary>The No. column.</summary>
    public virtual string ColumnNumber => "No.";

    /// <summary>The Time column.</summary>
    public virtual string ColumnTime => "Time";

    /// <summary>The Size column.</summary>
    public virtual string ColumnSize => "Size";

    /// <summary>The Info column.</summary>
    public virtual string ColumnInfo => "Info";

    /// <summary>The Description column: a title long enough to be cut at the column's default width, so the list shows
    /// a cut column
    /// title with its tooltip.</summary>
    public virtual string ColumnDescription => "Description of the frame";

    /// <summary>One text line of a mixed-height row.</summary>
    /// <param name="row">The 1-based row.</param>
    /// <param name="line">The line, 1 to 3.</param>
    /// <returns>The text.</returns>
    public virtual string MixedLine(long row, int line) => Invariant($"Row {row:N0}, line {line}");

    /// <summary>The title of the Ten lists page.</summary>
    public virtual string TenListsTitle => "Ten lists";

    /// <summary>The accessible name of one of the ten lists.</summary>
    /// <param name="number">1 to 10.</param>
    /// <returns>The name.</returns>
    public virtual string TenListName(int number) => Invariant($"Growing list {number}");

    /// <summary>The title of the clock widget.</summary>
    public virtual string ClockTitle => "Clock";

    /// <summary>The header control of the counter widget.</summary>
    public virtual string ResetToZero => "Reset to 0";

    /// <summary>The field of the counter's creation popup.</summary>
    public virtual string StartValue => "Start value";

    /// <summary>The title of the counter's creation popup.</summary>
    public virtual string NewCounterWidget => "New counter widget";

    /// <summary>The tooltip of the time in the status line of a clock in the local zone.</summary>
    public virtual string LocalTime => "Local time";

    /// <summary>The tooltip of the time in the status line of a clock in UTC.</summary>
    public virtual string UtcTime => "UTC";

    /// <summary>The status part of a counter widget: its value as counts.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    public virtual string WidgetCounts(long value) => value == 1
        ? "1 count"
        : Invariant($"{value} counts");

    /// <summary>The first status part of a counter widget while the counting job runs.</summary>
    public virtual string Counting => "counting";

    /// <summary>The second status part of a counter widget while the counting job runs.</summary>
    /// <param name="step">The steps done.</param>
    /// <param name="steps">The steps in all.</param>
    /// <returns>The text.</returns>
    public virtual string StepsOf(int step, int steps) => Invariant($"{step} of {steps}");

    /// <summary>The status text of the demo job <c>sample.job.count</c> after each step (the Jobs page shows it on the
    /// job's
    /// entry).</summary>
    /// <param name="done">The steps done, from 1.</param>
    /// <param name="total">The steps in all.</param>
    /// <returns>The text.</returns>
    public virtual string CountingStatus(int done, int total) => Invariant($"Counting {done} of {total}");

    /// <summary>The tooltip of the counting job's steps part.</summary>
    public virtual string StepsTip => "Steps counted so far";

    /// <summary>The About row of the project site.</summary>
    public virtual string ProjectSite => "Project";

    /// <summary>The rail group of the pages that let a person try the base.</summary>
    public virtual string DemoGroup => "Demo";

    /// <summary>The title of the Demo page.</summary>
    /// <remarks>Not <c>Demo</c>: the app menu's submenu Sample ▸ Demo and the rail group Demo already carry that label,
    /// and a page
    /// title never repeats a menu label (one home per label).</remarks>
    public virtual string DemoTitle => "Demos";

    /// <summary>The heading of the Demo page's Messages section.</summary>
    public virtual string DemoMessagesHeading => "Messages";

    /// <summary>The sentence the Messages section starts with.</summary>
    public virtual string MessagesDemoIntro => "Creates messages of each type; the Messages page lists them, and an Error with an exception shows it in its details.";

    /// <summary>The button that creates an Info message.</summary>
    public virtual string DemoInfo => "Info";

    /// <summary>The button that creates a Warning message.</summary>
    public virtual string DemoWarning => "Warning";

    /// <summary>The button that creates an Error message.</summary>
    public virtual string DemoError => "Error";

    /// <summary>The button that creates an Error message with an exception.</summary>
    public virtual string DemoErrorWithException => "Error with exception";

    /// <summary>The button that creates one hundred messages.</summary>
    public virtual string DemoBurst => "Burst of 100";

    /// <summary>The heading of the Demo page's Jobs section.</summary>
    public virtual string DemoJobsHeading => "Jobs";

    /// <summary>The sentence the Jobs section starts with.</summary>
    public virtual string JobsDemoIntro => "Starts a job, stops the running ones, starts a job that fails, and one with a status of 1,000,000 characters; "
        + "the Jobs page and the status bar follow them.";

    /// <summary>The button that starts the job with a status of 1,000,000 characters.</summary>
    public virtual string StartLongStatusJob => "Start job with a very long status";

    /// <summary>The button that starts a counting job.</summary>
    public virtual string StartJob => "Start job";

    /// <summary>The button that starts a job that fails.</summary>
    public virtual string StartFailingJob => "Start failing job";

    /// <summary>The button that stops every running job of the sample.</summary>
    public virtual string StopAll => "Stop all";

    /// <summary>The heading of the Demo page's Popups section.</summary>
    public virtual string DemoPopupsHeading => "Popups";

    /// <summary>The sentence the Popups section starts with.</summary>
    public virtual string PopupsDemoIntro => "Opens three page popups on top of each other (the top one names all three) and a popup inside a dashboard widget.";

    /// <summary>The button that opens three stacked page popups.</summary>
    public virtual string OpenPopupStack => "Open a stack of three";

    /// <summary>The button that opens a widget popup on the dashboard.</summary>
    public virtual string OpenWidgetPopup => "Open a widget popup";

    /// <summary>The title of the stack's confirm popup.</summary>
    public virtual string StackConfirmTitle => "Second of three";

    /// <summary>What the stack's confirm popup says.</summary>
    public virtual string StackConfirmStatement => "This popup lies above the rename popup; the file browser lies above it.";

    /// <summary>The confirm button of the stack's confirm popup.</summary>
    public virtual string StackConfirm => "Continue";

    /// <summary>The cancel button of the stack's confirm popup.</summary>
    public virtual string StackCancel => "Close";

    /// <summary>Why the widget popup cannot open: the dashboard holds no counter widget.</summary>
    public virtual string NoCounterWidget => "The dashboard has no counter widget; add one with Add widget.";

    /// <summary>The label of a Gallery button that opens a component.</summary>
    /// <param name="component">The component's type name.</param>
    /// <returns>The label.</returns>
    public virtual string OpenComponent(string component) => Invariant($"Open {component}");

    /// <summary>The Gallery's tooltip target.</summary>
    public virtual string HoverForTip => "Point at me or focus me";

    /// <summary>The Gallery's tooltip.</summary>
    public virtual string GalleryTip => "A tooltip opens on hover and on focus and closes with Escape.";

    /// <summary>The title of the Gallery's card whose list holds texts at and past the tooltip bound.</summary>
    public virtual string TooltipBoundTitle => "Tooltip bound";

    /// <summary>The Gallery's target whose tooltip names the counter's value at the moment of hovering.</summary>
    public virtual string CurrentCounter => "Current counter";

    /// <summary>The tooltip of <see cref="CurrentCounter"/>, computed when it shows.</summary>
    /// <param name="value">The counter's value now.</param>
    /// <returns>The tooltip.</returns>
    public virtual string CounterTip(long value) => Invariant($"Counter {value}");

    /// <summary>The Gallery's target whose tooltip has three lines.</summary>
    public virtual string ThreeLines => "Three lines";

    /// <summary>The tooltip of <see cref="ThreeLines"/>: three lines separated by line feeds.</summary>
    public virtual string ThreeLinesTip => "First line\nSecond line\nThird line";

    /// <summary>The Gallery's target whose tooltip is 5,000 characters long.</summary>
    public virtual string LongTooltip => "A long tooltip";

    /// <summary>The tooltip of a row of the synthetic list, computed when it shows.</summary>
    /// <param name="number">The 1-based row number.</param>
    /// <param name="size">The row's size in bytes.</param>
    /// <returns>The tooltip.</returns>
    public virtual string RowTip(long number, long size) => Invariant($"Row {number:N0} of the synthetic list, {size:N0} bytes");

    /// <summary>The title of the Gallery's card of the base's data palette.</summary>
    public virtual string DataPalette => "Data palette";

    /// <summary>The title of the Gallery's icon catalog card and the accessible name of its list.</summary>
    public virtual string IconsTitle => "Icons";

    /// <summary>The label of the icon catalog's search field.</summary>
    public virtual string SearchIcons => "Search icons by name";

    /// <summary>How many icons the icon catalog lists.</summary>
    /// <param name="count">The count.</param>
    /// <returns>The sentence, digits grouped; the singular for one icon.</returns>
    public virtual string IconCount(long count) => count == 1
        ? "1 icon"
        : Invariant($"{count:N0} icons");

    /// <summary>The name and tooltip of an icon row's Copy name button.</summary>
    /// <param name="name">The icon name.</param>
    /// <returns>The label.</returns>
    public virtual string CopyIconName(string name) => Invariant($"Copy name {name}");

    /// <summary>The verdict line of the palette card when every palette color passes the base's muted check.</summary>
    public virtual string AllMuted => "all muted";

    /// <summary>The label of a palette color's channel spread on the palette card.</summary>
    public virtual string Spread => "spread";

    /// <summary>The label of a palette color's contrast to the dark panel on the palette card.</summary>
    public virtual string Contrast => "contrast";

    /// <summary>The Gallery's context menu target.</summary>
    public virtual string RightClickHere => "Right-click here, or focus here and press the menu key";

    /// <summary>The Gallery's busy label.</summary>
    public virtual string Working => "Working";

    /// <summary>The accessible name of the Gallery's tool bars.</summary>
    public virtual string GalleryTools => "Gallery tools";

    /// <summary>The Gallery's popover trigger.</summary>
    public virtual string ShowPopover => "Show popover";

    /// <summary>The Gallery's popover content.</summary>
    public virtual string PopoverText => "A popover sits next to its trigger and closes with Escape or a press outside.";

    /// <summary>The Gallery's menu bar card.</summary>
    public virtual string MenuBarInTopRow => "The classic menu bar of this page is in its top row: File and View.";

    /// <summary>The Gallery's card component card.</summary>
    public virtual string CardText => "Every component of this page sits in a card.";

    /// <summary>The details title of a Gallery row.</summary>
    /// <param name="row">The 1-based row.</param>
    /// <returns>The title.</returns>
    public virtual string GalleryRowDetails(long row) => Invariant($"Row {row:N0}");

    /// <summary>The label of the Gallery's choice how many entries the entry list holds.</summary>
    public virtual string EntryListSize => "Entries";

    /// <summary>The choice of no entry.</summary>
    public virtual string EntriesNone => "None";

    /// <summary>The choice of one entry.</summary>
    public virtual string EntriesOne => "One";

    /// <summary>The choice of two entries.</summary>
    public virtual string EntriesTwo => "Two";

    /// <summary>The choice of all 100,000 entries.</summary>
    public virtual string EntriesAll => "All (100,000)";

    /// <summary>The empty text of the Gallery's entry list: what appears there and how.</summary>
    public virtual string EntriesEmpty => "No entries. Choose one, two, or all entries above.";

    /// <summary>The accessible name of the Gallery's entry list in the 300 px column.</summary>
    public virtual string EntryListColumn => "EntryList in a 300 px column";

    /// <summary>The state word of a running Gallery entry.</summary>
    public virtual string EntryRunning => "running";

    /// <summary>The state word of a done Gallery entry.</summary>
    public virtual string EntryDone => "done";

    /// <summary>The state word of a failed Gallery entry.</summary>
    public virtual string EntryFailed => "failed";

    /// <summary>The main line of a Gallery entry.</summary>
    /// <param name="number">The 1-based entry number.</param>
    /// <returns>The line.</returns>
    public virtual string EntryTitle(long number) => Invariant($"Entry {number:N0}");

    /// <summary>The second line of a Gallery entry.</summary>
    /// <param name="number">The 1-based entry number.</param>
    /// <returns>The line.</returns>
    public virtual string EntryDetail(long number) => Invariant($"Synthetic entry {number:N0} of the Gallery");

    /// <summary>The duration fact of a Gallery entry.</summary>
    /// <param name="seconds">The seconds.</param>
    /// <returns>The fact.</returns>
    public virtual string EntryElapsed(long seconds) => Invariant($"{seconds:N0} s");

    /// <summary>The size fact of a Gallery entry.</summary>
    /// <param name="kib">The size in KiB.</param>
    /// <returns>The fact.</returns>
    public virtual string EntrySize(long kib) => Invariant($"{kib:N0} KiB");

    /// <summary>The expanded part of a Gallery entry.</summary>
    /// <param name="number">The 1-based entry number.</param>
    /// <returns>The text.</returns>
    public virtual string EntryExpanded(long number) =>
        Invariant($"Entry {number:N0} in full: a synthetic entry whose tools run a sample command with the entry as its target.");

    /// <summary>The Restart tool of a Gallery entry.</summary>
    public virtual string EntryRestart => "Restart";

    /// <summary>The tooltip of <see cref="EntryRestart"/>.</summary>
    public virtual string EntryRestartTip => "Restart this entry: runs sample.entry.restart with the entry as its target";

    /// <summary>The Remove tool of a Gallery entry.</summary>
    public virtual string EntryRemove => "Remove";

    /// <summary>The tooltip of <see cref="EntryRemove"/>.</summary>
    public virtual string EntryRemoveTip => "Remove this entry: runs sample.entry.remove with the entry as its target; the demo keeps the entry";

    /// <summary>The title of the developer page.</summary>
    public virtual string DeveloperTitle => "Developer";

    /// <summary>The sentence the developer page starts with.</summary>
    public virtual string DeveloperIntro =>
        "What an agent reads, read through the same commands: the UI state, the log, the latest Errors, the command log, and the plugin faults.";

    /// <summary>The heading of the UI state.</summary>
    public virtual string UiStateHeading => "UI state";

    /// <summary>The heading of the log section.</summary>
    public virtual string LogHeading => "Log";

    /// <summary>The label of the log file path.</summary>
    public virtual string LogFile => "Log file";

    /// <summary>The label of the log level.</summary>
    public virtual string LogLevel => "Log level";

    /// <summary>The label of the applied log level.</summary>
    public virtual string LogLevelApplied => "Applied level";

    /// <summary>The text when the log folder holds no log file.</summary>
    public virtual string NoLogFile => "No log file";

    /// <summary>The heading of the latest Errors.</summary>
    public virtual string LatestErrors => "Latest Errors";

    /// <summary>The empty state of the latest Errors.</summary>
    public virtual string NoErrors => "No errors";

    /// <summary>The heading of the command log.</summary>
    public virtual string CommandLogHeading => "Command log";

    /// <summary>The replay button.</summary>
    public virtual string Replay => "Replay the last three";

    /// <summary>Why the replay button is disabled.</summary>
    public virtual string ReplayNeedsEntries => "The command log holds no changing command to replay.";

    /// <summary>The empty state of the command log.</summary>
    public virtual string NoCommands => "No changing commands";

    /// <summary>The result of a replay.</summary>
    /// <param name="replayed">Lines that ran.</param>
    /// <param name="total">Lines of the journal.</param>
    /// <returns>The text.</returns>
    public virtual string Replayed(int replayed, int total) => Invariant($"Replayed {replayed} of {total}");

    /// <summary>The heading of the plugin faults.</summary>
    public virtual string PluginFaults => "Plugin faults";

    /// <summary>The empty state of the plugin faults.</summary>
    public virtual string NoFaults => "No faults";

    /// <summary>The fault count of a plugin.</summary>
    /// <param name="count">The faults.</param>
    /// <returns>The text.</returns>
    public virtual string FaultCount(int count) => count == 1
        ? "1 fault"
        : Invariant($"{count} faults");

    /// <summary>The refresh button.</summary>
    public virtual string Refresh => "Refresh";

    /// <summary>The tooltip of the developer page's refresh tool.</summary>
    public virtual string RefreshTip => "Read everything on this page again";

    /// <summary>The tooltip of an Add one tool.</summary>
    public virtual string AddOneTip => "Add one to the counter";

    /// <summary>The tooltip of a Reset counter tool.</summary>
    public virtual string ResetCounterTip => "Reset the counter to 0";

    /// <summary>Why a Reset counter tool is disabled: the counter is 0.</summary>
    public virtual string AlreadyZero => "Already 0";

    /// <summary>The app menu entry that resets a counter.</summary>
    /// <param name="instance">The counter's number.</param>
    /// <returns>The text.</returns>
    public virtual string ResetCounterEntry(int instance) => Invariant($"Reset counter {instance}");

    /// <summary>The app menu entry whose check mark shows <c>sample.countOnStart</c>.</summary>
    public virtual string CountOnStart => "Count on start";

    /// <summary>The tooltip of <see cref="CountOnStart"/>.</summary>
    public virtual string CountOnStartTip => "Add one to the counter each time the sample starts";

    /// <summary>The app menu entry four submenu levels deep (Sample ▸ Demo ▸ Level 2 ▸ Level 3 ▸ Level 4); it adds one
    /// to the counter.</summary>
    public virtual string DeepEntry => "Deep entry";

    /// <summary>The app menu submenu Sample ▸ Counters, which holds one entry per named counter.</summary>
    public virtual string Counters => "Counters";

    /// <summary>The tooltip of <see cref="Counters"/>.</summary>
    public virtual string CountersTip => "One entry per counter";

    /// <summary>The Gallery tool that writes an info message.</summary>
    public virtual string InfoMessage => "Info message";

    /// <summary>The tooltip of <see cref="InfoMessage"/>.</summary>
    public virtual string InfoMessageTip => "Write an info message to Messages";

    /// <summary>The Gallery tool that writes a warning.</summary>
    public virtual string WarningMessage => "Warning message";

    /// <summary>The tooltip of <see cref="WarningMessage"/>.</summary>
    public virtual string WarningMessageTip => "Write a warning to Messages";

    /// <summary>The Gallery tool that writes an error.</summary>
    public virtual string ErrorMessage => "Error message";

    /// <summary>The tooltip of <see cref="ErrorMessage"/>.</summary>
    public virtual string ErrorMessageTip => "Write an error to Messages";

    /// <summary>The Gallery tool that starts the job Count to 10.</summary>
    public virtual string CountToTen => "Count to 10";

    /// <summary>The tooltip of <see cref="CountToTen"/>.</summary>
    public virtual string CountToTenTip => "Start a job that counts to 10";

    /// <summary>The Lists page's toggle tool that pauses and resumes adding rows to the growing list.</summary>
    public virtual string AddingRows => "Adding rows";

    /// <summary>The tooltip of the adding-rows tool while rows are added: the state and what a click does.</summary>
    public virtual string AddingRowsOnTip => "Adding rows: on — click to pause";

    /// <summary>The tooltip of the adding-rows tool while adding is paused: the state and what a click does.</summary>
    public virtual string AddingRowsPausedTip => "Adding rows: paused — click to resume";

    /// <summary>Why the adding-rows tool is disabled: the reversed order holds the rows still.</summary>
    public virtual string AddingRowsReversed => "Paused while the order is reversed";

    /// <summary>The tooltip of a counter widget's Rename tool.</summary>
    public virtual string RenameCounterTip => "Rename this counter";

    /// <summary>The tooltip of a counter widget's Reset tool.</summary>
    public virtual string ResetThisCounterTip => "Reset this counter to 0";
}

/// <summary>The German texts of the sample. Immutable. <see cref="SampleTexts.CounterValue"/> stays English on
/// purpose.</summary>
public class SampleTextsGerman : SampleTexts
{
    /// <inheritdoc/>
    public override string CounterTitle => "Zähler";

    /// <inheritdoc/>
    public override string CounterDescription => "Beispielzähler erhöhen, zurücksetzen und verwalten";

    /// <inheritdoc/>
    public override string AddOne => "Eins addieren";

    /// <inheritdoc/>
    public override string CounterStatusTip => "Der Wert des Beispielzählers";

    /// <inheritdoc/>
    public override string CounterHeading(int instance) => Invariant($"Zähler {instance}");

    /// <inheritdoc/>
    public override string CounterKind => "Zähler";

    /// <inheritdoc/>
    public override string CounterRow(string instance, string name) => Invariant($"Zähler {instance} · {name}");

    /// <inheritdoc/>
    public override string EntryKind => "Eintrag";

    /// <inheritdoc/>
    public override string Note => "Notiz";

    /// <inheritdoc/>
    public override string CopyValue => "Wert kopieren";

    /// <inheritdoc/>
    public override string ResetCounter => "Zähler zurücksetzen";

    /// <inheritdoc/>
    public override string Copied => "Kopiert";

    /// <inheritdoc/>
    public override string CopyRefused => "Der Browser hat das Kopieren verweigert.";

    /// <inheritdoc/>
    public override string GalleryTitle => "Galerie";

    /// <inheritdoc/>
    public override string GalleryIntro => "Ein Rundgang durch die Komponenten der Basis.";

    /// <inheritdoc/>
    public override string GalleryMenu => "Galerie-Menü";

    /// <inheritdoc/>
    public override string GalleryTour => "Galerie-Rundgang";

    /// <inheritdoc/>
    public override string DebuggingGuide => "Anleitung zur Fehlersuche";

    /// <inheritdoc/>
    public override string DebuggingGuideLink => "Anleitung zur Fehlersuche: wie man die Ursache eines Fehlers findet";

    /// <inheritdoc/>
    public override string MenuFile => "Datei";

    /// <inheritdoc/>
    public override string NewCounterTip => "Formular zum Anlegen eines neuen benannten Zählers öffnen";

    /// <inheritdoc/>
    public override string ExportCounters => "Zähler exportieren";

    /// <inheritdoc/>
    public override string ExportDisabledReason => "In der Galerie-Demo gibt es nichts zu exportieren";

    /// <inheritdoc/>
    public override string MenuView => "Ansicht";

    /// <inheritdoc/>
    public override string SampleCounterEntry => "Beispielzähler";

    /// <inheritdoc/>
    public override string WelcomeText =>
        "Das Beispiel zeigt jede Erweiterungsstelle der Basis: eine Seite mit Zähler, ein Statuselement und Einträge im Anwendungsmenü.";

    /// <inheritdoc/>
    public override string Rename => "Umbenennen";

    /// <inheritdoc/>
    public override string NewCounter => "Neuer Zähler";

    /// <inheritdoc/>
    public override string Import => "Importieren";

    /// <inheritdoc/>
    public override string StartCounting => "Zählen starten";

    /// <inheritdoc/>
    public override string Imported(int count) => count == 1
        ? "1 Datei importiert"
        : Invariant($"{count} Dateien importiert");

    /// <inheritdoc/>
    public override string ListsTitle => "Listen";

    /// <inheritdoc/>
    public override string ListKind => "Liste";

    /// <inheritdoc/>
    public override string Synthetic => "Synthetisch";

    /// <inheritdoc/>
    public override string Growing => "Wachsend";

    /// <inheritdoc/>
    public override string RowsInList => "Zeilen in der Liste";

    /// <inheritdoc/>
    public override string FailRows => "Zeilen 100 bis 109 fehlschlagen lassen";

    /// <inheritdoc/>
    public override string StartRows => "Startzeilen";

    /// <inheritdoc/>
    public override string RowsPerSecond => "Zeilen pro Sekunde";

    /// <inheritdoc/>
    public override string ReverseOrder => "Reihenfolge umkehren";

    /// <inheritdoc/>
    public override string RestoreOrder => "Reihenfolge wiederherstellen";

    /// <inheritdoc/>
    public override string NativeReference => "Native Vergleichsliste";

    /// <inheritdoc/>
    public override string SelectedRows(long count) => Invariant($"Ausgewählt: {count:N0}");

    /// <inheritdoc/>
    public override string PastedBytes(long count) => Invariant($"{count:N0} Bytes eingefügt");

    /// <inheritdoc/>
    public override string ShowRowNumber => "Zeilennummer zeigen";

    /// <inheritdoc/>
    public override string Mark => "Markieren";

    /// <inheritdoc/>
    public override string MarkNeedsWritable => "Markieren braucht eine beschreibbare Quelle.";

    /// <inheritdoc/>
    public override string More => "Mehr";

    /// <inheritdoc/>
    public override string CopyRowNumber => "Zeilennummer kopieren";

    /// <inheritdoc/>
    public override string RowNumber(long row) => Invariant($"Zeile {row:N0}");

    /// <inheritdoc/>
    public override string MixedHeights => "Gemischte Höhen";

    /// <inheritdoc/>
    public override string StyledRows => "Gestaltete Zeilen";

    /// <inheritdoc/>
    public override string ColumnNumber => "Nr.";

    /// <inheritdoc/>
    public override string ColumnTime => "Zeit";

    /// <inheritdoc/>
    public override string ColumnSize => "Größe";

    /// <inheritdoc/>
    public override string ColumnInfo => "Info";

    /// <inheritdoc/>
    public override string ColumnDescription => "Beschreibung des Frames";

    /// <inheritdoc/>
    public override string MixedLine(long row, int line) => Invariant($"Zeile {row:N0}, Linie {line}");

    /// <inheritdoc/>
    public override string TenListsTitle => "Zehn Listen";

    /// <inheritdoc/>
    public override string TenListName(int number) => Invariant($"Wachsende Liste {number}");

    /// <inheritdoc/>
    public override string ClockTitle => "Uhr";

    /// <inheritdoc/>
    public override string ResetToZero => "Auf 0 setzen";

    /// <inheritdoc/>
    public override string StartValue => "Startwert";

    /// <inheritdoc/>
    public override string NewCounterWidget => "Neues Zähler-Widget";

    /// <inheritdoc/>
    public override string LocalTime => "Ortszeit";

    /// <inheritdoc/>
    public override string UtcTime => "UTC";

    /// <inheritdoc/>
    public override string WidgetCounts(long value) => value == 1
        ? "1 Zählung"
        : Invariant($"{value} Zählungen");

    /// <inheritdoc/>
    public override string Counting => "zählt";

    /// <inheritdoc/>
    public override string StepsOf(int step, int steps) => Invariant($"{step} von {steps}");

    /// <inheritdoc/>
    public override string CountingStatus(int done, int total) => Invariant($"Zähle {done} von {total}");

    /// <inheritdoc/>
    public override string StepsTip => "Bisher gezählte Schritte";

    /// <inheritdoc/>
    public override string ProjectSite => "Projekt";

    /// <inheritdoc/>
    public override string DemoGroup => "Demo";

    /// <inheritdoc/>
    public override string DemoTitle => "Demos";

    /// <inheritdoc/>
    public override string DemoMessagesHeading => "Meldungen";

    /// <inheritdoc/>
    public override string MessagesDemoIntro =>
        "Erzeugt Meldungen jeder Art; die Seite Meldungen listet sie, und ein Fehler mit Ausnahme zeigt sie in seinen Details.";

    /// <inheritdoc/>
    public override string DemoInfo => "Info";

    /// <inheritdoc/>
    public override string DemoWarning => "Warnung";

    /// <inheritdoc/>
    public override string DemoError => "Fehler";

    /// <inheritdoc/>
    public override string DemoErrorWithException => "Fehler mit Ausnahme";

    /// <inheritdoc/>
    public override string DemoBurst => "100 auf einmal";

    /// <inheritdoc/>
    public override string DemoJobsHeading => "Aufträge";

    /// <inheritdoc/>
    public override string JobsDemoIntro =>
        "Startet einen Auftrag, stoppt die laufenden, startet einen, der fehlschlägt, und einen mit einem Status von 1.000.000 Zeichen; "
        + "die Seite Aufträge und die Statusleiste folgen ihnen.";

    /// <inheritdoc/>
    public override string StartLongStatusJob => "Auftrag mit sehr langem Status starten";

    /// <inheritdoc/>
    public override string StartJob => "Auftrag starten";

    /// <inheritdoc/>
    public override string StartFailingJob => "Fehlschlagenden Auftrag starten";

    /// <inheritdoc/>
    public override string StopAll => "Alle stoppen";

    /// <inheritdoc/>
    public override string DemoPopupsHeading => "Popups";

    /// <inheritdoc/>
    public override string PopupsDemoIntro =>
        "Öffnet drei Seiten-Popups übereinander (das oberste nennt alle drei) und ein Popup in einem Widget des Dashboards.";

    /// <inheritdoc/>
    public override string OpenPopupStack => "Drei übereinander öffnen";

    /// <inheritdoc/>
    public override string OpenWidgetPopup => "Widget-Popup öffnen";

    /// <inheritdoc/>
    public override string StackConfirmTitle => "Zweites von dreien";

    /// <inheritdoc/>
    public override string StackConfirmStatement => "Dieses Popup liegt über dem Umbenennen-Popup; der Dateibrowser liegt darüber.";

    /// <inheritdoc/>
    public override string StackConfirm => "Weiter";

    /// <inheritdoc/>
    public override string StackCancel => "Schließen";

    /// <inheritdoc/>
    public override string NoCounterWidget => "Das Dashboard hat kein Zähler-Widget; fügen Sie eines mit Widget hinzufügen hinzu.";

    /// <inheritdoc/>
    public override string OpenComponent(string component) => Invariant($"{component} öffnen");

    /// <inheritdoc/>
    public override string HoverForTip => "Zeigen Sie auf mich oder fokussieren Sie mich";

    /// <inheritdoc/>
    public override string GalleryTip => "Ein Tooltip öffnet sich beim Zeigen und beim Fokus und schließt mit Escape.";

    /// <inheritdoc/>
    public override string TooltipBoundTitle => "Tooltip-Grenze";

    /// <inheritdoc/>
    public override string CurrentCounter => "Aktueller Zähler";

    /// <inheritdoc/>
    public override string CounterTip(long value) => Invariant($"Zähler {value}");

    /// <inheritdoc/>
    public override string ThreeLines => "Drei Zeilen";

    /// <inheritdoc/>
    public override string ThreeLinesTip => "Erste Zeile\nZweite Zeile\nDritte Zeile";

    /// <inheritdoc/>
    public override string LongTooltip => "Ein langer Tooltip";

    /// <inheritdoc/>
    public override string RowTip(long number, long size) => Invariant($"Zeile {number:N0} der synthetischen Liste, {size:N0} Bytes");

    /// <inheritdoc/>
    public override string DataPalette => "Datenpalette";

    /// <inheritdoc/>
    public override string IconsTitle => "Symbole";

    /// <inheritdoc/>
    public override string SearchIcons => "Symbole nach Namen suchen";

    /// <inheritdoc/>
    public override string IconCount(long count) => count == 1
        ? "1 Symbol"
        : Invariant($"{count:N0} Symbole");

    /// <inheritdoc/>
    public override string CopyIconName(string name) => Invariant($"Namen {name} kopieren");

    /// <inheritdoc/>
    public override string AllMuted => "alle gedämpft";

    /// <inheritdoc/>
    public override string Spread => "Spreizung";

    /// <inheritdoc/>
    public override string Contrast => "Kontrast";

    /// <inheritdoc/>
    public override string RightClickHere => "Hier rechts klicken, oder hier fokussieren und die Menütaste drücken";

    /// <inheritdoc/>
    public override string Working => "In Arbeit";

    /// <inheritdoc/>
    public override string GalleryTools => "Galerie-Werkzeuge";

    /// <inheritdoc/>
    public override string ShowPopover => "Popover zeigen";

    /// <inheritdoc/>
    public override string PopoverText => "Ein Popover liegt neben seinem Auslöser und schließt mit Escape oder einem Klick daneben.";

    /// <inheritdoc/>
    public override string MenuBarInTopRow => "Die klassische Menüleiste dieser Seite steht in ihrer obersten Zeile: Datei und Ansicht.";

    /// <inheritdoc/>
    public override string CardText => "Jede Komponente dieser Seite steht in einer Karte.";

    /// <inheritdoc/>
    public override string GalleryRowDetails(long row) => Invariant($"Zeile {row:N0}");

    /// <inheritdoc/>
    public override string EntryListSize => "Einträge";

    /// <inheritdoc/>
    public override string EntriesNone => "Keine";

    /// <inheritdoc/>
    public override string EntriesOne => "Einer";

    /// <inheritdoc/>
    public override string EntriesTwo => "Zwei";

    /// <inheritdoc/>
    public override string EntriesAll => "Alle (100.000)";

    /// <inheritdoc/>
    public override string EntriesEmpty => "Keine Einträge. Wählen Sie oben einen, zwei oder alle Einträge.";

    /// <inheritdoc/>
    public override string EntryListColumn => "EntryList in einer 300-px-Spalte";

    /// <inheritdoc/>
    public override string EntryRunning => "läuft";

    /// <inheritdoc/>
    public override string EntryDone => "fertig";

    /// <inheritdoc/>
    public override string EntryFailed => "fehlgeschlagen";

    /// <inheritdoc/>
    public override string EntryTitle(long number) => Invariant($"Eintrag {number:N0}");

    /// <inheritdoc/>
    public override string EntryDetail(long number) => Invariant($"Künstlicher Eintrag {number:N0} der Galerie");

    /// <inheritdoc/>
    public override string EntryElapsed(long seconds) => Invariant($"{seconds:N0} s");

    /// <inheritdoc/>
    public override string EntrySize(long kib) => Invariant($"{kib:N0} KiB");

    /// <inheritdoc/>
    public override string EntryExpanded(long number) =>
        Invariant($"Eintrag {number:N0} vollständig: ein künstlicher Eintrag, dessen Werkzeuge einen Beispielbefehl mit dem Eintrag als Ziel ausführen.");

    /// <inheritdoc/>
    public override string EntryRestart => "Neu starten";

    /// <inheritdoc/>
    public override string EntryRestartTip => "Diesen Eintrag neu starten: führt sample.entry.restart mit dem Eintrag als Ziel aus";

    /// <inheritdoc/>
    public override string EntryRemove => "Entfernen";

    /// <inheritdoc/>
    public override string EntryRemoveTip =>
        "Diesen Eintrag entfernen: führt sample.entry.remove mit dem Eintrag als Ziel aus; die Vorführung behält den Eintrag";

    /// <inheritdoc/>
    public override string DeveloperTitle => "Entwickler";

    /// <inheritdoc/>
    public override string DeveloperIntro =>
        "Was ein Agent liest, über dieselben Befehle gelesen: der UI-Zustand, das Protokoll, die letzten Fehler, das Befehlsprotokoll und die Plugin-Fehler.";

    /// <inheritdoc/>
    public override string UiStateHeading => "UI-Zustand";

    /// <inheritdoc/>
    public override string LogHeading => "Protokoll";

    /// <inheritdoc/>
    public override string LogFile => "Protokolldatei";

    /// <inheritdoc/>
    public override string LogLevel => "Protokollstufe";

    /// <inheritdoc/>
    public override string LogLevelApplied => "Angewendete Stufe";

    /// <inheritdoc/>
    public override string NoLogFile => "Keine Protokolldatei";

    /// <inheritdoc/>
    public override string LatestErrors => "Letzte Fehler";

    /// <inheritdoc/>
    public override string NoErrors => "Keine Fehler";

    /// <inheritdoc/>
    public override string CommandLogHeading => "Befehlsprotokoll";

    /// <inheritdoc/>
    public override string Replay => "Die letzten drei wiederholen";

    /// <inheritdoc/>
    public override string ReplayNeedsEntries => "Das Befehlsprotokoll enthält keinen ändernden Befehl zum Wiederholen.";

    /// <inheritdoc/>
    public override string NoCommands => "Keine ändernden Befehle";

    /// <inheritdoc/>
    public override string Replayed(int replayed, int total) => Invariant($"{replayed} von {total} wiederholt");

    /// <inheritdoc/>
    public override string PluginFaults => "Plugin-Fehler";

    /// <inheritdoc/>
    public override string NoFaults => "Keine Fehler";

    /// <inheritdoc/>
    public override string FaultCount(int count) => count == 1
        ? "1 Fehler"
        : Invariant($"{count} Fehler");

    /// <inheritdoc/>
    public override string Refresh => "Aktualisieren";

    /// <inheritdoc/>
    public override string RefreshTip => "Alles auf dieser Seite neu lesen";

    /// <inheritdoc/>
    public override string AddOneTip => "Eins zum Zähler addieren";

    /// <inheritdoc/>
    public override string ResetCounterTip => "Den Zähler auf 0 zurücksetzen";

    /// <inheritdoc/>
    public override string AlreadyZero => "Bereits 0";

    /// <inheritdoc/>
    public override string ResetCounterEntry(int instance) => Invariant($"Zähler {instance} zurücksetzen");

    /// <inheritdoc/>
    public override string CountOnStart => "Beim Start zählen";

    /// <inheritdoc/>
    public override string CountOnStartTip => "Bei jedem Start des Beispiels eins zum Zähler addieren";

    /// <inheritdoc/>
    public override string DeepEntry => "Tiefer Eintrag";

    /// <inheritdoc/>
    public override string Counters => "Benannte Zähler";

    /// <inheritdoc/>
    public override string CountersTip => "Ein Eintrag pro Zähler";

    /// <inheritdoc/>
    public override string InfoMessage => "Info-Meldung";

    /// <inheritdoc/>
    public override string InfoMessageTip => "Eine Info-Meldung in die Meldungen schreiben";

    /// <inheritdoc/>
    public override string WarningMessage => "Warnmeldung";

    /// <inheritdoc/>
    public override string WarningMessageTip => "Eine Warnung in die Meldungen schreiben";

    /// <inheritdoc/>
    public override string ErrorMessage => "Fehlermeldung";

    /// <inheritdoc/>
    public override string ErrorMessageTip => "Einen Fehler in die Meldungen schreiben";

    /// <inheritdoc/>
    public override string CountToTen => "Bis 10 zählen";

    /// <inheritdoc/>
    public override string CountToTenTip => "Einen Job starten, der bis 10 zählt";

    /// <inheritdoc/>
    public override string AddingRows => "Zeilen hinzufügen";

    /// <inheritdoc/>
    public override string AddingRowsOnTip => "Zeilen hinzufügen: an — klicken zum Pausieren";

    /// <inheritdoc/>
    public override string AddingRowsPausedTip => "Zeilen hinzufügen: pausiert — klicken zum Fortsetzen";

    /// <inheritdoc/>
    public override string AddingRowsReversed => "Pausiert, solange die Reihenfolge umgekehrt ist";

    /// <inheritdoc/>
    public override string RenameCounterTip => "Diesen Zähler umbenennen";

    /// <inheritdoc/>
    public override string ResetThisCounterTip => "Diesen Zähler auf 0 setzen";
}
