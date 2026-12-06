# Tests — Settings

Cards that prove the settings system: declarations, scopes, pending values, problems, operations, and the Settings page.

### TEST-SETTINGS-DECLARED

- **Proves:** REQ-SETTINGS-DECLARED
- **Class:** error
- **Layer:** UI
- **Content:** The sample declares `sample.greeting`, the sample plugin declares one setting of its own, and a test plugin of `samples/Sample.Application.TestPlugins` declares `sample.greeting` again. The user opens Settings and searches `greeting`. The row shows the sample's UI name, description, and key `sample.greeting`; the sample plugin's setting sits in a group named after the plugin's UI name; the Plugins page shows the test plugin `failed` with a reason naming both owners, `Sample Application` and the test plugin. Catches a second declaration that silently replaces the first, an error without its owners, or plugin settings mixed into base groups.
- **Out:** a duplicate between base and application (same registration path; code tests of `SettingsDeclarations.Add`); activation kinds (TEST-SETTINGS-PENDING-SET); bounds (TEST-SETTINGS-PROBLEMS-VALUE).
- **State:** active · **Status:** ✅

### TEST-SETTINGS-SCOPES

- **Proves:** REQ-SETTINGS-SCOPES
- **Class:** happy
- **Layer:** UI
- **Content:** The sample defines scope kind `counter` and starts instances `1` and `2`. The user opens Settings. The tabs show Profile, Application, and one tab per counter instance (`1` and `2`); the sample ends instance `2` and its tab disappears without a reload while the tab of instance `1` stays. Catches instance tabs that do not follow the instance lifetime.
- **Out:** values per instance (TEST-SETTINGS-SCOPES-INSTANCE).
- **State:** active · **Status:** ✅

### TEST-SETTINGS-SCOPES-INSTANCE

- **Proves:** REQ-SETTINGS-SCOPES
- **Class:** absence
- **Layer:** unit
- **Content:** `SettingsService` has scope kind `counter` with one setting declared for it and instances `counter:1` and `counter:2`. The test sets and applies `5` on `counter:1` and `7` on `counter:2`, then ends `counter:2`. `Read` for `counter:1` still shows `5`; `Read` and `TrySetPending` for `counter:2` are refused with a sentence naming the instance; a new `counter:2` starts with the default. Catches values leaking between instances or surviving the end of their instance.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PENDING

- **Proves:** REQ-SETTINGS-PENDING
- **Class:** happy
- **Layer:** UI
- **Content:** Windows A and B show the Settings page, Application tab. In window A the user changes `sample.greeting` to `Hi` without Apply; window B shows the row as edited with `Hi`. An agent posts `settings.apply` with scope `application`; the answer lists `sample.greeting` as applied and both windows show `Hi` as the stored value with no edited count. Catches pending values kept per window or an Apply that does not reach every window.
- **Out:** Discard and the waiting report (TEST-SETTINGS-PENDING-SET); invalid text (TEST-SETTINGS-PENDING-INVALID); parallel edits (TEST-SETTINGS-PENDING-CONCURRENT).
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PENDING-INVALID

- **Proves:** REQ-SETTINGS-PENDING
- **Class:** error
- **Layer:** UI
- **Content:** Windows A and B show the Settings page, Application tab. In window A the user types `abc` into the `sample.counter.startValue` editor. Window A shows the problem sentence next to the field and the edited count stays 0; window B shows the stored value without an edited mark; `settings.read` for `sample.counter.startValue` returns no pending text; after the user types `120`, the row is edited in both windows. Catches an invalid text that becomes pending, reaches another window, or is stored.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PENDING-SET

- **Proves:** REQ-SETTINGS-PENDING
- **Class:** collection
- **Layer:** unit
- **Content:** `SettingsService` over a temporary settings folder holds three settings with activation at once, after an instance reset, and after a restart. `Apply` with no pending value returns three empty lists; with one pending value it lists that key under applied; with all three pending it lists one key each under applied, waiting for reset, and waiting for restart and raises `Applied` once; `Discard` after two edits leaves no pending value. The settings file is byte-identical after every `TrySetPending` and `Discard`. Catches partial applies, a lost waiting report, pending values written to disk, or a Discard that keeps values.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PENDING-CONCURRENT

- **Proves:** REQ-SETTINGS-PENDING
- **Class:** concurrency
- **Layer:** unit
- **Content:** Two tasks call `TrySetPending` on scope `profile` 1,000 times each, one for `ui.theme` and one for `ui.scale`, while a third task calls `Read` for scope `profile` in a loop. Every read sees for each key either no pending text or one complete valid pending text; after the tasks end, `Apply` stores the last value each task set. Catches a torn or lost pending value in the set shared by windows and agents.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PROBLEMS

- **Proves:** REQ-SETTINGS-PROBLEMS
- **Class:** error
- **Layer:** integration
- **Content:** The sample runs. An agent posts `settings.set` with scope `application`, key `sample.greting`, value `Hi` to `/api/commands/settings.set`, and `<app> run settings.set --param scope=application --param key=sample.greting --param value=Hi` runs against the same process. REST answers 400 `InvalidParameters` and the command line exits 1, both with exactly `Unknown setting sample.greting. Did you mean sample.greeting?`; `settings.read` afterwards shows no pending value and the settings file is unchanged. Catches surface-specific wording, a missing suggestion, or a refused call that still changes state.
- **Out:** MCP `run_command` (same pipeline answer; command pipeline cards); refused values (TEST-SETTINGS-PROBLEMS-VALUE); the UI editor (TEST-SETTINGS-PENDING-INVALID).
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PROBLEMS-VALUE

- **Proves:** REQ-SETTINGS-PROBLEMS
- **Class:** error
- **Layer:** unit
- **Content:** `SettingsService.TrySetPending` runs for `ui.scale` with `210 %`, `125`, and `abc`, and for `ui.theme` with `blue`. Each returns false with one sentence that names the key, the value, and the rule (the choices 90 % to 200 %; the choices dark and light), and the pending set stays empty. Catches a refusal without key, value, or rule, or a refusal that leaves a partial change.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-OPERATIONS

- **Proves:** REQ-SETTINGS-OPERATIONS
- **Class:** happy
- **Layer:** UI
- **Content:** Two windows show the shell in dark. An agent runs `settings.read` with group `appearance` (rows include `ui.theme`), `settings.set` with scope `profile`, key `ui.theme`, value `light`, then `settings.apply` with scope `profile`; both windows turn light (`html[data-theme="light"]`). `settings.restoreDefault` for `ui.theme` plus `settings.apply` turns them dark again, and `settings.discard` after a pending `ui.scale` of `120 %` leaves the windows at 100 %. Catches an operation missing on the agent surface or applied without reaching the windows.
- **Out:** MCP and command line (same pipeline; command pipeline cards); narrowing by scope, instance, key, and search (TEST-SETTINGS-READ-FILTER).
- **State:** active · **Status:** ✅

### TEST-SETTINGS-READ-FILTER

- **Proves:** REQ-SETTINGS-OPERATIONS
- **Class:** collection
- **Layer:** unit
- **Content:** `SettingsService.Read` runs over the base and sample declarations with instances `counter:1` and `counter:2`. Search `zzz` returns 0 rows; key `ui.theme` returns exactly one row; group `appearance` with search `scale` returns only `ui.scale`; scope `counter:2` returns only rows of that instance. Catches a narrowing that is ignored or combined wrongly.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PAGE

- **Proves:** REQ-SETTINGS-PAGE
- **Class:** happy
- **Layer:** UI
- **Content:** A fresh profile is dark; the user opens Settings on the Profile tab. The user types `theme` into the search; the Appearance group is open and shows the `ui.theme` row with name, description, key, state, value control, and Restore default. The user picks light; the bar shows `1 edited in this tab` and the group shows an edited count of 1; Apply turns the theme light and the counts disappear. Catches a search that misses the key, counts that do not follow edits, or an Apply bar that is not wired.
- **Out:** tabs per instance (TEST-SETTINGS-SCOPES); plugin groups (TEST-SETTINGS-DECLARED); Apply on one tab only (TEST-SETTINGS-PAGE-TAB-APPLY).
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PAGE-TAB-APPLY

- **Proves:** REQ-SETTINGS-PAGE
- **Class:** collection
- **Layer:** UI
- **Content:** The user edits `sample.greeting` on the Application tab and `ui.scale` to `120 %` on the Profile tab. Apply on the Profile tab applies only `ui.scale`; the Application tab still shows `sample.greeting` edited and `1 edited in this tab`; Discard there drops it. Catches an Apply bar that acts on every tab or on the wrong scope.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PAGE-GUIDE

- **Proves:** REQ-SETTINGS-PAGE-GUIDE
- **Class:** happy
- **Layer:** UI
- **Content:** At 1920 × 1080 on the Application tab the hint under the search names the number of groups; each group head
    reads its count as `1 setting` or `N settings`. The user searches `sample`: the hint names the hits and the groups they
    are in (several of each). Each setting takes one row with its name, key and type, control, and Restore default; its description is one
    line, and hovering it shows the full description with the default value and, for `sample.counter.startValue`, the
    range 0 to 1,000,000. The Limits group shows one sub-group for the base and one for the sample plugin. Catches two
    settings per line, a description without its full text, and one long limits group.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-GUIDE-NO-HIT

- **Proves:** REQ-SETTINGS-PAGE-GUIDE
- **Class:** absence
- **Layer:** UI
- **Content:** The user searches `zzz`: no group shows, a sentence says that no setting matches `zzz`, and the hint reads zero
    hits. A search of `<b>x</b>` shows the text literally in that sentence. Catches an empty page without words and a
    search echoed as markup.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-GUIDE-TAB-MARK

- **Proves:** REQ-SETTINGS-PAGE-GUIDE
- **Class:** collection
- **Layer:** UI
- **Content:** No tab carries a mark. The user edits a value on the tab of counter 1 and one on the Profile tab, then opens the
    Application tab: both other tabs carry the mark and its tooltip names the number of edits. Apply on the Profile tab
    removes only its mark; Discard on counter 1 removes the other. A second window shows the same marks. Catches a mark
    only on the shown tab and a mark that stays after Apply or Discard.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PAGE-INVALID-LINE

- **Proves:** REQ-SETTINGS-PAGE-GUIDE
- **Class:** error
- **Layer:** UI
- **Content:** The user types `abc` as `sample.counter.startValue`: the row shows `invalid` and the refusal sentence that names
    the key, the value, and the rule and ends with what Apply does (`Apply keeps the old value`); Apply stores nothing for
    that row and the old value stays. Catches a refusal that leaves the user guessing what Apply does.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-ONE-COLUMN

- **Proves:** REQ-SETTINGS-ONE-COLUMN
- **Class:** happy
- **Layer:** UI
- **Content:** At 1920 × 1080, 1280 × 800, and 390 × 844, on the Profile and the Application tab with every group open, the test reads the box of every setting row and of its value control. All rows start at the same left edge, no two rows overlap in height (one below the other), each row is at most 40 rem wide, and each value control ends at most 40 rem from the start of its row. At 1920 × 1080 and UI scale 200 % the same holds. Catches settings in two columns and a control pushed to the far edge of a wide window.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-GROUP-LOOK

- **Proves:** REQ-SETTINGS-GROUP-LOOK
- **Class:** happy
- **Layer:** UI
- **Content:** At 1920 × 1080 and at 390 × 844, in dark and in light, the test reads two adjacent groups of the Application tab, one open and one closed. The gap between them is at least 8 px; each group has a border or a background that differs from the page background; each group head differs from a setting row inside it in background colour or font weight. Catches groups that run together and a head that looks like a row.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-APPEARANCE-FIRST

- **Proves:** REQ-SETTINGS-APPEARANCE-FIRST
- **Class:** happy
- **Layer:** UI
- **Content:** On a fresh settings folder at 390 × 844 the user opens Settings from the drawer. The first tab is Profile and it is selected; the first group is Appearance and it is open; Theme, UI scale, and Language are visible without scrolling, each as a choice list: Theme offers Dark and Light, UI scale 90 % to 200 %, Language English and Deutsch. After switching the language to Deutsch the theme choices read in German. The address `settings` without a tab opens the same. Catches a default tab that hides the appearance settings, raw values such as `dark` or `en` in the choices, or a free text field for the language.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-OPEN-TARGET

- **Proves:** REQ-SETTINGS-OPEN-TARGET
- **Class:** happy
- **Layer:** UI
- **Content:** Plugin paths on the Plugins page opens Settings on the Application tab with the plugin group open and the `plugins.paths` row in view. The address `settings?tab=counter:1&group=counter&search=step` opens the tab of counter 1 with the counter group open and the search `step`. An agent runs `ui.navigate` to Settings with the same tab and group over REST and the window that follows shows them. Catches a link that opens the page without its target.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-OPEN-TARGET-UNKNOWN

- **Proves:** REQ-SETTINGS-OPEN-TARGET
- **Class:** error
- **Layer:** UI
- **Content:** The address with the tab `nope` opens the Profile tab, the first tab, and a sentence that names `nope`; the group `nothing` opens the tab with every group closed and a sentence naming `nothing`; a tab text of 2,000 characters with `<script>` is refused with the same sentence showing the text cut and literal. `ui.navigate` with an unknown tab answers `InvalidParameters` naming it. Catches a silent fallback, a fallback to a tab that is no longer first, a blank page, and address text rendered as markup.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-APPLY-NOTICE

- **Proves:** REQ-SETTINGS-APPLY-NOTICE
- **Class:** happy
- **Layer:** UI
- **Content:** The user adds a folder to `plugins.paths` and applies: a notice names `plugins.paths` and that it takes effect
    after a restart; it stays when the user changes tabs and pages and goes when the user closes it. On the tab of
    counter 1 the user applies the sample's counter setting that takes effect after a reset: a notice names it and offers
    `Reset counter 1`; pressing it runs the reset the counter kind declares, the counter uses the new value, and the
    notice goes. Catches a notice without the values, a reset the user must find elsewhere, and a notice that never
    goes.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-NOTICE-NO-RESET

- **Proves:** REQ-SETTINGS-APPLY-NOTICE
- **Class:** absence
- **Layer:** UI
- **Content:** A test application's instance kind declares no reset. Applying a value of that kind that waits for a reset shows
    the notice naming the value with no button; applying a value that takes effect at once shows no notice. Catches a
    button that does nothing and a notice for a value that already took effect.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-LINK

- **Proves:** REQ-SETTINGS-LINK
- **Class:** happy
- **Layer:** UI
- **Content:** Plugin paths on the Plugins page opens Settings on the Application tab with the plugin group open and the
    `plugins.paths` row in view. The address `settings?tab=counter:1&group=counter&search=step` opens the tab of counter 1
    with the counter group open and the search `step`. An agent runs `ui.navigate` to Settings with the same tab and
    group over REST and the window that follows shows them. Catches a link that opens the page without its target.
- **State:** retired · **Status:** ✅

### TEST-SETTINGS-LINK-UNKNOWN

- **Proves:** REQ-SETTINGS-LINK
- **Class:** error
- **Layer:** UI
- **Content:** The address with the tab `nope` opens the Application tab and a sentence that names `nope`; the group
    `nothing` opens the tab with every group closed and a sentence naming `nothing`; a tab text of 2,000 characters with
    `<script>` is refused with the same sentence showing the text cut and literal. `ui.navigate` with an unknown tab
    answers `InvalidParameters` naming it. Catches a silent fallback, a blank page, and address text rendered as markup.
- **State:** retired · **Status:** ✅

### TEST-SETTINGS-EDITORS

- **Proves:** REQ-SETTINGS-PATH-EDITORS
- **Class:** happy
- **Layer:** UI
- **Content:** The Profile tab shows `ui.menuCollapsed` as a switch, `ui.theme` as a choice with dark before light, `ui.scale` as a choice of the twelve steps 90 % to 200 %, and `sample.greeting` on the Application tab as a text input; the user opens `plugins.paths` on the Application tab. The user adds folder A through the file browser and types the absolute path of folder B; adding A again is refused with a sentence next to the editor and the list keeps two entries. After Apply, `settings.read` returns `plugins.paths` as A, B in the shown order. Catches a wrong editor per type, a duplicate entry, or an order that changes on Apply.
- **Out:** relative paths and agent input (TEST-SETTINGS-PATHS-UNTRUSTED).
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PATHS-UNTRUSTED

- **Proves:** REQ-SETTINGS-PATH-VALUES
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** `settings.set` runs from origin `rest` with scope `application` and key `plugins.paths` for the lists `plugins`, `../x`, and one absolute path twice. Each is refused with a sentence naming the key, the entry, and the rule (absolute paths only, no duplicates), and the pending set stays empty; two different absolute paths are accepted in the given order. Catches relative or duplicate paths accepted from an agent that bypasses the editor.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PATH-EDITOR

- **Proves:** REQ-SETTINGS-PATH-EDITOR
- **Class:** boundary
- **Layer:** UI
- **Content:** `plugins.paths` is empty: the add field shows its placeholder and no entry has a move tool. With one entry both
    Move up and Move down are disabled with their reasons. With two entries Move up of the first and Move down of the
    second are disabled with their reasons and the other two move the entries; the picker buttons show tooltips that say
    what they add. Catches move tools that do nothing at the ends without saying so.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PATH-BROWSER

- **Proves:** REQ-SETTINGS-PATH-EDITOR
- **Class:** happy
- **Layer:** UI
- **Content:** A temporary folder holds `a.dll`, `b.txt`, `c.json`, `d.pdb`, and a sub-folder. The user opens the file browser
    from `plugins.paths` with the file picker: its head names `plugins.paths`, the folder lists the sub-folder and
    `a.dll`, and a line says that 3 files are hidden by the type filter `.dll`; in a folder with no hidden file that line
    is absent. Catches a browser that hides files without saying so or does not name what it serves.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-LIMIT-ROW

- **Proves:** REQ-SETTINGS-LIMIT-ROW
- **Class:** happy
- **Layer:** UI
- **Content:** The user opens Settings, Application tab, and searches the limit `messages.entries`. The row shows `10 000 entries`, the range 10 to 10 000 000, the default 10 000, scope application, an off switch with the effect of turning it off, and the limit's help texts. The user turns the switch off; the warning text of the off state shows and the tab counts one edit. Catches a limit shown as a plain number without its facts or its off effect.
- **Out:** a limit without off (every base limit allows off).
- **State:** active · **Status:** ✅

### TEST-SETTINGS-RUN-OVERRIDE

- **Proves:** REQ-SETTINGS-RUN-OVERRIDE
- **Class:** happy
- **Layer:** UI
- **Content:** The stored `ui.scale` is 100 %. The sample starts with `--set ui.scale=120`. Settings, Profile tab, shows the row at 120 % with `set for this run`, the page renders at 120 %, and the profile settings file still holds 100 %; after a restart without the option, the row shows 100 % as stored. Catches an override written to disk or not marked.
- **Out:** unknown key or invalid value at start (TEST-SETTINGS-RUN-OVERRIDE-UNKNOWN).
- **State:** active · **Status:** ✅

### TEST-SETTINGS-RUN-OVERRIDE-UNKNOWN

- **Proves:** REQ-SETTINGS-RUN-OVERRIDE
- **Class:** error
- **Layer:** integration
- **Content:** The sample process starts once with `--set ui.scal=120` and once with `--set ui.scale=125`. Each exits with code 2 before the host listens; standard error holds `Unknown setting ui.scal. Did you mean ui.scale?` and the choices sentence for `125`; no settings file changed. Catches a start that ignores a bad override silently or stores part of it.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-APPLY-BAR-VISIBLE

- **Proves:** REQ-SETTINGS-APPLY-BAR-VISIBLE
- **Class:** happy
- **Layer:** UI
- **Content:** At 1280 × 720 and at 390 × 844 the Application tab holds more settings than fit. The user changes the first setting. Without a scroll Apply, Discard, and `1 edited in this tab` lie inside the window; after a scroll to the end the bar is at the same place; Tab to the last setting leaves that setting fully above the bar. Catches an Apply bar below the fold and a fixed bar that covers the focused setting.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-APPLY-BAR-SCALE

- **Proves:** REQ-SETTINGS-APPLY-BAR-VISIBLE
- **Class:** boundary
- **Layer:** UI
- **Content:** At 320 px width with the UI scale 200 % stored (shown capped) and at 1280 px with 200 %, in English and in German, the bar lies inside the window, neither button is cut, and at least one setting row is fully visible above it; in a window only 300 px high (a phone with its keyboard open) the focused editor stays visible. Catches a bar that takes the page at a large scale, with longer German labels, or under an on-screen keyboard.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-ACTIVATION-SHOWN

- **Proves:** REQ-SETTINGS-ACTIVATION-SHOWN
- **Class:** happy
- **Layer:** UI
- **Content:** Before any edit the row of `plugins.paths` reads `Takes effect after a restart`, the row of the start value on the tab of counter 1 names `Reset counter 1`, and the rows of `ui.theme`, `ui.scale`, and the language carry no such mark; the mark stays readable in the compact row at 390 px. Catches an activation the user learns only after Apply.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-ACTIVATION-READ

- **Proves:** REQ-SETTINGS-ACTIVATION-SHOWN
- **Class:** happy
- **Layer:** integration
- **Content:** An agent reads the settings over REST, MCP, and the command line. Each answer names the activation `restart` for `plugins.paths`, `reset` for the start value of a counter, and `immediate` for `ui.theme`. Catches a row mark that agents cannot read and a surface that differs.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-LONG-VALUE

- **Proves:** REQ-SETTINGS-ONE-COLUMN
- **Class:** boundary
- **Layer:** UI
- **Content:** An agent sets `sample.greeting` to 10,000 characters without a space and adds a path of 250 characters to `plugins.paths`. At 320 px and at 1920 px the Settings page does not scroll sideways, each row stays within 40 rem, the long value can be edited and cleared, and the path shows shortened with its full text in a tooltip. Catches a long value that widens the page or cannot be reached.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-SCOPE-EXPLAINED

- **Proves:** REQ-SETTINGS-SCOPE-EXPLAINED
- **Class:** happy
- **Layer:** UI
- **Content:** On Settings, the Profile tab tooltip names `default`, then after creating and switching to `work` names `work`, then after switching back names `default`; the Application tab tooltip explains that values apply to every profile; the `counter:1` tab tooltip starts with `Counter 1 · Front door` and states that values apply to this instance; all three localize in German. Catches unexplained scope tabs or stale profile names in tooltips.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-GROUP-DESCRIPTION

- **Proves:** REQ-SETTINGS-GROUP-DESCRIPTION
- **Class:** happy
- **Layer:** UI
- **Content:** On Settings (Application tab), the sample group with a 300-character description renders its description on a single ellipsized line without widening the Settings page, shows the full 300-character English text in its tooltip in both English and German, and exposes `groupDescription` in `settings.read`; the sample group with no description renders no `[data-test=group-description]` element. Catches missing group descriptions, column widening, empty description rows, or translated setting texts.
- **State:** active · **Status:** ✅


### TEST-SETTINGS-PATH-TYPES

- **Proves:** REQ-SETTINGS-PATH-TYPES
- **Class:** happy
- **Layer:** unit
- **Content:** Valid `Path` and `PathArray` declarations read back `PathKind`, `PathFilters`, and `AllowsRelativePath`; six broken declarations (unknown kind, filters on `Folder`, malformed filter, duplicate filter ignoring case, control character in default, relative default when disallowed / duplicate default on `PathArray`) throw `ArgumentException` naming setting and rule; `PathArray` has no `allowRelative` parameter. Catches missing path metadata or broken declarations accepted.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PATH-TYPES-STORED

- **Proves:** REQ-SETTINGS-PATH-TYPES
- **Class:** happy
- **Layer:** unit
- **Content:** A settings file written as plain JSON string and JSON string array loads unchanged when keys are declared as `Path` and `PathArray`; a path containing a comma round-trips through JSON and text forms. Catches incompatible persisted formats or broken comma escaping.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PATH-VALUES

- **Proves:** REQ-SETTINGS-PATH-VALUES
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** Control characters, relative paths where disallowed, bare `\\` / `\\server` on Windows, and lexically duplicate list entries (`C:/a` vs `C:\a\`, `..` normalization) are refused with one sentence naming key, value, and rule across Settings and REST `settings.set`; empty single paths and relative single paths when allowed are accepted. Catches inconsistent path validation across entry points.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PATH-VALUES-STORED

- **Proves:** REQ-SETTINGS-PATH-VALUES
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Persisted files holding a control character, a disallowed relative path, or a lexically duplicate path list load as the default value with one load warning each. Catches tampered settings files injecting invalid paths.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PATH-VALUES-CLI

- **Proves:** REQ-SETTINGS-PATH-VALUES
- **Class:** happy
- **Layer:** integration
- **Content:** `ni settings set` resolves relative entries against its working directory on `PathArray` and on `Path` without `AllowsRelativePath`, keeps relative entries on `Path` with `AllowsRelativePath`, and refuses control characters and lexical duplicates with exit code 1. Catches CLI relative-resolution or refusal regressions.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PATH-READ

- **Proves:** REQ-SETTINGS-PATH-READ
- **Class:** happy
- **Layer:** integration
- **Content:** `settings.read` over REST returns `type`, `pathKind`, `pathFilters`, and `allowsRelativePath` for `plugins.paths` and `sample.importFile` and omits those fields on non-path rows; `ni settings list --json` returns them for `someip.config_file` and omits them on non-path entries. Catches missing or leaking path facts on agent and CLI JSON surfaces.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PATH-DECLARED

- **Proves:** REQ-SETTINGS-PATH-DECLARED
- **Class:** happy
- **Layer:** integration
- **Content:** `settings.read` verifies `plugins.paths`, `access.agentReadFolders`, `access.agentWriteFolders`, `sample.importFile`, and `sample.exportFolders` are declared as `Path`/`PathArray` with expected kinds, filters, and relative flags; `ni settings list --json` verifies `can.config_file`, `pdu_transport.config_file`, `someip.config_file`, and `signal_message.config_file` are declared as `Path` (`existingFile`, `["*.json"]`, relative allowed). Catches shipped path settings left as plain text.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PATH-EDITORS

- **Proves:** REQ-SETTINGS-PATH-EDITORS
- **Class:** happy
- **Layer:** UI
- **Content:** On Settings (Application tab), `sample.importFile` shows one `File…` button that opens the file browser in the documents folder when empty and in the current file's folder with `*.json` filter when set, committing the chosen file as pending; `sample.exportFolders` shows only `Folder…` (no `File…`). Catches missing single-path pickers, wrong start folder, or wrong picker set.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PATH-BOTH-PICKERS

- **Proves:** REQ-SETTINGS-PATH-EDITORS
- **Class:** happy
- **Layer:** UI
- **Content:** `plugins.paths` (`FileOrFolder`) renders both `Folder…` and `File…` buttons passing `*.dll`; a `NewFile` setting (`test.export.file`, `*.csv`) renders `File…` opening in Save mode with the current file name pre-filled and commits the chosen path. Catches missing save-mode suggestion or missing dual pickers.
- **State:** active · **Status:** ✅


### TEST-SETTINGS-NETWORK-PATHS

- **Proves:** REQ-SETTINGS-NETWORK-PATHS
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** Agents (`rest`, `mcp`) are refused on `access.networkPaths`; `--set access.networkPaths=true` and `CoreBuilder.NetworkPathsDefault = true` open network access; a pending change does not open access until applied; over a recording `IFileProbe`, `NetworkPaths.IsNetworkPath` classifies UNC, `\\?\UNC\`, `\\.\UNC\`, unknown device forms (`\\?\Volume{...}`, `\\?\GLOBALROOT\...`), network drives, local links (rooted, relative, NT, 63-hop limit, unreadable segment) without contacting targets, and returns false outside Windows with zero probe calls. Catches classifier bypasses or agent privilege escalation.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-NETWORK-EDITORS

- **Proves:** REQ-SETTINGS-NETWORK-EDITORS
- **Class:** trust-boundary
- **Layer:** UI
- **Content:** On Windows with `access.networkPaths` off, typing `\\server\share\in.json` into `sample.importFile` or `sample.exportFolders` is refused naming `access.networkPaths` without contacting `server`; a stored share shows `data-test=setting-network-note`, remains removable, and opens the file browser in a local fallback folder with a note; turning `access.networkPaths` on removes the refusal. Catches path editors contacting or silently accepting network paths while the switch is off.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PLACEHOLDER

- **Proves:** REQ-SETTINGS-PLACEHOLDER
- **Class:** happy
- **Layer:** unit
- **Content:** Declaring a placeholder on all twelve supported setting factories and every matching `SettingsRegistrar` method reads back through `Setting.Placeholder` and `ReadOnlySettingView.Placeholder`; empty, whitespace-only, and control-character (`\n`, `\r`, `\t`, `\0`) placeholders throw `ArgumentException` naming the setting; `Bool`, `Enum`, `EnumWithMetadata`, and `FromLimit` expose no placeholder parameter; saving a setting whose value is empty never writes the placeholder text to JSON and reloading keeps the empty value. Catches broken placeholder validation, missing factory support, or placeholder text leaking into saved values.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PLACEHOLDER-CLI

- **Proves:** REQ-SETTINGS-PLACEHOLDER
- **Class:** happy
- **Layer:** integration
- **Content:** `ni settings list --json` emits `placeholder` for `plugins.paths` and omits it for settings without one; `ni settings describe plugins.paths` prints a `Placeholder:` line in text format and emits `"placeholder"` in `--format json`; REST `settings.read` returns `placeholder` marked in `untrusted` on `sample.greeting` and omits it when null, and `OptionFormSession.Rows()` carries declared placeholders. Catches missing CLI or agent placeholder output or missing untrusted classification.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PLACEHOLDER-SHOWN

- **Proves:** REQ-SETTINGS-PLACEHOLDER-SHOWN
- **Class:** happy
- **Layer:** UI
- **Content:** On Settings (Application tab), clearing `sample.greeting` reveals `e.g. Hello, world` as placeholder while keeping its visible label and accessible description; typing replaces the hint and clearing + applying saves an empty string (never the placeholder); `sampleplugin.greeting` and `plugins.paths` show their declared placeholders; the `New counter` option form shows placeholders on `sample.counter.name` and `sample.counter.startValue`; at 320 px width no input overflows horizontally. Catches placeholders not rendered, stored as values, hiding labels, or overflowing narrow screens.
- **State:** active · **Status:** ✅

### TEST-SETTINGS-PLACEHOLDER-BASE

- **Proves:** REQ-SETTINGS-PLACEHOLDER-BASE
- **Class:** happy
- **Layer:** UI
- **Content:** Walking every Settings tab (Profile, Application, counter instance) and the `New counter` option form verifies that every non-limit text-input setting (`<input type="text">`) carries a non-empty English `placeholder` attribute. Catches any base, plugin-loader, or sample text-input setting shipped without a placeholder.
- **State:** active · **Status:** ✅
