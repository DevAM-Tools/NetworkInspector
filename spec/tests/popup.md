# Tests — Popup

Cards that prove typed popups, page popups and their stack, widget popups, the confirm popup, the option form, the file
browser, and agent file access.

### TEST-POPUP-TYPED

- **Proves:** REQ-POPUP-TYPED
- **Class:** happy
- **Layer:** UI
- **Content:** The sample runs with a browser window on its Counter page. An agent posts `ui.popup.open` with type
    `sample.rename` and parameters `{"name":"Alpha"}`, reads `ui.state`, posts `ui.popup.answer` with that id, button
    `Rename`, and values `{"name":"Beta"}`, then opens `sample.rename` again. The first open answers an id at once, the
    window shows the rename popup with `Alpha`, `ui.state` lists the popup with that id, type, and parameters, the answer
    closes the popup and the window shows `Beta`, and the second open answers a higher id than the first. Catches a popup
    agents cannot see or answer, a result that never reaches the opener, and a reused popup id.
- **Out:** wrong types, parameters, ids, and buttons (TEST-POPUP-TYPED-INVALID).
- **State:** active · **Status:** ✅

### TEST-POPUP-TYPED-INVALID

- **Proves:** REQ-POPUP-TYPED
- **Class:** error
- **Layer:** unit
- **Content:** The core composition of the sample has `sample.rename` registered and runs commands with origin agent. It
    runs `ui.popup.open` with type `sample.missing`, then with `sample.rename` and parameters `{"nam":"Alpha"}`, then
    `ui.popup.answer` for an id that was already answered and for an open popup with button `Delete`, which it does not
    offer, and answers a popup whose typed result throws during serialization. The answers are `NotFound` naming `sample.missing`, `InvalidParameters` naming `nam`, `NotFound` naming the
    id, `InvalidParameters` naming `button`, and `Failed` on serialization error while the popup stays open and cancellable, and the popup stack is unchanged after each. Catches untyped parameters
    that reach the popup view, answers to popups that no longer exist, and serialization failures stranding a popped dialog.
- **State:** active · **Status:** ✅

### TEST-POPUP-STACK

- **Proves:** REQ-POPUP-PAGE-STACK
- **Class:** happy
- **Layer:** UI
- **Content:** The sample runs a job `Count to 100` and two browser windows show the dashboard. In window 1 the user opens
    the `New counter` option form, types a name, and presses Cancel, which opens the confirm popup `Discard changes?`;
    while both are open an agent runs `app.status`. The form stays visible and inert behind the confirm, and the trail
    reads `New counter › Discard changes?`. Escape closes only the confirm, focus returns to the form's Cancel button,
    both windows show the form as the only popup and the form is inert in neither, the job's progress rises between two
    reads while both popups are open, and `app.status` answers. Catches Escape that closes the whole stack, a hidden lower
    popup, lost focus, a stack per window, and popups that block commands or jobs.
- **Out:** the open-popup limit (TEST-POPUP-LIMIT-OPEN); simultaneous opens (TEST-POPUP-STACK-CONCURRENT); coverage of
    the page only (TEST-POPUP-PAGE-SCOPE).
- **State:** active · **Status:** ✅

### TEST-POPUP-PAGE-SCOPE

- **Proves:** REQ-POPUP-PAGE-SCOPE
- **Class:** happy
- **Layer:** UI
- **Content:** At 1920 × 1080 the user opens the sample's import file browser on Counter. The popup's box lies inside the
    page area; at the center of the page rail, of the app-menu button, and of the status bar `elementFromPoint` returns
    the rail, the button, and the status bar, not the popup or its scrim. The user switches to Messages through the
    rail, the popup is not shown there, and Messages is operable; back on Counter the file browser shows the same folder.
    At 390 × 844 with the popup open, `elementFromPoint` at the app-menu button returns the button and a click opens the
    drawer. Catches a popup that blocks the whole window, hides the one global button on a phone, or is lost on a page
    switch.
- **Out:** popups without a page (TEST-POPUP-PAGE-SCOPE-AGENT); removed pages (TEST-POPUP-PAGE-REMOVED).
- **State:** active · **Status:** ✅

### TEST-POPUP-PAGE-SCOPE-AGENT

- **Proves:** REQ-POPUP-PAGE-SCOPE
- **Class:** absence
- **Layer:** UI
- **Content:** Window 1 shows Messages; window 2 is closed. An agent runs `ui.popup.open` of `sample.rename` without a page,
    then with page `counter`; `ui.state` lists the first popup on the start page `counter` and the second on `counter`.
    Then the user in window 1 runs the sample's `New counter` entry of the app menu while on Messages; that form belongs to
    `messages`. Catches a popup without an owner page or one that lands on a page nobody sees.
- **State:** active · **Status:** ✅

### TEST-POPUP-PAGE-REMOVED

- **Proves:** REQ-POPUP-PAGE-SCOPE
- **Class:** error
- **Layer:** UI
- **Content:** The sample's page `counter-2` shows the `sample.rename` popup and the opener awaits its result. The sample
    removes page `counter-2`. The opener receives Cancel, `ui.state` holds no popup of `counter-2`, and the window shows
    the start page with the removal notice. Catches popups that outlive their page and an opener that waits forever.
- **State:** active · **Status:** ✅

### TEST-POPUP-CARD

- **Proves:** REQ-POPUP-CARD
- **Class:** boundary
- **Layer:** UI
- **Content:** The user chooses `Reset layout` on the Dashboard and the confirmation opens. At 744 × 900 and at 1920 × 1080 the confirm is a card
    narrower than the page area with equal left and right gaps (± 1 px) and its top inside the page area; at 743 × 900 and
    at 390 × 844 it fills the page area (± 1 px). Catches an off-by-one band edge and a card wider than the page.
- **State:** active · **Status:** ✅

### TEST-POPUP-WIDGET

- **Proves:** REQ-POPUP-WIDGET
- **Class:** happy
- **Layer:** UI
- **Content:** The dashboard shows two counter widgets A and B at 1920 × 1080. The user opens the rename widget popup on A.
    The popup's box equals A's frame from header to status line (± 1 px), `elementFromPoint` at A's center returns the
    popup, B's add button still counts, and the page rail still navigates. An agent reads `ui.state`, sees the popup with
    widget A's id, and answers it with `Rename` and name `Gamma`; A's title shows `Gamma`. Catches a widget popup that
    covers more than its widget, blocks the page, or is invisible to agents.
- **Out:** one at a time (TEST-POPUP-WIDGET-ONE); detach and close (TEST-POPUP-WIDGET-LIFECYCLE).
- **State:** active · **Status:** ✅

### TEST-POPUP-WIDGET-ONE

- **Proves:** REQ-POPUP-WIDGET
- **Class:** collection
- **Layer:** unit
- **Content:** Widget A has no widget popup, then one, then a second open is tried; widget B opens one while A has one.
    The first open on A succeeds, the second answers `InvalidState` naming the open popup's id and type, and B's open
    succeeds; the shared state holds exactly one popup for A and one for B. Escape inside A's popup runs its Cancel and
    leaves B's popup open. Catches a widget with two popups or a refusal that leaks to other widgets.
- **State:** active · **Status:** ✅

### TEST-POPUP-WIDGET-LIFECYCLE

- **Proves:** REQ-POPUP-WIDGET
- **Class:** boundary
- **Layer:** UI
- **Content:** Widget A shows its rename widget popup, opened with the name `Typed`. The user detaches A (through
    `widget.detach`, because the popup covers A's header); the detached window shows the popup with `Typed`, and the
    dashboard placeholder shows none. Typed text that was not answered yet stays in the window it was typed in. The user returns A; the popup is back on the
    dashboard. The user closes A; its opener receives Cancel and `ui.state` holds no popup of A. Catches a popup lost on
    detach or left behind by a closed widget.
- **State:** active · **Status:** ✅

### TEST-POPUP-STACK-CONCURRENT

- **Proves:** REQ-POPUP-PAGE-STACK
- **Class:** concurrency
- **Layer:** unit
- **Content:** The core composition has `ui.popupsOpen` at 32 and no popup open. Eight threads each run `ui.popup.open`
    of `sample.rename` ten times at once. Exactly 32 opens succeed with 32 distinct ids, 48 answer `LimitExceeded`, and
    `PopupStackState` holds exactly the 32 opened popups. Catches a check-then-add race that overshoots the limit and
    duplicate ids under parallel opens.
- **State:** active · **Status:** ✅

### TEST-POPUP-LIMIT-OPEN

- **Proves:** REQ-POPUP-PAGE-STACK
- **Class:** boundary
- **Layer:** unit
- **Content:** The core composition starts with `RunOverride("ui.popupsOpen", "3")`, then with `"off"`, then without an
    override. With 3, three `ui.popup.open` calls succeed and the fourth answers `LimitExceeded` with the hit sentence
    naming `ui.popupsOpen`, 4 popups, and the limit 3; with `off`, 40 opens succeed; unset, the 33rd open is refused.
    Catches an off-by-one at the limit, an off that still bounds, and a missing default.
- **State:** active · **Status:** ✅

### TEST-POPUP-CONFIRM

- **Proves:** REQ-POPUP-CONFIRM
- **Class:** happy
- **Layer:** UI
- **Content:** On the Dashboard the user has added a widget to the default layout. The user chooses `Reset layout`, then
    Cancel, then `Reset layout` again and confirms. A popup titled `Reset the dashboard?` shows a statement of what will
    happen, a `Reset layout` button marked destructive (visibly and in its accessible description), and a `Cancel`
    button; Cancel keeps the added widget and the confirmed reset removes it. Catches a destructive action without
    confirmation and a confirm whose buttons do not say what they do.
- **State:** active · **Status:** ✅

### TEST-POPUP-OPTION-FORM

- **Proves:** REQ-POPUP-OPTION-FORM
- **Class:** happy
- **Layer:** UI
- **Content:** The user opens the sample's `New counter` form, which asks Name and Start value. The user types `Gamma` and
    `-5`, then changes the start value to `10` and presses OK. With `-5` the form shows the same problem sentence the
    Settings page shows for that declaration and OK does not answer; with `10` the form closes and the sample shows a new
    counter `Gamma` at 10. Catches a form with its own validation texts and a result that loses or retypes a value.
- **State:** active · **Status:** ✅

### TEST-POPUP-FILE-BROWSER

- **Proves:** REQ-POPUP-FILE-BROWSER
- **Class:** happy
- **Layer:** UI
- **Content:** A temporary folder holds `a.json`, `b.json`, `c.txt`, and a subfolder `sub` with `d.json`. The user opens the
    sample's import, enters `sub` and returns, sets the filter `*.json`, types the path of `sub/d.json` and then of a
    missing `x.json`, and Ctrl-selects `a.json` and `b.json` and presses Open; then an agent with read folders set to
    the temporary folder answers the import's browser with a folder outside it. Typed file matching also prefers an exact
    ordinal match, falls back to an unambiguous case-folded match (including entries hidden by an active filter), and refuses
    ambiguous case variants without picking one silently. The filter hides `c.txt`, the typed path
    selects `d.json`, the missing path shows a problem sentence and disables Open, the sample reports two imported files,
    and the agent's answer is refused with `NotAllowed`. Catches navigation that loses the start folder, a filter that is
    ignored, silent ambiguous case selection, and an unchecked choice.
- **Out:** a folder above the listing limit (TEST-POPUP-LIMIT-FILES); traversal and symbolic links
    (TEST-POPUP-FILE-BROWSER-RESTRICT).
- **State:** active · **Status:** ✅

### TEST-POPUP-FILE-BROWSER-RESTRICT

- **Proves:** REQ-POPUP-FILE-BROWSER
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** The sample host runs in process with `access.restrictAgentFiles` on, read folders `[<temp>/allowed]`, and
    write folders `[<temp>/out]`; `<temp>/allowed/link` is a symbolic link or junction to `<temp>/secret`. An agent calls
    `files.list` for `<temp>/allowed/sub`, `<temp>/allowed/../secret`, `<temp>/allowedX`, and `<temp>/allowed/link`, and
    answers a save-mode file browser with `<temp>/allowed/new.json`. Only `<temp>/allowed/sub` is listed; the three other
    paths and the save answer are refused with `NotAllowed` naming the path and the rule (`access.agentReadFolders` or
    `access.agentWriteFolders`). Catches `..` traversal, a prefix match without a separator, a link that leaves the
    folder, and reading rights used for writing.
- **State:** active · **Status:** ✅

### TEST-POPUP-LIMIT-FILES

- **Proves:** REQ-POPUP-FILE-BROWSER
- **Class:** boundary
- **Layer:** integration
- **Content:** The sample host runs in process with `--set ui.fileListEntries=100`, then with `off`; folders hold 100,
    101, and 10,050 entries. With 100, `files.list` returns all 100 entries of the first folder and, for the second, the
    hit sentence naming `ui.fileListEntries` and the limit 100 instead of a silent cut; with `off`, all 10,050 entries are
    returned over their cursor pages. Catches an off-by-one at the limit, a silently cut listing, and an off that still
    bounds.
- **State:** active · **Status:** ✅

### TEST-POPUP-AGENT-FILES

- **Proves:** REQ-POPUP-AGENT-FILES
- **Class:** error
- **Layer:** integration
- **Content:** The sample host runs in process with default settings; `<temp>/data/in.json` and `<temp>/other/x.json`
    exist. An agent posts `sample.import` with `<temp>/other/x.json`, then the user sets `access.restrictAgentFiles` on and
    read folders to `[<temp>/data]`, and the agent posts the same import and one of `<temp>/data/in.json`. The first
    import succeeds (open by default), the second answers HTTP 403 `NotAllowed` naming `<temp>/other/x.json` and
    `access.agentReadFolders`, and the third succeeds. Catches a restriction that is on by default, a refusal without the
    rule, and a restriction that also blocks allowed folders.
- **Out:** traversal, links, and write folders (TEST-POPUP-FILE-BROWSER-RESTRICT).
- **State:** active · **Status:** ✅


### TEST-POPUP-FILE-NETWORK

- **Proves:** REQ-POPUP-FILE-NETWORK
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** On Windows with `access.networkPaths` off, `files.list`, `FileBrowserRules.Check`, and `FileBrowser` refuse UNC shares, network drives, and links to shares with `NotAllowed` naming `access.networkPaths` and zero file-system calls on the probe; a caller's `NetworkPermission.Deny` refuses with `NetworkDenied` even when the switch is on and even when an agent answers the popup; an agent's `ui.popup.open` forces `Network = FollowSwitch`; `FileBrowser` falls back through documents, home, and system drive root with a note when a start folder is refused; turning `access.networkPaths` on allows listing through the probe. Catches file-browser network leaks or ignored caller restrictions.
- **State:** active · **Status:** ✅

### TEST-POPUP-AGENT-NETWORK

- **Proves:** REQ-POPUP-AGENT-NETWORK
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** On Windows with `access.networkPaths` off, agent commands (`rest`, `mcp`, `cli`, `replay`) targeting a UNC share or network drive fail with `NotAllowed` naming `access.networkPaths` even when `access.restrictAgentFiles` is off or lists a network folder, and pending `access.networkPaths` values do not open access. Catches agent file access bypassing the network-paths switch.
- **State:** active · **Status:** ✅

### TEST-POPUP-FILE-DRIVES

- **Proves:** REQ-POPUP-FILE-DRIVES
- **Class:** happy
- **Layer:** UI
- **Content:** On Windows (or against a Windows-mode fake probe with `C:\`, `D:\`, and a permitted UNC share `\\server\share`), the user steps up from `C:\` and from `\\server\share` into the drives view: the path input is empty with a localized drives placeholder and still accepts a typed full path, Choose and the filter control are disabled with localized reasons, selecting `D:\` opens `D:\`, picking `C:\` from the header drive switcher jumps straight to `C:\`, opening an unready/unreachable drive shows an error sentence while keeping the prior view, a failing startup drive enumeration still opens the start folder with a note and disabled switcher, and when zero drives are permitted an empty message appears. On Linux and macOS, the header drive switcher is not rendered and Up is disabled at `/`. Catches root navigation dead-ends, missing UNC step-up, startup drive-load failure crashes, and missing drive switching.
- **Out:** network-drive filtering and agent restrictions (TEST-POPUP-FILE-DRIVES-NETWORK); slow-drive timeout and cancellation (TEST-POPUP-LIMIT-LIST-TIMEOUT).
- **State:** active · **Status:** ✅

### TEST-POPUP-FILE-DRIVES-NETWORK

- **Proves:** REQ-POPUP-FILE-DRIVES
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** Against a fake `IFileProbe` exposing Fixed `C:\` (label `System`), unready Removable `E:\` (null label), `NoRootDirectory` `Q:\`, and Network `Z:\` drives, `files.drives` accepts `{}` and returns an unpaged array sorted by `path` with exact lowercase `kind` values (`fixed`, `removable`, `network`, `unknown`) and marks `label` as `[UntrustedText]` in agent JSON output (`untrusted` names `label`): while `access.networkPaths` is off, `Z:\` is omitted with zero share-label or folder probes; with `access.networkPaths` on and caller `NetworkPermission.Deny`, the file browser hides `Z:\`; with `access.networkPaths` on and `FollowSwitch`, `Z:\` appears with `kind: "network"`, `label: null`, and zero readiness/label probes on `Z:\` while unready `E:\` appears with `label: null`; with `access.restrictAgentFiles` on and read folders `[C:\allowed]`, an agent calling `files.drives` receives only `C:\`, and with read folders `[]` receives zero drives; on Linux/macOS `files.drives` returns an empty list. Catches drive enumeration leaking or probing disallowed network shares, unmarked untrusted labels, wrong `kind` wire strings, or unready-drive crashes.
- **State:** active · **Status:** ✅

### TEST-POPUP-LIMIT-LIST-TIMEOUT

- **Proves:** REQ-POPUP-FILE-LIST-TIMEOUT
- **Class:** boundary
- **Layer:** integration
- **Content:** `BaseAppLimits.UiFileListTimeout` declares default `30 s`, range `1 s` to `5 min`, `off` allowed, and rejects `500ms` and `10min` naming the allowed range. Against a deterministic `TimeProvider` and fake `IFileProbe`, at-limit (`1 s` / `30 s` default) succeeds while over-limit fails with `LimitExceeded` and the standard hit sentence naming `ui.fileListTimeout`, measured duration, and active limit across `files.drives`, `files.list` (including folder-timestamp/link probes), and `ui.popup.answer` (`FileBrowserRules.Check`) without blocking concurrent `app.status` or UI Cancel; while a slow load is in flight `FileBrowser` shows `BusyPulse`, keeps Cancel/Up/switcher operable, and marks `Choose` `aria-disabled="true"` with a localized reason; with `--set ui.fileListTimeout=off`, a listing exceeding `1 s` succeeds; switching folder or closing the browser mid-wait cancels cleanly (`Cancelled`, no error banner in UI) and discards the late result so the active folder stays intact. Catches freezing drive/folder/answer access, missing loading state, wrong default or range, missing hit sentence, ignored `off`, and stale async overwrites.
- **State:** active · **Status:** ✅

### TEST-POPUP-FILE-FOLDER-MULTI

- **Proves:** REQ-POPUP-FILE-FOLDER-MULTI
- **Class:** happy
- **Layer:** UI
- **Content:** A temporary folder holds subfolders `alpha`, `beta`, and file `note.txt`. Opening the file browser in `Folder` mode with `MultiSelect` enabled renders `note.txt` muted with `aria-disabled="true"` and a localized reason (tooltip and `aria-description`) and ignores click, double-click, Space, and Enter on it; selecting `alpha` and `beta` via mouse Ctrl-click, via row checkboxes, and via keyboard (`Space`/`Ctrl+Space`) and pressing Choose returns both full paths; choosing with no subfolder selected returns the parent folder; a `PathArray` setting editor opens both `Open` and `Folder` pickers with `MultiSelect` enabled while a single `Path` setting editor keeps `MultiSelect` disabled; multi-picking `[alpha, beta]` into a `PathArray` that already holds `alpha` (including case/separator variants per OS rules) adds `beta` and shows a localized skipped-count note (cleared on next edit/browse), picking only `[alpha]` shows the duplicate refusal, and picking any disallowed network path refuses without modifying the list. Catches single-only folder selection, selectable files in folder mode, wrong `MultiSelect` wiring, and broken duplicate handling.
- **Out:** Save multi-select refusal and cross-parent validation (TEST-POPUP-FOLDER-MULTI-RULES).
- **State:** active · **Status:** ✅

### TEST-POPUP-FOLDER-MULTI-RULES

- **Proves:** REQ-POPUP-FILE-FOLDER-MULTI
- **Class:** error
- **Layer:** unit
- **Content:** Opening `base.fileBrowser` (both directly and through `ui.popup.open`) with `Mode = Save` and `MultiSelect = true` fails with `InvalidParameters` naming `multiSelect`; `ui.popup.answer` / `FileBrowserRules.Check` accepts two existing subfolders in the same parent for `Folder` with `MultiSelect = true` (including trailing path separators), respects OS path case-sensitivity, and refuses two drive roots (`C:\`, `D:\`), two folders in different parents, duplicate paths, file paths in `Folder` mode, two folders when `MultiSelect = false`, and two paths in `Save` mode. Catches callers or agents bypassing multi-select mode or parent-folder constraints.
- **State:** active · **Status:** ✅

### TEST-POPUP-FILE-METADATA

- **Proves:** REQ-POPUP-FILE-METADATA
- **Class:** boundary
- **Layer:** UI
- **Content:** A temporary folder holds an empty file (`0 B`), a 1,023-byte file (`1023 B`), a 2,048-byte file (`2.0 KiB`), a 1,048,525-byte file (`1.0 MiB` after away-from-zero promotion), a 1,572,864-byte file (`1.5 MiB`), a file with unavailable modified time (`FileEntry.Modified == null` rendering `—`), and a subfolder (`—`); unit checks cover `GiB`/`TiB`/`PiB`/`EiB` and negative sizes (`—`); the drives view exposes Fixed `C:\` (`System`), Removable `E:\` (null label `—`), and Network `Z:\` (null label `—`). At 1920 × 1080 and 320 × 568 in both English and German, each entry displays its name, exact IEC size, and local `yyyy-MM-dd HH:mm:ss` timestamp (or `—` when null), each drive displays path, localized kind (`Festplatte`, `Wechseldatenträger`, `Netzwerk`, etc.), and label or `—`, and nothing scrolls horizontally. Catches missing metadata, wrong SI vs IEC units, rounding promotion bugs, null-timestamp failures, missing folder/label dashes, and German narrow-width overflow.
- **State:** active · **Status:** ✅

### TEST-POPUP-FILE-RESPONSIVE

- **Proves:** REQ-POPUP-FILE-RESPONSIVE
- **Class:** boundary
- **Layer:** UI
- **Content:** At `320 × 568`, `390 × 844` (100% and 200% capped to 120% scale per REQ-UI-SCALE-BANDS), and `744 × 1133` with touch emulation (`hasTouch: true`, `isMobile: true`, asserting `matchMedia("(pointer: coarse)").matches`) in both English and German, opening `Open`, `Save` (with filename input), `Folder` (`MultiSelect`), and Windows drives views fills the page area below `744 px` with zero horizontal scroll (`document.documentElement.scrollWidth <= window.innerWidth`), wraps header controls without clipping, keeps every interactive control and selection checkbox hit box at least `40 × 40 px` without overlap (rows ≥ `40 px` with checkboxes, `36 px` without, or `48 px` two-line cards), passes an automated axe-core scan with zero `nested-interactive` or other violations, lets the entry list scroll within the popup body while `Save` filename and `Cancel`/`Choose` remain visible and tappable, allows multi-selecting two subfolders in `Folder` mode and two files in `Open` mode via row checkboxes without Ctrl, and opens a subfolder on tap of its row name. Catches clipped headers, `nested-interactive` checkbox bugs, cramped phone/tablet hit targets, unreachable Save/footer buttons, and keyboard-only multi-select unusable on smartphones.
- **State:** active · **Status:** ✅
