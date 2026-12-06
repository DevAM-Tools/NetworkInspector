# Settings

One settings system for the base, the application, and plugins, built on the settings and limits packages. Values are
edited as pending values and applied together.

### Settings

- **REQ-SETTINGS-DECLARED** — The system shall let the base, the application, and plugins declare settings with key,
    type, default, UI name, description, group, scope, activation (at once, after an instance reset, after a restart), and
    bounds; a second declaration of a key shall be an Error naming both owners.
  - **Done when:** The sample declares `sample.greeting`; the Settings page shows it with its UI name and description;
    a test plugin declaring `sample.greeting` again is `failed` with both owners named.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/UserSettings/SettingsDeclarations.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/SettingsDeclarations.cs) `SettingsDeclarations`, [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPageModel.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPageModel.cs) `SettingsPageModel`
- **REQ-SETTINGS-SCOPES** — The system shall offer the scopes application and profile, plus application-defined scopes
    whose instances come and go; values of an instance scope are kept per instance while it exists.
  - **Done when:** The sample defines scope `counter` with instances `1` and `2`; Settings shows a tab per instance; the
    tab of instance 2 disappears when the instance ends.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs) `SettingsService.Scopes`; [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs) `SettingsPage` (tabs)
- **REQ-SETTINGS-PENDING** — The system shall hold edited values as one pending set per scope instance, shared by all
    windows and agents and never stored; Apply shall apply them together, report what was applied and what waits for a
    reset or restart, and tell the application and plugins; Discard shall drop them; an invalid text shall never become
    pending and shall stay only in the editor that holds it.
  - **Done when:** Window A edits the greeting; window B shows it as edited; an agent applies; both windows show the
    applied value and the answer lists `sample.greeting applied`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs) `SettingsService.TrySetPending`, `SettingsService.Apply`; [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs) `SettingsPage._CommitAsync`
- **REQ-SETTINGS-PROBLEMS** — The system shall refuse a value with one precise sentence, identical on every surface,
    that names the key, the value, and the rule, and suggests the closest key for an unknown name; a refused operation
    shall change nothing.
  - **Done when:** `settings.set` with key `sample.greting` answers `Unknown setting sample.greting. Did you mean
    sample.greeting?` over REST and on the command line, and nothing changed.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs) `SettingsService.TrySetPending`, [`NetworkInspector.BaseApp.Core/UserSettings/ValueRules.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/ValueRules.cs) `ValueRules`
- **REQ-SETTINGS-OPERATIONS** — The system shall offer read (narrowed by scope, instance, group, key, search), set
    pending, apply, discard, and restore default as commands on every surface.
  - **Done when:** An agent reads `settings.read` with group `appearance`, sets `ui.theme` to `light` pending, applies,
    and the windows turn light.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/AppearanceHost.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppearanceHost.razor.cs) `AppearanceHost`
- **REQ-SETTINGS-PAGE** — The system shall offer the base page Settings: one tab for the application, one for the
    profile, and one per instance of each application scope; collapsible groups (base groups, application groups, one
    group per plugin) with edited counts; one generated editor row per setting with name, description, key, state, value
    control, and Restore default; a search by name, description, and key; an Apply bar acting on the shown tab.
  - **Done when:** The user searches `theme`, sees the Appearance group open with the theme row, changes it, sees `1
    edited in this tab`, presses Apply, and the theme changes.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs) `SettingsPage`; [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPageModel.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPageModel.cs) `SettingsPageModel.Build`
- **REQ-SETTINGS-PAGE-GUIDE** — The Settings page shall orient the user (narrows REQ-SETTINGS-PAGE): a hint under the
    search with the number of groups and, while searching, the number of hits, and a sentence when nothing matches;
    `N settings` in singular and plural on each group head; a mark on every tab that holds edits; one sub-group per
    owner inside the limits; one compact row per setting whose description is cut to one line and complete in a tooltip
    together with the default value and, where it has one, the allowed range; and a refusal line of an invalid value
    that ends with what Apply will do with it.
  - **Done when:** The user searches `step` and reads the hits and groups; searches `zzz` and reads that nothing
    matches; edits a value on the tab of counter 1, switches to Application, and sees the mark on that tab; types `abc`
    as the start value and reads the refusal ending with `Apply keeps the old value`; hovers the description of
    `sample.greeting` and reads its default; the limits show a sub-group for the base and one for the sample plugin.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs) `SettingsPage`, [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPageModel.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPageModel.cs) `SettingsPageModel`
- **REQ-SETTINGS-ONE-COLUMN** — The Settings page shall show its settings as one column at every width: one setting below
    the other, never two side by side, and each setting's name, description, and value control together within a form
    width of at most 40 rem, so no control sits at the far edge of a wide window (narrows REQ-SETTINGS-PAGE).
  - **Done when:** At 1920 × 1080, 1280 × 800, and 390 × 844 the Profile and the Application tab show every setting row
    at the same left edge, no two rows side by side, and every value control at most 40 rem from the start of its row.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styles/settings.css`](../../NetworkInspector.BaseApp/Styles/settings.css) `.ni-settings-row`
- **REQ-SETTINGS-GROUP-LOOK** — Each settings group shall stand apart in both themes: from its neighbour groups by space
    and a frame or background of its own, and from the setting rows inside it by a group head set off in background or
    text weight (narrows REQ-SETTINGS-PAGE).
  - **Done when:** At 1920 px and at 390 px, in dark and in light, two adjacent groups of the Application tab have at
    least 8 px between them, each has a border or a background that differs from the page, and each group head differs
    from a setting row in background or text weight.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styles/settings.css`](../../NetworkInspector.BaseApp/Styles/settings.css) `.ni-settings-group-head`
- **REQ-SETTINGS-APPEARANCE-FIRST** — The Settings page shall open on the Profile tab, placed as the first tab, with the
    Appearance group first and open, showing theme, UI scale, and language as choices named in the user's language.
  - **Done when:** The user opens Settings from the rail at 390 × 844 and, without scrolling or searching, sees the
    Profile tab selected as the first tab and the rows Theme (Dark, Light), UI scale (90 % to 200 %), and Language
    (English, Deutsch) as choice lists.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs) `SettingsPage`, [`NetworkInspector.BaseApp/Components/Shared/SettingChoiceLabels.cs`](../../NetworkInspector.BaseApp/Components/Shared/SettingChoiceLabels.cs) `SettingChoiceLabels`
- **REQ-SETTINGS-APPLY-NOTICE** — After Apply the Settings page shall show one notice per kind of wait, naming the values
    that take effect only after a restart or only after an instance reset; a reset notice shall offer the reset the
    instance's kind declares, and a notice shall stay until the user closes it or the wait ends.
  - **Done when:** The user applies a new entry of `plugins.paths` and reads a notice that names it and the restart; on
    the tab of counter 1 the user applies a value that waits for a reset, presses the notice's `Reset counter 1`, and
    the value takes effect and the notice goes.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/SettingsNotices.cs`](../../NetworkInspector.BaseApp/Components/Shell/SettingsNotices.cs) `SettingsNotices`, [`NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs) `SettingsService.ActivateReset`
- **REQ-SETTINGS-APPLY-BAR-VISIBLE** — The Apply bar of the Settings page shall stay visible at the lower edge of the page at
    every scroll position, width, and UI scale, and shall never cover the setting that has focus (narrows
    REQ-SETTINGS-PAGE).
  - **Done when:** At 1280 × 720 and at 390 × 844 the user opens a tab with more settings than fit, changes the first
    setting, and without scrolling sees Apply, Discard, and `1 edited in this tab`; the user tabs to the last setting and
    sees it above the bar.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor) `SettingsPage`
- **REQ-SETTINGS-ACTIVATION-SHOWN** — A setting whose change does not take effect at once shall say so on its row before
    it is edited: after a restart, or after the reset its instance kind declares; a setting that takes effect at once
    shall carry no such mark; agents shall read the activation of each setting with the settings read (extends
    REQ-SETTINGS-DECLARED).
  - **Done when:** The user opens the row of `plugins.paths` and reads `Takes effect after a restart` before editing; the
    row of the start value of counter 1 reads that it takes effect after `Reset counter 1`; the theme row shows no such
    mark; an agent's settings read names the activation `restart` for `plugins.paths` and `immediate` for `ui.theme`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs) `SettingRow`, [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs) `SettingsPage`
- **REQ-SETTINGS-OPEN-TARGET** — The system shall open Settings at a given tab, group, and search from a link inside the
    application, from the address, and by command, with the target row in view; an unknown tab or group shall open the
    first tab with a sentence that names what was not found.
  - **Done when:** Plugin paths on the Plugins page opens Settings with the plugin group open and the `plugins.paths` row
    in view; an agent runs `ui.navigate` to Settings with the tab of counter 1 and the group of the counter settings and
    every window that follows shows them; the address with the tab `nope` shows the Profile tab and names `nope`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPageModel.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPageModel.cs) `SettingsPageModel.TryFindScope`, [`NetworkInspector.BaseApp/Components/Pages/PageHost.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/PageHost.razor.cs) `PageHost`
- **REQ-SETTINGS-EDITORS** — The system shall generate one editor per setting type: switch for booleans, choice in
    declaration order for closed sets, text input in the text form for numbers and text, and one ordered list editor for
    lists; a path list shall add entries by typing or through the file browser and refuse duplicates and relative paths.
  - **Done when:** The user adds a plugin folder through the file browser and a second one by typing; a duplicate is
    refused with a sentence; the list applies in the shown order.
  - **State:** retired · **Replaced by:** REQ-SETTINGS-PATH-EDITORS
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.cs) `SettingEditor`
- **REQ-SETTINGS-PATH-TYPES** — The settings library shall provide `Path` and `PathArray` setting types with declared
    `SettingPathKind` (`ExistingFile`, `NewFile`, `Folder`, `FileOrFolder`), optional `*.<alnum+>` file filters (refused
    on `Folder` and on duplicate filters ignoring case), and relative-path allowance on single paths only (path lists
    never allow relative entries); path values shall serialize as strings and string arrays so text-era files load
    unchanged.
  - **Done when:** Declaring valid `Path` and `PathArray` settings reads back their kind, filters, and relative flag;
    broken declarations throw `ArgumentException` naming setting and rule; text-era JSON files load unchanged.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingType.cs`](../../NetworkInspector.Settings/SettingType.cs) `SettingType`, [`NetworkInspector.Settings/SettingPathKind.cs`](../../NetworkInspector.Settings/SettingPathKind.cs) `SettingPathKind`, [`NetworkInspector.Settings/Setting.cs`](../../NetworkInspector.Settings/Setting.cs) `Setting.Path`, `Setting.PathArray`
- **REQ-SETTINGS-PATH-VALUES** — Path and path-list values shall be validated everywhere a value enters (editor, agent,
    CLI, preload, persisted load): control characters are refused; relative paths are refused unless allowed on a single
    path (empty single path is allowed as not set); path-list duplicates after lexical normalization without disk access
    are refused; broken stored paths fall back to the default with one load warning; `ni settings set` resolves relative
    entries against its working directory when relative paths are not allowed.
  - **Done when:** Control characters, relative paths where disallowed, and lexically duplicate list entries are refused
    with one sentence naming key, value, and rule; broken stored files yield default + warning; `ni settings set`
    resolves relative paths on path lists and absolute path settings.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/PathRules.cs`](../../NetworkInspector.Settings/PathRules.cs) `PathRules`, [`NetworkInspector.Settings/SettingValidation.cs`](../../NetworkInspector.Settings/SettingValidation.cs) `SettingValidation`, [`NetworkInspector.CLI.Core/Commands/SettingsCommand.cs`](../../NetworkInspector.CLI.Core/Commands/SettingsCommand.cs) `SettingsCommand`
- **REQ-SETTINGS-PATH-READ** — `settings.read` and `ni settings list --json` shall report `type` (`Path` / `PathArray`),
    `pathKind`, `pathFilters`, and `allowsRelativePath` on path rows and omit those path fields on non-path rows.
  - **Done when:** `settings.read` reports path metadata for `plugins.paths` and `sample.importFile` and omits them for
    non-path rows; `ni settings list --json` reports them for `someip.config_file`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs) `SettingRow`, [`NetworkInspector.CLI.Core/Commands/SettingsCommand.cs`](../../NetworkInspector.CLI.Core/Commands/SettingsCommand.cs) `SettingsCommand`
- **REQ-SETTINGS-PATH-DECLARED** — Every shipped setting that holds a file or folder path (`plugins.paths`,
    `access.agentReadFolders`, `access.agentWriteFolders`, `someip.config_file`, `signal_message.config_file`,
    `can.config_file`, `pdu_transport.config_file`, `sample.importFile`, `sample.exportFolders`) shall be declared with
    `SettingType.Path` or `SettingType.PathArray` and its accurate kind, filters, and relative-path rule.
  - **Done when:** `settings.read` and `ni settings list --json` show every shipped path setting with its declared path
    type, kind, filters, and relative-path rule.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Plugins.Loader/Settings/PluginPathsSetting.cs`](../../NetworkInspector.Plugins.Loader/Settings/PluginPathsSetting.cs) `PluginPathsSetting`, [`NetworkInspector.BaseApp.Core/BaseSettings.cs`](../../NetworkInspector.BaseApp.Core/BaseSettings.cs) `BaseSettings`, [`NetworkInspector.Protocols/Attributes/SettingAttributes.cs`](../../NetworkInspector.Protocols/Attributes/SettingAttributes.cs) `PathSettingAttribute`
- **REQ-SETTINGS-PATH-EDITORS** — The system shall generate one editor per setting type (switch for booleans, choice in
    declaration order for closed sets, text input for numbers and text, ordered list for arrays) and derive path picker
    buttons, browser mode (open, save with suggested file name, folder), filters, and lexical start folder solely from
    the setting's declared `PathKind` and `PathFilters` without key-based checks or disk probes.
  - **Done when:** Single paths and path lists render pickers matching their declared kind (`ExistingFile`, `NewFile`,
    `Folder`, `FileOrFolder`), open the browser in the lexical parent folder or documents folder with declared filters
    and suggested name for save, and commit or add the chosen full path.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.cs) `SettingEditor`
- **REQ-SETTINGS-PATH-EDITOR** — The path list editor shall show a placeholder in its add field, disable Move up on the
    first and Move down on the last entry with the reason, and give each picker button a tooltip; the file browser shall
    name the setting it serves and say how many files its type filter hides (narrows REQ-SETTINGS-PATH-EDITORS).
  - **Done when:** With two entries in `plugins.paths`, Move up of the first is disabled and its tooltip says why; the
    user opens the file browser, reads `plugins.paths` in its head, and in a folder with three files that are no `.dll`
    reads that 3 files are hidden by the type filter.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.cs) `SettingEditor`, [`NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs) `FileBrowser`
- **REQ-SETTINGS-LIMIT-ROW** — A limit shall show as a setting row with value and unit, range, default, scope, an off
    switch with the effect of turning it off, and the limit's help texts.
  - **Done when:** The user opens the limit `messages.entries`, sees `10 000 entries`, range, default, and the off
    switch, turns it off, and sees the warning text of the off state.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs) `SettingsPage` (limit facts); [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPageModel.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPageModel.cs) `SettingsPageModel.LimitDisplay`
- **REQ-SETTINGS-RUN-OVERRIDE** — Values given with `--set` shall hold for this run only, shall show as `set for this
    run`, and shall never be stored.
  - **Done when:** The sample starts with `--set ui.scale=120`; Settings shows `set for this run`; after a restart
    without the option the stored value applies.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs) `SettingsService.Read` (`SetForThisRun`); [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs) `SettingsPage._Chip`
- **REQ-SETTINGS-SCOPE-EXPLAINED** — Every scope tab on the Settings page shall carry a tooltip in the window language
    explaining where its values apply: the Profile tab shall name the active profile, the Application tab shall state
    that values apply to every profile, and each instance tab shall pair its instance badge tooltip with its instance
    scope line.
  - **Done when:** Hovering and focusing the Profile tab names `work` after switching to `work` and `default` after
    switching back; Application states every profile; counter 1 names counter 1 and its scope.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs) `SettingsPage._TabTip`
- **REQ-SETTINGS-GROUP-DESCRIPTION** — Each Settings group head shall display its group description (when declared) on
    one line truncated with an ellipsis without widening the Settings column, expose the full description in a tooltip,
    keep setting group descriptions in English in every window language, omit the element when no description is
    declared, and expose `groupDescription` in `settings.read`.
  - **Done when:** A sample group with a 300-character description renders on one truncated line with the full text in
    its tooltip and stays English in German, `settings.read` returns `groupDescription`, and a group without a
    description renders no description element.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor), [`NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs) `SettingRow.GroupDescription`

## Retired

- **REQ-SETTINGS-LINK** — The system shall open Settings at a given tab, group, and search from a link inside the
    application, from the address, and by command, with the target row in view; an unknown tab or group shall open the
    Application tab with a sentence that names what was not found.
  - **State:** retired · **Replaced by:** REQ-SETTINGS-OPEN-TARGET · **Why:** Settings now opens on the Profile tab, the
    first tab, so an unknown link target falls back there (2026-11-24).

- **REQ-SETTINGS-NETWORK-PATHS** — On Windows, the application setting `access.networkPaths` (Bool, off by default unless
    `CoreBuilder.NetworkPathsDefault` is true, refused to agents) shall govern whether the application touches UNC
    shares, mapped network drives, unknown device namespaces, or local links leading to them; outside Windows all paths
    are local.
  - **Done when:** Agents are refused on `access.networkPaths`; `--set` and `CoreBuilder.NetworkPathsDefault` set its
    applied value; pending changes do not open access; the classifier detects UNC forms, network drives, unknown device
    forms, and local links hop-by-hop without contacting targets.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Files/NetworkPaths.cs`](../../NetworkInspector.BaseApp.Core/Files/NetworkPaths.cs) `NetworkPaths`, [`NetworkInspector.BaseApp.Core/Files/AgentFileAccess.cs`](../../NetworkInspector.BaseApp.Core/Files/AgentFileAccess.cs) `AgentFileAccess`, [`NetworkInspector.BaseApp.Core/BaseSettings.cs`](../../NetworkInspector.BaseApp.Core/BaseSettings.cs) `BaseSettings`
- **REQ-SETTINGS-NETWORK-EDITORS** — While `access.networkPaths` is off on Windows, path editors shall refuse newly typed
    or chosen network paths without contacting them, show a note (`data-test=setting-network-note`) for stored network
    values while keeping stored list entries removable and movable, and open the file browser in a local fallback folder
    with a note when a stored path is on a network location.
  - **Done when:** Typing a share into a path editor is refused naming `access.networkPaths`; a stored share shows its
    note, remains removable, and opens the browser in a local fallback; turning `access.networkPaths` on removes the
    refusal.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.cs) `SettingEditor`

- **REQ-SETTINGS-PLACEHOLDER** — A setting declaration for a text, number, byte-array, path, or list setting may
    provide a one-line English placeholder hint shown while an editor input is empty; empty, whitespace-only, or
    control-character placeholders shall be refused at declaration; boolean, enumeration, and limit declarations carry
    no placeholder; a placeholder is never treated as a value and is never stored in settings files; `settings.read`,
    `ni settings list --json`, and `ni settings describe` shall expose a declared placeholder and omit it when none is
    declared.
  - **Done when:** `sample.greeting` declares `e.g. Hello, world`; `settings.read` and `ni settings list --json` expose
    it (marked untrusted in `settings.read`); saving settings writes no placeholder to disk; empty or multi-line
    placeholders throw `ArgumentException`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/Setting.cs`](../../NetworkInspector.Settings/Setting.cs) `Setting`,
    [`NetworkInspector.Settings/SettingsRegistrar.cs`](../../NetworkInspector.Settings/SettingsRegistrar.cs)
    `SettingsRegistrar`,
    [`NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs)
    `SettingsService`,
    [`NetworkInspector.BaseApp.Core/Ui/OptionForms.cs`](../../NetworkInspector.BaseApp.Core/Ui/OptionForms.cs)
    `OptionFormSession`,
    [`NetworkInspector.CLI.Core/Commands/SettingsCommand.cs`](../../NetworkInspector.CLI.Core/Commands/SettingsCommand.cs)
    `SettingsCommand`,
    [`NetworkInspector.CLI.Core/Commands/SettingsDescribe.cs`](../../NetworkInspector.CLI.Core/Commands/SettingsDescribe.cs)
    `SettingsDescribe`
- **REQ-SETTINGS-PLACEHOLDER-SHOWN** — Text-input editors on the Settings page and in option forms shall render a
    declared placeholder while the input is empty and hide it once text is entered; list editors shall show it in the
    add input (replacing the generic path hint when declared); the visible label and accessible description shall remain
    intact, and placeholder text shall use a contrast-checked theme token and fit without horizontal overflow at 320 px.
  - **Done when:** Emptying `sample.greeting` reveals `e.g. Hello, world`, typing hides it, applying never stores the
    placeholder text, a plugin setting and option form show their declared placeholders, and 320 px width has no
    horizontal overflow.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor`](../../NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor)
    `SettingEditor`,
    [`NetworkInspector.BaseApp/Styles/forms.css`](../../NetworkInspector.BaseApp/Styles/forms.css)
- **REQ-SETTINGS-PLACEHOLDER-BASE** — Every non-limit setting with a text input declared by the base packages, the
    plugin loader, and the sample applications and plugins shall declare a concise English placeholder hint.
  - **Done when:** Walking every non-limit text-input setting row across Profile, Application, and instance tabs plus
    the sample option form finds a non-empty placeholder on every one.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/BaseSettings.cs`](../../NetworkInspector.BaseApp.Core/BaseSettings.cs)
    `BaseSettings`,
    [`NetworkInspector.BaseApp/Hosting/WebSettings.cs`](../../NetworkInspector.BaseApp/Hosting/WebSettings.cs)
    `WebSettings`,
    [`NetworkInspector.Plugins.Loader/Settings/PluginPathsSetting.cs`](../../NetworkInspector.Plugins.Loader/Settings/PluginPathsSetting.cs)
    `PluginPathsSetting`,
    [`samples/Sample.Application/SampleApplication.cs`](../../samples/Sample.Application/SampleApplication.cs)
    `SampleSettings`,
    [`samples/Sample.Application/SampleInstances.cs`](../../samples/Sample.Application/SampleInstances.cs)
    `SampleInstances`,
    [`samples/Sample.Application.Plugin/SamplePlugin.cs`](../../samples/Sample.Application.Plugin/SamplePlugin.cs)
    `SamplePlugin`
