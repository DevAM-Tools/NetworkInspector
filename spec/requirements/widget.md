# Widget

A dashboard is one page of widgets side by side. The user arranges them, resizes them, and moves any of them into its
own window.

### Widget

- **REQ-WIDGET-ARRANGE** — The user shall reorder widgets by dragging the header and by move buttons, and resize two
    neighbors by dragging the divider or with arrow keys; minimum widths hold; each finished gesture is one command.
  - **Done when:** The user drags widget C before A, then narrows B by keyboard; the order and widths change in every
    window, and the command log shows one `dashboard.move` and one `dashboard.resize`.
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
    menu, code, agents) with a never-reused id; the number of widgets shall be a limit.
  - **Done when:** The user adds a counter widget from the add control, an agent adds a second one with `widget.create`;
    both exist with different ids; the widget beyond the limit is refused with the hit sentence.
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
