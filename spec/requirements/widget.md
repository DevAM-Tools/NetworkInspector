# Widget

A dashboard is one page of widgets side by side. The user arranges them, resizes them, and moves any of them into its
own window.

### Widget

- **REQ-WIDGET-ARRANGE** — The user shall reorder widgets by dragging the header and by move buttons, and resize two
    neighbors by dragging the divider or with arrow keys; minimum widths hold, `dashboard.resize` preserves strictly positive
    finite width shares (refusing unrepresentable splits without mutating state), a cancelled divider drag (`pointercancel`)
    restores the prior preview shares without sending a command, and each finished gesture is one command.
  - **Done when:** The user drags widget C before A, then narrows B by keyboard; the order and widths change in every
    window, and the command log shows one `dashboard.move` and one `dashboard.resize`; cancelling a divider drag restores the
    prior visual widths with no `dashboard.resize`; and extreme `dashboard.resize` splits keep finite positive shares or
    refuse cleanly without corrupting the layout.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Dashboard/DashboardPage.razor.js`](../../NetworkInspector.BaseApp/Dashboard/DashboardPage.razor.js) `observe`, [`NetworkInspector.BaseApp/Dashboard/DashboardBridge.cs`](../../NetworkInspector.BaseApp/Dashboard/DashboardBridge.cs) `DashboardBridge`
- **REQ-WIDGET-EQUAL-WIDTHS** — A double click on the divider between two widgets shall give both the same width share
    of their combined width, as one command (narrows REQ-WIDGET-ARRANGE).
  - **Done when:** Widgets A and B have shares 3 and 1; the user double-clicks their divider; both are equally wide in
    every window and the command log shows one `dashboard.resize`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Dashboard/DashboardPage.razor.js`](../../NetworkInspector.BaseApp/Dashboard/DashboardPage.razor.js) `observe` (divider double click)
- **REQ-WIDGET-DROP-MARK** — While the user drags a widget header, the dashboard shall show a mark at the place where the
    widget lands, before or after the column under the pointer (narrows REQ-WIDGET-ARRANGE).
  - **Done when:** The user drags widget C over the left half of A; a mark shows at A's left edge; dropping puts C before
    A.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Dashboard/DashboardPage.razor.js`](../../NetworkInspector.BaseApp/Dashboard/DashboardPage.razor.js) `observe` (drop marker, Escape)
- **REQ-WIDGET-DETACH** — The user shall move a widget into its own window (a browser window in web mode, a desktop window
    in desktop mode) and back; the widget keeps its state; the dashboard shows where it is; closing the detached window
    returns it.
  - **Done when:** The user detaches the counter widget, changes the counter in the detached window, sees the change on
    the dashboard placeholder's status, closes the window, and the widget is back in its column.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Dashboard/DetachedWindows.cs`](../../NetworkInspector.BaseApp/Dashboard/DetachedWindows.cs) `DetachLauncher.OpenAsync`, [`NetworkInspector.BaseApp/Dashboard/DetachedPage.razor.cs`](../../NetworkInspector.BaseApp/Dashboard/DetachedPage.razor.cs) `DetachedPage`
- **REQ-WIDGET-TYPES** — The system shall let the application and plugins register widget types with a typed state, a
    creation popup, a minimum width, and an agent read; widgets are created by one command from every route (add control,
    menu, code, agents) with a never-reused 64-bit id (refusing single or batch widget-id allocations atomically when the
    `Int64` id space would overflow without partially mutating state); the number of widgets shall be a limit.
  - **Done when:** The user adds a counter widget from the add control, an agent adds a second one with `widget.create`;
    both exist with different ids; exhausting the `Int64` widget id space refuses single and batch creates/resets/imports
    atomically without mutation; and the widget beyond the limit is refused with the hit sentence.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Widgets/WidgetBuilder.cs`](../../NetworkInspector.BaseApp/Widgets/WidgetBuilder.cs) `WidgetBuilder.Add`, [`NetworkInspector.BaseApp/Widgets/WidgetRegistration.cs`](../../NetworkInspector.BaseApp/Widgets/WidgetRegistration.cs) `WidgetRegistration.CreateAsync`
- **REQ-WIDGET-FRAME-PARTS** — Each widget shall have a frame with a header (title, plugin badge, the tools it
    declares, move, detach, close), a status line unless its type declares none, and a block state with reason that
    always offers Close; a widget that fails shall show a failure panel with Retry and one Error, a tool that fails shall
    be left out with one Error, and every other widget keeps working.
  - **Done when:** The test plugin's failing widget shows the panel; Retry renders it; the widget whose tool throws shows
    its frame without that tool; the counter widget next to them still works and shows its tools as icon buttons.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Dashboard/WidgetFrame.razor.cs`](../../NetworkInspector.BaseApp/Dashboard/WidgetFrame.razor.cs) `WidgetFrame`, [`NetworkInspector.BaseApp/Widgets/WidgetView.cs`](../../NetworkInspector.BaseApp/Widgets/WidgetView.cs) `Tools`
- **REQ-WIDGET-STATUS-LINE** — The system shall let a widget show a status line of a state (none, idle, busy, live), drawn
    as a dot and a word, and ordered text parts with an optional tooltip each; the widget's view and the application, by
    widget id, shall set it while running; an update shall repaint the line only and reach every window that shows the
    widget; nothing in the line shall react to a click or a key; a widget type may declare that its widgets have no
    status line.
  - **Done when:** The sample's clock widget shows `live` and the ticking time; the counter widget shows `idle · 5
    counts`; the sample sets the counter's line from its service and two windows follow; the widget of a type without a
    status line gives its body the space; a test that sets 100,000 statuses in one second renders the widget body no
    additional time.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Widgets/WidgetStatus.cs`](../../NetworkInspector.BaseApp/Widgets/WidgetStatus.cs) `WidgetStatuses`, [`NetworkInspector.BaseApp/Widgets/WidgetStatusBoard.cs`](../../NetworkInspector.BaseApp/Widgets/WidgetStatusBoard.cs) `WidgetStatusBoard`, [`NetworkInspector.BaseApp/Dashboard/WidgetStatusLine.razor.cs`](../../NetworkInspector.BaseApp/Dashboard/WidgetStatusLine.razor.cs) `WidgetStatusLine`
- **REQ-WIDGET-TITLE-FIRST** — As a widget header narrows, the widget's own controls shall move into a header menu and the
    badge shall shorten before the title is shortened; move, detach, and close stay reachable at every width.
  - **Done when:** At 390 px the counter widget's header shows its full title `Counter`; `Reset to 0` is in the header
    menu; close is visible.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Dashboard/WidgetFrame.razor.cs`](../../NetworkInspector.BaseApp/Dashboard/WidgetFrame.razor.cs) `WidgetFrame` (header menu), [`NetworkInspector.BaseApp/Styles/dashboard.css`](../../NetworkInspector.BaseApp/Styles/dashboard.css) `.ni-widget-head`
- **REQ-WIDGET-CLOSE-CONFIRM** — Closing a widget from its header shall ask in a widget popup whether to close it, unless
    the user turned the question off in the settings; a close by an agent or a command never asks.
  - **Done when:** The user clicks close on a counter widget; a widget popup asks; Cancel keeps it; with the setting off
    the widget closes at once.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Dashboard/WidgetFrame.razor.cs`](../../NetworkInspector.BaseApp/Dashboard/WidgetFrame.razor.cs) `WidgetFrame` (close question), [`NetworkInspector.BaseApp.Core/BaseSettings.cs`](../../NetworkInspector.BaseApp.Core/BaseSettings.cs) `widgets.confirmClose`
- **REQ-WIDGET-COLOR** — The user shall pick a color for each widget from a palette in its header; the color marks the
    header's top edge and is stored with the layout.
  - **Done when:** The user picks the third palette color for a counter widget and restarts; the header's top edge has
    that color.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/Base/WidgetCommands.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/WidgetCommands.cs) `WidgetCommands.SetColor`, [`NetworkInspector.BaseApp.Core/Ui/UiStateFile.cs`](../../NetworkInspector.BaseApp.Core/Ui/UiStateFile.cs) `UiStateFile`
- **REQ-WIDGET-PERSIST** — The system shall store the dashboard layout (order, width shares, states of widgets whose
    state may be stored) and restore it tolerantly: a bad entry is left out with a Warning, a bad value becomes its
    default, and an entry of a plugin that is missing is kept for the next save; the application defines the default
    layout and the user can reset to it.
  - **Done when:** The user arranges three widgets and restarts; the layout returns; with the plugin of one widget
    removed, two widgets show and the third returns when the plugin is back.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Ui/DashboardState.cs`](../../NetworkInspector.BaseApp.Core/Ui/DashboardState.cs) `DashboardState.Restore`, [`NetworkInspector.BaseApp/Dashboard/DashboardView.cs`](../../NetworkInspector.BaseApp/Dashboard/DashboardView.cs) `DashboardView.Compute`

- **REQ-WIDGET-COLUMNS** — The system shall offer one dashboard page per application on which widgets stand side by side
    as columns with width shares; the visible columns shall be the longest prefix of the column order that fits the
    window width, and below 744 px one column shall show; at every width one widget chooser in the page's top row, a
    widgets icon with the shown and the total count (`3/7`), shall list every widget with its colour, its title, and
    whether it shows, and choosing one shall bring it into view; the list shall scroll when the widgets do not fit; with
    no widget the chooser shall be disabled and say so.
  - **Done when:** At 1920 px four widgets show and the chooser reads `4/4`; at 1280 px with the rail expanded three
    show, the chooser reads `3/4` and lists the four with their colours, and choosing the fourth shows it; at 390 px one
    shows and the chooser has the same icon, reads `1/4`, and lists the same four; with 64 widgets the list scrolls and
    every widget can be chosen by keyboard.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Dashboard/DashboardPage.razor.cs`](../../NetworkInspector.BaseApp/Dashboard/DashboardPage.razor.cs) `DashboardPage`; [`NetworkInspector.BaseApp/Dashboard/DashboardView.cs`](../../NetworkInspector.BaseApp/Dashboard/DashboardView.cs) `DashboardView.Compute`, `DashboardView.Choices`
- **REQ-WIDGET-STATE-KINDS** — A widget type shall be either plain or persistent, told apart by its type and not by a
    flag: the state of a plain widget shall never be written to the stored layout or to an export; a persistent widget
    type shall declare a state version and shall be able to check, convert, and refuse a stored state when it is
    restored; a refused state shall give the widget at its place with its default state and one Warning that names the
    widget and the reason; a state stored before versions existed shall be read as version 1 (narrows REQ-WIDGET-TYPES
    and REQ-WIDGET-PERSIST).
  - **Done when:** The sample's clock (plain) and counter (persistent) widgets are arranged and the sample restarts: the
    counter shows its value again and the stored layout holds no state of the clock; a stored counter state of an older
    version is converted by the counter's own step; a stored state the counter refuses gives a counter widget at its
    place with the default value and one Warning naming the widget and the reason, and the other widgets are unchanged.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Ui/Widgets.cs`](../../NetworkInspector.BaseApp.Core/Ui/Widgets.cs) `PersistentWidgetType<TState>`, `WidgetType.RestoreStored`; [`NetworkInspector.BaseApp.Core/Ui/UiStateFile.cs`](../../NetworkInspector.BaseApp.Core/Ui/UiStateFile.cs) `UiStateFile`; [`NetworkInspector.BaseApp.Core/Ui/DashboardState.cs`](../../NetworkInspector.BaseApp.Core/Ui/DashboardState.cs) `DashboardState.RestoreKept`
- **REQ-WIDGET-LAYOUT-EXPORT** — The user shall export the dashboard layout from the dashboard's top row to a file and to
    the clipboard, and agents by command: one JSON document with a format version, the application's name and version,
    and per widget its type, the plugin that provides the type, order, width share, colour, and the state of persistent
    widgets; a persistent widget type shall be able to leave parts of its state out of an export; the document shall
    hold no path, user name, machine name, or token that the base adds; a file path given by an agent shall obey the
    file access lists for agents; a write that fails shall leave no partial file and say why; an export larger than the
    import limit shall say so.
  - **Done when:** The user arranges three widgets, exports to the file `team.layout.json`, and reads the toast naming
    the file; Copy layout puts the same document on the clipboard; `dashboard.export` answers the same document; the
    document names the format version and the three widgets and holds no path of this machine.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Ui/LayoutDocument.cs`](../../NetworkInspector.BaseApp.Core/Ui/LayoutDocument.cs) `LayoutDocument.TryWrite`; [`NetworkInspector.BaseApp.Core/Commands/Base/DashboardCommands.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/DashboardCommands.cs) `DashboardCommands`; [`NetworkInspector.BaseApp/Dashboard/DashboardPage.razor.cs`](../../NetworkInspector.BaseApp/Dashboard/DashboardPage.razor.cs) `DashboardPage`
- **REQ-WIDGET-LAYOUT-IMPORT** — The user shall import a layout from a file or from the clipboard, and agents by command;
    the system shall check the document as untrusted input (its size against the limit `ui.layoutImportSize`, default
    1 MiB, 16 KiB to 256 MiB, may be off; its JSON form; its format version; its application name; its widget count
    against the widget limit) and refuse a failing document with one sentence that names the reason, changing nothing;
    an accepted document shall replace the dashboard layout in every window after a confirmation that names how many
    widgets go and how many come, and shall be restored as tolerantly as a stored layout, each left-out or defaulted
    part with a Warning that names the missing plugin where the document names one; one Undo, in the UI and by command,
    shall bring the replaced layout back until the next layout change; a file path given by an agent shall obey the file
    access lists for agents.
  - **Done when:** A second sample on a fresh settings folder imports `team.layout.json` and shows the same three widgets
    in the same order, widths, colours, and counter values; a document that names a widget type of a plugin that is not
    loaded shows the other widgets and one Warning naming the type; a document of 2 MiB, a text that is not JSON, a
    document of another application, and a document of a newer format version are each refused with their reason and
    the dashboard is unchanged; Undo brings back the layout from before the import.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Ui/LayoutDocument.cs`](../../NetworkInspector.BaseApp.Core/Ui/LayoutDocument.cs) `LayoutDocument.TryRead`; [`NetworkInspector.BaseApp.Core/Ui/DashboardState.cs`](../../NetworkInspector.BaseApp.Core/Ui/DashboardState.cs) `DashboardState.TryImport`, `DashboardState.TryUndoImport`; [`NetworkInspector.BaseApp.Core/BaseAppLimits.cs`](../../NetworkInspector.BaseApp.Core/BaseAppLimits.cs) `BaseAppLimits.UiLayoutImportSize`
- **REQ-WIDGET-PERSIST-OPT** — The system shall let an application disable dashboard layout persistence on its core or
    web builder before build; layout persistence shall remain enabled by default, calling `DisableLayoutPersistence` more
    than once before build shall be idempotent, the effective persistence state shall be readable on the composed core,
    and changing the switch after `Build` or `BuildAsync` shall throw `InvalidOperationException` (narrows
    REQ-WIDGET-PERSIST, REQ-WIDGET-LAYOUT-EXPORT, REQ-WIDGET-LAYOUT-IMPORT, and REQ-APP-UI-STATE-SAVED).
  - **Done when:** An application built without calling `DisableLayoutPersistence` keeps saving its dashboard and
    showing the dashboard menu as before; an application calling `DisableLayoutPersistence` once or twice starts with
    layout persistence off and exposes that state on the composed core; calling `DisableLayoutPersistence` after `Build`
    or `BuildAsync` throws `InvalidOperationException`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Ui/Widgets.cs`](../../NetworkInspector.BaseApp.Core/Ui/Widgets.cs) `WidgetRegistry.DisableLayoutPersistence`, [`NetworkInspector.BaseApp/Widgets/WidgetBuilder.cs`](../../NetworkInspector.BaseApp/Widgets/WidgetBuilder.cs) `WidgetBuilder.DisableLayoutPersistence`, [`NetworkInspector.BaseApp.Core/CoreComposition.cs`](../../NetworkInspector.BaseApp.Core/CoreComposition.cs) `CoreComposition.IsLayoutPersistenceEnabled`
- **REQ-WIDGET-NO-PERSIST** — While dashboard layout persistence is disabled, the system shall start the dashboard with
    the application's default layout (or empty when none is configured) without reading or restoring any `"dashboard"`
    entry from `ui-state.json` and without invoking `dashboard.restoreKept` (including when plugins are enabled), shall
    never write dashboard columns or widget state (including states of persistent widget types) to `ui-state.json` on
    change or at exit, shall not schedule a UI state save on dashboard or widget changes, shall keep other UI state
    parts (open page, details panel shares, application parts) restoring and saving normally, and shall omit the
    dashboard layout from the close question and `app.exit` saved list (narrows REQ-WIDGET-PERSIST,
    REQ-WIDGET-STATE-KINDS, REQ-WIDGET-COLOR, REQ-APP-UI-STATE-SAVED, and REQ-APP-CLOSE-QUESTION).
  - **Done when:** A test application with layout persistence disabled (including with plugins enabled) starts on a
    settings folder holding a `ui-state.json` with a saved open page, a details share, and saved dashboard widgets
    (including an invalid entry and a missing plugin type): it opens the saved page, restores the details share, and
    shows its default dashboard with zero dashboard restore warnings; the user adds a persistent counter widget, changes
    its value and color, moves it, advances the clock past the save delay, opens the close question and runs `app.exit`
    dry run, and exits; no save is scheduled by dashboard commands, both the close question and `app.exit` omit the
    dashboard layout from the saved list, the written `ui-state.json` keeps the open page and details share with no
    `"dashboard"` property, and the next start shows the default dashboard again.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Ui/UiStateFile.cs`](../../NetworkInspector.BaseApp.Core/Ui/UiStateFile.cs) `UiStateFile`, [`NetworkInspector.BaseApp.Core/CoreComposition.cs`](../../NetworkInspector.BaseApp.Core/CoreComposition.cs) `CoreComposition`, [`NetworkInspector.BaseApp/Hosting/CloseReport.cs`](../../NetworkInspector.BaseApp/Hosting/CloseReport.cs) `CloseReport.SavedList`
- **REQ-WIDGET-NO-MENU** — While dashboard layout persistence is disabled, the dashboard page shall omit the dashboard
    menu control and its popover (export, copy, import, paste, undo import, reset layout) from the top row, the system
    shall omit `dashboard.export`, `dashboard.import`, `dashboard.importUndo`, `dashboard.restoreKept`, and
    `dashboard.reset` from the command catalog (and REST, OpenAPI, MCP, and CLI), and shall omit live settings
    registration of `ui.layoutImportSize` (keeping it in `BaseAppLimits.All`, leaving any pre-existing value in
    `application/ui.json` as a silent orphan, and refusing `--set ui.layoutImportSize=…` with exit code 2 and
    `settings.set` as unknown), while keeping live widget use (Add widget, widget chooser, arranging, resizing,
    detaching, coloring, closing, status lines, widget popups, `ui.widgets`, and the remaining `dashboard.*` and
    `widget.*` commands) working normally (narrows REQ-WIDGET-PERSIST, REQ-WIDGET-LAYOUT-EXPORT, and
    REQ-WIDGET-LAYOUT-IMPORT).
  - **Done when:** Opening the dashboard of an application with layout persistence disabled shows Add widget and the
    widget chooser with no dashboard menu button or layout actions at desktop and phone widths; the user adds, moves,
    resizes, colors, detaches, and closes widgets normally; `commands.search`, `commands.describe`, `/api/openapi.json`,
    MCP, and CLI `run` omit or refuse `dashboard.export`, `dashboard.import`, `dashboard.importUndo`,
    `dashboard.restoreKept`, and `dashboard.reset` with `UnknownCommand`; Settings omits `ui.layoutImportSize`, an
    existing entry in `application/ui.json` raises no warning, and `--set ui.layoutImportSize=1MiB` fails with exit
    code 2.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Dashboard/DashboardPage.razor.cs`](../../NetworkInspector.BaseApp/Dashboard/DashboardPage.razor.cs) `DashboardPage`, [`NetworkInspector.BaseApp.Core/Commands/Base/BaseCommandSet.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/BaseCommandSet.cs) `BaseCommandSet`, [`NetworkInspector.BaseApp.Core/CoreBuilder.cs`](../../NetworkInspector.BaseApp.Core/CoreBuilder.cs) `CoreBuilder`
- **REQ-WIDGET-DEFAULT-LAYOUT** — The system shall let an application declare its default layout (including an empty
    0-widget layout) through a typed builder (referencing registered widget types with optional typed state, width share,
    and palette color, without manual widget IDs or raw JSON, validating non-null type, finite positive share, and valid
    palette color or none eagerly on `Add`), from a layout document JSON of the application (validated strictly for
    UTF-8, JSON depth 64, closed member sets, format, format version, and application name without depending on the
    `ui.layoutImportSize` setting; plain widgets carry neither `"state"` nor `"stateVersion"` and start with their
    default state, while a hand-authored `"state"` or `"stateVersion"` on a plain widget or a non-positive, non-integer,
    or unsupported `stateVersion` is refused), or through the existing `DefaultLayout` property (where `null` `StateJson`
    is refused and empty `StateJson` resolves to the type's default state); null arguments to configuration setters or
    methods shall throw `ArgumentNullException` at call entry; sequential widget IDs starting at 1 shall be assigned
    automatically for typed-builder and layout-document defaults (and existing `DefaultLayout` entries must carry unique
    positive IDs); every default layout entry (including structurally invalid layouts with null column lists or null
    entries) shall be validated strictly at build time before starting (registered type, docked placement, finite
    positive width share, valid palette color or none, strict state validation including `PersistentWidgetType.Restore`
    for persistent types, and widget count within the built-in default `ui.widgets` ceiling of 64), refusing an invalid
    declaration with `InvalidOperationException` on `BaseApplicationBuilder.Build` or exit code 1 on
    `CoreBuilder.BuildAsync` before touching disk with one sentence naming the problem, and freezing default layout
    configuration once composed (while keeping `WidgetRegistry.TryAdd` open for plugins); whenever the default layout
    remains active at startup because no saved `"dashboard"` array was restored (fresh folder,
    `DisableLayoutPersistence()`, missing `"dashboard"`, damaged/oversized/unreadable `ui-state.json` fallback, or
    non-window start modes) and holds more widgets than a finite live `ui.widgets` setting, startup shall keep the full
    default layout and emit one Warning (source `ui`) naming `ui.widgets`, the default widget count, and the live limit,
    emitting no such warning when `ui.widgets` is `off` or when any saved `"dashboard"` array (including empty `[]`) is
    restored (extends REQ-WIDGET-PERSIST).
  - **Done when:** An application declares its default layout via the typed builder with shares, colors, and typed
    states, a second declares its default layout from an exported layout document JSON (including with layout persistence
    disabled), and a third declares an empty default layout; each starts on a fresh folder showing the exact configured
    widgets with sequential IDs starting at 1; starting an application whose active default layout holds 4 widgets with
    `--set ui.widgets=2` (on a fresh folder or after a damaged `ui-state.json` fallback) succeeds with all 4 widgets and
    emits one Warning of source `ui` naming `ui.widgets`, 4, and 2 (whereas `--set ui.widgets=off` or restoring a saved
    `"dashboard"` array emits no such warning); null configuration arguments throw `ArgumentNullException` immediately,
    and declarations with a null column list, null entry, unregistered type, non-positive or non-finite share,
    out-of-range color, detached placement, null `StateJson`, invalid or refused state, `"state"` or `"stateVersion"` on
    a plain widget or invalid `stateVersion` in a document, mismatched layout document, duplicate or non-positive IDs on
    `DefaultLayout`, or more than 64 widgets are each refused before touching disk with one sentence naming the problem;
    mutating default layout configuration after build throws `InvalidOperationException`.
  - **State:** active · **Met:** ⬜
  - **Proof:** test
- **REQ-WIDGET-RESET-LAYOUT** — While dashboard layout persistence is enabled, the system shall let an application
    configure the reset layout restored by `dashboard.reset` and the dashboard menu's Reset layout either as a static
    layout (typed builder, strict layout document JSON following the same rules as `REQ-WIDGET-DEFAULT-LAYOUT`
    independent of `ui.layoutImportSize`, or `DashboardLayout`, validated strictly at build time including the built-in
    default `ui.widgets` ceiling of 64 before touching disk; defaulting to the default layout when unset) or through a
    runtime provider evaluated on the command queue when `dashboard.reset` runs (allowing empty layouts, runtime-chosen
    defaults, and plugin-provided widget types loaded after startup; providers must not re-enter queue `app` commands);
    null arguments to reset layout configuration methods shall throw `ArgumentNullException` at call entry, reset layout
    configuration shall freeze once composed (throwing `InvalidOperationException` on post-build mutation while keeping
    `WidgetRegistry.TryAdd` open for plugins), and configuring a separate reset layout while layout persistence is
    disabled shall be refused before touching disk (`InvalidOperationException` on `BaseApplicationBuilder.Build`, exit
    code 1 on `CoreBuilder.BuildAsync`) with one sentence naming both options; incoming widget IDs on static
    `DashboardLayout` reset declarations and dynamic reset providers shall be ignored because a successful reset always
    replaces the dashboard atomically with fresh never-reused widget IDs, cancels widget popups and drops status lines of
    removed widgets, marks open detached widget windows as gone, and clears `dashboard.importUndo`; `dryRun=true` shall
    evaluate and validate the reset layout and preview it without changing the dashboard, widget IDs, detached windows,
    popups, or `dashboard.importUndo`; every produced reset layout shall be validated strictly (non-null layout, non-null
    columns and entries, registered non-disabled type, docked placement, finite positive shares, valid palette colors,
    non-null `StateJson` with empty resolving to the type's default state, valid states including
    `PersistentWidgetType.Restore`, and widget count within live `ui.widgets`), answering `LimitExceeded` with the
    `ui.widgets` hit sentence when over the widget limit or `Failed` with a safe sentence (no raw exception or stack
    trace leaked) plus one Error in Messages for an invalid or throwing provider, while leaving the dashboard, widget IDs,
    detached windows, popups, status lines, `dashboard.importUndo`, and UI view focus unchanged (extends
    REQ-WIDGET-PERSIST).
  - **Done when:** An application without a separate reset layout resets to its default layout; an application combining
    `DisableLayoutPersistence` with a separate reset layout is refused before creating its settings folder; an
    application with a separate static reset layout starts with its initial layout, previews the reset layout with
    `dashboard.reset` `dryRun=true` without mutating state or `dashboard.importUndo`, refuses unconfirmed agent reset
    with `InvalidState`, and resets via UI Reset layout and `dashboard.reset` to the reset layout (including an empty
    reset layout) with fresh IDs while cancelling open widget popups, dropping status lines, marking detached windows
    gone, and clearing `dashboard.importUndo`; a dynamic reset provider resets to runtime-chosen widgets including a
    loaded plugin widget type; invalid static reset layouts (> 64 widgets, invalid document JSON, bad columns) fail
    before touching disk and post-build reset layout mutation throws `InvalidOperationException`; a provider that returns
    null, a null column/state, an unregistered or disabled-plugin type, an invalid share, color, placement, or state,
    exceeds live `ui.widgets`, or throws causes `dashboard.reset` (and `dryRun=true`) to answer `LimitExceeded` or safe
    `Failed` (emitting one Error to Messages for invalid/throwing providers) while leaving the dashboard, widget IDs,
    detached windows, popups, status lines, `dashboard.importUndo`, and window focus unchanged.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

## Retired

- **REQ-WIDGET-DASHBOARD** — The system shall offer one dashboard page per application on which widgets stand side by
    side as columns with width shares; the visible columns are the longest prefix of the column order that fits the window
    width, the rest are reachable through an overflow strip; below 744 px one column shows with a switcher.
  - **State:** retired · **Replaced by:** REQ-WIDGET-COLUMNS · **Why:** one widget chooser with colours at every width replaces the overflow strip and the phone switcher (owner, 2026-11-24).
- **REQ-WIDGET-FRAME** — Each widget shall have a frame with header (title, plugin badge, own controls, move, detach,
    close), a status line, and a block state with reason that always offers Close; a widget that fails shall show a
    failure panel with Retry and one Error, and every other widget keeps working.
  - **State:** retired · **Replaced by:** REQ-WIDGET-FRAME-PARTS · **Why:** header controls become declared tools, and a
    widget type may have no status line (owner, 2026-11-20).
