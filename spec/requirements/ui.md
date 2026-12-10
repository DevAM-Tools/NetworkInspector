# UI

The shell, its look, and the shared UI building blocks. Design values (colors, sizes, spacing) are not requirements: they
live once in the style values and show on the sample's Gallery page. Only floors and behavior are requirements here.

### UI

- **REQ-UI-STYLE-SHARED** — Every surface of the base shall draw its look from one set of style values exposed as CSS
    custom properties for both themes; applications and plugins shall be able to use the same values and components.
  - **Done when:** A test reads the stylesheet the base serves and finds no color, size, or duration literal outside the
    style value block; the sample's own page uses the custom properties and follows a theme switch.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styling/StyleValues.cs`](../../NetworkInspector.BaseApp/Styling/StyleValues.cs) `StyleValues`, [`NetworkInspector.BaseApp/Styles/foundation.css`](../../NetworkInspector.BaseApp/Styles/foundation.css) `foundation.css`
- **REQ-UI-STYLE-OPTIONAL** — The uniform look shall be offered, never enforced: an application shall be able to style
    its own pages, widgets, and popups freely, override style values, and replace the base stylesheet completely; base
    styles shall not change elements the application styles itself.
  - **Done when:** The sample overrides the accent color and its page uses its own stylesheet; a second test application
    replaces the base stylesheet and the shell still works with its own look.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styling/StyleBuilder.cs`](../../NetworkInspector.BaseApp/Styling/StyleBuilder.cs) `StyleBuilder`, [`NetworkInspector.BaseApp/Styling/StyleAssets.cs`](../../NetworkInspector.BaseApp/Styling/StyleAssets.cs) `StyleAssets`
- **REQ-UI-THEME-MODES** — The system shall offer a dark and a light theme, dark by default, switchable on the Settings
    page and by agents through one command; the first frame shall paint in the stored theme; text shall meet contrast
    4.5:1 and lines and focus rings 3:1 in both themes.
  - **Done when:** The user switches to light on the Settings page and restarts; the first frame is light; an automated
    contrast check of every base page passes in both themes.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/AppearanceHost.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppearanceHost.razor.cs) `AppearanceHost`
- **REQ-UI-PALETTE** — The system shall offer a named data palette of at least ten colours in both themes, as style
    values and to application code, for marks, badges, series, instances, and widgets; widget colours and instance colours
    shall come from it.
  - **Done when:** The sample's Gallery shows the palette with its colour names; a widget and a counter instance that
    both take palette colour 3 show the same colour; the sample's own page reads a palette colour from a custom property
    and follows a theme switch.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styling/PaletteColors.cs`](../../NetworkInspector.BaseApp/Styling/PaletteColors.cs) `PaletteColors`, [`NetworkInspector.BaseApp.Core/Ui/DataPalette.cs`](../../NetworkInspector.BaseApp.Core/Ui/DataPalette.cs) `DataPalette`, [`NetworkInspector.BaseApp/Components/Shared/InstanceBadge.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/InstanceBadge.razor.cs) `InstanceBadge`
- **REQ-UI-PALETTE-MUTED** — Every state colour, accent text colour, and data palette colour of the dark theme shall
    exhibit a channel spread (the largest minus the smallest of red, green, and blue) of at most 128 and a contrast to the
    panel between 4.5:1 and 13:1; the base shall offer the same check to an application for its own colours.
  - **Done when:** A test walks these colours of the base and finds none outside the bounds; the palette card of the
    sample's Gallery reads `all muted`; a test application that adds `#4da3ff` as a mark colour and runs the check gets
    `#4da3ff: channel spread 178, at most 128 allowed`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styling/PaletteColors.cs`](../../NetworkInspector.BaseApp/Styling/PaletteColors.cs) `PaletteColors.CheckMuted`, [`NetworkInspector.BaseApp/Styling/StyleValues.cs`](../../NetworkInspector.BaseApp/Styling/StyleValues.cs) `MutedChecked`, `data-1` … `data-10`
- **REQ-UI-SCALE** — The system shall offer a UI scale from 90 % to 200 % in steps of 10 %, picked from a list on the
    Settings page and set by agents through one command, applied at once in every window and stored per profile, scaling
    text and every length except borders and focus rings; an invalid stored value shall give 100 % with one Warning.
  - **Done when:** The user picks 200 % from the UI scale list; text and controls in both open windows are twice as
    large and borders stay one pixel; after a restart the scale is still 200 %; an agent sets 120 % with `ui.scale.set`
    and both windows follow.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/UserSettings/ScaleRule.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/ScaleRule.cs) `ScaleRule`, [`NetworkInspector.BaseApp/Styling/StyleAssets.cs`](../../NetworkInspector.BaseApp/Styling/StyleAssets.cs) `Appearance.ScalePercent`
- **REQ-UI-SCALE-BANDS** — The choice between the phone, tablet, notebook, desktop, and ultrawide layouts shall follow the
    scale: every window shall lay out for its width divided by the UI scale; where that width would fall below 320 px, the window shall show the largest step that keeps 320 px, and
    the Settings page shall say that this window shows a smaller scale (narrows REQ-UI-RESPONSIVE and REQ-UI-SCALE).
  - **Done when:** At 1280 × 800 and 200 % the window shows the phone layout (the app-menu button, no rail) and nothing
    scrolls sideways; at 1920 × 1080 and 150 % it shows the notebook layout; at 390 × 844 and 200 % it shows 120 %,
    nothing scrolls sideways, and the UI scale row says that this window shows 120 %.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/wwwroot/shell.js`](../../NetworkInspector.BaseApp/wwwroot/shell.js) `applyScale`, [`NetworkInspector.BaseApp/Styles/foundation.css`](../../NetworkInspector.BaseApp/Styles/foundation.css) `ni-window`
- **REQ-UI-FONTS-ICONS** — The system shall bundle its UI font and icon set and work offline; each icon shall have one
    meaning, be hidden from assistive technology, and every icon-only control shall have a tooltip and an accessible name.
  - **Done when:** With the network off, the shell shows the bundled font and icons; an accessibility scan finds no
    icon-only control without name and tooltip.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/Icons.cs`](../../NetworkInspector.BaseApp/Components/Shared/Icons.cs) `Icons`, [`NetworkInspector.BaseApp/Styling/StyleBuilder.cs`](../../NetworkInspector.BaseApp/Styling/StyleBuilder.cs) `StyleSheetWriter.WriteTokens`
- **REQ-UI-ICONS-CATALOG** — The base shall offer the complete bundled icon set by name to applications and plugins, not
    only the icons the base uses itself, and the sample's Gallery shall list every icon with its name and a search by
    name (extends REQ-UI-FONTS-ICONS).
  - **Done when:** The plugin's page shows a bundled icon that the base uses nowhere; on the Gallery the user types
    `plug`, sees the matching icons with their names, and copies a name; with the network off every icon still shows.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/Icons.cs`](../../NetworkInspector.BaseApp/Components/Shared/Icons.cs) `Icons.Names`, `Icons.TryGetDrawing`; [`samples/Sample.Application/Pages/GalleryPage.razor.cs`](../../samples/Sample.Application/Pages/GalleryPage.razor.cs) `GalleryPage` (icon catalog)
- **REQ-UI-ICONS-APP** — An application shall be able to add its own icons by name as SVG and use them wherever the
    base takes an icon (rail pages, app-menu entries and submenus, tools, status items, context menus); an added icon
    shall be drawn in the current text colour like a base icon and work offline; a name that no one added shall show the
    neutral icon (extends REQ-UI-FONTS-ICONS).
  - **Done when:** The sample adds the icon `sample.flask` and shows it on its Counter page in the rail, on the menu entry
    New counter, and on a Gallery tool; in the dark and the light theme it takes the text colour; with the network off it
    still shows; a menu entry that names `sample.nothing` shows the neutral icon.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/IconCatalog.cs`](../../NetworkInspector.BaseApp/Components/Shared/IconCatalog.cs) `IconCatalog`, [`NetworkInspector.BaseApp/ShellBuilder.cs`](../../NetworkInspector.BaseApp/ShellBuilder.cs) `ShellBuilder.AddIcon`
- **REQ-UI-ICONS-APP-SAFE** — The system shall refuse, when the application adds it, an icon that is not one plain SVG
    image (it holds a script, an event attribute, an external reference, or an embedded document) or whose name is
    already taken, with a sentence that names the icon and the reason; nothing of a refused icon shall reach a page.
  - **Done when:** A test application that adds an icon with a `<script>` element, one with an `onload` attribute, one
    that links `https://example.com/x.svg`, and one named `menu` fails to start, and each sentence names the icon and its
    reason.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/ApplicationIconCheck.cs`](../../NetworkInspector.BaseApp/Components/Shared/ApplicationIconCheck.cs) `ApplicationIconCheck`
- **REQ-UI-RESPONSIVE** — The UI shall be usable from 320 px width without horizontal page scroll, with layout bands at
    744, 1280, 1920, and 2560 px, touch targets of at least 40 × 40 px with a coarse pointer (a list row at least 36 px
    high) and 24 × 24 px with a fine pointer, single-line text that does not fit ending in an ellipsis with the full text on hover or focus, and tables
    turning into one card per row where columns do not fit.
  - **Done when:** The UI test walks every base page at 320, 744, 1280, 1920, and 2560 px with touch and mouse
    emulation; no page scrolls horizontally, no control is smaller than the floor, and the Plugins table shows cards at
    320 px.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styles/foundation.css`](../../NetworkInspector.BaseApp/Styles/foundation.css) `--target`, [`NetworkInspector.BaseApp/Lists/VirtualList.razor.cs`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor.cs) `VirtualList.ContainerRule`
- **REQ-UI-REDUCED-MOTION** — The UI shall use no animation except a busy pulse, and none when the user prefers reduced
    motion.
  - **Done when:** With reduced motion emulated, the busy pulse of a running job does not animate.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/BusyPulse.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/BusyPulse.razor.cs) `BusyPulse`, [`NetworkInspector.BaseApp/Styles/listpages.css`](../../NetworkInspector.BaseApp/Styles/listpages.css)
- **REQ-UI-DENSITY** — The UI shall exhibit one compact size scale chosen by the pointer, not by the window width, at
    UI scale 100 %: with a fine pointer a one-line list row and a list header 24 px high, an entry with a second line
    40 px, and buttons, inputs, and menu entries 28 px; with a coarse pointer rows 36 px, entries 48 px, and every other
    target at least 40 × 40 px, where a smaller icon keeps its drawn size inside a hit area of that size; body text
    12.5 px and no text below 10 px (sets the sizes above the floors of REQ-UI-RESPONSIVE).
  - **Done when:** At 1920 × 1080 with a mouse the sample's Lists page shows at least 36 rows, and a UI test measures a
    row at 24 px and the top-row buttons at 28 px; at 390 × 844 with touch it measures rows at 36 px and no target below
    40 × 40 px; no text on a base page computes below 10 px.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styling/StyleValues.cs`](../../NetworkInspector.BaseApp/Styling/StyleValues.cs) `list-row`, `list-entry`, `target-coarse`, [`NetworkInspector.BaseApp/Styling/StyleBuilder.cs`](../../NetworkInspector.BaseApp/Styling/StyleBuilder.cs) `StyleSheetWriter.CoarsePointerBlock`
- **REQ-UI-SHELL-FRAME** — The system shall show a shell of a page rail, the active page, and a status bar, with no
    toolbar or menu bar of its own; the shell itself never scrolls; the page rail can be collapsed to icons and becomes a
    drawer below 744 px.
  - **Done when:** At 1280 px the user collapses the rail to icons and the page grows; at 320 px the app-menu button
    opens the drawer, Escape closes it, and `document.scrollingElement.scrollTop` stays 0 on every base page.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs) `Shell`, [`NetworkInspector.BaseApp/Styles/shell.css`](../../NetworkInspector.BaseApp/Styles/shell.css) `.ni-shell-body`
- **REQ-UI-RAIL-ENTRIES** — The page rail shall list every visible page: Welcome, the application's pages and groups, the
    plugins' pages marked with the plugin's UI name, then the base pages as a fixed lower block that ends with Plugins,
    Settings, and About; below them, set apart, only the Exit control of REQ-UI-RAIL-EXIT; it shall mark the current page,
    show badges, follow pages added or removed while running, and start collapsed to icons, each with a tooltip, until
    the user expands it.
  - **Done when:** After a first start the rail shows icons only and hovering an entry names its page; the user expands
    it, sees the sample's pages, the plugin page with its badge, Messages, Jobs, Commands, Plugins, Settings, and About,
    and below them Exit set apart; opens Settings with one click and finds the rail still expanded after a restart; a
    page the sample adds while running appears in the rail of every window in its place.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/PageRail.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/PageRail.razor.cs) `PageRail`; [`NetworkInspector.BaseApp/Components/Shell/Shell.razor`](../../NetworkInspector.BaseApp/Components/Shell/Shell.razor) `Shell`
- **REQ-UI-RAIL-EXIT** — The page rail and the drawer shall end with one Exit control at their foot, set apart from the
    pages by space and a line and drawn as a control, not as a page: a power icon, the label `Exit {display name}` while
    the rail is expanded and that text as tooltip while it is collapsed, never a current-page mark; it shall run the same
    exit as the close of the main desktop window, always after the close question, also when nothing is affected; it shall
    stay at the foot while the pages scroll above it; it shall be the only Exit of the shell.
  - **Done when:** At 1920 × 1080 the collapsed rail shows the power icon at its foot below a line and a gap, its tooltip
    reads `Exit Sample Application`, and assistive technology names it a button, not a link; expanded, it reads the same
    label; pressing it with the demo job running shows the close question with `1 running job`, and confirming ends the
    process with exit code 0; at 390 × 844 the drawer ends with the same control; the app menu holds no Exit.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/RailExit.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/RailExit.razor.cs) `RailExit`; [`NetworkInspector.BaseApp/Components/Shell/Shell.razor`](../../NetworkInspector.BaseApp/Components/Shell/Shell.razor) `Shell` (rail foot, drawer scroll box)
- **REQ-UI-BADGE-CAP** — A count badge of the page rail shall show at most three digits: a count above 999 shall show as
    `999+` with the exact count in its tooltip, and the badge shall never widen or leave its entry.
  - **Done when:** The sample emits 1,500 different warnings; the Messages entry of the collapsed and of the expanded
    rail reads `999+`, its tooltip reads `1 500`, and the entry keeps its size.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/PageRail.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/PageRail.razor.cs) `PageRail.CappedCount`; [`NetworkInspector.BaseApp/Components/Shared/Badge.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/Badge.razor.cs) `Badge.Tip`
- **REQ-UI-APP-MENU** — The system shall offer exactly one app-wide menu: one button styled as application chrome, at
    the top of the page rail from 744 px and as the only global button at the start of the window below 744 px, where it
    opens the drawer holding the menu and the pages; the menu is one keyboard-operable tree with plugin entries marked.
  - **Done when:** At 1920 px and at 390 px the window shows exactly one app-menu button; the user opens it, moves to
    Sample ▸ New counter with the arrow keys, and runs it with Enter; the option form opens.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/AppMenu.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppMenu.razor.cs) `AppMenu`, [`NetworkInspector.BaseApp/Components/Shell/AppMenuPhoneButton.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppMenuPhoneButton.razor.cs) `AppMenuPhoneButton`
- **REQ-UI-APP-MENU-ORDER** — The app menu shall hold commands and no entry for a page of the rail and no Exit, in this
    order: the application's own branches, one branch per plugin that adds entries, Profiles, and Help with the
    application's guides; the application and plugins add entries only inside their own branches.
  - **Done when:** The sample with its demo plugin loaded shows Sample, Sample plugin, Profiles, and Help in this order,
    no Exit, and no entry named like a page of the rail; the sample's `New counter` entry is under Sample and runs its
    command; the plugin entry carries the badge.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs) `AppMenuTree.Build`, `AppMenuTree.Reserved`
- **REQ-UI-APP-MENU-ENTRIES** — An app menu entry of the application or of a plugin shall be able to carry an icon, a
    tooltip, a check mark, and an enabled state with a reason, each read when the menu opens; entries of one branch shall
    be grouped with a separator between groups; an entry of a plugin that failed to start shall stay, disabled, with
    the reason.
  - **Done when:** The sample's entry `Count on start` shows a check mark that follows its setting, an icon, and a
    tooltip; `Reset counter 1` is disabled at 0 and its tooltip reads `Already 0`; two groups under Sample show a
    separator; the entry of the test plugin that fails to start is disabled and names the failed plugin.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/ShellBuilder.cs`](../../NetworkInspector.BaseApp/ShellBuilder.cs) `AppMenuEntry`, `MenuEntryState`, [`NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs) `AppMenuTree.Build`
- **REQ-UI-APP-MENU-LIVE** — The application shall be able to add and remove its own app menu entries while running; every
    window shall follow without a reload.
  - **Done when:** The sample adds one entry per existing counter under Sample ▸ Counters; creating a third counter adds
    its entry in two open windows, and removing the counter removes it.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/AppMenuEntries.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppMenuEntries.cs) `AppMenuEntries`
- **REQ-UI-DRAWER-MENU-NODE** — In the drawer below 744 px the app menu shall show as one node named `Menu` above the
    pages, closed each time the drawer opens; opening it shall show only the top-level entries and branches, every
    branch closed; opening a branch shall show only its direct children, their branches closed, and close the other open
    branch of the same level; a node shall open and close by tap, click, Enter, and the arrow keys; the pages shall stand
    below the node under a heading of their own.
  - **Done when:** At 390 × 844 the user opens the drawer and sees `Menu` closed and the pages below it under `Pages`,
    with no menu command among them; taps Menu and sees Sample, Sample plugin, Profiles, and Help and no entry
    below them; taps Sample and sees its entries with Counters closed; taps Help, and Sample closes; closes and reopens
    the drawer and sees Menu closed.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/AppMenu.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppMenu.razor.cs) `AppMenu`; [`NetworkInspector.BaseApp/wwwroot/shell.js`](../../NetworkInspector.BaseApp/wwwroot/shell.js) `walkDrawerPages`
- **REQ-UI-APP-MENU-DEPTH** — The application and plugins shall be able to nest submenus inside their app-menu branches
    up to 8 levels below the branch, shown the same way in the menu and in the drawer; a deeper path shall be refused when
    it is added, with a sentence that names the path and the bound of 8.
  - **Done when:** The sample's entry Sample ▸ Demo ▸ Level 2 ▸ Level 3 ▸ Level 4 ▸ Deep entry runs its command from the
    menu at 1920 px with the arrow keys and from the drawer at 390 px with taps; a test application that adds an entry 9
    submenu levels deep fails to start with a sentence naming its path and the bound of 8.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs) `AppMenuTree.MaxSubmenuDepth`, [`NetworkInspector.BaseApp/wwwroot/shell.js`](../../NetworkInspector.BaseApp/wwwroot/shell.js) `placeSubmenu`
- **REQ-UI-MENU-BRANCH-PARTS** — A submenu of the application or of a plugin shall be able to carry an icon and a
    tooltip like an entry, shown in the menu and in the drawer (extends REQ-UI-APP-MENU-ENTRIES).
  - **Done when:** The sample's submenu Counters shows its icon in the menu at 1920 px and in the drawer at 390 px, and
    pointing at it or focusing it shows its tooltip.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/ShellBuilder.cs`](../../NetworkInspector.BaseApp/ShellBuilder.cs) `AppMenuSubmenu`, `ShellBuilder.AddMenuSubmenu`
- **REQ-UI-ONE-HOME** — Each function of the shell shall have exactly one menu place; a second way to reach it shall only
    be a keyboard shortcut or a control that acts on the element it sits on (the rail's collapse button); settings shall
    be changed only on the Settings page and by command.
  - **Done when:** A UI test collects every menu entry of the shell at 1920 px and at 390 px and finds no label twice and
    no control for theme, UI scale, or language outside the Settings page.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs) `AppMenuTree.Build`
- **REQ-UI-PAGE-TOP-ROW** — Each page shall own its top row: the shell shall give it a default top row with the page
    title and the page's tools, which a page may replace completely, and shall offer a page tool bar and a classic menu
    bar as components a page may place there.
  - **Done when:** The Dashboard shows its title and the add-widget control in one row; the sample's Gallery page shows
    its own top row with a menu bar of File and View whose entries run the sample's commands.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/PageTopRow.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/PageTopRow.razor.cs) `PageTopRow`, [`NetworkInspector.BaseApp/Components/Shared/MenuBar.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/MenuBar.razor.cs) `MenuBar`
- **REQ-UI-ICON-ACTIONS** — Actions in page top rows, widget headers, and entries shall be declared tools (icon, name,
    tooltip, an optional pressed state, an enabled state with a reason) that the base draws as icon buttons with
    tooltips; text shall stay on dialog buttons, on one primary action per page, and on a tool that declares a visible
    label.
  - **Done when:** The sample's counter widget shows Rename and Reset as icon buttons whose tooltips name the action;
    Reset is disabled at 0 and its tooltip gives the reason; a UI test finds no button without a tooltip in a top row, a
    widget header, or an entry of the base pages and the sample.
  - **State:** active · **Met:** ✅
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/Tool.cs`](../../NetworkInspector.BaseApp/Components/Shared/Tool.cs) `Tool`, [`NetworkInspector.BaseApp/Components/Shared/ToolRow.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/ToolRow.razor.cs) `ToolRow`, [`NetworkInspector.BaseApp/Widgets/WidgetView.cs`](../../NetworkInspector.BaseApp/Widgets/WidgetView.cs) `Tools`
  - **Proof:** test
- **REQ-UI-TOOL-FOLD** — Where the declared tools of a top row or a widget header do not fit, the base shall keep them
    by their declared priority and move the rest into one `More` menu that lists them with icon and name; nothing shall
    scroll sideways or leave the row.
  - **Done when:** At 390 px the top row of the sample's Gallery with six tools shows the two of highest priority and a
    More menu with the other four by name; each of the six runs its command.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/ToolOrder.cs`](../../NetworkInspector.BaseApp/Components/Shared/ToolOrder.cs) `ToolOrder.Fold`, [`NetworkInspector.BaseApp/Components/Shared/ToolRow.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/ToolRow.razor.cs) `ToolRow`
- **REQ-UI-VERTICAL-BUDGET** — The chrome shall stay small: from 744 px the page top row shall be at most 44 px high, and
    at 320 × 568 px the top row and the status bar together shall take less than a quarter of the window height.
  - **Done when:** A UI test measures the top row of every base page at 1280 × 900 at most 44 px, and top row plus status
    bar at 320 × 568 below 142 px.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styles/shell.css`](../../NetworkInspector.BaseApp/Styles/shell.css) `.ni-top`
- **REQ-UI-FILL-HEIGHT** — Every page shall get the full height between its top row and the status bar; a list, a
    widget column, or a details panel that a page shows as its main content shall fill the height left to it, and only
    that part shall scroll.
  - **Done when:** At 1920 × 1080 and at 390 × 844 the list of Messages, Jobs, and Commands ends less than 16 px above
    the status bar, each dashboard column is as high as the dashboard body, and the ten lists share the height of their
    page.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styles/shell.css`](../../NetworkInspector.BaseApp/Styles/shell.css) `.ni-page-area`, `.ni-page-fill`; [`NetworkInspector.BaseApp/Styles/listpages.css`](../../NetworkInspector.BaseApp/Styles/listpages.css) `.ni-list-page`
- **REQ-UI-STATUS-INFO** — The system shall let the base, the application, and plugins declare status bar items that show
    application-wide state as information: a text, an optional icon, a state, and an optional tooltip, set while running
    from any thread; no item shall react to a click or a key; the bar shall stay one line and drop the items of lowest
    priority first where they do not fit; an item whose value cannot be read shall be left out with one Error.
  - **Done when:** The sample's item shows `Counter 3`, follows the counter within one second, shows its tooltip on hover
    and on keyboard focus, and does nothing on a click or on Enter; at 320 px the bar is one line without the items of
    low priority; the failing item of the test plugin is missing and one Error names it; a test that sets an item
    100,000 times in one second sees the last value in the bar after fewer than 100 repaints.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/StatusItems.cs`](../../NetworkInspector.BaseApp/Components/Shell/StatusItems.cs) `StatusItem`, `StatusValue`, [`NetworkInspector.BaseApp/Components/Shell/StatusBar.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/StatusBar.razor.cs) `StatusBar`
- **REQ-UI-STATUS-BASE-ITEMS** — The status bar shall show these base items, each of which an application may hide:
    activity (`busy` while a job runs, else `idle`), the number of running jobs, the number of connected agents with the
    clients in its tooltip, the active profile, and the language.
  - **Done when:** With the sample idle the bar reads `idle`, the profile name, and `EN`; the user starts the demo job and
    reads `busy` and `1 job`; an agent connects and the bar reads `1 agent` with the client's name in the tooltip; a test
    application that hides the language item shows none.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/StatusItems.cs`](../../NetworkInspector.BaseApp/Components/Shell/StatusItems.cs) `BaseStatusItems`, `BaseStatusReads`, [`NetworkInspector.BaseApp/ShellBuilder.cs`](../../NetworkInspector.BaseApp/ShellBuilder.cs) `HideStatusItem`
- **REQ-UI-LAYERS** — The system shall stack its layers in this order, bottom to top, and never draw an element of a lower
    layer above one of a higher layer: page and widget content; widget panels; widget popups; popovers and menus; page
    popups; the application-wide gates (license popup, loading screen, close question); the context menu; tooltips,
    toasts, and the reconnect notice; a popover opened inside a popup belongs to that popup's layer.
  - **Done when:** A UI test opens each pair of layers over the same point and finds the element of the higher layer
    topmost there (`elementFromPoint`).
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styling/StyleValues.cs`](../../NetworkInspector.BaseApp/Styling/StyleValues.cs) layer tokens, [`NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs) `Shell`
- **REQ-UI-POPOVER-ANCHOR** — A popover or menu shall open at its trigger, aligned to it, move or flip to stay inside the
    window, and never be cut off by a scrolling container.
  - **Done when:** The dashboard's add-widget menu opens touching its button at 1920 px and at 390 px; a header menu of
    the rightmost widget flips to the left and is fully visible.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/wwwroot/shell.js`](../../NetworkInspector.BaseApp/wwwroot/shell.js) `anchorPopover`, `placePopover`; [`NetworkInspector.BaseApp/Styles/overlays.css`](../../NetworkInspector.BaseApp/Styles/overlays.css) `.ni-popover`
- **REQ-UI-ENTRY-LIST** — The system shall offer an entry list for things that have a state, built on the virtual list:
    each entry shows a state mark (a coloured stripe together with the state word), a main line, an optional muted second
    line, trailing facts, and its tools, and may expand in place; where the width does not fit the facts, the entry
    becomes a card of at most three lines; an empty list says what will appear; applications get it as a component.
  - **Done when:** The sample's Gallery shows an entry list of 100,000 entries in three states; the user scrolls to the
    end, expands an entry, and runs its tool; at 390 px each entry is a card of at most three lines that names its state
    in words; the empty list reads its empty text.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/EntryList.razor.cs`](../../NetworkInspector.BaseApp/Lists/EntryList.razor.cs) `EntryList`, [`NetworkInspector.BaseApp/Lists/EntryView.cs`](../../NetworkInspector.BaseApp/Lists/EntryView.cs) `EntryView`, [`NetworkInspector.BaseApp/Styles/lists.css`](../../NetworkInspector.BaseApp/Styles/lists.css) § Entry list
- **REQ-UI-DETAILS-SPLIT** — The base pages Messages, Jobs, Commands, and Plugins shall show the details of the selected
    entry only in a panel that folds out at the bottom of the page, at every width: closed at first; opened by Enter, a
    double click, the page's Details tool, and the Details entry of the entry's menu; closed by Escape and its close
    tool, with focus back on the entry; while open it follows the selection, takes half of the page height at first,
    shows on its upper edge a grip that is visible at every width and pointer and sets the share by mouse, finger, and
    arrow keys while the list stays usable above it, and offers a Maximize tool that gives it the whole height of the
    list area and then reads Restore; it shows every field in full as a name over its value, one below the other,
    scrolling only up and down, and gives long text its own scroll area with a Copy tool; no entry of these pages opens
    in place; each page keeps its open state, share, and maximized state; applications get the panel as a component.
  - **Done when:** At 390 × 844 with a finger the user opens Details from a message's menu: the panel opens
    over the lower half with a visible grip, the list stays visible and scrolls above it, and the panel shows the full
    text without scrolling sideways; the user drags the grip up, taps Maximize and the panel fills the list area, and
    taps Restore; a tap on another message shows that one; at 1920 × 1080 Enter opens the panel on Jobs, Commands, and
    Plugins, the user drags it taller, presses Escape, and focus is on the row; after a reload Enter opens it at the new
    height.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/DetailsPanel.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/DetailsPanel.razor.cs) `DetailsPanel`; [`NetworkInspector.BaseApp/Components/Shell/ShellSession.cs`](../../NetworkInspector.BaseApp/Components/Shell/ShellSession.cs) `ShellSession`
- **REQ-UI-DETAILS-FIELD-TIPS** — A details field of a base list page whose name does not explain itself shall carry a tooltip
    on its name that says what the value means, shown on hover, on keyboard focus, and on long press.
  - **Done when:** In the details of a message the user hovers `Count` and reads that it counts the arrivals of
    equal messages; at 390 px a long press on `Instance` explains it; `Text` carries no tooltip.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/DetailsFields.razor`](../../NetworkInspector.BaseApp/Components/Shared/DetailsFields.razor) `DetailsFields`, [`NetworkInspector.BaseApp/Components/Shared/DetailsField.cs`](../../NetworkInspector.BaseApp/Components/Shared/DetailsField.cs) `DetailsField.Tip`
- **REQ-UI-CARD-LINE** — Where an entry shows as a card, its first line shall hold only the state mark, the main text,
    and the entry's More tool, and each fact below shall carry its name (narrows REQ-UI-ENTRY-LIST).
  - **Done when:** At 390 × 844 the user opens Messages with a message that arrived four times: its card shows the
    type, the text, and More on the first line, the source on the second, and `Count 4`, `First` and `Latest` with their
    times on the third; the cards of Jobs and Commands name their facts the same way.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/EntryList.razor`](../../NetworkInspector.BaseApp/Lists/EntryList.razor) `EntryList`, [`NetworkInspector.BaseApp/Styles/lists.css`](../../NetworkInspector.BaseApp/Styles/lists.css) § Entry list
- **REQ-UI-ENTRY-ACTIONS-ONCE** — On the base pages Messages, Jobs, Commands, and Plugins an entry shall offer its actions,
    Details included, only in its menu, opened by its More tool at every width, a right click, a long press, the context
    menu key, or Shift+F10, each action once, and shall show no other action button (narrows REQ-UI-ENTRY-LIST).
  - **Done when:** On each of the four pages at 390 px and at 1920 px an entry shows More and no other button; its
    menu lists Details once, on Messages Copy and Delete once each, and on Jobs Cancel and Remove once each.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/DetailsPageRules.cs`](../../NetworkInspector.BaseApp/Components/Shared/DetailsPageRules.cs) `DetailsPageRules.DetailsMenuEntry`, [`NetworkInspector.BaseApp/Lists/EntryList.razor`](../../NetworkInspector.BaseApp/Lists/EntryList.razor) `EntryList`
- **REQ-UI-LIST-COLUMNS-WIDE** — Where all columns of a base list page fit its width, the page shall show its entries as a
    table: one heading row that names each column, columns of one width for all entries, the state mark first and More
    last, a cut value in full in a tooltip; below that width each entry is a card (REQ-UI-CARD-LINE).
  - **Done when:** At 1920 × 1080 on Commands the headings `State`, `Command`, `Time`, `Origin`, and `Duration`
    stand above the entries, the names of an `ok` and a `refused` call start at the same x, and every origin starts at
    the same x under `Origin`; Messages, Jobs, and Plugins show their headings the same way; at 390 px cards show.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/EntryTable.cs`](../../NetworkInspector.BaseApp/Lists/EntryTable.cs) `EntryTable`, [`NetworkInspector.BaseApp/Lists/EntryList.razor.cs`](../../NetworkInspector.BaseApp/Lists/EntryList.razor.cs) `EntryList<TItem>.Table`
- **REQ-UI-ROW-MENU-UNNUMBERED** — The menu of an entry on a base list page shall not show a row number.
  - **Done when:** More on a plugin, a message, a job, and a command opens a menu without `Row 1`; the row menu of
    the sample's virtual list still shows `Row 7` (REQ-UI-CONTEXT-MENU-PARTS).
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/VirtualList.razor.cs`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor.cs) `VirtualList<TItem>.NumberRowsInMenu`
- **REQ-UI-EXPAND-START** — Everything that opens in place (a settings group, a license entry, a branch of the drawer, a
    group of the details panel, an entry of an application's entry list) shall show its open and close control at the
    start of its line, with one pair of icons across the base.
  - **Done when:** A UI test opens Settings, About, the drawer, the details of a plugin, and the entry list of the
    sample's Gallery at 1280 px and at 390 px and finds every open and close control as the first control of its line,
    with the same two icons.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/EntryList.razor`](../../NetworkInspector.BaseApp/Lists/EntryList.razor) `EntryList<TItem>`, [`NetworkInspector.BaseApp/Components/Shell/AppMenu.razor`](../../NetworkInspector.BaseApp/Components/Shell/AppMenu.razor) `AppMenu`
- **REQ-UI-PAGE-FILTER** — The base pages Messages, Jobs, and Commands shall let the user filter their list by a text
    in a field that reads `Filter`, matched ignoring case as Contains (the default), Starts with, Ends with, or Pattern
    (a regular expression matched in linear time), and by the facets of the page (Messages: type with its count, source,
    instance; Jobs: state, instance; Commands: origin, outcome, instance); an invalid pattern, or one longer than the
    limit `ui.filterPatternSize`, shall be named next to the field and hide nothing; the page shall show how many
    entries the filter hides with one way to clear it and keep text, mode, and facets per window; agents shall filter
    the same reads by the same facets, text, and mode.
  - **Done when:** On Messages the user picks the type Error, whose chip reads `Error 3`, types `plugin`, and sees
    only the matching errors and the number of hidden entries; with Starts with and `port`, then with Pattern and
    `^port \d+ is taken`, only the port message shows; the pattern `(` is named as invalid and all entries stay; the
    user clears the filter and sees all; `messages.list` with types Error and text `plugin` returns the same entries,
    and with match `pattern` the port message; `commands.log` with origin `ui` and outcome failed and `jobs.list` with
    state running return only those.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/TextMatcher.cs`](../../NetworkInspector.BaseApp.Core/Commands/TextMatcher.cs) `TextMatcher`; [`NetworkInspector.BaseApp.Core/Commands/Base/BaseCommandSet.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/BaseCommandSet.cs) `BaseCommandSet.TryFilter`; [`NetworkInspector.BaseApp/Components/Shared/NarrowBar.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/NarrowBar.razor.cs) `NarrowBar`
- **REQ-UI-ARMED-CLEAR** — Clear all on Messages and Clear ended on Jobs shall take two presses without a popup: the
    first arms the tool (shown as dangerous, its tooltip names how many entries go and what keeps them) and shows Cancel
    beside it; the second clears; Cancel and leaving the page disarm it.
  - **Done when:** With 3 messages the user presses Clear all, reads that a second press clears all 3 messages and the
    log file keeps them, presses Cancel, and all 3 remain; two presses clear the list; no popup opened; on Jobs two
    presses of Clear ended remove the ended jobs and leave the running one.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/ArmedClear.cs`](../../NetworkInspector.BaseApp/Components/Shared/ArmedClear.cs) `ArmedClear`
- **REQ-UI-ITEM-SEPARATION** — Adjacent rows, cards, and entries of lists and menus shall be visibly separated by a line,
    a gap, or a background change in both themes.
  - **Done when:** A UI test reads two adjacent rows of Messages and two adjacent license cards at 390 px in dark and light
    and finds a border, a gap of at least 2 px, or different backgrounds.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styles/shell.css`](../../NetworkInspector.BaseApp/Styles/shell.css) `.ni-menu-item`, [`NetworkInspector.BaseApp/Styles/lists.css`](../../NetworkInspector.BaseApp/Styles/lists.css) `.ni-list-row`
- **REQ-UI-CONTEXT-MENU** — The system shall offer a context menu opened by right click, long press, the context menu key,
    and Shift+F10, with submenus, disabled entries with the reason, and entries contributed by the page, widget, or list
    that owns the clicked element.
  - **Done when:** The user long-presses a row of the sample list at 320 px and right-clicks it with a mouse; both open the
    same menu with `Copy` and the sample's own entry.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/VirtualList.razor.js`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor.js) `observe` (contextmenu, long press, keys); [`NetworkInspector.BaseApp/Lists/VirtualList.razor.cs`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor.cs) `VirtualList<TItem>._OpenMenu`; [`NetworkInspector.BaseApp/Components/Shared/ContextMenu.razor`](../../NetworkInspector.BaseApp/Components/Shared/ContextMenu.razor) `ContextMenu`
- **REQ-UI-CONTEXT-MENU-PARTS** — A context menu shall be able to show a header line that names what it is about,
    entries with an icon, a trailing detail text, and a tooltip, and a block of wrapping text; submenus shall open to the
    side, flip at the window edge, and show inline below 744 px; a card shall be able to offer a `More` button that opens
    the same menu as a right click (extends REQ-UI-CONTEXT-MENU).
  - **Done when:** The row menu of the sample's list shows the header `Row 7` and a `Copy` submenu whose entry `Text` shows
    `12 ch` as detail and the text as tooltip; at the right window edge the submenu opens to the left; at 390 px it shows
    inline, and the card's More button opens the same menu.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/ContextMenu.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/ContextMenu.razor.cs) `ContextMenu`, [`NetworkInspector.BaseApp/wwwroot/shell.js`](../../NetworkInspector.BaseApp/wwwroot/shell.js) `placeContextSubmenu`, [`NetworkInspector.BaseApp/Lists/VirtualList.razor.cs`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor.cs) (row menu, More)
- **REQ-UI-FEEDBACK** — The system shall offer tooltips (for every control without visible text and every disabled
    control, with the reason), one popover at a time, and toasts for actions the user caused; tooltips and menus of
    list rows shall cost nothing per row.
  - **Done when:** The user hovers a disabled Apply button and reads `Nothing edited in this tab`; copying a message
    shows the toast `Copied`; a list of 100,000 rows has no tooltip or menu handler per rendered row.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/IconButton.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/IconButton.razor.cs) `IconButton.DisabledReason`, [`NetworkInspector.BaseApp/Components/Shared/ShellServices.cs`](../../NetworkInspector.BaseApp/Components/Shared/ShellServices.cs) `ToastService.Show`
- **REQ-UI-DISABLED-LOOK** — A disabled control shall look disabled in both themes and shall not change its look when it
    is pointed at or pressed; its tooltip shall still give the reason, and keyboard focus shall still show its focus ring
    (extends REQ-UI-FEEDBACK).
  - **Done when:** On Settings the user points at Restore default of a setting that holds its default: the button keeps
    its muted look, shows no hover background, reads `The value is the default`, and a press changes nothing; the Cancel
    tool of an ended job on Jobs behaves the same.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/IconButton.razor`](../../NetworkInspector.BaseApp/Components/Shared/IconButton.razor) `IconButton`
- **REQ-UI-PRESS-FEEDBACK** — Every enabled interactive control of the base (text buttons, primary buttons unified on one
    primary class, destructive buttons, icon buttons, link buttons, switches, menu and drawer entries, rail entries, and
    selectable virtual-list and file-browser rows) shall show a visually distinct hover state and a visually distinct
    pressed state (distinct computed background, border, or foreground color from contrast-checked style tokens)
    immediately on input in both dark and light themes with `transition-duration: 0s` and no animations, while disabled
    controls show neither (extends REQ-UI-FEEDBACK, REQ-UI-DISABLED-LOOK, and REQ-UI-REDUCED-MOTION).
  - **Done when:** In dark and light themes, an automated UI check observes distinct computed background, border, or
    foreground color for rest, hover, and active press on enabled base controls with `transition-duration` equal to `0s`,
    passes contrast checks for every pressed color token in `StyleValues.ContrastPairs`, and confirms `aria-disabled="true"`
    controls keep identical computed colors across rest, hover, and press.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styling/StyleValues.cs`](../../NetworkInspector.BaseApp/Styling/StyleValues.cs) `StyleValues`, [`NetworkInspector.BaseApp/Styles/foundation.css`](../../NetworkInspector.BaseApp/Styles/foundation.css) `foundation.css`
- **REQ-UI-NO-SILENT-NOOP** — Every interactive base control whose action does not apply in the current state (`IconButton`,
    file-browser Up at the top-most navigable level and Choose without a valid target, `SettingEditor` Add with empty text
    and boundary Move up / Move down controls, and `SettingsPage` Apply, Discard, Expand all, and Collapse all when
    already at the target state) shall carry `aria-disabled="true"`, render with the disabled look, and expose a non-empty
    localized reason in both its rendered tooltip and `aria-description` (English and German); no base control shall appear
    enabled and silently do nothing when activated (extends REQ-UI-FEEDBACK and REQ-UI-DISABLED-LOOK).
  - **Done when:** In English and German, file-browser Up when no parent level exists (drives view on Windows, `/` on
    Linux/macOS), Choose without a valid selection or save name, Settings Add with empty text, boundary list-move controls,
    and Settings Apply/Discard/Expand all/Collapse all when already at their target state all carry `aria-disabled="true"`,
    display muted disabled styling, show a localized rendered tooltip and matching `aria-description`, and leave state
    unchanged on activation.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/IconButton.razor`](../../NetworkInspector.BaseApp/Components/Shared/IconButton.razor) `IconButton`, [`NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/FileBrowser.razor.cs) `FileBrowser`, [`NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.cs) `SettingEditor`, [`NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/SettingsPage.razor.cs) `SettingsPage`
- **REQ-UI-TEXT-SHORTENED** — Every single-line text the base shortens with an ellipsis, list cells and list headers
    included, shall show its full value in a tooltip up to 600 characters or 12 lines; past that bound the tooltip shall
    end with a note that the text continues (narrows REQ-UI-RESPONSIVE).
  - **Done when:** On Jobs a shortened cell shows its full text on hover and on keyboard focus; a text of 5,000
    characters shows its first 600 and the note; a UI test finds no shortened text without a tooltip on any base page at
    1280 px and at 390 px.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/wwwroot/shell.js`](../../NetworkInspector.BaseApp/wwwroot/shell.js) § Tooltips (`targetOf`, `boundTip`), [`NetworkInspector.BaseApp/Components/Shared/TooltipBound.cs`](../../NetworkInspector.BaseApp/Components/Shared/TooltipBound.cs) `TooltipBound`
- **REQ-UI-TOOLTIP-CONTENT** — A tooltip shall be able to take its text at the moment it is shown, from the owner of the
    element, hold line breaks, show its content as text only, and stay inside the window at a bounded width and height;
    tooltips of list rows shall still cost nothing per row (extends REQ-UI-FEEDBACK).
  - **Done when:** The sample's Gallery shows a tooltip that names the counter's value at the moment of hovering, a
    tooltip of three lines, and a tooltip of 5,000 characters that stays inside the window at 390 × 844; a tooltip text
    of `<b>x</b>` shows these seven characters; a list of 100,000 rows with row tooltips has no handler per row.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/TipSources.cs`](../../NetworkInspector.BaseApp/Components/Shared/TipSources.cs) `TipSources`, [`NetworkInspector.BaseApp/Lists/VirtualList.razor.cs`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor.cs) `RowTooltip`, [`NetworkInspector.BaseApp/Components/Shell/ShellCallbacks.cs`](../../NetworkInspector.BaseApp/Components/Shell/ShellCallbacks.cs) `TipText`
- **REQ-UI-TOOLTIP-LIFETIME** — A tooltip shall show while its element is pointed at or has keyboard focus and hide as
    soon as the pointer leaves the element, the focus moves on, or Escape is pressed; it shall never take a click, so the
    control under it stays usable (extends REQ-UI-FEEDBACK).
  - **Done when:** At 1920 × 1080 the user points at a rail entry and reads its tooltip, moves the pointer straight down
    onto the next rail entry where the tooltip lay, and clicks: the first tooltip is gone and the next page opens; the
    user tabs to a tool, reads its tooltip, and Escape hides it.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/wwwroot/shell.js`](../../NetworkInspector.BaseApp/wwwroot/shell.js) `initTooltips`, [`NetworkInspector.BaseApp/Styles/foundation.css`](../../NetworkInspector.BaseApp/Styles/foundation.css) `.ni-tip`
- **REQ-UI-KEYBOARD-A11Y** — Every control shall be reachable and operable by keyboard with a visible focus ring, have
    an accessible name equal to its visible label or tooltip and an accessible state; focus shall be trapped only inside
    an open popup, popover, or drawer, which Escape closes.
  - **Done when:** An automated accessibility scan of every base page finds no violation; the UI test tabs through the
    shell and every page without a focus trap.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Styles/foundation.css`](../../NetworkInspector.BaseApp/Styles/foundation.css) `:focus-visible`, [`NetworkInspector.BaseApp/Components/Shared/Toolbar.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/Toolbar.razor.cs) `Toolbar`
- **REQ-UI-CLIPBOARD** — The system shall copy text to the clipboard in the browser and in the desktop window, and read
    from it only on a user action, bounded by a read limit.
  - **Done when:** The user copies a message in the browser and in the desktop window and pastes it elsewhere; pasting a
    text above the read limit shows the hit sentence.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/wwwroot/clipboard.js`](../../NetworkInspector.BaseApp/wwwroot/clipboard.js), [`NetworkInspector.BaseApp.Desktop/DesktopBridge.cs`](../../NetworkInspector.BaseApp.Desktop/DesktopBridge.cs) `DesktopBridge`
- **REQ-UI-BASE-ENTRY-TIPS** — Every base entry and branch of the app menu and phone drawer (including Exit) shall carry
    a localized tooltip beyond its label in English and German, exposed as `aria-description`, reachable by hover,
    keyboard focus, and touch long press; a long press that shows a tooltip on a menu entry or Exit shall swallow the
    trailing click so the entry does not run.
  - **Done when:** A UI test walks every base app-menu and drawer entry and Exit at 1920 px and 390 px in English and
    German, verifies hover, focus, `aria-description`, and touch long press, and confirms a long press on Exit keeps
    the application running.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/AppMenu.razor`](../../NetworkInspector.BaseApp/Components/Shell/AppMenu.razor), [`NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs), [`NetworkInspector.BaseApp/Components/Shell/RailExit.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/RailExit.razor.cs), [`NetworkInspector.BaseApp/wwwroot/shell.js`](../../NetworkInspector.BaseApp/wwwroot/shell.js)
- **REQ-UI-MENU-TIP-PLACE** — A tooltip for an entry inside a menu or drawer shall never overlap its entry or an open
    submenu; where side room exists beside the menu list it shall sit beside the list without overlapping other entries,
    except at the top edge of a full-width drawer taller than the window where it sits below the entry without
    overlapping it.
  - **Done when:** Hovering a branch with an open submenu (Sample ▸ Counters) and a drawer entry places the tooltip
    without overlapping the entry or the open submenu.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/wwwroot/shell.js`](../../NetworkInspector.BaseApp/wwwroot/shell.js) `placeMenuTip`
- **REQ-UI-MENU-BAR-TIPS** — Page menu bar entries (`MenuBarItem`) shall support an optional tooltip and an optional
    disabled reason (disabling the entry and showing the reason as its tooltip and `aria-description`), reachable by
    hover, keyboard focus, and long press.
  - **Done when:** On the sample Gallery page, `File ▸ New counter` shows its tooltip via hover, focus, long press, and
    `aria-description`, and the disabled `File ▸ Export counters` entry shows its disabled reason and runs nothing on
    click.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/MenuBarItem.cs`](../../NetworkInspector.BaseApp/Components/Shared/MenuBarItem.cs) `MenuBarItem`, [`NetworkInspector.BaseApp/Components/Shared/MenuBar.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/MenuBar.razor.cs) `MenuBar`

## Retired

- **REQ-UI-CARD-FACTS** — Where an entry shows as a card, its first line shall hold only the state mark, the main text,
    and the entry's Details and More tools, and each fact below shall carry its name (narrows REQ-UI-ENTRY-LIST).
  - **State:** retired · **Replaced by:** REQ-UI-CARD-LINE · **Why:** owner feedback at Gate B (2026-11-25): the entry offers its actions in its menu only (REQ-UI-ENTRY-ACTIONS-ONCE)
- **REQ-UI-DETAILS-BOTTOM** — The base pages Messages, Jobs, Commands, and Plugins shall show the details of the selected
    entry only in a panel that folds out at the bottom of the page, at every width: closed at first; opened by Enter, a
    double click, the entry's Details tool, which shows on every entry at every width, and its context menu entry;
    closed by Escape and its close tool, with focus back on the entry; while open it follows the selection, takes half
    of the page height at first and a share the user can change while the list stays usable above it, shows every field
    in full as a name over its value, one below the other, scrolling only up and down, and gives long text its own
    scroll area with a Copy tool; no entry of these pages opens in place; each page keeps its open state and share;
    applications get the panel as a component.
  - **State:** retired · **Replaced by:** REQ-UI-DETAILS-SPLIT · **Why:** owner feedback at Gate B (2026-11-25): the grip was invisible on a phone, the panel could not take the full height, and Details was offered three times
- **REQ-UI-PAGE-NARROW** — The base pages Messages, Jobs, and Commands shall let the user narrow their list by a text
    and by the facets of the page (Messages: type with its count, source, instance; Jobs: state, instance; Commands:
    origin, outcome, instance), show how many entries the narrowing hides with one way to clear it, and keep the
    narrowing per window; agents shall narrow the same reads by the same facets and the same text.
  - **State:** retired · **Replaced by:** REQ-UI-PAGE-FILTER · **Why:** owner feedback at Gate B (2026-11-25): `Narrow by text` is jargon, and a long list needs anchored and pattern matches
- **REQ-UI-DRAWER-STEPS** — In the drawer below 744 px the app menu shall open with only its top-level entries
    and branches shown, every branch closed; opening a branch shall show only its direct children, their branches closed,
    and close the other open branch of the same level; a branch shall open and close by tap, click, Enter, and the arrow
    keys; the drawer shall open with every branch closed again each time.
  - **State:** retired · **Replaced by:** REQ-UI-DRAWER-MENU-NODE · **Why:** the menu shows as one node above the pages in the drawer (owner, 2026-11-24).
- **REQ-UI-APP-MENU-COMMANDS** — The app menu shall hold commands and no entry for a page of the rail, in this order: the
    application's own branches, one branch per plugin that adds entries, Profiles, Help with the application's guides,
    and Exit; the application and plugins add entries only inside their own branches.
  - **State:** retired · **Replaced by:** REQ-UI-APP-MENU-ORDER · **Why:** Exit left the app menu for the foot of the rail (owner, 2026-11-24).
- **REQ-UI-RAIL-PAGES** — The page rail shall list every visible page and nothing else: Welcome, the application's pages
    and groups, the plugins' pages marked with the plugin's UI name, then the base pages as a fixed lower block that ends
    with Plugins, Settings, and About; it shall mark the current page, show badges, follow pages added or removed while
    running, and start collapsed to icons, each with a tooltip, until the user expands it.
  - **State:** retired · **Replaced by:** REQ-UI-RAIL-ENTRIES · **Why:** the rail ends with the Exit control set apart below the pages (owner, 2026-11-24).
- **REQ-UI-DETAILS-PANEL** — The base pages Messages, Jobs, and Commands shall show the details of the selected entry
    in a panel that folds out at the bottom of the page: closed at first; opened by Enter, a double click, and the
    entry's Details tool or context menu entry; closed by Escape and its close tool, with focus back on the entry; while
    open it follows the selection, shows every field in full, gives long text (a stack trace, parameters) its own scroll
    area and a Copy tool, and takes a share of the page height the user can change while the list stays usable above
    it; on a phone it covers the list; each page keeps its open state and share; applications get it as a component.
  - **State:** retired · **Replaced by:** REQ-UI-DETAILS-BOTTOM · **Why:** the owner wants the panel at half height on every width, also on a phone and on Plugins, and no entry that opens in place (2026-11-24).
- **REQ-UI-TEXT-SIZE** — The system shall offer a text size from 90 % to 140 % in steps of 10 %, applied at once in every
    window and stored, scaling every length except borders and focus rings through the root font size; an invalid stored
    value shall give 100 % with one Warning.
  - **State:** retired · **Replaced by:** REQ-UI-SCALE · **Why:** the owner asked for a UI scale up to 200 % for shared
    screens, picked from a list (2026-11-23).
- **REQ-UI-MASTER-DETAIL** — The base list pages shall show the details of the selected entry in one pattern: a details
    panel beside the list from 1280 px and a page popup below 1280 px, opened by selection, Enter, and a context menu
    entry, closed by Escape, showing every field of the entry in full; applications get the same pattern as a component.
  - **State:** retired · **Replaced by:** REQ-UI-DETAILS-PANEL · **Why:** the owner wants the details in a panel at the
    bottom of the page, closed by default (2026-11-20).
- **REQ-UI-THEMES** — The system shall offer a dark and a light theme, dark by default, switchable from the toolbar, the
    Settings page, and agents through one command; the first frame shall paint in the stored theme; text shall meet
    contrast 4.5:1 and lines and focus rings 3:1 in both themes.
  - **State:** retired · **Replaced by:** REQ-UI-THEME-MODES · **Why:** the owner wants one home per function; the
    toolbar switch duplicated the Settings page.
- **REQ-UI-SHELL** — The system shall show a shell of a menu panel, one toolbar row, a page area, and a status bar; only
    the page area scrolls; the menu panel can be collapsed and becomes a drawer below 744 px.
  - **State:** retired · **Replaced by:** REQ-UI-SHELL-FRAME · **Why:** pages own their top row; the shell has no
    toolbar row of its own.
- **REQ-UI-MENU-PANEL** — The menu panel shall list Welcome, then application and plugin pages, then Messages, Jobs,
    Commands, Plugins, Settings, Licenses, and About; mark the current page; show badges; follow pages added or removed
    while running; and mark plugin pages with the plugin's UI name.
  - **State:** retired · **Replaced by:** REQ-UI-PAGE-RAIL · **Why:** application-wide pages moved into the one app menu.
- **REQ-UI-TOOLBAR-STATUS** — The system shall let the base, the application, and plugins contribute toolbar items and
    status bar items, each optionally opening a popover; a failing item shall be left out with one Error.
  - **State:** retired · **Replaced by:** REQ-UI-STATUS-ITEMS · **Why:** the shell toolbar is gone; app-wide actions live
    in the app menu, page actions in the page's top row.
- **REQ-UI-PAGE-RAIL** — The page rail shall list only pages: the application and plugin pages, then Messages, Jobs, and
    Commands; it shall mark the current page, show badges, follow pages added or removed while running, and mark plugin
    pages with the plugin's UI name; Welcome, Settings, Plugins, Licenses, and About are reached from the app menu.
  - **State:** retired · **Replaced by:** REQ-UI-RAIL-PAGES · **Why:** the owner could not find Settings; every page is on
    the rail again (owner, 2026-11-20).
- **REQ-UI-APP-MENU-TREE** — The app menu shall hold, in this order: Application (Settings, Profiles, Plugins), the
    application's own branches, one branch per plugin that adds entries, Help (Welcome, the application's guides,
    Licenses, About), and Exit; the application and plugins add entries only inside their own branches.
  - **State:** retired · **Replaced by:** REQ-UI-APP-MENU-COMMANDS · **Why:** pages left the menu; it holds commands only.
- **REQ-UI-STATUS-ITEMS** — The system shall let the base, the application, and plugins contribute status bar items that
    show application-wide state, each optionally opening a popover or its home page; a failing item shall be left out with
    one Error.
  - **State:** retired · **Replaced by:** REQ-UI-STATUS-INFO · **Why:** status bars show information only; nothing in
    them is a control (owner, 2026-11-20).
- **REQ-UI-MAIN-MENU** — The system shall offer a main menu tree with base entries (File, View, Tools, Help) that the
    application and plugins extend, keyboard-operable, with plugin entries marked.
  - **State:** retired · **Replaced by:** REQ-UI-APP-MENU · **Why:** one app-wide menu behind one button; a classic menu
    bar is only a component a page may use.
