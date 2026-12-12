# Tests — Widget

Cards that prove the dashboard, widget types, arranging, detaching, the widget frame, and the stored layout.

### TEST-WIDGET-DASHBOARD

- **Proves:** REQ-WIDGET-COLUMNS
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's dashboard holds its default four widgets A, B, C, and D in that column order. The journey
    opens it at 1920, 1280, 744, 743, and 320 px width and at 320 px picks C in the switcher. At 1920 px A to D show side
    by side; at 1280 px A to C show and the overflow strip lists D, which opens from there; at 744 px columns still show;
    at 743 and 320 px one widget shows with a switcher, and picking C shows C. Catches a visible set that is not a prefix
    of the order, an unreachable widget, and the wrong breakpoint for one column.
- **Out:** the column count rule at exact fits and for 0 and 1 widgets (TEST-WIDGET-DASHBOARD-RULE).
- **State:** retired · **Replaced by:** TEST-WIDGET-COLUMNS · **Why:** one widget chooser replaces the strip and the phone switcher

### TEST-WIDGET-DASHBOARD-RULE

- **Proves:** REQ-WIDGET-COLUMNS
- **Class:** boundary
- **Layer:** unit
- **Content:** `DashboardRules.VisibleCount` gets minimum widths `[300, 300, 300]` with 899, 900, and 0 px available, then
    `[]` and `[2000]` with 900 px. It returns 2, 3, 1, 0, and 1. Catches an off-by-one at an exact fit, a dashboard with
    no visible column, and a crash on an empty layout.
- **State:** active · **Status:** ✅

### TEST-WIDGET-ARRANGE

- **Proves:** REQ-WIDGET-ARRANGE
- **Class:** happy
- **Layer:** UI
- **Content:** Two browser windows show the sample's dashboard with widgets A, B, C, and D. In window 1 the user drags C's
    header before A, then focuses the divider between B and its right neighbor and presses ArrowLeft once, then holds
    ArrowLeft until B stops shrinking, then clicks A's move-right button. After the drag both windows show C, A, B, D,
    after the key press B is narrower in both windows and `commands.log` holds exactly one `dashboard.move` and one
    `dashboard.resize` for the two gestures, B never gets narrower than its minimum width, and the move button puts A
    after B. Cancelling a divider drag (`pointercancel`) restores the prior preview shares with no `dashboard.resize` command,
    and extreme `dashboard.resize` splits keep finite positive shares or refuse cleanly without mutating state. Catches a drag that sends a command per pointer move, stuck preview shares after `pointercancel`, non-finite resize shares, arrangement seen in one window only, and a minimum
    width that does not hold.
- **Out:** two windows arranging at the same moment: the commands run in order on queue `app` (code test of
    the dashboard commands in Step 27).
- **State:** active · **Status:** ✅

### TEST-WIDGET-EQUAL-WIDTHS

- **Proves:** REQ-WIDGET-EQUAL-WIDTHS
- **Class:** happy
- **Layer:** UI
- **Content:** Windows 1 and 2 show the dashboard with widgets A, B, C at shares 3, 1, 1. The user double-clicks the
    divider between A and B. A and B both get share 2 and C keeps 1, both windows show A and B equally wide (± 1 px), and
    `commands.log` holds exactly one new `dashboard.resize`. A double click on the divider between B and C after that
    gives B and C share 1.5 each. Catches a reset that touches other columns or sends one command per click.
- **State:** active · **Status:** ✅

### TEST-WIDGET-DROP-MARK

- **Proves:** REQ-WIDGET-DROP-MARK
- **Class:** boundary
- **Layer:** UI
- **Content:** The dashboard shows A, B, C. The user drags C's header over the left half of A: a mark shows at A's left
    edge; over the right half of A the mark moves to A's right edge; over C itself no mark shows. Dropping on the left
    half of A gives the order C, A, B; Escape during a drag removes the mark and keeps the order. Catches a drag without
    feedback or a mark that disagrees with the drop.
- **State:** active · **Status:** ✅

### TEST-WIDGET-DETACH

- **Proves:** REQ-WIDGET-DETACH
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's dashboard shows the counter widget at 5 in its second column. The user clicks Detach, presses
    the counter's plus button in the new browser window, then closes that window. The new window shows the counter at 5,
    the dashboard column shows a placeholder whose status reads detached with the count 6, and after the close the
    counter is back in its second column at 6. While the new window is open, a theme, UI scale, and language change made
    over REST shows in it without a reload. Catches a detached
    widget that ignores the window settings of the other windows, a detached widget that loses its state, a dashboard that does not
    show where the widget is, and a closed window that loses the widget.
- **Out:** desktop windows: the same `widget.detach` through `IDesktopShell.OpenWindow`, tested with the desktop package
    in Step 29 (Playwright cannot drive an Avalonia window); reload of the detached window: code test in Step 28.
- **State:** active · **Status:** ✅

### TEST-WIDGET-TYPES

- **Proves:** REQ-WIDGET-TYPES
- **Class:** happy
- **Layer:** UI
- **Content:** The sample starts with `--set ui.widgets=2` and an empty dashboard. The user adds a counter from the add
    control and answers its creation popup with start value 3; an agent posts `widget.create` with type `sample.counter`
    and state `{"value":7}` and reads `dashboard.read`; the user adds a third counter. The dashboard shows both counters,
    `dashboard.read` lists two different ids with values 3 and 7, and the third add shows the hit sentence naming
    `ui.widgets` and the limit 2 with no third widget. Catches routes that create widgets differently, reused ids, and
    an unbounded widget count.
- **Out:** at, over, off, and default of the limit (TEST-WIDGET-LIMIT-COUNT).
- **State:** active · **Status:** ✅

### TEST-WIDGET-LIMIT-COUNT

- **Proves:** REQ-WIDGET-TYPES
- **Class:** boundary
- **Layer:** unit
- **Content:** The core composition starts with `RunOverride("ui.widgets", "3")`, then with `"off"`, then without an
    override. With 3, three `widget.create` calls succeed, the fourth answers `LimitExceeded` with the hit sentence naming
    `ui.widgets`, 4 widgets, and the limit 3, and after `widget.close` of the second a new create succeeds with id 4, not
    2; with `off`, 70 creates succeed; unset, the 65th is refused; and exhausting the `Int64` widget id space refuses single
    and batch creates, resets, and imports atomically without mutation. Catches an off-by-one at the limit, an off that still
    bounds, an id reused after close, and `Int64` id overflow mutating state.
- **State:** active · **Status:** ✅

### TEST-WIDGET-FRAME

- **Proves:** REQ-WIDGET-FRAME-PARTS
- **Class:** error
- **Layer:** UI
- **Content:** The sample loads `Sample.Application.TestPlugins`, whose failing widget throws on its first render and whose
    blocked widget reports a block reason; a counter widget stands next to them. The user reads the frames, clicks Retry
    on the failure panel, presses the counter's plus button, and clicks Close on the blocked widget. Each frame shows
    title, plugin badge, its declared tools as icon buttons, move, detach, and close; the failing widget shows the failure
    panel with Retry and the Messages page holds exactly one Error for it; Retry renders it; the counter still counts;
    the blocked widget shows its reason and Close removes it. A fourth widget one of whose declared tools throws in its
    enabled check shows its frame without that tool, the other widgets and the page keep working, and the Messages page
    holds one Error for it. Catches one failing widget that takes down the dashboard, repeated errors, and a block state
    without a way out.
- **Out:** the status line (TEST-WIDGET-STATUS-LINE).
- **State:** active · **Status:** ✅

### TEST-WIDGET-STATUS-LINE

- **Proves:** REQ-WIDGET-STATUS-LINE
- **Class:** happy
- **Layer:** UI
- **Content:** The Dashboard shows the sample's clock and counter widgets in windows A and B. The clock's line shows a dot,
    the word `live`, and the time, which changes each second; the counter's line shows `idle` and `5 counts`. The sample's
    counter service sets the counter's line by widget id to busy with the parts `counting` and `3 of 10`; both windows
    show the busy dot, `busy`, and `counting · 3 of 10` within one second. Hovering and focusing the second part shows
    its tooltip. A click and Enter on the line run no command and move no focus into a control. In a 300 px column the
    line is one row with an ellipsis and its tooltip holds the whole line. Catches a line that is a plain text, a line
    only the view can set, a window that does not follow, and a control in the line.
- **State:** active · **Status:** ✅

### TEST-WIDGET-STATUS-LINE-NONE

- **Proves:** REQ-WIDGET-STATUS-LINE
- **Class:** absence
- **Layer:** UI
- **Content:** A widget type of a test plugin declares no status line: its frame draws none and its body ends at the
    frame's lower edge, one status line lower than the body of a counter widget beside it. Setting a status for that
    widget by id is refused with a sentence and changes nothing. A widget that never set a status shows an empty line of
    normal height with no dot and no word. Catches a line that takes space without content by default and a status
    that appears on a type that declared none.
- **State:** active · **Status:** ✅

### TEST-WIDGET-STATUS-LINE-RATE

- **Proves:** REQ-WIDGET-STATUS-LINE
- **Class:** concurrency
- **Layer:** integration
- **Content:** Eight threads set the status of one widget 100,000 times in total within one second, each with a rising
    row range as its last part, while two windows show the widget. Afterwards both lines show the last value set, the
    widget's body rendered no additional time, and the line repainted fewer than 100 times per window. Setting the status
    of a widget that was closed meanwhile is refused without an exception. Catches a body render per update, a lost
    last value, a race between setters, and a set on a closed widget that throws.
- **State:** active · **Status:** ✅

### TEST-WIDGET-STATUS-LINE-HOSTILE

- **Proves:** REQ-WIDGET-STATUS-LINE
- **Class:** trust-boundary
- **Layer:** UI
- **Content:** A plugin widget sets a status part to `<img src=x onerror=alert(1)>` and another to 5,000 characters. The
    line shows the characters as text in one row with an ellipsis, runs no script, and its tooltip is bounded as every
    tooltip. A status with 200 parts shows the first parts and an ellipsis in one row. Catches markup injection through a
    status and a status that grows the frame.
- **State:** active · **Status:** ✅

### TEST-WIDGET-TITLE-FIRST

- **Proves:** REQ-WIDGET-TITLE-FIRST
- **Class:** boundary
- **Layer:** UI
- **Content:** The counter widget is shown alone at 1920 × 1080, at 744 × 900, and at 390 × 844. At 1920 the header shows
    title, badge of a plugin widget, `Reset to 0`, move, detach, and close; at 390 the full title `Counter` is visible
    (`scrollWidth <= clientWidth`), `Reset to 0` is an entry of the header menu, and move, detach, and close are reachable.
    A plugin widget with a 60-character UI name shortens its badge before its title. Catches a title cut to a few letters
    while other controls keep their width.
- **State:** active · **Status:** ✅

### TEST-WIDGET-CLOSE-CONFIRM

- **Proves:** REQ-WIDGET-CLOSE-CONFIRM
- **Class:** happy
- **Layer:** UI
- **Content:** The user clicks close on counter widget A: a widget popup over A asks whether to close it, and widget B stays
    usable. Cancel keeps A; Close removes A in every window. With the setting that asks before closing turned off, close
    removes widget B at once without a popup. An agent's `widget.close` never asks. Catches a close without the question,
    a question that blocks the page, or one that agents must answer.
- **State:** active · **Status:** ✅

### TEST-WIDGET-COLOR

- **Proves:** REQ-WIDGET-COLOR
- **Class:** happy
- **Layer:** UI
- **Content:** The user opens the color palette in counter widget A's header and picks the third color. A's header top
    edge has that color in both windows and in dark and light; B keeps its own. After a restart A still has it; a stored
    layout whose color value is unknown restores A with the default color and one Warning. Catches a color that is not
    stored, spreads to other widgets, or breaks the restore.
- **State:** active · **Status:** ✅

### TEST-WIDGET-PERSIST

- **Proves:** REQ-WIDGET-PERSIST
- **Class:** happy
- **Layer:** UI
- **Content:** The sample starts with a fresh settings folder and `Sample.Application.TestPlugins`; the user arranges a
    counter at 7, a clock, and the test plugin's gauge in the order gauge, counter, clock with the counter widened. The
    sample restarts, then restarts without the test plugin folder, then with it again, and the user finally picks Reset in
    the dashboard menu. After the first restart order, widths, and the count 7 return; without the plugin counter and
    clock show; with it the gauge is back first; Reset shows the sample's default layout. Catches a layout that is not
    stored, an entry lost while its plugin is missing, and a reset that keeps the user's layout.
- **Out:** a save while the plugin is missing (TEST-WIDGET-PERSIST-MISSING); damaged entries (TEST-WIDGET-PERSIST-DAMAGED).
- **State:** active · **Status:** ✅

### TEST-WIDGET-PERSIST-MISSING

- **Proves:** REQ-WIDGET-PERSIST
- **Class:** absence
- **Layer:** unit
- **Content:** A stored layout holds `sample.counter`, `testplugins.gauge` with state `{"needle":42}`, and `sample.clock`,
    and the core composition has no `testplugins.gauge` type registered. The composition restores it, runs
    `dashboard.move` of the clock to index 0 (which saves), and is then rebuilt with the gauge type registered. The first
    restore shows two widgets, the saved file still holds the gauge entry with state `{"needle":42}` unchanged, and the
    rebuilt dashboard shows all three widgets with the gauge's state intact. Catches a save that drops entries of a
    missing plugin.
- **State:** active · **Status:** ✅

### TEST-WIDGET-PERSIST-DAMAGED

- **Proves:** REQ-WIDGET-PERSIST
- **Class:** error
- **Layer:** unit
- **Content:** A stored layout holds a counter, an entry without a type id, and a clock with width share `"abc"`; a second
    file is cut off in the middle of its JSON. The core composition restores each. The first restore shows counter and
    clock with the clock at its default share and emits one Warning naming the left-out entry; the cut-off file gives the
    application's default layout with one Warning and a kept copy of the damaged file. Catches a start that fails or
    loses the whole layout over one bad entry and a damaged file overwritten without a copy.
- **State:** active · **Status:** ✅

### TEST-WIDGET-COLUMNS

- **Proves:** REQ-WIDGET-COLUMNS
- **Class:** happy
- **Layer:** UI
- **Content:** Four widgets with four colours exist. At 1920 px all four show and the chooser in the top row reads `4/4`; at 1280 px with the rail expanded three show and it reads `3/4`; at 390 px one shows and it reads `1/4`. At each width the chooser has the same widgets icon and a tooltip, and its list names all four with their colour mark, their title, and a mark on those that show; choosing a hidden one brings it into view and the count follows. No strip of look-alike buttons shows at any width. With no widget on the dashboard the chooser is disabled and its tooltip says that there is no widget. Catches a control that changes its form with the width and a list in which two clocks cannot be told apart.
- **State:** active · **Status:** ✅

### TEST-WIDGET-COLUMNS-MANY

- **Proves:** REQ-WIDGET-COLUMNS
- **Class:** collection
- **Layer:** UI
- **Content:** With 64 widgets (the default widget limit), some with titles of 200 characters, the chooser reads its count without leaving the top row at 390 px, its list scrolls inside the window, long titles are shortened with a tooltip, and arrow keys and Enter choose the last widget. Catches a list that leaves the window and a count that breaks the top row.
- **State:** active · **Status:** ✅

### TEST-WIDGET-STATE-KINDS

- **Proves:** REQ-WIDGET-STATE-KINDS
- **Class:** happy
- **Layer:** integration
- **Content:** A clock (plain) and a counter (persistent, value 7) stand on the dashboard. After a restart the counter shows 7 and the clock shows its default; the stored layout and an export hold a state for the counter and none for the clock. A widget type cannot be registered as persistent without a state version. Catches the state of a plain widget written to disk and a persistent type without a version.
- **State:** active · **Status:** ✅

### TEST-WIDGET-STATE-OLDER

- **Proves:** REQ-WIDGET-STATE-KINDS
- **Class:** boundary
- **Layer:** integration
- **Content:** The stored layout holds a counter state of version 1 while the counter type declares version 2 with a conversion; a second entry holds version 3, newer than the type. The first counter shows the converted value without a Warning; the second shows the default value with one Warning that names the widget, the stored version, and the version the type reads. A counter state stored before versions existed is read as version 1 and converted; a stored state of a type that is now plain is dropped without a Warning. Catches an older state that is thrown away and a newer state that is read as if it were current.
- **State:** active · **Status:** ✅

### TEST-WIDGET-STATE-REFUSED

- **Proves:** REQ-WIDGET-STATE-KINDS
- **Class:** error
- **Layer:** integration
- **Content:** Three widgets are stored. The restore step of the second refuses its state with a reason; in a second run it throws. Each time all three widgets stand at their places, the second with its default state, one Warning names the widget and the reason, and the next save keeps the first and the third unchanged. Catches a refused state that drops the widget, the whole layout, or the start.
- **State:** active · **Status:** ✅

### TEST-WIDGET-LAYOUT-EXPORT

- **Proves:** REQ-WIDGET-LAYOUT-EXPORT
- **Class:** happy
- **Layer:** UI
- **Content:** Three widgets are arranged with colours and width shares. Export to file writes `team.layout.json` into the temp folder of the test through the file browser popup and shows a toast naming the file; Copy layout puts the same text on the clipboard seam of the test host; `dashboard.export` answers the same text on REST, MCP, and the command line. The document names the format version, the application name and version, and the three widgets in order with type, providing plugin, share, colour, and the counter value; a detached widget is exported like the others. A write into a folder that refuses it shows the reason and leaves no file; an agent's path outside the file access lists is refused; an export larger than the import limit says so in the toast and in the answer. Catches three ways to export that give three documents, a half-written file, and a document its own application cannot read back.
- **State:** active · **Status:** ✅

### TEST-WIDGET-LAYOUT-EXPORT-PRIVATE

- **Proves:** REQ-WIDGET-LAYOUT-EXPORT
- **Class:** absence
- **Layer:** integration
- **Content:** The sample runs from a settings folder whose path holds a marker word, under a profile with a marker name; a test widget type keeps a local path in its state and leaves it out of exports. The exported document holds none of the markers, no access token, and no machine or user name, while the stored layout still holds the widget's path. Exporting with a clock (plain) on the dashboard names the clock without a state. Catches a document that leaks where it came from.
- **State:** active · **Status:** ✅

### TEST-WIDGET-LAYOUT-IMPORT

- **Proves:** REQ-WIDGET-LAYOUT-IMPORT
- **Class:** happy
- **Layer:** UI
- **Content:** A second sample on a fresh settings folder imports the document of TEST-WIDGET-LAYOUT-EXPORT from the file and, in a second run, from the clipboard seam. The confirmation names how many widgets go and how many come; after it both open windows show the same three widgets in the same order, shares, colours, and counter value; `dashboard.import` with `confirm` does the same and answers the Warnings; with `dryRun` it answers what would change and changes nothing, and with neither it is refused with the sentence that asks for one. After a restart the imported layout is still there. Catches an import that only the importing window sees or that is lost at exit.
- **State:** active · **Status:** ✅

### TEST-WIDGET-LAYOUT-IMPORT-REFUSED

- **Proves:** REQ-WIDGET-LAYOUT-IMPORT
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** With `ui.layoutImportSize` at 1 MiB the system is given: a document of exactly 1 MiB (accepted), one byte more, a text that is not JSON, JSON nested 10,000 levels deep, a document without a format version, one of a newer format version, one of another application, one with 65 widgets against the widget limit of 64, one with a width share of `-1` and one with a colour of `99`, one whose widget title and counter state hold markup, an empty clipboard, a clipboard the browser refuses to read, a clipboard text above the clipboard read limit, and an agent's file path outside the file access lists. Each refused document answers one sentence that names the reason (for the size: the measured size, the limit, and its key), leaves the dashboard and the stored layout unchanged, and takes less than one second; the bad share and colour become their defaults with a Warning each; the markup shows as text and reaches the widget's own check as data. With the limit `off` the larger document is read. Catches a hostile file that exhausts memory, a half-applied import, and a refusal that does not say why.
- **State:** active · **Status:** ✅

### TEST-WIDGET-LAYOUT-IMPORT-TOLERANT

- **Proves:** REQ-WIDGET-LAYOUT-IMPORT
- **Class:** error
- **Layer:** integration
- **Content:** A document names a counter, a widget type of a plugin that is not loaded, and a counter whose state its restore step refuses. The import shows the two counters, the second with its default state, and two Warnings that name the missing type with the plugin that provides it and the refused state; the confirmation said beforehand that one widget cannot be shown. Catches an import that fails as a whole over one widget of a colleague's plugin.
- **State:** active · **Status:** ✅

### TEST-WIDGET-LAYOUT-IMPORT-UNDO

- **Proves:** REQ-WIDGET-LAYOUT-IMPORT
- **Class:** happy
- **Layer:** UI
- **Content:** Four widgets stand on the dashboard, one of them detached into its own window. The user imports a layout of two widgets: the detached window says that its widget is gone, and Undo is offered. Undo brings back the four widgets with their order, shares, colours, and states in every window, the detached one included. After a second import the user moves a widget: Undo is no longer offered, and `dashboard.importUndo` answers that there is nothing to undo; before the move the command undoes the import like the button. Catches an import that cannot be taken back and an Undo that restores over later work.
- **State:** active · **Status:** ✅

### TEST-WIDGET-LAYOUT-IMPORT-TWO

- **Proves:** REQ-WIDGET-LAYOUT-IMPORT
- **Class:** concurrency
- **Layer:** integration
- **Content:** Two agents import two different valid documents at the same moment, a hundred times. After each pair the dashboard holds exactly one of the two layouts, complete, every window shows that one, and widget ids are never reused. Catches a layout mixed from two imports.
- **State:** active · **Status:** ✅

### TEST-WIDGET-PERSIST-OPT

- **Proves:** REQ-WIDGET-PERSIST-OPT
- **Class:** happy
- **Layer:** unit
- **Content:** Default `CoreBuilder` and `BaseApplicationBuilder` compositions keep layout persistence enabled. Calling
    `DisableLayoutPersistence()` once or twice on either builder before build turns it off idempotently and exposes that
    state on `CoreComposition`. Calling `DisableLayoutPersistence()` after `Build()` or `BuildAsync()` throws
    `InvalidOperationException`. Catches a broken default, non-idempotent opt-out, missing composition state, or
    post-freeze mutation.
- **State:** active · **Status:** ✅

### TEST-WIDGET-NO-PERSIST

- **Proves:** REQ-WIDGET-NO-PERSIST
- **Class:** absence
- **Layer:** integration
- **Content:** An application with layout persistence disabled (tested both with plugins off and with plugins enabled)
    starts in window mode with a manual `TimeProvider` on a settings folder whose `ui-state.json` holds open page `jobs`,
    a details share, and saved dashboard widgets (a counter at 7, a missing plugin type, and a malformed entry). At
    start, `jobs` is open, the details share is restored, the dashboard holds the application's default layout (not the
    stored widgets), zero dashboard restore warnings are emitted, and `dashboard.restoreKept` is never invoked after
    plugins load. Next, the caller creates a persistent counter widget with value 42 and color 3, moves and resizes it,
    advances the manual clock past the 1 s save debounce, inspects the close question and `app.exit` dry run, and stops
    the composition. Dashboard commands schedule no UI state save, both the close question and `app.exit` dry run omit
    the dashboard layout from the saved list, the written `ui-state.json` preserves the open page and details share with
    no `"dashboard"` property, and a second start opens with the default dashboard again. Catches leaked widget state on
    disk, false saved claims, timer-driven dashboard saves, or restored stale layouts.
- **State:** active · **Status:** ✅

### TEST-WIDGET-NO-MENU

- **Proves:** REQ-WIDGET-NO-MENU
- **Class:** happy
- **Layer:** UI
- **Content:** A test application built with layout persistence disabled starts on a settings folder whose
    `application/ui.json` holds a pre-existing `ui.layoutImportSize` entry and opens its dashboard in Playwright at
    1440 × 900 and 390 × 844. Startup emits no warning for the orphan limit entry; the top row shows Add widget and the
    widget chooser (`2/2`), and renders no dashboard menu button (`data-tool=dash-menu`) and no layout popover
    (`dash-menu`). The user adds a counter widget, moves it, resizes a divider, picks a palette color, detaches and
    returns it, and closes it — every live widget action succeeds. Over REST, MCP, and CLI `run`, `commands.search`,
    `commands.describe`, and `/api/openapi.json` omit `dashboard.export`, `dashboard.import`, `dashboard.importUndo`,
    `dashboard.restoreKept`, and `dashboard.reset`, and calling each returns `UnknownCommand`. Settings omits
    `ui.layoutImportSize`, `settings.set` refuses it as unknown, and starting with `--set ui.layoutImportSize=1MiB` fails
    with exit code 2. Catches a dead menu control, leaked layout commands on any agent surface, orphan limit warnings, or
    broken live widget interaction.
- **State:** active · **Status:** ✅

### TEST-WIDGET-DEFAULT-LAYOUT

- **Proves:** REQ-WIDGET-DEFAULT-LAYOUT
- **Class:** happy
- **Layer:** integration
- **Content:** Application A configures its default layout with the typed builder (a persistent counter with share 1.5,
    color 3, and state value 12, followed by a plain clock with default share and UTC zone) without manual widget IDs or
    raw JSON. Application B exports a layout document and configures its default layout from that JSON document (tested
    both with layout persistence enabled and with `DisableLayoutPersistence()` so `ui.layoutImportSize` is unregistered).
    Application C configures an empty 0-widget default layout. Each starts on a fresh settings folder and shows the exact
    configured widgets in order with sequential IDs starting at 1, matching shares, colors, docked placement, and typed
    states (plain widget in JSON document starting with `DefaultState`, raw column with empty `StateJson` resolving to
    `DefaultStateJson`). Starting an application with a 4-widget default layout under `--set ui.widgets=2` on a fresh
    folder and after a damaged `ui-state.json` fallback succeeds with all 4 widgets and emits one Warning of source `ui`
    naming `ui.widgets`, 4, and 2; starting with `--set ui.widgets=off` or restoring a saved `"dashboard"` array
    (including `[]`) emits no such warning. Mutating default layout configuration on `CoreComposition.Widgets` after
    `BuildAsync` throws `InvalidOperationException` while plugin `WidgetRegistry.TryAdd` stays allowed. Catches ignored
    typed defaults, broken document loading without `ui.layoutImportSize`, missing or spurious startup limit warnings,
    empty-layout crashes, or unguarded post-build mutation.
- **State:** active · **Status:** ⬜

### TEST-WIDGET-DEFAULT-INVALID

- **Proves:** REQ-WIDGET-DEFAULT-LAYOUT
- **Class:** error
- **Layer:** unit
- **Content:** Passing `null` to `DefaultLayout`, `SetDefaultLayout`, or `SetDefaultLayoutDocument` throws
    `ArgumentNullException` immediately at call entry, and `DashboardLayoutBuilder.Add` throws on null type, non-positive
    or non-finite share, or out-of-range color eagerly. Composing default layouts is then tested with one invalid case
    each against a non-existent settings folder: `new DashboardLayout(null!)`, a `null` `DashboardColumn` entry, an
    unregistered widget type, width share 0, negative, `NaN`, `+Infinity`, and `-Infinity`, palette color 0 and 11,
    `WidgetPlacement.Detached`, `null` `StateJson`, state JSON violating the widget type's strict schema, persistent
    state refused by `PersistentWidgetType.Restore`, hand-authored `"state"` or `"stateVersion"` on a plain widget in a
    layout document, non-positive, non-integer, or unsupported `stateVersion`, a layout document that is invalid JSON,
    nested over depth 64, has an unknown member, belongs to another application, or has a newer format version, duplicate
    or non-positive IDs on `DefaultLayout`, and a default layout holding 65 widgets (above the built-in default
    `ui.widgets` ceiling of 64). Every build-time case refuses `BaseApplicationBuilder.Build`
    (`InvalidOperationException`) or `CoreBuilder.BuildAsync` (exit code 1) with one sentence naming the invalid entry
    and reason without creating the settings folder on disk. Catches invalid default layouts silently producing broken
    dashboards at runtime.
- **State:** active · **Status:** ⬜

### TEST-WIDGET-RESET-LAYOUT

- **Proves:** REQ-WIDGET-RESET-LAYOUT
- **Class:** happy
- **Layer:** UI
- **Content:** Application A without a separate reset layout rearranges its dashboard and resets via UI Reset layout and
    `dashboard.reset` back to its default layout. Application B configures an initial default layout of two widgets and a
    separate static reset layout of three widgets (with distinct shares, colors, and states). After an import creates an
    active `dashboard.importUndo`, the user detaches widget 2 into its own window, opens a widget popup on widget 1, sets
    its status line, calls `dashboard.reset` without `confirm` (refused with `InvalidState`), and runs `dashboard.reset`
    with `dryRun=true`: the answer previews the three reset widgets while the dashboard, widget IDs, detached window,
    popup, and `dashboard.importUndo` stay unchanged. The user then chooses Reset layout in the dashboard menu and
    confirms: every window shows the three reset widgets with fresh widget IDs greater than all prior IDs (ignoring any
    incoming IDs on the reset columns), the widget popup is cancelled, old status lines are dropped, the detached window
    says its widget is gone, and `dashboard.importUndo` answers nothing to undo. Application C uses a dynamic reset
    provider returning a plugin-provided widget type loaded after startup and, in a second call, an empty 0-widget layout;
    both apply cleanly. Catches a reset stuck on the startup layout, reused IDs, orphaned popups or undo state, detached
    windows left stale, or ignored dynamic providers.
- **State:** active · **Status:** ⬜

### TEST-WIDGET-RESET-INVALID

- **Proves:** REQ-WIDGET-RESET-LAYOUT
- **Class:** error
- **Layer:** integration
- **Content:** First, passing `null` to `SetResetLayout` or `SetResetLayoutDocument` throws `ArgumentNullException`
    immediately, and mutating reset layout configuration after `Build` or `BuildAsync` throws
    `InvalidOperationException`. Combining `DisableLayoutPersistence()` with a separate reset layout (static or provider)
    refuses `BaseApplicationBuilder.Build` (`InvalidOperationException`) and `CoreBuilder.BuildAsync` (exit code 1) with
    one sentence naming both options without creating the settings folder on disk; an invalid static separate reset
    layout (unregistered type, invalid share/color/state, detached placement, invalid layout document JSON, or 65 widgets
    exceeding the built-in ceiling of 64) is likewise refused before touching disk. Second, an application with a dynamic
    reset provider has a detached widget, an open widget popup, a status line, an active `dashboard.importUndo`, and a
    selected front widget, and runs `dashboard.reset` (both `confirm=true` and `dryRun=true`) against each failure case:
    provider returns `null`, `new DashboardLayout(null!)`, a `null` column entry, `null` `StateJson`, an unregistered
    type, a widget type owned by a disabled plugin, width share 0 or `Infinity`, color 11, detached placement, invalid or
    `Restore`-refused state, more widgets than live `ui.widgets`, or throws an exception. Exceeding live `ui.widgets`
    answers `LimitExceeded` with the `ui.widgets` hit sentence; every other failure answers `Failed` with a safe sentence
    leaking no raw exception message or stack trace and emits one Error to Messages. In every failure case the dashboard,
    widget IDs, detached window, widget popup, status line, `dashboard.importUndo`, and window focus remain completely
    unchanged. Catches partial resets, leaked exceptions, disabled-plugin resurrection, or invalid layouts replacing a
    healthy dashboard.
- **State:** active · **Status:** ⬜
