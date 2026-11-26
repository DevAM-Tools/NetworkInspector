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
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.cs) `SettingEditor`
- **REQ-SETTINGS-PATH-EDITOR** — The path list editor shall show a placeholder in its add field, disable Move up on the
    first and Move down on the last entry with the reason, and give each picker button a tooltip; the file browser shall
    name the setting it serves and say how many files its type filter hides (narrows REQ-SETTINGS-EDITORS).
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

## Retired

- **REQ-SETTINGS-LINK** — The system shall open Settings at a given tab, group, and search from a link inside the
    application, from the address, and by command, with the target row in view; an unknown tab or group shall open the
    Application tab with a sentence that names what was not found.
  - **State:** retired · **Replaced by:** REQ-SETTINGS-OPEN-TARGET · **Why:** Settings now opens on the Profile tab, the
    first tab, so an unknown link target falls back there (2026-11-24).
