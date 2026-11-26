# Action

An action is one definition of something a person can do with a thing on the screen. The base, the application, and
plugins define actions; context menus, the app menu, and tools show them. Terms: [UI terms](../../docs/domain/ui-terms.md)
§ Action and subject.

## User stories

- As an end user, I right-click a thing and find everything I can do with it in one menu, whoever added it. → REQ-ACTION-MENU
- As a plugin developer, I add an action for a kind of thing without knowing which lists show it. → REQ-ACTION-DEFINE
- As an agent, I read which actions exist for a kind of thing and run their commands. → REQ-ACTION-READ

### Action

- **REQ-ACTION-DEFINE** — The system shall let the base, the application, and plugins define actions: an id, a label, an
    optional icon, a tooltip, the subject kind it applies to or none, the command it runs with parameters taken from the
    subject, and a check that answers enabled or disabled with a reason for a given subject; a second definition of an id
    shall be an Error naming both owners.
  - **Done when:** The sample defines `sample.counter.reset` for the subject kind `counter` and the sample plugin defines
    `sample.plugin.greet` for the same kind; both show for a counter; a test plugin that defines `sample.counter.reset`
    again is `failed` with both owners named.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Actions/Actions.cs`](../../NetworkInspector.BaseApp.Core/Actions/Actions.cs) `ActionDefinition`, `ActionRegistry`, [`NetworkInspector.BaseApp.Core/Actions/BaseActions.cs`](../../NetworkInspector.BaseApp.Core/Actions/BaseActions.cs)
- **REQ-ACTION-SUBJECT** — The system shall let any element, list row, or card declare the subject it stands for, a kind
    and a value; the base shall declare the kinds `message`, `job`, `command`, `plugin`, and `widget`, every instance kind
    shall be a subject kind, and the application and plugins shall declare further kinds; an action or an element that
    names an undeclared kind shall be refused with a sentence naming the kind.
  - **Done when:** A row of the sample's counter list and the header of a counter widget both declare the subject
    `counter:1`; a right click on either lists the same counter actions; a test application whose action names the kind
    `nosuch` fails its build with `Subject kind nosuch is not declared.`
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/ShellServices.cs`](../../NetworkInspector.BaseApp/Components/Shared/ShellServices.cs) `ContextMenuService.RegisterSubject`, `SubjectEntries`, [`NetworkInspector.BaseApp.Core/Actions/Actions.cs`](../../NetworkInspector.BaseApp.Core/Actions/Actions.cs) `Subject`
- **REQ-ACTION-MENU** — The context menu of a subject shall be built by the base: the entries of the element's owner
    first, then the application's actions for the subject kind, then one submenu per plugin, named after the plugin, with
    that plugin's actions; a disabled action shall show its reason, and an action whose check fails shall be left out
    with one Error.
  - **Done when:** The user right-clicks a counter row and sees Copy, the sample's `Reset to 0`, and the submenu `Sample
    plugin` with `Say hello to this counter`; for a counter at 0 `Reset to 0` is disabled and reads `Already 0`; picking
    the plugin's action runs its command for that counter and the command log shows it with origin `ui`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/ShellServices.cs`](../../NetworkInspector.BaseApp/Components/Shared/ShellServices.cs) `ContextMenuService`, [`NetworkInspector.BaseApp/Components/Shared/ContextMenu.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/ContextMenu.razor.cs) `ContextMenu`
- **REQ-ACTION-TOOLS** — An app menu entry and a declared tool shall be able to name an action in place of a command and
    then take their label, icon, tooltip, and enabled state from it.
  - **Done when:** The sample's app menu entry `Reset counter 1` and the Reset tool of the counter widget name the same
    action; with the counter at 0 both are disabled with the same reason, and after `Add one` both are enabled.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/Tool.cs`](../../NetworkInspector.BaseApp/Components/Shared/Tool.cs) `Tool.ForAction`, [`NetworkInspector.BaseApp/ShellBuilder.cs`](../../NetworkInspector.BaseApp/ShellBuilder.cs) `AppMenuEntry.Action`, [`NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs)
- **REQ-ACTION-READ** — Agents shall read the actions that apply to a subject kind, each with id, label, tooltip, command,
    and owner, on every agent surface.
  - **Done when:** An agent reads `actions.list` with kind `counter` over REST and over MCP and gets the sample's and the
    plugin's actions with their command names, in the same order.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/Base/ActionCommands.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/ActionCommands.cs) `actions.list`
