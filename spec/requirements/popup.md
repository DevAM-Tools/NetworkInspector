# Popup

Popups are typed dialogs opened by command, and agents can operate them. A page popup covers one page and stacks on it; a
widget popup covers one widget. The layer order is REQ-UI-LAYERS.

### Popup

- **REQ-POPUP-TYPED** — The system shall let the base, the application, and plugins register popup types with typed
    parameters and a typed result, open them by command with a never-reused id, and let agents read and answer open
    popups; answering a popup shall serialize its typed result before removing the popup from the open stack so a
    serialization failure returns `Failed` while keeping the popup open and cancellable.
  - **Done when:** An agent opens the sample's popup `sample.rename` with parameter `name`, reads it in `ui.state`, and
    answers it with `Rename` (the window shows the new name); and when serializing an answer throws, `ui.popup.answer`
    returns `Failed` while the popup stays open and can still be cancelled.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Ui/Popups.cs`](../../NetworkInspector.BaseApp.Core/Ui/Popups.cs) `PopupService.TryAnswer`, [`NetworkInspector.BaseApp/Components/Popups/PopupFrame.razor.cs`](../../NetworkInspector.BaseApp/Components/Popups/PopupFrame.razor.cs) `PopupFrame`
- **REQ-POPUP-PAGE-STACK** — Page popups of one page shall form one stack shared by every window that shows the page; only
    the top one is operable; the lower ones stay visible and inert, with a trail naming each popup of the stack; Escape
    runs the top one's Cancel; focus moves into it and returns to the opener; a popup shall not hold back commands,
    agents, or running work; the number of open popups shall be a limit.
  - **Done when:** The user opens a confirm popup from the option form; the form stays visible behind it and the trail
    reads `New counter › Discard changes?`; Escape closes only the confirm; the form keeps focus; a job keeps progressing
    while both are open.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/PopupLayer.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/PopupLayer.razor.cs) `PopupLayer`, [`NetworkInspector.BaseApp/Components/Popups/PopupFrame.razor.cs`](../../NetworkInspector.BaseApp/Components/Popups/PopupFrame.razor.cs) `PopupTrail`
- **REQ-POPUP-PAGE-SCOPE** — A page popup shall belong to one page and cover only that page's area: the page rail, the app
    menu, the status bar, and other pages stay usable; a person who switches pages finds the popup waiting on its page on
    return; a popup opened without a page (by an agent or a command) belongs to the page shown in the opening window, or
    the start page when there is none; the popups of a removed page close with Cancel.
  - **Done when:** The user opens the sample's import file browser on Counter, switches to Messages through the rail,
    reads a message, returns to Counter, and finds the file browser where it was; an agent's `ui.popup.open` without a
    page opens on the start page.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Ui/Popups.cs`](../../NetworkInspector.BaseApp.Core/Ui/Popups.cs) `PopupService` (page stamp, removal cancel), [`NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs) `Shell` (page-only cover)
- **REQ-POPUP-CARD** — A short dialog (confirm, option form) shall show as a card of readable width centered on its page
    area, and fill the page area below 744 px.
  - **Done when:** The clear-messages confirmation is a centered card at 1920 px and fills the page area at 390 px.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styles/popups.css`](../../NetworkInspector.BaseApp/Styles/popups.css) `.ni-popup-card`
- **REQ-POPUP-WIDGET** — The system shall let a widget open typed widget popups that cover exactly that widget, from its
    header to its status line, and block only that widget while the rest of the page stays usable; a widget shows at most
    one widget popup at a time, and a second open is refused with `InvalidState` naming the open one; a widget popup closes by its own buttons and by Escape when focus is inside it, follows its
    widget into a detached window and back, closes with Cancel when its widget closes, and is read and answered by agents
    like a page popup.
  - **Done when:** The user opens the sample's rename widget popup on one counter widget; the second counter widget next to
    it still counts; the user detaches the first widget and finds the popup in the new window; an agent answers it with
    `Rename` and the widget shows the new name.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Widgets/WidgetView.cs`](../../NetworkInspector.BaseApp/Widgets/WidgetView.cs) `WidgetView.OpenPopupAsync`, [`NetworkInspector.BaseApp/Dashboard/WidgetFrame.razor.cs`](../../NetworkInspector.BaseApp/Dashboard/WidgetFrame.razor.cs) `WidgetFrame`, [`NetworkInspector.BaseApp.Core/Ui/Popups.cs`](../../NetworkInspector.BaseApp.Core/Ui/Popups.cs) `PopupService.CancelForWidget`
- **REQ-POPUP-CONFIRM** — The system shall offer a confirm popup with a title, a statement of what will happen, and named
    buttons, the destructive one marked.
  - **Done when:** Clearing messages opens `Clear 12 messages?` with `Clear` marked destructive and `Cancel`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/ConfirmPopup.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/ConfirmPopup.razor.cs) `ConfirmPopup`
- **REQ-POPUP-OPTION-FORM** — The system shall offer an option form popup generated from setting declarations, with the
    same editors and problem sentences as the Settings page, returning the chosen values as a typed result.
  - **Done when:** The sample's `New counter` form asks name and start value; an invalid start value shows the settings
    problem sentence; OK returns both values.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Ui/OptionForms.cs`](../../NetworkInspector.BaseApp.Core/Ui/OptionForms.cs) `OptionFormSession`, [`NetworkInspector.BaseApp/Components/Shared/OptionForm.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/OptionForm.razor.cs) `OptionForm`
- **REQ-POPUP-FILE-BROWSER** — The system shall offer a file browser popup to open files, save a file, or choose a folder,
    with filters, a typed path input (resolving typed file names against the folder by preferring an exact ordinal match,
    falling back to an unambiguous case-folded match — also across entries hidden by an active filter — and refusing ambiguous
    case variants without silently picking one), a start folder, multi-select within one folder, validation of the choice, and a
    listing bounded by a limit; when agent file access is restricted it shall honor the allowed folders.
  - **Done when:** The user opens the sample's import, navigates, filters `*.json`, types a path, and selects two files;
    typing a file name prefers an exact ordinal match, rejects ambiguous case variants, and resolves unfiltered matches cleanly;
    a folder with more entries than the limit shows the hit sentence; a restricted agent cannot choose a folder outside
    the list.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs) `FileBrowser`, [`NetworkInspector.BaseApp.Core/Files/FileListing.cs`](../../NetworkInspector.BaseApp.Core/Files/FileListing.cs) `FileListing.ListAsync`, [`NetworkInspector.BaseApp.Core/Ui/BasePopups.cs`](../../NetworkInspector.BaseApp.Core/Ui/BasePopups.cs) `FileBrowserRules.Check`
- **REQ-POPUP-AGENT-FILES** — The system shall let the user restrict file access of agents to lists of readable and
    writable folders (open by default); a command with a path outside them shall answer `NotAllowed` naming the path rule.
  - **Done when:** With read folders set to one folder, an agent's `sample.import` of a file elsewhere answers `NotAllowed`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Files/AgentFileAccess.cs`](../../NetworkInspector.BaseApp.Core/Files/AgentFileAccess.cs) `AgentFileAccess`
- **REQ-POPUP-FILE-NETWORK** — While `access.networkPaths` is off on Windows (or when a window caller sets
    `FileBrowserParameters.Network = NetworkPermission.Deny`), `files.list`, `FileBrowser`, and `FileBrowserRules.Check`
    shall refuse network paths before any file-system probe; the file browser shall fall back through documents, home,
    and the system drive root with a note for the first refusal, and an agent's `Network` parameter in `ui.popup.open`
    shall be forced to `FollowSwitch`.
  - **Done when:** Network paths are refused in `files.list`, typed browser paths, and browser answers with zero probe
    calls; start fallback shows a note; `Deny` refuses even when the switch is on; turning the switch on allows listing.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Files/FileListing.cs`](../../NetworkInspector.BaseApp.Core/Files/FileListing.cs) `FileListing`, [`NetworkInspector.BaseApp.Core/Ui/BasePopups.cs`](../../NetworkInspector.BaseApp.Core/Ui/BasePopups.cs) `FileBrowserRules`, [`NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs) `FileBrowser`
- **REQ-POPUP-AGENT-NETWORK** — While `access.networkPaths` is off on Windows, every agent command (`rest`, `mcp`, `cli`,
    `replay`) that reads or writes a file path shall refuse network paths with `NotAllowed` naming `access.networkPaths`
    regardless of `access.restrictAgentFiles` and folder lists, before touching the file system.
  - **Done when:** Agent read, write, listing, import, export, and replay calls on network paths return `NotAllowed`
    naming `access.networkPaths` even when `access.restrictAgentFiles` is off or lists a network folder, and pending
    `access.networkPaths` changes do not grant access.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Files/AgentFileAccess.cs`](../../NetworkInspector.BaseApp.Core/Files/AgentFileAccess.cs) `AgentFileAccess`
- **REQ-POPUP-FILE-DRIVES** — On Windows, stepping up from a drive root or network share root in the file browser shall
    open a drives view (showing an empty path input with a localized drives placeholder that still accepts typed full
    paths, Choose and filter disabled with localized reasons, and an empty message when zero drives are permitted), and a
    header drive switcher shall jump directly to any permitted drive; opening an unreachable or unready drive shall show an
    error sentence and keep the prior view, and if startup drive enumeration fails or times out the browser shall still
    list its start folder, show a non-blocking note, and disable the drive switcher with a localized reason; `files.drives`
    shall take empty parameters (`{}`) and return an unpaged list of permitted drives sorted by `path` (`path`, stable
    lowercase English `kind` in `fixed`, `removable`, `network`, `cdRom`, `ram`, `unknown` with `NoRootDirectory` mapped to
    `unknown`, and nullable `[UntrustedText]` `label`; empty on Linux and macOS) while obeying REQ-POPUP-FILE-NETWORK,
    REQ-POPUP-AGENT-FILES, and REQ-POPUP-FILE-LIST-TIMEOUT, never probing `DriveType.Network` readiness or volume labels
    even when `access.networkPaths` is on, keeping unready local drives with a null label, and returning zero drives when
    `access.restrictAgentFiles` is on with an empty read list (a window caller's `NetworkPermission.Deny` hides `network`
    drives in the browser); on Linux and macOS the switcher is omitted and stepping up from `/` is disabled (extends
    REQ-POPUP-FILE-BROWSER).
  - **Done when:** On Windows, the user steps up from `C:\` and from a permitted `\\server\share` root to the drives view
    (seeing the empty path input with drives placeholder and Choose/filter disabled) and jumps to another permitted drive
    via the header switcher; an unreachable drive shows an error and keeps the prior view; a failing startup drive read
    still opens the start folder with a note and disabled switcher; `files.drives` omits network drives with zero probes
    while `access.networkPaths` is off, returns permitted network drives with `kind: "network"` and `label: null` when on,
    marks `label` untrusted, and filters drives by `access.agentReadFolders` (returning none when empty and restricted).
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Files/DriveListing.cs`](../../NetworkInspector.BaseApp.Core/Files/DriveListing.cs) `DriveListing`, [`NetworkInspector.BaseApp.Core/Commands/Base/FileCommands.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/FileCommands.cs) `FileCommands.Drives`, [`NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs) `FileBrowser`
- **REQ-POPUP-FILE-LIST-TIMEOUT** — Every drive access and folder listing (`files.drives`, `files.list` including its
    folder-timestamp read and path link resolution, `ui.popup.answer` path existence checks for `base.fileBrowser`, and
    each start-folder fallback attempt) shall execute off the UI render thread without freezing the application and shall
    be bounded per command call by the configurable trust-boundary duration limit `ui.fileListTimeout` (default `30 s`,
    allowed range `1 s` to `5 min`, `off` allowed); exceeding the active timeout shall fail with `LimitExceeded` and the
    standard hit sentence naming `ui.fileListTimeout`, the measured duration, and the active limit (abandoning blocked OS
    calls off the UI thread with bounded worker concurrency), while caller cancellation (changing folder, drive, or filter
    or closing the popup) shall return `Cancelled` silently in the UI and discard late responses; while a drive or folder
    load is in flight, the file browser shall show `BusyPulse` (obeying REQ-UI-REDUCED-MOTION) with a localized loading
    status, keep Cancel, Up, and the drive switcher operable to cancel or pivot, and disable Choose (`aria-disabled="true"`
    with a localized reason) so stale selections cannot be submitted mid-wait (extends REQ-POPUP-FILE-BROWSER and
    REQ-POPUP-FILE-DRIVES).
  - **Done when:** With `ui.fileListTimeout` set to `1s`, a stalled drive listing, folder listing, or `ui.popup.answer`
    path check fails with `LimitExceeded` naming `ui.fileListTimeout`, the measured duration, and `1 s` while `BusyPulse`
    shows, Choose is disabled with a localized reason, and Cancel/navigation/other commands stay responsive; navigating away
    or closing mid-wait cancels cleanly without an error banner and discards late completions; with `off` a listing
    exceeding `1 s` completes; out-of-range values such as `500ms` or `10min` are refused naming `1 s` to `5 min`; unset,
    the default is `30 s`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/BaseAppLimits.cs`](../../NetworkInspector.BaseApp.Core/BaseAppLimits.cs) `BaseAppLimits.UiFileListTimeout`, [`NetworkInspector.BaseApp.Core/Files/BoundedFileAccess.cs`](../../NetworkInspector.BaseApp.Core/Files/BoundedFileAccess.cs) `BoundedFileAccess`, [`NetworkInspector.BaseApp.Core/Files/FileListing.cs`](../../NetworkInspector.BaseApp.Core/Files/FileListing.cs) `FileListing`, [`NetworkInspector.BaseApp.Core/Ui/BasePopups.cs`](../../NetworkInspector.BaseApp.Core/Ui/BasePopups.cs) `FileBrowserRules.CheckAsync`, [`NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs) `FileBrowser`
- **REQ-POPUP-FILE-FOLDER-MULTI** — The file browser shall support caller-set `MultiSelect` within one parent folder for
    both `Open` (several files) and `Folder` (several subfolders, or the current folder when none is selected), and shall
    refuse `Save` with `MultiSelect` enabled with `InvalidParameters` naming `multiSelect`; in `Folder` mode files shall
    render muted with `aria-disabled="true"` and a localized reason (tooltip and `aria-description`) and ignore click,
    double-click, Space, and Enter; with a fine pointer single-click selects (Ctrl/Meta-click toggles in `MultiSelect`) and
    double-click opens a folder or chooses a file in `Open` mode, while selection checkboxes (when `MultiSelect` is
    enabled) toggle selection on every pointer; answer validation shall normalize trailing separators, match OS path
    case-sensitivity, and refuse duplicate paths, file paths in `Folder` mode, multiple drive roots, and paths from
    different parents; path-list setting editors shall open `Open` and `Folder` pickers with `MultiSelect` enabled while
    single-path editors keep `MultiSelect` disabled; when a multi-pick into a path list contains both new paths and
    lexically duplicate entries (per REQ-SETTINGS-PATH-VALUES), the editor shall add the new paths and skip duplicates with
    a localized note naming the skipped count (cleared on the next edit or picker open), refuse when all picked paths are
    already present, and refuse without modifying the list if any picked path violates REQ-SETTINGS-NETWORK-EDITORS
    (extends REQ-POPUP-FILE-BROWSER and REQ-SETTINGS-PATH-EDITORS).
  - **Done when:** In `Folder` mode with `MultiSelect` enabled, files appear muted with `aria-disabled="true"` and a
    localized reason and ignore activation, selecting two subfolders of one parent via mouse, row checkbox, or keyboard
    returns both paths, and choosing with no subfolder selected returns the current folder; `ui.popup.open` of
    `base.fileBrowser` with `Save` and `MultiSelect` enabled returns `InvalidParameters` naming `multiSelect`;
    `ui.popup.answer` accepts two subfolders of one parent in `Folder` multi-select mode and refuses two drive roots,
    different parents, duplicates, files in `Folder` mode, or multiple paths when `MultiSelect` is false; multi-picking
    one new and one existing path into a `PathArray` setting adds the new path and shows a localized skipped-count note,
    while picking only existing paths shows the duplicate refusal.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Ui/BasePopups.cs`](../../NetworkInspector.BaseApp.Core/Ui/BasePopups.cs) `BasePopups.CheckFileBrowser`, `FileBrowserRules.Check`, [`NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs) `FileBrowser`, [`NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.cs) `SettingEditor`
- **REQ-POPUP-FILE-METADATA** — Each entry row in the file browser shall display its name, compact IEC binary size
    (`0 B`–`1023 B` as ungrouped whole bytes, `KiB`/`MiB`/`GiB`/`TiB`/`PiB`/`EiB` with one invariant decimal digit rounded
    away from zero and promoted when rounding reaches `1024.0` so `1023.95 KiB` renders `1.0 MiB`, and `—` for folders or
    null/negative sizes), and local modified time formatted as `yyyy-MM-dd HH:mm:ss` (`—` when `FileEntry.Modified` is
    `null`); each drive row in the drives view shall display its drive path, localized kind in English and German (`Fixed`,
    `Removable`, `Network`, `CD-ROM`, `RAM`, `Unknown` / `Festplatte`, `Wechseldatenträger`, `Netzwerk`, `CD-ROM`, `RAM`,
    `Unbekannt`), and volume label (`—` when absent), fitting down to 320 px in both languages without horizontal scroll
    (extends REQ-POPUP-FILE-BROWSER; narrows REQ-I18N-FORMATS for compact tabular sizes and fixed `yyyy-MM-dd HH:mm:ss`).
  - **Done when:** A folder with a 0-byte file, a 1,023-byte file, a 2,048-byte file, a 1,048,525-byte file (`1.0 MiB`
    after promotion), a file with `null` modified time, and a subfolder shows `0 B`, `1023 B`, `2.0 KiB`, `1.0 MiB`, `—`,
    and local `yyyy-MM-dd HH:mm:ss` timestamps (or `—` when null), and the Windows drives view shows path, localized kind,
    and label in English and German at 1920 px and 320 px with zero horizontal scroll.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Texts/DisplayFormat.cs`](../../NetworkInspector.BaseApp.Core/Texts/DisplayFormat.cs) `DisplayFormat.FileSize`, [`NetworkInspector.BaseApp.Core/Commands/Base/FileCommands.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/FileCommands.cs) `FileEntry`, [`NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs) `FileBrowser`
- **REQ-POPUP-FILE-RESPONSIVE** — The file and folder browser popup shall be fully responsive from `320 px` width upward
    (including `320 × 568` and `390 × 844` phone viewports, `390 × 844` at capped `120%` UI scale, and `744 × 1133` tablet
    with `pointer: coarse`): below `744 px` it shall fill the page area, wrap header controls (Up, drive switcher, path
    input, filter) cleanly without clipping or horizontal scroll, size its scrollable entry list via flex-fill to use the
    available popup height while keeping `Save` filename input and footer actions (`Cancel`, `Choose`) visible and
    reachable, enforce touch target floors of at least `40 × 40 px` on `pointer: coarse` (rows at least `40 px` high when
    carrying checkboxes, `36 px` single-line without checkboxes, or `48 px` two-line narrow cards) and `24 × 24 px` on
    `pointer: fine`, stack entry metadata cleanly on narrow viewports, and render accessible non-nested selection
    checkboxes (zero `nested-interactive` violations per REQ-UI-KEYBOARD-A11Y) on every selectable row when `MultiSelect`
    is enabled so touch users toggle selection via checkbox without keyboard modifiers while tapping a folder row's name
    opens the folder on `pointer: coarse` (extends REQ-POPUP-FILE-BROWSER, REQ-UI-RESPONSIVE, and REQ-UI-DENSITY).
  - **Done when:** At `320 × 568`, `390 × 844` (100% and 200% capped to 120%), and `744 × 1133` with touch emulation
    (`pointer: coarse`) in English and German, `Open`, `Save`, `Folder` (`MultiSelect`), and Windows drives views show zero
    horizontal scroll and zero axe-core accessibility violations, every control and checkbox meets the pointer target
    floor without overlap, the entry list scrolls within the popup while `Save` filename and footer buttons remain visible,
    tapping row checkboxes multi-selects files or subfolders without Ctrl, and tapping a subfolder name opens it.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor`](../../NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor) `FileBrowser`, [`NetworkInspector.BaseApp/Styles/popups.css`](../../NetworkInspector.BaseApp/Styles/popups.css) `.ni-file-browser`, [`NetworkInspector.BaseApp/wwwroot/shell.js`](../../NetworkInspector.BaseApp/wwwroot/shell.js) `isCoarsePointer`

## Retired

- **REQ-POPUP-STACK** — Popups shall form one stack shared by all windows; only the top one is operable; Escape runs its
    Cancel; focus moves into it and returns to the opener; a popup shall not hold back commands, agents, or running
    work; the number of open popups shall be a limit.
  - **State:** retired · **Replaced by:** REQ-POPUP-PAGE-STACK · **Why:** the owner decided that page popups cover only
    their page, so the stack is per page, and lower popups stay visible.
