# Profile

A profile is a named set of profile-scoped settings. Exactly one is active; the user switches between them.

### Profile

- **REQ-PROFILE-ACTIVE** — The system shall always have exactly one active profile, create `default` at the first start,
    remember the active profile across starts, and let `--profile <name>` choose an existing profile for one run (an unknown name ends the start with exit code 2).
  - **Done when:** A first start shows profile `default`; the user switches to `work`, restarts, and sees `work`;
    `--profile default` shows `default` for that run only.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/UserSettings/ProfileService.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/ProfileService.cs) `ProfileService.TryOpen`, `ProfileService.TrySwitch`
- **REQ-PROFILE-SWITCH** — Switching the profile shall apply its values in every window at once, atomically, discard
    pending profile values with a notice, and tell the application and plugins.
  - **Done when:** Profile `work` has theme light; the user switches from `default` (dark) with a pending UI scale; both
    windows turn light, the pending value is gone, and a notice says it was discarded.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/UserSettings/ProfileService.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/ProfileService.cs) `ProfileService.TrySwitch`; [`NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs) `Shell._OnProfileChanged`
- **REQ-PROFILE-MANAGE** — The system shall let users and agents create (empty or as a copy), rename, and delete profiles;
    deleting needs a confirmation; deleting the active or the last profile shall be refused with a sentence naming why.
  - **Done when:** The user copies `default` to `work`, renames it to `office`, tries to delete the active profile and
    reads the refusal, switches to `default`, and deletes `office` after confirming.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/UserSettings/ProfileService.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/ProfileService.cs) `ProfileService.TryCreate`, `TryRename`, `TryDelete`; [`NetworkInspector.BaseApp/Components/Pages/Settings/ProfileManager.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/ProfileManager.razor.cs) `ProfileManager`
- **REQ-PROFILE-NAMES** — The system shall accept a profile name only when it is a valid folder name on every supported
    operating system, without path separators or reserved device names, at most 256 characters, and refuse others with the rule.
  - **Done when:** Creating `con` or `a/b` is refused with the rule; `Team 2` is accepted.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/UserSettings/ProfileService.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/ProfileService.cs) `ProfileService.TryCreate`, `ProfileService.TryRename`
- **REQ-PROFILE-APP-MENU** — The system shall show the active profile as a status bar item, offer switching under
    Profiles in the app menu with the active profile marked, and offer profile management on the Settings page.
  - **Done when:** The user opens Profiles in the app menu, picks `work`, and the status bar shows `work`; clicking the
    status item opens nothing.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs) `AppMenuTree`, [`NetworkInspector.BaseApp/Components/Shell/StatusItems.cs`](../../NetworkInspector.BaseApp/Components/Shell/StatusItems.cs) `BaseStatusReads`

- **REQ-PROFILE-MANAGER-TOOLS** — The profile management on the Settings page shall offer Switch, Rename, and Delete of
    each profile as icon tools whose tooltips name the action and the profile, shall show the rename field only after
    Rename is pressed, and shall keep every tool reachable for a name of 256 characters, shortened with its full text in
    a tooltip (narrows REQ-PROFILE-MENU).
  - **Done when:** The user points at the switch tool of `work` and reads `Switch to profile work`; presses Rename, types
    `office`, and Enter renames it, while Escape keeps the old name; at 390 px a profile with a name of 256 characters
    shows one shortened line with the full name in its tooltip, and its three tools stay inside the page.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/Settings/ProfileManager.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/ProfileManager.razor.cs) `ProfileManager`
- **REQ-PROFILE-FOLDER** — Profiles shall live only in `profiles/<name>` below the settings base (skipping hidden and
    invalid names; sidecar name files and work folders live inside `profiles`); nothing at the top of the settings folder
    shall be treated as a profile, and every syntactically valid profile name shall be allowed; a file named `profiles`
    at the top shall end the start with exit code 1 naming the path; an earlier layout with `active-profile.txt` and no
    listed profile in `profiles` shall emit one Info message without migrating or modifying earlier folders.
  - **Done when:** With `webview` and `developer` folders at the top of the settings base, only `default` is listed,
    creating a profile named `application` succeeds under `profiles/application`, and starting on an earlier layout emits
    one Info while leaving top-level profile folders untouched.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Settings/SettingsProfiles.cs`](../../NetworkInspector.Settings/SettingsProfiles.cs) `SettingsProfiles`, [`NetworkInspector.Settings/SettingsManagerFactory.cs`](../../NetworkInspector.Settings/SettingsManagerFactory.cs) `SettingsManagerFactory`, [`NetworkInspector.BaseApp.Core/CoreBuilder.cs`](../../NetworkInspector.BaseApp.Core/CoreBuilder.cs) `CoreBuilder.BuildAsync`
- **REQ-PROFILE-EXPLAINED** — The Profile tab shall explain what profiles hold and what stays shared across profiles
    (omitting the plugins clause while plugins are off); the app menu's Profiles branch, each profile entry, Manage
    profiles, and the profile status bar item shall carry explanatory tooltips in English and German.
  - **Done when:** Hovering Profiles, each profile, Manage profiles, and the profile status item shows its explanation
    in English and German; the Profile tab explains profiles with plugins in the sample and without mentioning plugins
    in the minimal application.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/Settings/ProfileManager.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/Settings/ProfileManager.razor.cs) `ProfileManager`, [`NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs`](../../NetworkInspector.BaseApp/Components/Shell/AppMenuTree.cs) `AppMenuTree._Profiles`, [`NetworkInspector.BaseApp/Components/Shell/StatusItems.cs`](../../NetworkInspector.BaseApp/Components/Shell/StatusItems.cs) `BaseStatusReads.Profile`

## Retired

- **REQ-PROFILE-UI** — The system shall show the active profile in the toolbar with a menu to switch, and offer profile
    management on the Settings page.
  - **State:** retired · **Replaced by:** REQ-PROFILE-MENU · **Why:** the shell toolbar is gone; switching moved into the
    one app menu.
- **REQ-PROFILE-MENU** — The system shall show the active profile as a status bar item, offer switching under
    Application ▸ Profiles in the app menu with the active profile marked, and offer profile management on the Settings
    page.
  - **State:** retired · **Replaced by:** REQ-PROFILE-APP-MENU · **Why:** Profiles is a top-level app-menu branch
    (REQ-UI-APP-MENU-ORDER) and status items are information only (REQ-UI-STATUS-INFO).
