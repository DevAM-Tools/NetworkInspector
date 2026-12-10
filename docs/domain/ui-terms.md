<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# UI terms

The words the owner uses for the parts of a base application's window. Requirements, docs, and code use them with exactly
this meaning. **Source:** owner, 2026-11-19, and the Network Inspector mockup.

## Page

The top level of the UI hierarchy. A page owns its whole area, including its top row; everything else in the window is
application chrome. Say "page", not "view" or "screen".

## Page rail

The narrow column at the window's start that lists every page: Welcome, the application's and the plugins' pages, then the
base pages as a fixed lower block (Messages, Jobs, Commands, Plugins, Settings, About). It is navigation, not a menu: it
holds pages and nothing else but, set apart at its foot, the one Exit control that ends the application (owner,
2026-11-24: a closed window leaves the server running, so the exit must stay visible). It starts collapsed to icons; on phones it becomes the drawer. **Source:** owner, 2026-11-20
(corrects the answer of 2026-11-19 that had moved Settings, Plugins, and About into the app menu).

## Rail group

A named section of the page rail: a small heading above the pages that belong together (the sample's "Demo"), never a link and
never a menu. Groups stay inside their owner's block (the application's pages, then the plugins' pages): within a block
the pages without a group come first, then the groups; a collapsed rail shows a divider in place of the heading. Say "rail group",
not "category" or "folder".

## App menu

The one application-wide menu, behind one button at the top of the page rail (on phones the only global button). It holds
commands, never page links: the application's branches, one branch per plugin, profiles, and the guides under Help; Exit left it for the foot of the page rail (owner, 2026-11-24).
There is no second application-wide menu. Anti-example the owner named: tools with menus at the left, the right, the top, and
the bottom, and parallel "Settings", "Options", and "Properties" entries.

## Page top row

The first row of a page. The page decides what it holds; the base offers a default (title and page tools), a page tool bar,
and a classic menu bar (File, View, …) as components. A classic menu bar is never application chrome.

## Widget

A full-height column on the dashboard. Columns stand side by side; the user sets their relative widths and their order.

## Page popup

A popup that covers the area of one page and lies above every widget and widget popup of that page. Page popups stack; the
lower ones stay visible and inert. The page rail, the app menu, and the status bar stay usable.

## Details panel

The panel that folds out at the bottom of a page and shows every field of the selected entry in full. It is closed until the
user asks for it (Enter, a double click, the page's Details tool, or Details in the entry's menu), follows the selection while
open, and leaves the list usable above it, at half the page height at first and on every width. Its upper edge carries a
visible grip that sets the height by mouse, finger, or arrow keys; Maximize gives it the whole list area and then reads
Restore. A field name that does not explain itself carries a tooltip with its meaning. Messages, Jobs, Commands, and Plugins use it, and
no entry of these pages opens in place; an application's own short lists may still open entries in place. Say "details panel", not "detail view", "inspector", or "preview". **Source:** owner, 2026-11-20
("a fold-out panel at the bottom, closed by default"); it replaced the panel beside the list. Owner, 2026-11-24: half
the height, also on a phone and for Plugins. Owner, 2026-11-25: a grip a phone user can see, Maximize for the full
height, tooltips on field names.

## Armed tool

A tool for a destructive action that takes two presses instead of a popup: the first press arms it (shown as dangerous, with a
tooltip that names what goes and what keeps it) and shows Cancel; the second press acts. Cancel or leaving the page disarms it.
**Source:** the mockup's Clear all on Messages.

## Instance reset

The one command an instance kind declares to restart one instance (the sample's counter: `sample.counter.restart`). A setting
of that instance whose change takes effect only after a reset waits until that command answers ok; the Settings page then
offers the reset in its notice (`Reset counter 1`). A kind without a declared reset gets no button: the notice only names what
waits. Not the same as a reset of a value to its default (Restore default) or the sample's "Reset to 0". **Source:**
REQ-SETTINGS-APPLY-NOTICE; owner's delta assumption "an instance reset only when the kind declares one".

## Filter

Showing only the entries of a list whose text matches the filter text and that match the picked chips (Messages: type,
source, instance; Jobs: state, instance; Commands: origin, outcome, instance). The text matches, ignoring case, by one of
four modes: Contains (the default), Starts with, Ends with, or Pattern (a regular expression). A chip shows how many entries
it would leave given the rest of the filter; the bar says how many entries are hidden and offers one tool that clears it
all. The filter belongs to the window: a reload keeps it, another window never sees it. Agents filter the same reads with
the same parameters (`text`, `match`, `types`, `states`, `origins`, `outcomes`, `instance`). Say "filter", not "narrow" or
"search": the owner reads "narrow" as jargon (2026-11-25), and the list stays the same list, only shorter. **Source:**
REQ-UI-PAGE-FILTER; the mockup's chips.

## Returned message

A message that arrives again after the user deleted its entry. It starts a new entry with count 1, marked `new` with the
tooltip "Arrived again after it was deleted"; agents read it as `returned: true` from `messages.list`. The list remembers at
most as many deletions as `messages.entries` holds entries, and Clear all forgets nothing and adds nothing. On screen say
"new", in code and to agents "returned". **Source:** REQ-MSG-RETURNED; the mockup's `new` chip.

## Widget popup

A popup that covers exactly one widget and overlays everything inside that widget, except page popups, which lie above it.
The rest of the page stays usable. The owner first called it a "widget-local popup".

## Application-wide gate

A dialog that must stop the whole window: the license popup, the loading screen while plugins start, and the close question.

## Status bar and status item

The line at the foot of the window. It shows application-wide state as status items: a text, an optional icon, a state
colour, an optional tooltip. A status item is information: it never reacts to a click or a key. A control belongs on a page
or in the app menu. **Source:** owner, 2026-11-20 ("there should be information; nothing clickable buried there").

## Widget status line

The line at the foot of a widget: a state (idle, busy, live) as a dot and a word, and short text parts. The widget and the
application fill it; a widget type may have none. Like a status item it is information only.

## Entry and entry list

An entry is one thing with a state in a list (a message, a job, a command, a plugin, later a session): a coloured stripe
with the state word, a main line, an optional muted second line, trailing facts, and icon actions; it may expand in place.
An entry list is a list of entries; on narrow widths each entry is a compact card. Say "entry list" for things with a state
and "table" only for uniform records a person compares by column. **Source:** owner, 2026-11-20, and the mockup.

## Tool

An action a page or a widget offers in its top row or header, declared with icon, name, and tooltip and drawn by the base as
an icon button. Say "tool", not "toolbar item" or "header control".

## Action and subject

A subject is what an element stands for when a person points at it: a kind (`message`, `job`, a counter, later a packet)
and a value. An action is one definition of something a person can do with a subject of a kind: label, icon, tooltip, the
command it runs, and a check that says enabled or disabled with a reason. The base, the application, and plugins define
actions; context menus, the app menu, and tools show them. **Source:** owner, 2026-11-20 (plugins add actions to context
menus).

## Instance

One of several things of an application-defined kind that live while the application runs: a counter of the sample, a
session of Network Inspector. An instance has an id that never changes (`s1`), a display name a person may change, and a
colour. Commands, settings, jobs, and messages can belong to an instance, and the UI marks them with the instance badge. The
base knows instances, never sessions. **Source:** owner, 2026-11-20.

A display name is unique within its kind, ignoring case (`Front door` and `front door` are one name). The name rule
counts UTF-16 units: precomposed letters (`ä`) pass, while combining marks, emoji, and characters outside the basic plane
are refused. **Source:** the name rule of the base, 2026-11-21.

## Data palette

The named set of muted colours the base offers for marks, badges, series, instances, and widgets. A colour of the dark
theme is muted when its red, green, and blue values differ by at most 128 and its contrast to the panel is between 4.5:1
and 13:1. **Source:** the mockup's palette check; owner, 2026-11-20 (agent-chosen colours are often too bright).

## Density

How much of the window shows data. The base is compact: sizes follow the pointer (mouse or finger), not the window width,
and density comes from form first (one line per entry, icon buttons, a collapsed rail). **Source:** owner, 2026-11-20.

## Persistent widget

A widget whose state outlives the application: the base stores the state with the dashboard layout and hands it back at the
next start. The widget type itself checks, converts, and may refuse a stored state, because only it knows what the state
means; a refused state gives the widget with its default state and a Warning. A plain widget has no stored state. Example of
the owner: a packet list keeps its columns and colour rules. Say "persistent widget" and "plain widget". **Source:** owner,
2026-11-24.

## Layout document

The dashboard layout as one JSON text that leaves the application: the widgets in their order with type, width share, colour,
and the state of persistent widgets. A person exports it to a file or to the clipboard and passes it on; a colleague imports
it and works with the same arrangement. It comes back as untrusted input. **Source:** owner, 2026-11-24.

## Layout persistence

Whether the base saves and restores the dashboard layout and persistent widget states in `ui-state.json` and exposes the
dashboard menu (export, copy, import, paste, undo import, reset layout) with its matching layout commands and `ui.layoutImportSize`
limit. Enabled by default; an application that uses widgets only in memory disables it on its builder. **Source:** user requirement.

## Default layout

The dashboard layout an application starts with on a fresh settings folder, or on every start while layout persistence is disabled.
Declared by the application through a typed builder, a layout document JSON, or `DefaultLayout`. **Source:** REQ-WIDGET-PERSIST, user requirement.

## Reset layout

The dashboard layout restored by the dashboard menu's Reset layout and `dashboard.reset` while layout persistence is enabled.
Defaults to the application's default layout unless the application configures a separate static layout or a runtime reset provider. **Source:** user requirement.

## Widget chooser

The one control in the dashboard's top row that lists every widget with its colour and title and brings the chosen one into
view; it shows how many widgets are in view and how many exist. Say "widget chooser", not "overflow strip" or "switcher".
**Source:** owner, 2026-11-24 (one control with an icon at every width, the colours in its list).

## Closing work

Work that the application or a plugin registers to run when the application ends in order: it runs first, while jobs, settings,
and the UI state are still usable. A first stop signal (Ctrl+C) starts this orderly end; a second one ends the process at
once. **Source:** owner, 2026-11-24.

## Activation

When a changed setting takes effect: at once, after a reset of its instance (for Network Inspector: a session restart), or
after a restart of the application. **Source:** owner, 2026-11-24; the settings library names the three cases.
