<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Guide — Build a local tool on the base application

**For:** application developers · **Prerequisites:** .NET SDK 10.0.100; the packages `NetworkInspector.BaseApp` (and
`NetworkInspector.BaseApp.Desktop` for a desktop window)

Every snippet is copied from the sample application; the file and member are named above it. The empty-project start is the
[BaseApp README quickstart](../../NetworkInspector.BaseApp/README.md#quickstart).

## Steps

1. **Create the application.** An identity (technical name, display name, settings folder name; the version comes from the
   assembly), a builder, and the run. From [`SampleApplication.CreateIdentity`](../../samples/Sample.Application/SampleApplication.cs)
   and [`Program.Main`](../../samples/Sample.Application/Program.cs):

   ```csharp
   ApplicationIdentity.FromEntryAssembly("Sample.Application", "Sample Application", "SampleApplication");

   BaseApplicationBuilder builder = BaseApplication.CreateBuilder(args, SampleApplication.CreateIdentity());
   SampleApplication.Configure(builder);
   return await builder.Build().RunAsync().ConfigureAwait(false);
   ```

   `dotnet run` → the address line `http://127.0.0.1:<port>/` and the shell in the default browser. A broken identity exits 2.

2. **Add a command and its target kind.** A command is a typed definition plus a handler; a target kind lets a call name an
   instance (`counter:1`). From [`SampleCommands.CounterAdd`](../../samples/Sample.Application.Contract/SampleContract.cs) and
   `SampleApplication.Configure`:

   ```csharp
   public static CommandDefinition<CounterAddParameters, CounterValue> CounterAdd { get; } = new("sample.counter.add",
       "Adds an amount to the sample counter.", CommandKind.Change, examples: [new CommandExample("Add two", "{\"amount\":2}")]);

   builder.Core.Commands.Add(SampleCommands.CounterAdd, counter.AddAsync, SampleOwner.Name);
   builder.Core.Commands.AddTargetKind(SampleInstances.Kind, LocalText.Of<SampleTexts>(static t => t.CounterKind), SampleOwner.Name,
       resetCommand: SampleCounter.Restart.Name);
   ```

   The optional `resetCommand` names a command targeted at the kind that resets one instance; after it answers ok, the
   instance's settings that wait for a reset take effect, and the Settings page offers it in its notice.

   → `GET /api/commands` lists `sample.counter.add`; the UI, REST, MCP, and the command line run the same command.

3. **Add settings and a setting scope.** Application settings are declared once; a scope kind gives each instance its own
   settings. From [`SampleSettings.Register`](../../samples/Sample.Application/SampleApplication.cs) and `Configure`:

   ```csharp
   registrar.RegisterGroup("sample", "Sample", "The settings of the sample application.");
   _ = registrar.RegisterStringSetting("sample.greeting", "Greeting", "sample", "Hello", "The greeting the sample shows.");

   builder.Core.Settings.Add(SettingScopeId.Application, SampleOwner.Name, SampleSettings.Register);
   builder.Core.Settings.AddScopeKind(SampleInstances.Kind, SampleOwner.Name);
   builder.Core.Settings.Add(new SettingScopeId(SampleInstances.Kind, null), SampleOwner.Name, SampleInstances.RegisterCounterScope);
   ```

   → the Settings page shows the group `Sample` and the scopes `counter:1` and `counter:2`.

4. **Add pages, app menu entries, a guide, and status items.** From [`SamplePages.Counter`](../../samples/Sample.Application/SampleApplication.cs)
   and `Configure`:

   ```csharp
   internal static PageDeclaration Counter { get; } = new("counter", LocalText.Of<SampleTexts>(static t => t.CounterTitle),
       SampleIcons.FlaskName, MenuPlace.Application, 100, ReachableBeforeAcceptance: false,
       ParametersType: typeof(CounterPageParameters), SampleOwner.Name);

   builder.Shell.AddIcon(SampleIcons.FlaskName, SampleIcons.Flask);   // the sample's own icon, named like a bundled one
   builder.Pages.Add<CounterPage>(SamplePages.Counter);
   builder.Pages.StartPage = SamplePages.Counter.Id;
   new SampleCounterStatus(counter).Declare(builder);   // builder.Shell.AddStatusItem("sample.counter", 400, read)
   builder.Shell.AddMenuEntry(new AppMenuEntry("Sample/Sample counter", LocalText.Of<SampleTexts>(static t => t.SampleCounterEntry),
       SampleCommands.CounterAdd.Name, "{\"amount\":1}", SampleOwner.Name));
   builder.Shell.AddGuide("tour", LocalText.Of<SampleTexts>(static t => t.GalleryTour), "ui.navigate", "{\"page\":\"gallery\"}");
   builder.Shell.SetWelcomeContent<SampleWelcome>();
   builder.Shell.SetAboutContent<SampleAbout>();
   ```

   The page's tools live in its own top row as declared tools ([`CounterPage.razor`](../../samples/Sample.Application/Pages/CounterPage.razor)
   and its code-behind):

   ```razor
   <PageTopRow Tools="@_Tools" />
   @code {
       private IReadOnlyList<Tool> _Tools => [new("counter-add-tool", _T.Current.AddOne, Icons.Add, _T.Current.AddOneTip, _AddAsync)];
   }
   ```

   A status item is declared information: [`SampleCounterStatus`](../../samples/Sample.Application/Shell/SampleShell.cs) returns
   the value now from its read function and calls `Refresh()` of the returned `StatusItem` on every counter change:

   ```csharp
   StatusItem item = builder.Shell.AddStatusItem("sample.counter", 400, _Read);   // _Read returns new StatusValue("Counter 3", …)
   counter.Changed += (_, _) => item.Refresh();
   ```

   → the page rail shows `Counter`, the Counter page's top row its title and `+`, the app menu the branch `Sample ▸ Sample counter`
   and `Help ▸ Gallery tour`, the status bar the counter (`Counter 0` in an application of your own; the sample shows `Counter 5`
   after the licenses are accepted, because its own plugin adds 5 when it starts) after the base items `idle`, the profile, and
   `EN`.

5. **Add a popup.** A popup type has typed parameters, a typed answer, its buttons, and the command it answers with. From
   [`SamplePopups.Rename`](../../samples/Sample.Application/Popups/SamplePopups.cs) and `Configure`:

   ```csharp
   public static PopupType<RenameParameters, RenameResult> Rename { get; } = new("sample.rename", LocalText.Of<SampleTexts>(static t => t.Rename),
       SampleOwner.Name, ["Rename"], SamplePopupCommands.CounterRename);

   builder.Popups.Add<RenamePopup, RenameParameters, RenameResult>(SamplePopups.Rename);
   ```

   → the Counter page's Rename opens it in every window; an agent opens the same popup with `ui.popup.open`.

6. **Add widgets and the dashboard.** From [`SampleWidgets.Configure`](../../samples/Sample.Application/Widgets/SampleWidgets.cs):

   ```csharp
   builder.Popups.Add<CounterStartPopup, CounterWidgetState, CounterWidgetState>(CounterStart);
   builder.Widgets.Add<CounterWidget, CounterWidgetState>(Counter);
   builder.Widgets.Add<ClockWidget, ClockWidgetState>(Clock);
   builder.Widgets.DefaultLayout = DefaultLayout;
   builder.Widgets.DashboardPageId = "dashboard";
   ```

   → the Dashboard page shows the default layout; the layout returns after a restart.

7. **Add texts and a translation.** From `Configure`; the details are in the [texts guide](texts.md):

   ```csharp
   builder.Core.Texts.Add(english, SampleOwner.Name);
   builder.Core.Texts.AddTranslation<SampleTexts>("de", german, SampleOwner.Name);
   ```

8. **Enable plugins and define a plugin kind.** Plugins stay off unless the application opts in with `EnablePlugins()`.
   From `Configure`; the contract, a plugin, and its build are in the
   [plugin guide § 14](../plugins/guide.md#14-plugin-kinds-of-your-own-application):

   ```csharp
   PluginSetup plugins = builder.EnablePlugins();
   plugins.AddKind<ISamplePlugin, SamplePluginBuilder>("sample", SamplePluginBuilder.Create);
   ```

9. **Ship licenses.** Reference [`NetworkInspector.Licensing.Build`](../../NetworkInspector.Licensing.Build/README.md) (the web
   package brings it) and state the application's own facts in its project, as the
   [README quickstart](../../NetworkInspector.BaseApp/README.md#quickstart) shows (`Authors`, `PackageLicenseExpression`,
   `Copyright`). A package without facts gets them from `licenses.overrides.json`. → the licenses on About list every shipped
   package; the person accepts once per change of the inventory hash.

10. **Close impact lines.** What closing loses, shown in the close question and in `app.exit`. A provider returns a line only
    when something would be lost; the sample's counter at 0 loses nothing. From
    [`SampleCounter.CloseImpact`](../../samples/Sample.Application/SampleCounter.cs) and `Configure`:

    ```csharp
    public IReadOnlyList<CloseImpactLine> CloseImpact()
    {
        long value = Read();
        return value > 0
            ? [new CloseImpactLine("Sample Application", Invariant($"The counter value {value} is not kept"))]
            : [];
    }

    builder.Core.CloseImpact.Add(counter.CloseImpact, SampleOwner.Name);
    ```

    → with the counter at 5, `app.exit` with `dryRun` answers a section of kind `closeLine` with the title `Sample Application`
    and the consequence `The counter value 5 is not kept`, after the sections of the running jobs, the agents, and the windows
    ([docs/agents.md](../agents.md)); the close question of the desktop window shows the same section as a card under its group.

11. **Desktop window.** From `Configure`; the platforms and the Windows manifest are in the
    [Desktop README](../../NetworkInspector.BaseApp.Desktop/README.md):

    ```csharp
    builder.UseDesktop();
    ```

    → `--desktop` opens the application in its own maximized window.

12. **Agents.** Nothing to add: every command is reachable over REST, MCP, and the command line. See [agents](../agents.md).

13. **Limits.** Every bound on untrusted input is a limit and a setting; the base limits are in the
    [register](../limits/base-app.md). An application declares its own limits as `LimitDefinition`s, registers them with its
    settings (`SettingsRegistrar.RegisterLimit`), reads the live value, reports a hit with one sentence that names the key, and
    renders its own register with `LimitRegister.Render`. The rules: [limits guide](limits.md).

## Extension points

<!-- Sync: SampleApplication.Configure (one row per extension point); NetworkInspector.BaseApp.UiTest SampleExtensionPointsTests.SampleExtensionPointsShowUp. -->

| Extension point | Builder member | Sample file |
|-----------------|----------------|-------------|
| Desktop window | `builder.UseDesktop()` | [SampleApplication.cs](../../samples/Sample.Application/SampleApplication.cs) |
| Texts and a translation | `builder.Core.Texts.Add`, `AddTranslation` | [SampleApplication.cs](../../samples/Sample.Application/SampleApplication.cs) |
| Application settings | `builder.Core.Settings.Add(SettingScopeId.Application, …)` | [SampleApplication.cs](../../samples/Sample.Application/SampleApplication.cs) |
| Setting scope kind | `builder.Core.Settings.AddScopeKind`, `Add(new SettingScopeId(kind, null), …)` | [SampleInstances.cs](../../samples/Sample.Application/SampleInstances.cs) |
| Command and target kind | `builder.Core.Commands.Add`, `AddTargetKind` | [SampleContract.cs](../../samples/Sample.Application.Contract/SampleContract.cs) |
| Action and subject kind | `builder.Actions.AddAction`, `AddSubjectKind` | [SampleCounter.cs](../../samples/Sample.Application/SampleCounter.cs) |
| Status field | `builder.Core.Status.AddField` | [SampleCounter.cs](../../samples/Sample.Application/SampleCounter.cs) |
| Close impact line | `builder.Core.CloseImpact.Add` | [SampleCounter.cs](../../samples/Sample.Application/SampleCounter.cs) |
| Settings root and network paths | `builder.Core.UseSettingsFolder`, `builder.Core.NetworkPathsDefault` | [SampleApplication.cs](../../samples/Sample.Application/SampleApplication.cs) |
| Plugins and plugin kinds | `builder.EnablePlugins()` (`AddKind`, `AddApplicationFolder`, `AddBuiltIn`) | [Sample.Application.Contract](../../samples/Sample.Application.Contract/) |
| Page and start page | `builder.Pages.Add`, `StartPage` | [Pages/](../../samples/Sample.Application/Pages/) |
| Page top row | `PageTopRow`, `Tool`, `ToolRow`, `MenuBar` | [Pages/](../../samples/Sample.Application/Pages/) |
| App menu branch and guide | `builder.Shell.AddMenuEntry`, `AddGuide`, live entries `AppMenuEntries.Add` | [SampleApplication.cs](../../samples/Sample.Application/SampleApplication.cs), [Shell/](../../samples/Sample.Application/Shell/) |
| Status item | `builder.Shell.AddStatusItem`, `HideStatusItem` | [Shell/](../../samples/Sample.Application/Shell/) |
| Welcome and About content | `builder.Shell.SetWelcomeContent`, `SetAboutContent` | [Shell/](../../samples/Sample.Application/Shell/) |
| Style | `builder.Shell.Style.Override`, `AddStylesheet` | [wwwroot/](../../samples/Sample.Application/wwwroot/) |
| Popup | `builder.Popups.Add`, `AddOptionForm` | [Popups/](../../samples/Sample.Application/Popups/) |
| Widgets and dashboard | `builder.Widgets.Add`, `DefaultLayout`, `DashboardPageId` | [Widgets/](../../samples/Sample.Application/Widgets/) |
| Widget popup | `WidgetView<TState>.OpenPopupAsync` | [Widgets/CounterWidget.razor.cs](../../samples/Sample.Application/Widgets/CounterWidget.razor.cs) |

## Verify

`dotnet run --project samples/Sample.Application -c Release` → the address line; in the browser, after accepting the
licenses: the Counter page with its top row, `Sample ▸ Sample counter` in the app menu, the status items, the Dashboard, and the
Settings page with the scopes `counter:1` and `counter:2`.

## Troubleshoot

| Symptom | Cause | Fix |
|---------|-------|-----|
| Exit 2 before anything starts, one sentence names the identity | An identity value breaks its rule (names, folder name, a version that is not semantic) | Fix the value the sentence names |
| An Info message names two ports | The preferred port (`--port`, `app.port`) was taken; the host fell back to a free one | Free the port or choose another |
| `--desktop` opens the browser with one Warning | No usable WebView on the machine | Install the runtime the Warning names |
| The license popup shows at every start | The inventory hash changed (a package was added or updated) | Accept once; the hash stays until the next change |
| The build fails with `NILIC001` | A shipped package or the application itself states no license, holder, or text | State the fact in the project or in `licenses.overrides.json` |
