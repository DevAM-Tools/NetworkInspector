# Tests — UI

Cards that prove the shell, its look, and the shared UI building blocks; design values get no card, only floors and behavior.

### TEST-UI-STYLE-SHARED

- **Proves:** REQ-UI-STYLE-SHARED
- **Class:** happy
- **Layer:** UI
- **Content:** The test fetches `/_base/tokens.css` and the base component stylesheet from the running sample. Outside the custom-property blocks for `:root`, `[data-theme="dark"]`, and `[data-theme="light"]`, neither sheet holds a color literal (`#…`, `rgb(`, `hsl(`, a named color), a length literal other than `0`, or a duration literal. The sample's Counter page, whose own stylesheet uses `var(--…)`, changes its computed background after `ui.theme.set` with `light`. Catches hard-coded values that escape theming and an application that cannot use the shared values.
- **State:** active · **Status:** ✅

### TEST-UI-STYLE-OPTIONAL

- **Proves:** REQ-UI-STYLE-OPTIONAL
- **Class:** happy
- **Layer:** UI
- **Content:** The sample overrides the accent through `StyleBuilder.Override` and adds its own stylesheet that colors the buttons of its Counter page. A base button's computed accent equals the override in dark and light, and the Counter page buttons keep the sample's color because unlayered rules beat `@layer ni-base`. A second test application with `StyleBuilder.ReplaceStylesheet` never loads the base component sheet, and its shell still opens the menu and navigates from Welcome to About. Catches base styles that override application rules or a shell that needs the base sheet to work.
- **State:** active · **Status:** ✅

### TEST-UI-THEMES

- **Proves:** REQ-UI-THEME-MODES
- **Class:** happy
- **Layer:** UI
- **Content:** On a fresh settings folder the first page is dark. The user switches to light with the theme setting on the Settings page, applies, and the sample restarts; the raw HTML of `/` already carries `data-theme="light"`, and `ui.theme.set` with `dark` from an agent turns every window dark. The accessibility scan's contrast rule passes on every base page present in dark and in light. Catches a first frame in the wrong theme, a theme path that bypasses the one command, or text below 4.5:1.
- **Out:** lines and focus rings at 3:1 (TEST-UI-THEMES-CONTRAST); no theme control outside Settings (TEST-UI-ONE-HOME).
- **State:** active · **Status:** ✅

### TEST-UI-THEMES-CONTRAST

- **Proves:** REQ-UI-THEME-MODES
- **Class:** boundary
- **Layer:** unit
- **Content:** For the dark and the light `StyleValues`, the test pairs every text token with every background and surface token it is drawn on, and every line and focus-ring token with those backgrounds. Each text pair reaches a contrast of at least 4.5:1 and each line and focus-ring pair at least 3:1; the check fails a pair at 4.49:1. Catches a token change that drops one theme below the floor.
- **State:** active · **Status:** ✅

### TEST-UI-TEXT-SIZE

- **Proves:** REQ-UI-TEXT-SIZE
- **Class:** happy
- **Layer:** UI
- **Content:** Windows A and B show the sample at 100 %. The user sets 140 % (`ui.textSize.set` with `140`). Both windows render `html` at font size 140 % at once, a button of the page top row is 1.4 times as tall (± 1 px), its border stays `1px` and the focus ring width is unchanged, and at 320 px width `scrollWidth <= innerWidth`; after a restart the size is still 140 %. Catches pixel lengths that do not scale, borders that do, or a size that is not stored.
- **Out:** the range and a damaged stored value (TEST-UI-TEXT-SIZE-RANGE).
- **State:** retired · **Status:** ✅

### TEST-UI-TEXT-SIZE-RANGE

- **Proves:** REQ-UI-TEXT-SIZE
- **Class:** boundary
- **Layer:** unit
- **Content:** `ui.textSize.set` runs with `90`, `140`, `80`, `150`, and `125`. `90` and `140` are applied; the others are refused with the sentence naming 90 to 140 in steps of 10. A profile file holding `ui.textSize` as `200` or `abc` opens at 100 with exactly one Warning naming `ui.textSize`. Catches an off-by-one range, a value off the step, or a start that fails on a damaged value.
- **State:** retired · **Status:** ✅

### TEST-UI-SCALE

- **Proves:** REQ-UI-SCALE
- **Class:** happy
- **Layer:** UI
- **Content:** Windows A and B show the sample at 1920 × 1080 and 100 %. In window A the user opens the UI scale row on the Settings page, which offers exactly the twelve choices 90 % to 200 %, picks 200 %, and applies. Both windows render `html` at 200 % at once; a button of the page top row is twice as tall (± 1 px); its border stays `1px` and the focus ring width is unchanged. After a restart the scale is still 200 %. An agent runs `ui.scale.set` with `120` over REST and both windows show 120 %. Catches lengths that do not scale, borders that do, a free text field instead of the list, a scale that is not stored, or an agent path that bypasses the windows.
- **Out:** the range and a damaged stored value (TEST-UI-SCALE-RANGE); the layout band (TEST-UI-SCALE-BANDS).
- **State:** active · **Status:** ✅

### TEST-UI-SCALE-RANGE

- **Proves:** REQ-UI-SCALE
- **Class:** boundary
- **Layer:** unit
- **Content:** `ui.scale.set` runs with `90`, `200`, `80`, `210`, `125`, and `abc`. `90` and `200` are applied; the others are refused with one sentence naming `ui.scale`, the value, and 90 to 200 in steps of 10, and the stored value stays. A profile file holding `ui.scale` as `250` or `abc` opens at 100 with exactly one Warning naming `ui.scale`. Catches an off-by-one range, a value off the step, or a start that fails on a damaged value.
- **State:** active · **Status:** ✅

### TEST-UI-SCALE-BANDS

- **Proves:** REQ-UI-SCALE-BANDS
- **Class:** happy
- **Layer:** UI
- **Content:** At 1280 × 800 and 200 % the shell shows the app-menu button at the start of the window and no rail, and on every base page `scrollWidth <= clientWidth` for the document and the page area. At 1920 × 1080 and 150 % the shell shows the rail and the layout of the notebook band. Back at 100 % in the same window the tablet or notebook layout returns without a reload. Catches bands that ignore the scale, a page that scrolls sideways at a large scale, or a layout that needs a reload.
- **State:** active · **Status:** ✅

### TEST-UI-SCALE-BANDS-CAP

- **Proves:** REQ-UI-SCALE-BANDS
- **Class:** boundary
- **Layer:** UI
- **Content:** The profile holds 200 %. A window at 390 × 844 renders at 120 % (390 ÷ 320 = 1.22, the largest step that keeps 320 px), nothing scrolls sideways on any base page, and the UI scale row on the Settings page reads that this window shows 120 % while the stored value stays 200 %. A second window at 1920 × 1080 renders at 200 %. A window at 320 × 568 renders at 100 %. Catches a phone made unusable by a scale chosen on a large screen, a cap that changes the stored value, or a cap that reaches other windows.
- **State:** active · **Status:** ✅

### TEST-UI-FONTS-ICONS

- **Proves:** REQ-UI-FONTS-ICONS
- **Class:** happy
- **Layer:** UI
- **Content:** The browser context aborts and records every request to a host other than the loopback address. The shell loads with `document.fonts.check('1rem "JetBrains Mono"')` true, every icon is an inline SVG with `aria-hidden="true"`, and no request left the loopback address. The accessibility scan finds an accessible name on every icon-only control, and each one shows its tooltip on hover and on keyboard focus. Catches fonts or icons loaded from the network and icon buttons without name or tooltip.
- **Out:** one meaning per icon (review of the `Icons.cs` use sites; no runtime observable).
- **State:** active · **Status:** ✅

### TEST-UI-ICONS-APP

- **Proves:** REQ-UI-ICONS-APP
- **Class:** happy
- **Layer:** UI
- **Content:** The sample adds the icon `sample.flask` and uses it on its Counter page, on the menu entry New counter, and on one Gallery tool. The browser context aborts every request off the loopback address. The rail entry, the menu entry, and the tool each draw the flask as an inline SVG with `aria-hidden="true"` whose fill or stroke computes to the text colour, in dark and in light; no request left the loopback address; the controls keep their accessible names. `ui.pages` names `sample.flask` as the Counter page's icon. A menu entry that names `sample.nothing` shows the neutral icon and the menu still opens. Catches an application icon that is fetched, keeps a fixed colour, or is lost on one of the places, and an unknown name that breaks the menu.
- **State:** active · **Status:** ✅

### TEST-UI-ICONS-APP-SAFE

- **Proves:** REQ-UI-ICONS-APP-SAFE
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** A test application builder adds six icons in turn: one with a `<script>` element, one with an `onload` attribute, one whose `<use>` links `https://example.com/x.svg`, one with a `<foreignObject>`, one that is not SVG (`<b>x</b>`), and one named `menu` (a base icon). Each build is refused with one sentence naming the icon and its reason; a plain one-path SVG named `test.ok` is accepted, and its markup on a page holds only the SVG elements and attributes it was given. Catches script or external content reaching the page through an icon, and an application icon that replaces a base icon.
- **State:** active · **Status:** ✅

### TEST-UI-RESPONSIVE

- **Proves:** REQ-UI-RESPONSIVE
- **Class:** boundary
- **Layer:** UI
- **Content:** The test walks Welcome, Messages, Jobs, Commands, Plugins, Settings, About, and the sample's Counter page at 320 × 568, 744 × 1133, 1280 × 900, 1920 × 1080, and 2560 × 1440, once with touch emulation (coarse pointer) and once with a mouse. Each combination has `document.documentElement.scrollWidth <= window.innerWidth` and every visible interactive control at least 40 × 40 px with touch (a list row at least 36 px high) and 24 × 24 px with a mouse. At 320 px the Plugins table shows one card per row with each column value labeled. Catches page-level horizontal scroll, targets below the floor, or a table squeezed instead of turned into cards.
- **Out:** ellipsis with full text (TEST-UI-RESPONSIVE-ELLIPSIS); German labels (TEST-I18N-BASE-LANGUAGES); 140 % text (TEST-UI-TEXT-SIZE).
- **State:** active · **Status:** ✅

### TEST-UI-RESPONSIVE-ELLIPSIS

- **Proves:** REQ-UI-RESPONSIVE
- **Class:** boundary
- **Layer:** UI
- **Content:** The sample adds a page whose title has 120 characters; the viewport is 320 × 568 with the menu drawer open. The menu entry stays on one line ending in an ellipsis (`scrollWidth > clientWidth`, `text-overflow: ellipsis`), and the full title shows in its tooltip on hover and on keyboard focus. Catches clipped text without a way to read it or text that widens the layout.
- **State:** active · **Status:** ✅

### TEST-UI-REDUCED-MOTION

- **Proves:** REQ-UI-REDUCED-MOTION
- **Class:** happy
- **Layer:** UI
- **Content:** The sample starts a long-running job and the user opens Jobs. With `reducedMotion: "reduce"` emulated, the busy pulse has no running animation (`getAnimations()` is empty); without emulation it runs. On every base page `document.getAnimations()` holds nothing but the busy pulse. Catches animation that ignores the preference or animation beyond the busy pulse.
- **State:** active · **Status:** ✅

### TEST-UI-SHELL

- **Proves:** REQ-UI-SHELL-FRAME
- **Class:** happy
- **Layer:** UI
- **Content:** At 1280 × 900 the shell shows the page rail, the active page with its own top row, and the status bar, and no shell toolbar or menu bar exists. The user collapses the rail to icons and the page grows; scrolling a page longer than the viewport moves only the page's content while the rail and status bar keep their positions and `document.scrollingElement.scrollTop` stays 0. At 320 × 568 the app-menu button opens the drawer, Escape closes it, and focus returns to the button. Catches a scrolling document, a rail that cannot collapse, or a phone drawer that does not close.
- **Out:** the band edge (TEST-UI-SHELL-DRAWER-EDGE).
- **State:** active · **Status:** ✅

### TEST-UI-SHELL-DRAWER-EDGE

- **Proves:** REQ-UI-SHELL-FRAME
- **Class:** boundary
- **Layer:** UI
- **Content:** The test opens the sample at 743 px and at 744 px width. At 743 px the rail is hidden until the app-menu button opens it as a drawer; at 744 px the rail shows beside the page with the app-menu button on top. Catches an off-by-one band edge.
- **State:** active · **Status:** ✅

### TEST-UI-MENU-PANEL

- **Proves:** REQ-UI-RAIL-ENTRIES
- **Class:** happy
- **Layer:** UI
- **Content:** The licenses are accepted, the sample plugin is loaded, the rail is expanded, and windows A and B show the shell. The rail lists Welcome, the sample's pages and its Demo group, the sample plugin's page, then the base pages, ending with Plugins, Settings, and About, then, set apart, the Exit control, and nothing else; the open page carries `aria-current="page"` and the plugin page a badge with the plugin's UI name. The user opens Settings with one click on its rail entry. The sample adds a page while running and it appears in both windows at its declared place without a reload. Catches a static rail, a wrong order, an unmarked plugin page, or a base page that is missing from the rail.
- **Out:** removed pages (TEST-PAGE-DYNAMIC); hidden base pages (TEST-PAGE-CONTRACT); the collapsed start (TEST-UI-RAIL-COLLAPSED-START).
- **State:** active · **Status:** ✅

### TEST-UI-RAIL-COLLAPSED-START

- **Proves:** REQ-UI-RAIL-ENTRIES
- **Class:** boundary
- **Layer:** UI
- **Content:** The sample starts on an empty settings folder at 1280 × 900. The rail shows icons only; hovering and focusing the Settings entry shows the tooltip `Settings`, and the Jobs entry keeps its count. The user expands the rail, restarts the sample, and finds it expanded; collapsing and restarting finds it collapsed. Catches a rail that starts expanded, an icon without a tooltip, or a choice that is not kept.
- **State:** active · **Status:** ✅

### TEST-UI-TOOLBAR-STATUS

- **Proves:** REQ-UI-STATUS-INFO
- **Class:** error
- **Layer:** UI
- **Content:** The sample declares the status item `sample.counter` showing `Counter 3` with a tooltip; a test plugin of `samples/Sample.Application.TestPlugins` declares an item whose value function throws. The user adds one on the Counter page and the item reads `Counter 4` within one second in two windows. Hovering it and focusing it with the keyboard shows the tooltip; a click and Enter change nothing: no popover, no navigation, no command in the log. The failing item is missing while the other items show, and `messages.list` holds exactly one Error naming that item. Catches an item that acts as a control, a stale item, or a failing item that breaks the bar or repeats its Error.
- **State:** active · **Status:** ✅

### TEST-UI-STATUS-INFO-NARROW

- **Proves:** REQ-UI-STATUS-INFO
- **Class:** boundary
- **Layer:** UI
- **Content:** A test application declares six items with the priorities 1 to 6 and long texts. At 1920 px all six show in one line; at 744 px and at 320 px the bar is still one line as high as at 1920 px, the items of the lowest priorities are absent, and the item of priority 6 shows; no item is cut in the middle without an ellipsis. Catches a bar that wraps, grows, or drops the important item.
- **State:** active · **Status:** ✅

### TEST-UI-STATUS-INFO-RATE

- **Proves:** REQ-UI-STATUS-INFO
- **Class:** concurrency
- **Layer:** integration
- **Content:** Eight threads set one status item 100,000 times in total within one second, each with a rising number, while a window shows the bar. After the last set the bar shows the highest number, the bar repainted fewer than 100 times, and no update was lost or shown out of order at the end. Catches a repaint per update, a lost last value, and a data race between setters.
- **State:** active · **Status:** ✅

### TEST-UI-STATUS-BASE-ITEMS

- **Proves:** REQ-UI-STATUS-BASE-ITEMS
- **Class:** happy
- **Layer:** UI
- **Content:** With the sample idle the bar reads `idle`, the active profile name, and `EN`, and shows no jobs and no agents item. The user starts the demo job: the bar reads `busy` and `1 job`; a second job gives `2 jobs`; after both end it reads `idle`. A REST client connects: the bar reads `1 agent` and the tooltip names the client and its surface; after it disconnects the item is gone. After a switch to German the language item reads `DE`. A test application that hides the language item shows none. Catches a wrong plural, an item that does not follow its source, or a base item that cannot be hidden.
- **State:** active · **Status:** ✅

### TEST-UI-MAIN-MENU

- **Proves:** REQ-UI-APP-MENU
- **Class:** happy
- **Layer:** UI
- **Content:** At 1920 × 1080 and at 390 × 844 the window has exactly one element with the app-menu role and no other menu button outside page content. At 1280 × 900 the user works with the keyboard only: tabs to the app-menu button, opens it with Enter, moves to Sample with the arrow keys, opens it with ArrowRight, moves to New counter, and runs it with Enter; the option form opens. At 390 × 844 the same button opens the drawer with the menu and the pages. Catches a second global menu, mouse-only menus, or a phone drawer without the menu.
- **Out:** the branches and their order (TEST-UI-APP-MENU-TREE).
- **State:** active · **Status:** ✅

### TEST-UI-APP-MENU-TREE

- **Proves:** REQ-UI-APP-MENU-ORDER
- **Class:** happy
- **Layer:** UI
- **Content:** The sample runs with its demo plugin loaded. The app menu's top level reads Sample, Sample plugin, Profiles, Help, Exit in this order; Profiles holds the profile list and Manage profiles; Help holds the sample's guides; no entry of the whole tree is named like a page of the rail (no Settings, Plugins, Welcome, Licenses, About). The user picks Sample ▸ New counter and the option form opens with a `commands.log` entry of origin `ui`; the plugin branch carries the plugin badge. A test application that adds an entry with the path `Help/Extra` or `Profiles/Extra` is refused at build with a sentence naming its own branch. Catches a page link left in the menu, lost extension entries, a wrong order, or an application that writes into base branches.
- **State:** retired · **Replaced by:** TEST-UI-APP-MENU-ORDER · **Why:** Exit left the app menu; its test now proves the new order

### TEST-UI-APP-MENU-ENTRIES

- **Proves:** REQ-UI-APP-MENU-ENTRIES
- **Class:** happy
- **Layer:** UI
- **Content:** The sample declares under Sample the entry `Count on start` with an icon, a tooltip, and a check mark bound to its setting, and a second group of entries. The user opens the menu: the entry shows its icon and `aria-checked="false"`, its tooltip shows on hover and on focus, and a separator stands between the two groups. The user picks it, opens the menu again, and it reads `aria-checked="true"`; an agent switches the setting off and the next opening shows it unchecked. Catches a check mark read once at start, a missing tooltip, or groups that run together.
- **State:** active · **Status:** ✅

### TEST-UI-MENU-ENTRY-DISABLED

- **Proves:** REQ-UI-APP-MENU-ENTRIES
- **Class:** error
- **Layer:** UI
- **Content:** With counter 1 at 0 the entry `Reset counter 1` carries `aria-disabled="true"` and the tooltip `Already 0`; a click and Enter run no command. After `Add one` the next opening shows it enabled. The test plugin that fails in its start has added `Run test command`: the entry shows disabled with a tooltip naming the plugin and that it failed to start. An entry whose enabled check throws is left out and `messages.list` holds one Error naming it; the rest of the menu works. Catches a disabled entry without a reason, a disabled entry that still runs, and a throwing check that breaks the menu.
- **State:** active · **Status:** ✅

### TEST-UI-APP-MENU-LIVE

- **Proves:** REQ-UI-APP-MENU-LIVE
- **Class:** collection
- **Layer:** UI
- **Content:** Windows A and B show the sample with no counter: Sample ▸ Counters is absent. The sample creates counter 1: both windows show Counters with one entry; a second counter gives two entries in creation order; removing counter 1 leaves one; removing the last removes the branch. A plugin that tries to remove an entry of the application is refused with a sentence. Catches a menu that needs a reload, a wrong order, an empty branch that stays, or an owner check that is missing.
- **State:** active · **Status:** ✅

### TEST-UI-DRAWER-STEPS

- **Proves:** REQ-UI-DRAWER-MENU-NODE
- **Class:** happy
- **Layer:** UI
- **Content:** The sample with its demo plugin and two counters runs at 390 × 844 with touch. The user taps the app-menu button: the drawer shows Sample, Sample plugin, Profiles, Help, and Exit, each branch with `aria-expanded="false"`, and no entry of a lower level is visible. Tapping Sample shows New counter, Reset to 0, Count on start, and Counters with `aria-expanded="false"`, and no counter entry. Tapping Counters shows the two counter entries. Tapping Help shows the guides and sets Sample to `aria-expanded="false"`. Tapping Sample again closes Help. The user closes the drawer with Escape, reopens it, and every branch is closed. With Sample ▸ Counters open, the sample removes both counters: Counters disappears and focus moves to Sample, which stays open. Catches a drawer that opens fully expanded, a branch that shows grandchildren, two open branches of one level, a drawer that remembers its open branches, or focus lost with a removed branch.
- **State:** retired · **Replaced by:** TEST-UI-DRAWER-MENU-NODE · **Why:** the drawer shows the menu behind one Menu node

### TEST-UI-DRAWER-STEPS-KEYS

- **Proves:** REQ-UI-DRAWER-MENU-NODE
- **Class:** happy
- **Layer:** UI
- **Content:** At 390 × 844 with a keyboard the user opens the drawer with Enter on the app-menu button, moves to Sample with the arrow keys, opens it with ArrowRight, moves into it, opens Counters with Enter, closes Counters with ArrowLeft, and runs New counter with Enter; the option form opens and focus is in it. Catches a branch that opens by tap only.
- **State:** retired · **Replaced by:** TEST-UI-DRAWER-NODE-KEYS · **Why:** the drawer shows the menu behind one Menu node

### TEST-UI-APP-MENU-DEPTH

- **Proves:** REQ-UI-APP-MENU-DEPTH
- **Class:** happy
- **Layer:** UI
- **Content:** The sample adds the entry `Sample/Demo/Level 2/Level 3/Level 4/Deep entry` and its plugin adds `Plugin demo/Plugin level 2/Plugin level 3/Plugin deep entry`. At 1920 × 1080 the user opens the menu and reaches Deep entry with the arrow keys only; each submenu opens beside its parent and stays inside the window; Enter runs the entry's command (`commands.log` shows it with origin `ui`). At 390 × 844 the user reaches both deep entries in the drawer by taps, each level indented under its parent and no row wider than the drawer. Catches a fixed depth of two, a submenu cut off at the window edge, or an indent that pushes deep entries out of the drawer.
- **State:** active · **Status:** ✅

### TEST-UI-MENU-DEPTH-BOUND

- **Proves:** REQ-UI-APP-MENU-DEPTH
- **Class:** boundary
- **Layer:** unit
- **Content:** A test application adds an entry 8 submenu levels below its branch: accepted. Adding one 9 levels deep is refused when it is added, with one sentence naming the path and the bound of 8, and no part of it reaches the menu. A plugin's entry 8 levels below its plugin branch is accepted, and one 9 levels deep is refused with the same sentence and one Error naming the plugin; the plugin's other entries stay. An empty segment and a segment of 65 characters are refused as today. Catches an off-by-one bound, a refusal that drops the plugin's other entries, or an unbounded nesting.
- **State:** active · **Status:** ✅

### TEST-UI-MENU-BRANCH-PARTS

- **Proves:** REQ-UI-MENU-BRANCH-PARTS
- **Class:** happy
- **Layer:** UI
- **Content:** The sample gives its submenu Counters an icon and the tooltip `One entry per counter`. At 1920 × 1080 the menu shows the icon before Counters and the tooltip on hover and on focus; at 390 × 844 the drawer shows the same icon and the tooltip on focus. A submenu without parts shows no icon and no empty icon slot. Catches parts that reach entries only, or a submenu that shows a blank icon.
- **State:** active · **Status:** ✅

### TEST-UI-ONE-HOME

- **Proves:** REQ-UI-ONE-HOME
- **Class:** collection
- **Layer:** UI
- **Content:** With the sample and its plugin loaded, the test opens every branch of the app menu, the page rail, and the top row of every base page at 1920 × 1080 and at 390 × 844. Across the shell no entry label appears twice (page tools of different pages may repeat), no app menu entry is named like a rail page, and no control for theme, UI scale, or language exists outside the Settings page. Catches a function with two menu places.
- **Out:** status items that act as controls (TEST-UI-TOOLBAR-STATUS).
- **State:** active · **Status:** ✅

### TEST-UI-PAGE-TOP-ROW

- **Proves:** REQ-UI-PAGE-TOP-ROW
- **Class:** happy
- **Layer:** UI
- **Content:** At 1280 × 900 the Dashboard shows its title and the add-widget control in one row above the columns and no second control row; Messages shows its title and its tools in its top row. The sample's Gallery page replaces the default row with a menu bar of File and View; File ▸ New counter opens the option form, and the menu bar is keyboard-operable with the arrow keys. Catches pages that cannot shape their top row or a menu bar the shell forces.
- **State:** active · **Status:** ✅

### TEST-UI-VERTICAL-BUDGET

- **Proves:** REQ-UI-VERTICAL-BUDGET
- **Class:** boundary
- **Layer:** UI
- **Content:** The test measures the top row of every base page and of the Dashboard at 744 × 900, 1280 × 900, and 1920 × 1080: each is at most 44 px high. At 320 × 568 with touch emulation the top row plus the status bar are below 142 px on every base page. Catches chrome that eats the height the page needs.
- **State:** active · **Status:** ✅

### TEST-UI-FILL-HEIGHT

- **Proves:** REQ-UI-FILL-HEIGHT
- **Class:** boundary
- **Layer:** UI
- **Content:** At 1920 × 1080, 1366 × 768, and 390 × 844, with one row in each list: the list box (the list frame with its go-to bar) of Messages, Jobs, and Commands ends at the bottom of the page area's content box (± 2 px), which at a UI scale of 100 % is less than 16 px above the status bar's top; each dashboard column is as high as the dashboard body (± 1 px) with one and with four widgets; at 1920 × 1080 and 1366 × 768 the ten lists of the Ten lists page together fill the page body below their controls (± 16 px) with equal heights (± 2 px), and each is at least 120 px high at 1920 × 1080; the sample's Lists page list ends at the bottom of the page area's content box (± 2 px). At a UI scale of 140 % the base pages hold the same at 1366 × 768. Catches content-high pages, lists in an auto-sized grid row, and fixed heights.
- **State:** active · **Status:** ✅

### TEST-UI-LAYERS

- **Proves:** REQ-UI-LAYERS
- **Class:** collection
- **Layer:** UI
- **Content:** For each pair of layers (widget content and its block panel, widget popup and a widget header popover of the same widget, widget popup and a page popup, popover and page popup, page popup and the close question, close question and the context menu, context menu and a tooltip), the test opens both so that they overlap at one point and reads `elementFromPoint` there: the element of the higher layer is returned. A popover opened from inside a page popup is above that popup and closes with it. Catches a lower layer that draws above a higher one.
- **State:** active · **Status:** ✅

### TEST-UI-POPOVER-ANCHOR

- **Proves:** REQ-UI-POPOVER-ANCHOR
- **Class:** boundary
- **Layer:** UI
- **Content:** At 1920 × 1080 and at 390 × 844 the user opens the dashboard's add-widget menu: its box touches its button (gap ≤ 8 px) and lies fully inside the window. The rightmost widget's header menu opens flipped to the left and fully visible. A widget body scrolled down by 400 px opens a popover from a control near its bottom edge, and the whole popover is visible (its box inside the window and `elementFromPoint` at its corners returns it). Catches popovers anchored to the wrong box, opening off-screen, or clipped by a scroll box.
- **State:** active · **Status:** ✅

### TEST-UI-MASTER-DETAIL

- **Proves:** REQ-UI-DETAILS-SPLIT
- **Class:** happy
- **Layer:** UI
- **Content:** At 1920 × 1080, with `messages.stackTraces` on, the sample plugin has emitted the Error `Sample failed` with an exception, a job has failed, and a
    call was refused. On Messages no panel shows at first. The user selects the error and presses Enter: a panel opens at
    the bottom with the full text, the exception, and its stack trace in a scroll area of its own; the list rows above it
    stay visible and clickable. Copy in the panel puts the stack trace on the clipboard (the browser context grants
    clipboard read). Arrow down moves the selection and the panel shows the next entry; Escape closes it and the focus is
    on the selected row. A double click and the context menu entry Details open the same panel. On Jobs the failed job's
    panel shows the failure reason; on Commands the refused call's panel shows its full parameters. Catches details that
    open beside the list or in a popup, a panel that hides the list, details that cut text, and a page with its own
    behaviour.
- **Out:** the share, the stored state, and the phone form (TEST-UI-MASTER-DETAIL-NARROW).
- **State:** active · **Status:** ✅

### TEST-UI-MASTER-DETAIL-NARROW

- **Proves:** REQ-UI-DETAILS-SPLIT
- **Class:** boundary
- **Layer:** UI
- **Content:** At 1920 × 1080 the user opens the panel on Messages and drags its edge up until the panel takes the largest share
    the page allows; at least three list rows stay visible. The user drags it down to its smallest share; its close tool
    and one text line stay visible. After a reload Enter opens the panel at the last share, and Jobs keeps its own share
    and closed state. At 390 × 844 the panel opens below the list at half the page height, the list above it stays visible
    and scrolls, the page does not scroll sideways, and Escape returns the focus to the row. Catches a panel that swallows the list, one that can be dragged to nothing, a shared state between
    pages, and a phone form that hides the list.
- **State:** active · **Status:** ✅

### TEST-UI-DETAILS-PANEL-GONE

- **Proves:** REQ-UI-DETAILS-SPLIT
- **Class:** absence
- **Layer:** UI
- **Content:** The panel on Messages shows a message; an agent deletes that message with `messages.delete`. Within one second the
    panel says that the entry no longer exists and keeps its close tool; it shows no field of another message. With no
    entry selected, Enter and the Details entry open nothing. Catches a panel that keeps showing a removed entry as if it
    existed, or silently shows its neighbour.
- **State:** active · **Status:** ✅

### TEST-UI-PAGE-NARROW

- **Proves:** REQ-UI-PAGE-FILTER
- **Class:** happy
- **Layer:** UI
- **Content:** The sample holds 3 Errors (2 from the sample plugin, one of them for counter 1), 2 Warnings, and 4 Infos. On
    Messages the type chips read `Error 3`, `Warning 2`, `Info 4`. The user picks Error: three entries and `6 hidden`;
    types `plugin`: two entries; picks the instance counter 1: one entry; clears the filter with its one tool: all
    nine. A second window shows all nine while the first filters, and after a reload the first keeps its filter. On
    Jobs the user filters by state running and by instance; on Commands by origin `ui`, outcome failed, and instance.
    Catches facets that count wrong, a filter that leaks into another window, and a page without one way to clear.
- **State:** active · **Status:** ✅

### TEST-UI-PAGE-NARROW-AGENT

- **Proves:** REQ-UI-PAGE-FILTER
- **Class:** happy
- **Layer:** integration
- **Content:** With the messages of TEST-UI-PAGE-NARROW, an agent reads `messages.list` over REST with types Error and text
    `plugin` and gets the same two entries the page showed, newest first and paged; `jobs.list` with state running and
    `commands.log` with origin `ui`, outcome failed, and instance `counter:1` return only those entries; an unknown state
    or origin is refused with `InvalidParameters` naming the field and the allowed values. Catches agent reads that
    narrow differently from the page or accept a facet value they cannot match.
- **State:** active · **Status:** ✅

### TEST-UI-PAGE-NARROW-EMPTY

- **Proves:** REQ-UI-PAGE-FILTER
- **Class:** absence
- **Layer:** UI
- **Content:** On Messages the user types `zzz`: the list shows a sentence that no message matches and names how to clear the
    filter, the hidden count equals all entries, and a new matching message `zzz found` appears within one second.
    A text of 300 characters with `<b>` shows as typed and matches literally. Catches an empty list that looks like no
    messages, a filter that ignores new arrivals, and text read as markup or a pattern.
- **State:** active · **Status:** ✅

### TEST-UI-PAGE-FILTER-MODES

- **Proves:** REQ-UI-PAGE-FILTER
- **Class:** happy
- **Layer:** UI
- **Content:** With the messages of TEST-UI-PAGE-NARROW and the Info `Port 5100 is taken; Sample Application uses 5101`, the field reads `Filter` and its mode reads Contains. Starts with and `port` shows only the port message, Ends with and `5101` the same, Pattern and `^port \d+ is taken` the same (case ignored); Contains and `^port` shows nothing. After a reload the window keeps text and mode. `messages.list` with text `^port \d+` and match `pattern` returns the port message; `commands.log` and `jobs.list` accept the same match values. Catches a mode that the page and the agent read differ on.
- **State:** active · **Status:** ✅

### TEST-UI-FILTER-PATTERN-BAD

- **Proves:** REQ-UI-PAGE-FILTER
- **Class:** trust-boundary
- **Content:** On Messages the pattern `(` is named as invalid next to the field and all entries stay; a pattern of 1,025 characters names the limit `ui.filterPatternSize` with its hit sentence and all entries stay; `messages.list` with either answers `InvalidParameters` naming `text`, and a `match` value other than `contains`, `startsWith`, `endsWith`, or `pattern` answers `InvalidParameters` naming `match`. The pattern `(a+)+$` against a message of 50,000 `a` characters followed by `b` returns within 100 ms. Catches a crash, a silently empty list, and catastrophic backtracking.
- **State:** active · **Status:** ✅

### TEST-UI-PAGE-FILTER-MATCH

- **Proves:** REQ-UI-PAGE-FILTER
- **Class:** boundary
- **Layer:** unit
- **Content:** The shared matcher: an empty text matches every entry in each mode; Contains, Starts with, and Ends with ignore case ordinally and treat `.*` as two characters; Pattern ignores case; a missing text of an entry never matches; the limit, the limit plus one, and `off` of `ui.filterPatternSize` behave as declared. Catches a page and an agent read that match differently.
- **State:** active · **Status:** ✅

### TEST-UI-ARMED-CLEAR

- **Proves:** REQ-UI-ARMED-CLEAR
- **Class:** happy
- **Layer:** UI
- **Content:** Messages holds 3 entries. The user presses Clear all: no popup opens, the tool shows its dangerous state, its
    tooltip says that a second press clears all 3 messages and that the log file keeps them, and Cancel appears beside
    it. A second press empties the list and adds one `messages.clear` entry to the command log. On Jobs with one ended and
    one running job, two presses of Clear ended remove the ended job and leave the running one. Catches a clear in one
    press, a popup, and a clear that takes running jobs.
- **State:** active · **Status:** ✅

### TEST-UI-ARMED-CLEAR-CANCEL

- **Proves:** REQ-UI-ARMED-CLEAR
- **Class:** absence
- **Layer:** UI
- **Content:** Messages holds 3 entries and the user arms Clear all. Cancel disarms it and all 3 remain. The user arms it again,
    opens Jobs, returns, and finds it disarmed; one press then only arms it. With an empty list Clear all is disabled with
    its reason. No `messages.clear` entry exists in the command log. Catches an armed tool that survives a page change
    and clears by surprise.
- **State:** active · **Status:** ✅

### TEST-UI-ITEM-SEPARATION

- **Proves:** REQ-UI-ITEM-SEPARATION
- **Class:** happy
- **Layer:** UI
- **Content:** In dark and in light, at 1920 × 1080 and at 390 × 844, the test reads two adjacent rows of Messages, two adjacent app-menu entries, and two adjacent license entries on About: each pair has a dividing line between them (a border or an inset shadow line of at least 1 px), a gap of at least 2 px, or different computed backgrounds. Catches rows that run together.
- **State:** active · **Status:** ✅

### TEST-UI-CONTEXT-MENU

- **Proves:** REQ-UI-CONTEXT-MENU
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's list page shows rows, and the sample contributes row entries including one disabled entry with a reason and one submenu. A long press at 320 × 568 with touch emulation, a right click at 1280 × 900, Shift+F10, and the context menu key on the focused row each open the same menu with `Copy` and the sample's entries. The disabled entry shows its reason on hover and focus, ArrowRight opens the submenu, and Escape closes the menu. Catches an input that opens no menu or a different one, or entries of the owning list missing.
- **State:** active · **Status:** ✅

### TEST-UI-FEEDBACK

- **Proves:** REQ-UI-FEEDBACK
- **Class:** happy
- **Layer:** UI
- **Content:** On the Settings page with nothing edited, hovering the disabled Apply button and focusing it by keyboard both show the tooltip `Nothing edited in this tab`, and Escape closes it. Copying a message on the Messages page shows the toast `Copied` in that window only. The sample's list of 100,000 rows, scrolled through, renders rows that carry no tooltip element and no event handler of their own; one handler on the list serves them. Catches a disabled control without its reason, a toast in every window, or a per-row cost.
- **Out:** one popover at a time (TEST-UI-FEEDBACK-POPOVER).
- **State:** active · **Status:** ✅

### TEST-UI-FEEDBACK-POPOVER

- **Proves:** REQ-UI-FEEDBACK
- **Class:** collection
- **Layer:** UI
- **Content:** No popover is open at the start. The user opens the dashboard's menu, then the dashboard's add-widget menu. Only the second is open (one popover in the DOM), and Escape closes it, leaving none. Catches stacked popovers.
- **State:** active · **Status:** ✅

### TEST-UI-KEYBOARD-A11Y

- **Proves:** REQ-UI-KEYBOARD-A11Y
- **Class:** happy
- **Layer:** UI
- **Content:** The accessibility scan runs on every base page in dark and light and reports no violation, including accessible names that differ from the visible label. The test presses Tab from the start of each page through the shell and the page: every interactive control receives focus with a visible focus ring (computed outline or box-shadow not `none`), and the sequence returns to the first control. Enter and Space operate the focused button. Catches unreachable controls, invisible focus, or a focus trap outside a popup.
- **Out:** traps inside popups, popovers, and the drawer (TEST-UI-KEYBOARD-TRAP).
- **State:** active · **Status:** ✅

### TEST-UI-KEYBOARD-TRAP

- **Proves:** REQ-UI-KEYBOARD-A11Y
- **Class:** boundary
- **Layer:** UI
- **Content:** A confirm popup opened by `ui.popup.open`, the dashboard's add-widget menu, and the menu drawer at 320 × 568 are each opened by keyboard. While open, Tab and Shift+Tab cycle only through their controls; Escape closes them and focus returns to the control that opened them. Catches focus that escapes an open popup or stays trapped after it closes.
- **State:** active · **Status:** ✅

### TEST-UI-CLIPBOARD

- **Proves:** REQ-UI-CLIPBOARD
- **Class:** happy
- **Layer:** UI
- **Content:** The browser context has clipboard read and write permission; the user copies a message on the Messages page and `navigator.clipboard.readText()` in another page returns the message text. In headless Edge the page opened with `host=desktop` and a stand-in for the WebView message channel sends `{"op":"clipboard.write"}` with the message text when the user copies the same message; when the user pastes through the sample's paste action and the stand-in answers the read with a 10,000-character text, that text arrives whole. On the headless window platform the desktop bridge writes the text of a `clipboard.write` request into the window's clipboard and answers ok, answers a `clipboard.read` request with the clipboard text, and answers a malformed request with a failure. Catches a copy that works in one host only.
- **Out:** paste above the read limit (TEST-UI-LIMIT-CLIPBOARD); a read without a user action (TEST-UI-CLIPBOARD-USER-ONLY); the operating system clipboard itself (Avalonia's platform clipboard; tests never write the person's clipboard); the desktop window on Linux and macOS (shown by demo with the platforms requirement).
- **State:** active · **Status:** ✅

### TEST-UI-CLIPBOARD-USER-ONLY

- **Proves:** REQ-UI-CLIPBOARD
- **Class:** trust-boundary
- **Layer:** UI
- **Content:** A script the test runs in the page clicks the paste button from a timer (`setTimeout`), without a user action, and an agent runs `commands.search` with text `clipboard`. The read is refused and no clipboard text reaches the server; no command returns clipboard content; the same read from a click on the paste button returns the text. Catches page code or an agent reading the user's clipboard without a user action.
- **State:** active · **Status:** ✅

### TEST-UI-LIMIT-CLIPBOARD

- **Proves:** REQ-UI-CLIPBOARD
- **Class:** boundary
- **Layer:** UI
- **Content:** `ui.clipboardReadSize` is set to 1 KiB and the clipboard holds 1,024 bytes of UTF-8 text; the paste action takes it whole. With 1,025 bytes nothing is pasted and the hit sentence naming `ui.clipboardReadSize` and 1 KiB shows; with the limit off, 2 MiB are pasted whole. Unset, the default 1 MiB applies: 1 MiB passes, 1 MiB plus one byte is refused. Catches an off-by-one bound, silent truncation, or an off switch that keeps the bound.
- **State:** active · **Status:** ✅

### TEST-UI-DENSITY

- **Proves:** REQ-UI-DENSITY
- **Class:** happy
- **Layer:** UI
- **Content:** At UI scale 100 % and 1920 × 1080 with a mouse the test opens the sample's Lists page and the Dashboard: a list row is 24 px high, the list header 24 px, the top-row buttons and an input 28 px, a menu entry of the app menu 28 px, and the list shows at least 36 rows. At 390 × 844 with touch emulation a row is 36 px high and every visible button, input, menu entry, and tool measures at least 40 × 40 px as a hit area, while the icon inside an icon button keeps its drawn size (the icon token, smaller than the button). At 1920 × 1080 with touch emulation the touch sizes apply; at 390 × 844 with a mouse the mouse sizes apply. Catches sizes chosen by window width, a row that grew back, or a small icon without a hit area.
- **State:** active · **Status:** ✅

### TEST-UI-DENSITY-TEXT-FLOOR

- **Proves:** REQ-UI-DENSITY
- **Class:** boundary
- **Layer:** UI
- **Content:** At UI scale 100 % the test walks every base page, the Dashboard, and the sample's Gallery at 1920 × 1080 and at 390 × 844 and reads the computed font size of every visible text: body text is 12.5 px, none is below 10 px, and only count badges are below 11 px. At UI scale 90 % the same walk finds none below 9 px. Catches a tiny label that slipped in and a phone layout that shrinks the body text.
- **State:** active · **Status:** ✅

### TEST-UI-PALETTE

- **Proves:** REQ-UI-PALETTE
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's Gallery shows the data palette: at least ten named swatches. The user gives a counter widget palette colour 3 and the sample gives counter instance 1 colour 3: the widget's top edge and the instance badge compute to the same colour in the dark theme and, after a switch to light, to the same light value. The sample's own page draws a mark with the custom property of colour 3 and follows the switch. A widget whose stored colour is 11 with a palette of ten shows no colour and one Warning. Catches two palettes, a palette that ignores the theme, or a stored colour outside the palette that breaks the layout.
- **State:** active · **Status:** ✅

### TEST-UI-PALETTE-MUTED

- **Proves:** REQ-UI-PALETTE-MUTED
- **Class:** collection
- **Layer:** unit
- **Content:** The test walks every state colour, accent text colour, and data palette colour of the base in the dark theme and computes the channel spread and the contrast to the panel: each spread is at most 128 and each contrast is between 4.5:1 and 13:1. The same walk in the light theme finds each contrast at least 4.5:1. The Gallery's palette card lists every colour with its two numbers and reads `all muted`. Catches a glaring colour and a new colour added outside the checked list.
- **State:** active · **Status:** ✅

### TEST-UI-PALETTE-CHECK

- **Proves:** REQ-UI-PALETTE-MUTED
- **Class:** boundary
- **Layer:** unit
- **Content:** The check an application calls for its own colours answers per colour against a given panel: a spread of 128 passes and 129 fails with `…: channel spread 129, at most 128 allowed`; a contrast of 4.5:1 passes and 4.49:1 fails; 13:1 passes and 13.1:1 fails with a sentence naming the bound; `#4da3ff` fails with spread 178; a text that is no colour is refused with a sentence and no exception. Catches an off-by-one bound and a check that throws on bad input.
- **State:** active · **Status:** ✅

### TEST-UI-TEXT-SHORTENED

- **Proves:** REQ-UI-TEXT-SHORTENED
- **Class:** collection
- **Layer:** UI
- **Content:** With messages, jobs, commands, and the sample plugin present, the test walks every base page, the Dashboard, and the sample's Lists page at 1280 × 900 and at 390 × 844 and collects every element whose text is cut with an ellipsis, list cells and list headers included. Each shows a tooltip with the full text on hover and on keyboard focus; an element that is not cut shows none for its own text. Catches a clipped cell, header, title, or path without a way to read it.
- **State:** active · **Status:** ✅

### TEST-UI-TEXT-SHORTENED-BOUND

- **Proves:** REQ-UI-TEXT-SHORTENED
- **Class:** boundary
- **Layer:** UI
- **Content:** A list cell holds a text of exactly 600 characters, one of 601, one of 5,000, and one of 13 short lines. The tooltips show: all 600 without a note; the first 600 and the note that the text continues; the first 600 and the note; the first 12 lines and the note. The copy action of the row still copies each text whole. Catches an off-by-one bound, a tooltip that fills the window, and a bound that also cuts the copy.
- **State:** active · **Status:** ✅

### TEST-UI-TOOLTIP-CONTENT

- **Proves:** REQ-UI-TOOLTIP-CONTENT
- **Class:** happy
- **Layer:** UI
- **Content:** On the sample's Gallery one element takes its tooltip from a function that names the counter's value. The user hovers it and reads `Counter 3`, adds one on the Counter page, hovers again, and reads `Counter 4`. A second element shows a tooltip of three lines as three lines. A tooltip of 5,000 characters at 390 × 844 stays inside the window and is at most as wide as the tooltip width and half the window high. The sample's list of 100,000 rows with a row tooltip has no listener and no tooltip attribute computed per row before the pointer rests on a row. Catches a tooltip fixed at render time, lost line breaks, a tooltip outside the window, and a cost per row.
- **State:** active · **Status:** ✅

### TEST-UI-TOOLTIP-CONTENT-HOSTILE

- **Proves:** REQ-UI-TOOLTIP-CONTENT
- **Class:** trust-boundary
- **Layer:** UI
- **Content:** A message text, a job status, and a plugin's tool tooltip each hold `<img src=x onerror=alert(1)><b>x</b>` and a line of 2,000 characters without a space. Their tooltips show the characters as text, run no script, add no element to the page, and wrap inside the tooltip width. A tooltip function that throws shows no tooltip and writes one Error naming the owner. Catches markup injection through a tooltip and a throwing owner that breaks hovering.
- **State:** active · **Status:** ✅

### TEST-UI-TOOLTIP-LIFETIME

- **Proves:** REQ-UI-TOOLTIP-LIFETIME
- **Class:** happy
- **Layer:** UI
- **Content:** At 1920 × 1080 with the rail collapsed to icons the pointer rests on the rail entry Dashboard: its tooltip shows. The pointer moves straight down onto the next rail entry, across the place where the tooltip lay: the Dashboard tooltip is gone at once, and a click there opens the next page (`elementFromPoint` at the click point is the rail entry, never the tooltip). The user tabs to a top-row tool: its tooltip shows; Escape hides it and focus stays on the tool; Tab to the next control hides it too. Catches a tooltip that lingers after the pointer left, a tooltip that takes a click, and a tooltip that Escape does not close.
- **State:** active · **Status:** ✅

### TEST-UI-TOOLTIP-LIFETIME-RETURN

- **Proves:** REQ-UI-TOOLTIP-LIFETIME
- **Class:** absence
- **Layer:** UI
- **Content:** At 390 × 844 the user clicks the app-menu button; the drawer opens. The user clicks the area beside the drawer; the drawer closes and focus returns to the app-menu button while the pointer rests far from it. No tooltip shows, although the button has focus: the focus came back from a pointer action, not from a key. Then Tab and Shift+Tab bring keyboard focus to the button: its tooltip `App menu` shows. Catches a tooltip that focus returned by script shows and that no pointer move can hide, and a fix that drops the tooltip on keyboard focus.
- **State:** active · **Status:** ✅

### TEST-UI-ENTRY-LIST

- **Proves:** REQ-UI-ENTRY-LIST
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's Gallery shows an entry list of 100,000 entries in the states running, done, and failed. At 1280 × 900 each entry shows a stripe in its state colour, the state word, a main line, a muted second line, two trailing facts, and two tools with tooltips. The user scrolls to the last entry within the list's own scroll area, expands it and sees its expanded part below it without covering the next entry, runs its tool, and the command log shows the tool's command with that entry as its target. Selection and keys work as in the virtual list. Catches a state shown by colour alone, an entry list that renders every entry, and an expander that overlaps.
- **State:** active · **Status:** ✅

### TEST-UI-ENTRY-LIST-CARD

- **Proves:** REQ-UI-ENTRY-LIST
- **Class:** boundary
- **Layer:** UI
- **Content:** The same list at 390 × 844 and inside a 300 px wide dashboard column at 1920 × 1080: each entry is a card of at most three lines that shows the state word, the main line, and the tools; the trailing facts sit on the second or third line; no card scrolls sideways; a card is at most 120 px high until it is expanded. The switch follows the list's own width, not the window's. Catches a card with one line per field and a switch by window width.
- **State:** active · **Status:** ✅

### TEST-UI-ENTRY-LIST-EMPTY

- **Proves:** REQ-UI-ENTRY-LIST
- **Class:** collection
- **Layer:** UI
- **Content:** The Gallery's entry list is shown with no entry, with one, and with two. With none it shows its empty text and no header remains alone; with one and with two each entry shows complete and the list fills its area. An entry whose second line and trailing facts are absent shows a single line of row height. Catches a blank area without explanation and a layout that needs the optional parts.
- **State:** active · **Status:** ✅

### TEST-UI-ICON-ACTIONS

- **Proves:** REQ-UI-ICON-ACTIONS
- **Class:** collection
- **Layer:** UI
- **Content:** The test walks every base page, the Dashboard with the sample's widgets, and the sample's pages at 1280 × 900 and collects every button in a page top row, a widget header, and an entry. Each is an icon button with an accessible name and a tooltip, or carries a declared visible label; no page top row holds more than one button with a text. The counter widget's Rename and Reset show as icon buttons with the tooltips `Rename this counter` and `Reset this counter to 0`. Catches a text button in a header and a tool without a tooltip.
- **Out:** dialog buttons and form buttons inside a page body.
- **State:** active · **Status:** ✅

### TEST-UI-ICON-ACTIONS-STATES

- **Proves:** REQ-UI-ICON-ACTIONS
- **Class:** error
- **Layer:** UI
- **Content:** The counter widget's Reset tool at 0 carries `aria-disabled="true"`, shows `Already 0` as its tooltip, and runs nothing on a click or Enter; after `Add one` it is enabled and its tooltip names the action. The toggle tool of the sample's Lists page (adding rows to the growing list on or paused) carries `aria-pressed`, its tooltip names the current state and what a click does, before and after a click, and a click really pauses or resumes the rows. A tool declared without a tooltip is refused at build with a sentence naming the tool. Catches a disabled tool without a reason, a toggle without a state, and a tool that reaches the screen without a tooltip.
- **State:** active · **Status:** ✅

### TEST-UI-TOOL-FOLD

- **Proves:** REQ-UI-TOOL-FOLD
- **Class:** boundary
- **Layer:** UI
- **Content:** The top row of the sample's Gallery declares six tools with the priorities 6 to 1. At 1920 px all six show. At 390 px the two of highest priority show and a More button opens a menu with the other four, each with icon and name, in priority order; each of the six runs its command; a disabled tool in the menu shows its reason. A counter widget in a 300 px column shows its title in full and its tools in the header menu. No row scrolls sideways at 320 px. Catches tools that fold in declaration order, a More menu with icons only, and a tool lost at narrow widths.
- **State:** active · **Status:** ✅

### TEST-UI-CONTEXT-MENU-PARTS

- **Proves:** REQ-UI-CONTEXT-MENU-PARTS
- **Class:** happy
- **Layer:** UI
- **Content:** The user right-clicks row 7 of the sample's list at 1920 × 1080. The menu shows the header line `Row 7`, which is no menu item, then entries with icons; the `Copy` submenu opens to the side on hover, on ArrowRight, and on a click, and its entry `Text` shows `12 ch` at its end and the row's text as its tooltip; picking it copies the text and a toast names the result. A menu the sample opens for a long value shows that value as a wrapping text block above the entries. Arrow keys, Escape, and a press outside work as before. Catches a menu without a subject, a detail or tooltip that is lost, and a submenu that only opens by mouse.
- **State:** active · **Status:** ✅

### TEST-UI-CONTEXT-MENU-FLIP

- **Proves:** REQ-UI-CONTEXT-MENU-PARTS
- **Class:** boundary
- **Layer:** UI
- **Content:** The user opens the row menu 20 px from the right window edge at 1280 × 900: the submenu opens to the left and stays inside the window; 20 px from the bottom edge the menu moves up and stays inside. At 390 × 844 the submenu shows inline below its entry, indented, and the card of the row offers a More button whose tooltip reads `More actions`, and it opens the same menu as a right click. Catches a submenu outside the window and a touch layout without a way to the menu.
- **State:** active · **Status:** ✅

### TEST-UI-DISABLED-LOOK

- **Proves:** REQ-UI-DISABLED-LOOK
- **Class:** absence
- **Layer:** UI
- **Content:** In the dark and in the light theme the pointer rests on Restore default of a setting that holds its default, and on Cancel of an ended job. Each button has the same colour and background as before the pointer came, both differ from an enabled button of the same row, the tooltip gives the reason, keyboard focus shows the focus ring, and a press and Enter add no line to the command log. Catches a disabled button that lights up under the pointer like an enabled one.
- **State:** active · **Status:** ✅

### TEST-UI-EXPAND-START

- **Proves:** REQ-UI-EXPAND-START
- **Class:** collection
- **Layer:** UI
- **Content:** At 1280 px and at 390 px the test opens Settings (groups), About (license entries), the drawer (Menu and its branches), the details of the sample plugin (contribution groups), and the entry list of the Gallery (entries that open in place). In each, every open and close control is the first control of its line, and all of them use the same icon for closed and the same icon for open. Catches a chevron at the end of one list and at the start of another.
- **State:** active · **Status:** ✅

### TEST-UI-DETAILS-BOTTOM

- **Proves:** REQ-UI-DETAILS-SPLIT
- **Class:** happy
- **Layer:** UI
- **Content:** At 1920 × 1080 on Messages, Jobs, Commands, and Plugins: Enter on the selected entry opens the panel below the list at half of the page height; every field shows as its name above its value; arrow down shows the next entry in the panel; the user drags the panel taller; Escape closes it and focus is on the row; after a reload Enter opens it at the new height. A double click, the page's Details tool, and Details in the entry's menu open it the same way. Catches a page without the panel and a panel that forgets its share.
- **State:** active · **Status:** ✅

### TEST-UI-DETAILS-BOTTOM-PHONE

- **Proves:** REQ-UI-DETAILS-SPLIT
- **Class:** boundary
- **Layer:** UI
- **Content:** At 390 × 844 and at 320 × 568 the user opens Details from the menu of a message whose text is one word of 5,000 characters with an exception. The panel takes the lower half; above it, at 390 × 844 at least two entries show in full and at 320 × 568 one entry in full and the next in part, and the list scrolls; the panel scrolls only up and down and shows the complete text; a tap on another entry shows that entry; the close tool returns focus to the entry. Catches a panel that covers the list on a phone and a long word that makes the panel scroll sideways.
- **State:** active · **Status:** ✅

### TEST-UI-DETAILS-NO-INPLACE

- **Proves:** REQ-UI-DETAILS-SPLIT
- **Class:** absence
- **Layer:** UI
- **Content:** At 1280 px and at 390 px no entry of Messages, Jobs, Commands, or Plugins carries a control that opens it in place, and every entry's menu offers Details; a UI state stored by an older version with opened entries starts without a Warning and with every entry closed. Catches two ways to see details on one page.
- **State:** active · **Status:** ✅

### TEST-UI-DETAILS-SPLIT-GRIP

- **Proves:** REQ-UI-DETAILS-SPLIT
- **Class:** happy
- **Layer:** UI
- **Content:** At 390 × 844 with touch the open panel on Messages shows its grip without hover; a drag of the grip upwards raises the share; Maximize gives the panel the whole list area and then reads Restore; Restore returns to the share before; after a reload Enter opens the panel maximized when it was left so. At 1920 × 1080 with a mouse the grip shows without hover too. A UI state file written before this change, without the maximized state, loads without a Warning and opens the panel at its stored share. Catches a grip only a mouse finds and a maximized state that is lost.
- **State:** active · **Status:** ✅

### TEST-UI-DETAILS-FIELD-TIPS

- **Proves:** REQ-UI-DETAILS-FIELD-TIPS
- **Class:** happy
- **Layer:** UI
- **Content:** In the details of a message the pointer on the name `Count` shows a tooltip that it counts the arrivals of equal messages; keyboard focus on the name shows the same; at 390 × 844 with touch a long press on `Instance` explains it; the name `Text` has no tooltip. Jobs and Commands explain their non-obvious names the same way. Catches fields a first-time reader cannot read.
- **State:** active · **Status:** ✅

### TEST-UI-CARD-FACTS

- **Proves:** REQ-UI-CARD-LINE
- **Class:** happy
- **Layer:** UI
- **Content:** At 390 × 844 a message that arrived four times, a running job, and a refused command show as cards. The first line of each holds the state word, the main text, and More and nothing else; each fact below starts with its name (`Count 4`, `First`, `Latest`, `Duration`, `Origin`); in German the names are German. Catches a card of bare numbers and a main text squeezed by tools.
- **State:** active · **Status:** ✅

### TEST-UI-ENTRY-ACTIONS-ONCE

- **Proves:** REQ-UI-ENTRY-ACTIONS-ONCE
- **Class:** happy
- **Layer:** UI
- **Content:** On Messages, Jobs, Commands, and Plugins at 1920 × 1080 and at 390 × 844 each entry shows exactly one button, More. More, a right click, and a long press open the same menu: Details once, on Messages Copy and Delete once each, on Jobs Cancel and Remove once each, each with its tooltip. Catches an action that shows twice and a wide entry without More.
- **State:** active · **Status:** ✅

### TEST-UI-LIST-COLUMNS-WIDE

- **Proves:** REQ-UI-LIST-COLUMNS-WIDE
- **Class:** happy
- **Layer:** UI
- **Content:** At 1920 × 1080 Commands holds an `ok` and a `refused` call: the headings `State`, `Command`, `Time`, `Origin`, and `Duration` stand above the entries, and for each column the left edges of its cells are equal over all rows; Messages, Jobs, and Plugins show their headings and equal edges the same way; a cut cell shows its full value in a tooltip; at 390 × 844 the same pages show cards. Catches columns that size per entry and a table without headings.
- **State:** active · **Status:** ✅

### TEST-UI-ROW-MENU-UNNUMBERED

- **Proves:** REQ-UI-ROW-MENU-UNNUMBERED
- **Class:** absence
- **Layer:** UI
- **Content:** The menus of a plugin, a message, a job, and a command show no line with `Row` and a number; the row menu of the sample's virtual list still starts with `Row 7`. Catches a number that names nothing on the page.
- **State:** active · **Status:** ✅

### TEST-UI-DRAWER-MENU-NODE

- **Proves:** REQ-UI-DRAWER-MENU-NODE
- **Class:** happy
- **Layer:** UI
- **Content:** At 390 × 844 the drawer opens with the node `Menu` closed and, below it, the heading `Pages` with every page of the rail; no command shows among the pages. A tap on Menu shows Sample, Sample plugin, Profiles, and Help with every branch closed; the drawer ends with the Exit control below the pages; a tap on Sample shows its entries with Counters closed; a tap on Help closes Sample; Sample ▸ New counter runs its command. After closing and reopening the drawer Menu is closed again. Catches commands mixed into the pages and a drawer that remembers open branches.
- **State:** active · **Status:** ✅

### TEST-UI-DRAWER-NODE-KEYS

- **Proves:** REQ-UI-DRAWER-MENU-NODE
- **Class:** happy
- **Layer:** UI
- **Content:** At 390 × 844 the user opens the drawer with Enter on the app-menu button: focus is on Menu. Arrow right or Enter opens it, arrow down walks its entries and then the pages, arrow left closes the open branch, and Escape closes the drawer with focus on the app-menu button. Catches a Menu node that only a tap can open.
- **State:** active · **Status:** ✅

### TEST-UI-BADGE-CAP

- **Proves:** REQ-UI-BADGE-CAP
- **Class:** boundary
- **Layer:** UI
- **Content:** With 999 unseen warnings the Messages entry of the rail reads `999`; with 1,000 and with 1,500 it reads `999+` and its tooltip reads the exact count with digit groups, in the collapsed rail, the expanded rail, and the drawer. The entry has the same width and height in all three cases. Catches a badge that grows out of its entry and a cap without the exact count.
- **State:** active · **Status:** ✅

### TEST-UI-ICONS-CATALOG

- **Proves:** REQ-UI-ICONS-CATALOG
- **Class:** happy
- **Layer:** UI
- **Content:** With the network off, the page of the sample plugin shows a bundled icon that no base page uses, named by the plugin. The Gallery lists every bundled icon with its name; typing `plug` leaves only the icons whose name contains it and says how many; Copy name puts the name on the clipboard seam of the test host. A name that the catalog does not hold shows the neutral icon. Catches a catalog that only the application can use and an icon nobody can find by name.
- **State:** active · **Status:** ✅

### TEST-UI-ICONS-CATALOG-SAFE

- **Proves:** REQ-UI-ICONS-CATALOG
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Every icon of the bundled set passes the check an icon of an application passes (one plain SVG drawing, no script, no handler, no outside reference, colours `none` or `currentColor`), every name is unique, and each icon the base used before keeps its name and its drawing. Catches a vendored file with active content and a base icon that changes with the larger set.
- **State:** active · **Status:** ✅

### TEST-UI-RAIL-EXIT

- **Proves:** REQ-UI-RAIL-EXIT
- **Class:** happy
- **Layer:** UI
- **Content:** The sample runs at 1920 × 1080 with the rail collapsed and the demo job running. The last control of the rail is a button (role `button`, not a link) with the power icon, below a separator and a gap; it carries no `aria-current`, and its tooltip reads `Exit Sample Application`. Expanded, it shows that label. Pressing it shows the close question with `1 running job`; Cancel keeps the application running; with the job ended a press still shows the question (with nothing affected); pressing again and confirming ends the in-process sample with exit code 0 through the stop seam. At 390 × 844 the drawer ends with the same control below the pages. Catches an exit that looks like a page, an exit without the close question, and an exit only on one width.
- **State:** active · **Status:** ✅

### TEST-UI-RAIL-EXIT-ONLY

- **Proves:** REQ-UI-RAIL-EXIT
- **Class:** absence
- **Layer:** UI
- **Content:** At 1920 px and at 390 px the test collects every control of the shell whose name or command is the exit: exactly one shows (the rail's foot, or the drawer's foot below 744 px); the app menu tree holds no Exit; Tab from the last page entry reaches the Exit control, and Shift+Tab returns. At 1280 × 400 with a page added while running the pages scroll and the Exit control stays visible at the foot. Catches a second Exit left in the menu and an exit the keyboard cannot reach.
- **State:** active · **Status:** ✅

### TEST-UI-RAIL-ENTRIES

- **Proves:** REQ-UI-RAIL-ENTRIES
- **Class:** happy
- **Layer:** UI
- **Content:** The licenses are accepted, the sample plugin is loaded, the rail is expanded, and windows A and B show the shell. The rail lists Welcome, the sample's pages and its group, the sample plugin's page, then the base pages, ending with Plugins, Settings, and About, then, set apart, the Exit control and nothing else; the open page carries `aria-current="page"` and the plugin page a badge with the plugin's UI name. The sample adds a page while running and it appears in both windows at its declared place, above the Exit control, without a reload. Catches a page added below the Exit control and a rail that holds anything else.
- **State:** active · **Status:** ✅

### TEST-UI-APP-MENU-ORDER

- **Proves:** REQ-UI-APP-MENU-ORDER
- **Class:** happy
- **Layer:** UI
- **Content:** The sample runs with its demo plugin loaded. The app menu's top level reads Sample, Sample plugin, Profiles, Help in this order and holds no Exit; Profiles holds the profile list and Manage profiles; Help holds the sample's guides; no entry of the whole tree is named like a page of the rail. The user picks Sample ▸ New counter and the option form opens; the plugin branch carries the plugin badge. A test application that adds an entry with the path `Help/Extra` or `Profiles/Extra` is refused at build with a sentence naming its own branch. Catches an Exit left in the menu and a page link in the menu.
- **State:** active · **Status:** ✅

### TEST-UI-BASE-ENTRY-TIPS

- **Proves:** REQ-UI-BASE-ENTRY-TIPS
- **Class:** happy
- **Layer:** UI
- **Content:** At 1920 × 1080 and 390 × 844, in English and in German, every base app-menu entry (Profiles, active profile, inactive profile, Manage profiles, Help), the drawer's Menu node, and Exit carry `aria-description` and show a tooltip beyond their label on hover and keyboard focus; a touch long press on Exit shows its tooltip and swallows the trailing click so no close question opens and the application keeps running. Catches missing base menu tooltips, untranslated German tips, or long presses that run destructive entries.
- **State:** active · **Status:** ✅

### TEST-UI-MENU-TIP-PLACE

- **Proves:** REQ-UI-MENU-TIP-PLACE
- **Class:** boundary
- **Layer:** UI
- **Content:** With a named counter present so `Sample ▸ Counters` has an open submenu, hovering `Counters` places `#ni-tip` inside the viewport without overlapping the `Counters` entry or the open submenu; in the phone drawer at 390 × 844, focusing or hovering a base menu entry places `#ni-tip` inside the viewport without overlapping the entry. Catches menu tooltips covering their own entry or open submenu.
- **State:** active · **Status:** ✅

### TEST-UI-MENU-BAR-TIPS

- **Proves:** REQ-UI-MENU-BAR-TIPS
- **Class:** happy
- **Layer:** UI
- **Content:** On the sample Gallery page, `File ▸ New counter` carries `aria-description` and shows its tooltip on hover, keyboard focus, and touch long press (without opening the popup on long press); `File ▸ Export counters` is marked `aria-disabled="true"`, carries its disabled reason as `aria-description` and tooltip, and runs nothing when clicked. Catches menu bar entries lacking tooltips or disabled state.
- **State:** active · **Status:** ✅

### TEST-UI-PRESS-FEEDBACK

- **Proves:** REQ-UI-PRESS-FEEDBACK
- **Class:** happy
- **Layer:** UI
- **Content:** In both dark and light themes, an automated UI check inspects enabled base controls (text button, primary button including file-browser Choose, destructive button, icon button, link button, switch, menu and drawer entries, rail entry, `VirtualList` selectable row, and file-browser row) at rest, under hover, and under active press: hover differs in computed background, border, or foreground color from rest, active press differs from both rest and hover, `transition-duration` equals `0s`, every pressed color token is verified in `StyleValues.ContrastPairs`, and `aria-disabled="true"` controls keep identical computed colors across rest, hover, and press. Catches missing active feedback, unrequested transition delays, primary-class mismatches, and disabled controls reacting to pointer input.
- **State:** active · **Status:** ✅

### TEST-UI-NO-SILENT-NOOP

- **Proves:** REQ-UI-NO-SILENT-NOOP
- **Class:** error
- **Layer:** UI
- **Content:** In English and German, a UI check visits the file browser when no parent level exists (drives view on Windows, `/` on Linux/macOS) and with no selection / empty save name, and visits Settings with an empty list-add input, multi-item list boundary rows, unedited Apply/Discard, and already-expanded/collapsed groups: Up at top level, Choose without a valid target, Add with empty text, Move up on the first row, Move down on the last row, and already-satisfied Apply/Discard/Expand all/Collapse all each carry `aria-disabled="true"`, display muted disabled styling, expose a non-empty localized reason in both their rendered tooltip (`#ni-tip`) and `aria-description`, and leave state unchanged when activated. Catches controls that look clickable while silently doing nothing or lack localized disabled explanations.
- **State:** active · **Status:** ✅
