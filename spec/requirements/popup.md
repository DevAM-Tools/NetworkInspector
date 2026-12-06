# Popup

Popups are typed dialogs opened by command, and agents can operate them. A page popup covers one page and stacks on it; a
widget popup covers one widget. The layer order is REQ-UI-LAYERS.

### Popup

- **REQ-POPUP-TYPED** — The system shall let the base, the application, and plugins register popup types with typed
    parameters and a typed result, open them by command with a never-reused id, and let agents read and answer open
    popups.
  - **Done when:** An agent opens the sample's popup `sample.rename` with parameter `name`, reads it in `ui.state`, and
    answers it with `Rename`; the window shows the new name.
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
    with filters, a typed path input, a start folder, multi-select within one folder, validation of the choice, and a
    listing bounded by a limit; when agent file access is restricted it shall honor the allowed folders.
  - **Done when:** The user opens the sample's import, navigates, filters `*.json`, types a path, and selects two files;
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

## Retired

- **REQ-POPUP-STACK** — Popups shall form one stack shared by all windows; only the top one is operable; Escape runs its
    Cancel; focus moves into it and returns to the opener; a popup shall not hold back commands, agents, or running
    work; the number of open popups shall be a limit.
  - **State:** retired · **Replaced by:** REQ-POPUP-PAGE-STACK · **Why:** the owner decided that page popups cover only
    their page, so the stack is per page, and lower popups stay visible.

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
