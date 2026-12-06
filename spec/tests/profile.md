# Tests — Profile

Cards that prove the active profile, switching, profile management, profile names, and the Profiles branch of the app menu.

### TEST-PROFILE-ACTIVE

- **Proves:** REQ-PROFILE-ACTIVE
- **Class:** happy
- **Layer:** integration
- **Content:** The sample starts on an empty settings folder; `profiles.list` answers `default` as the only and active profile and `active-profile.txt` holds `default`. An agent runs `profiles.create` `work` and `profiles.switch` `work`, and the sample restarts; `profiles.list` answers `work` active. A start with `--profile default` answers `default` active, and the next start without the option answers `work` again. Catches a lost active profile or a `--profile` choice that is stored.
- **Out:** a damaged or missing active-profile file (TEST-PROFILE-ACTIVE-DAMAGED).
- **State:** active · **Status:** ✅

### TEST-PROFILE-ACTIVE-DAMAGED

- **Proves:** REQ-PROFILE-ACTIVE
- **Class:** absence
- **Layer:** unit
- **Content:** `ProfileService` opens a settings folder where `active-profile.txt` is missing, empty, or names `gone`, which has no profile folder. In each case exactly one profile is active and it is `default` (created when missing); the empty file and the name `gone` each give one Warning naming the file, the missing file none. Catches a start without an active profile or a silent fallback.
- **State:** active · **Status:** ✅

### TEST-PROFILE-SWITCH

- **Proves:** REQ-PROFILE-SWITCH
- **Class:** happy
- **Layer:** UI
- **Content:** Profile `default` is dark and active, profile `work` is light; windows A and B show the shell and window A has a pending `ui.scale` of `120 %` on the Settings Profile tab. The user switches to `work` from Profiles in the app menu. Both windows turn light at once, the Profile tab shows no edited value, and a notice says the pending value was discarded. Catches a switch that reaches one window only or carries pending values into the new profile.
- **Out:** atomicity and the notice to the application and plugins (TEST-PROFILE-SWITCH-ATOMIC); a switch to an unknown name (code tests of `ProfileService.TrySwitch`).
- **State:** active · **Status:** ✅

### TEST-PROFILE-SWITCH-ATOMIC

- **Proves:** REQ-PROFILE-SWITCH
- **Class:** concurrency
- **Layer:** unit
- **Content:** Profile `default` holds dark and 100 %, profile `work` holds light and 130 %. One task switches between them 1,000 times while two tasks read `ui.theme` and `ui.scale` from one `SettingsService.View` of scope `profile` per read. No read sees dark with 130 % or light with 100 %, and `ProfileChanged` is raised exactly once per switch. Catches a reader that sees a half-switched profile or an application told twice or never.
- **State:** active · **Status:** ✅

### TEST-PROFILE-MANAGE

- **Proves:** REQ-PROFILE-MANAGE
- **Class:** happy
- **Layer:** UI
- **Content:** `default` is active with theme light; the user opens profile management on the Settings page. The user copies `default` to `work` (it has theme light), renames `work` to `office`, switches to `office`, tries to delete `office`, and reads the refusal naming it as the active profile. The user switches back to `default`, deletes `office`, confirms in the confirm popup, and the list shows only `default`. Catches a copy without values, a rename that loses the profile, a deletion of the active profile, or a deletion without confirmation.
- **Out:** the last profile (TEST-PROFILE-DELETE-LAST); invalid names (TEST-PROFILE-NAMES).
- **State:** active · **Status:** ✅

### TEST-PROFILE-DELETE-LAST

- **Proves:** REQ-PROFILE-MANAGE
- **Class:** boundary
- **Layer:** unit
- **Content:** Only profile `default` exists. `profiles.delete` `default` from origin `rest` with `confirm` is refused with a sentence naming it as the last profile, and its folder stays. With `default` active and `work` present, `profiles.delete` `work` with `confirm` succeeds and `profiles.list` answers `default` alone. Catches the deletion of the last profile, which leaves no active profile.
- **State:** active · **Status:** ✅

### TEST-PROFILE-NAMES

- **Proves:** REQ-PROFILE-NAMES
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** `ProfileService.TryCreate` runs for `con`, `CON`, `nul.txt`, `com1`, `a/b`, `a\b`, `..`, `.`, an empty name, `a:b`, `a*b`, `name.`, and `name ` (trailing space), then for `Team 2`. Each refused name returns a sentence naming the rule and creates no folder; `Team 2` is accepted and its folder exists; `TryRename` to `con` is refused the same way. Catches path traversal or a name that works on Linux but breaks on Windows.
- **State:** active · **Status:** ✅

### TEST-PROFILE-UI

- **Proves:** REQ-PROFILE-APP-MENU
- **Class:** happy
- **Layer:** UI
- **Content:** Profiles `default` (active) and `work` exist. The status bar shows `default`. The user opens Profiles in the app menu, which marks `default` as current and lists `work`, and picks `work`. The status bar shows `work` and `profiles.list` answers `work` active; clicking the profile status item opens nothing (status items are information only). Catches a profile switch outside the app menu or a status that does not follow.
- **Out:** management on the Settings page (TEST-PROFILE-MANAGE).
- **State:** active · **Status:** ✅

### TEST-PROFILE-MANAGER-TOOLS

- **Proves:** REQ-PROFILE-MANAGER-TOOLS
- **Class:** happy
- **Layer:** UI
- **Content:** The profiles `default` (active) and `work` exist. Each row shows icon tools and no text button. The tooltips of the tools of `work` read `Switch to profile work`, `Rename profile work`, and `Delete profile work`; the switch tool of the active row is disabled and its tooltip says why. No rename field shows until Rename is pressed; then a field holds `work`; Escape closes it and keeps `work`; Rename, `office`, Enter renames the profile. Catches a text button without a tooltip, a tooltip that does not name the profile, and a rename field that is always open.
- **State:** active · **Status:** ✅

### TEST-PROFILE-MANAGER-LONG-NAME

- **Proves:** REQ-PROFILE-MANAGER-TOOLS
- **Class:** boundary
- **Layer:** UI
- **Content:** A profile with a name of 256 characters exists. At 390 px and at 1920 px its row is one line, the name ends with an ellipsis, its tooltip shows the full name within the tooltip bound, all three tools lie inside the page, and the page does not scroll sideways; the status bar item and the Profiles branch of the app menu shorten the same name where it does not fit (at 390 px). Catches a long name that pushes the tools out of reach.
- **State:** active · **Status:** ✅

### TEST-PROFILE-MANAGER-RENAME-REFUSED

- **Proves:** REQ-PROFILE-MANAGER-TOOLS
- **Class:** error
- **Layer:** UI
- **Content:** The user presses Rename on `work` and enters `con`, then the name of an existing profile. Each time the field stays open, the sentence with the rule shows below it, and the profile is still `work`. Catches a refused rename that closes the field without a word.
- **State:** active · **Status:** ✅

### TEST-PROFILE-FOLDER-LAYOUT

- **Proves:** REQ-PROFILE-FOLDER
- **Class:** happy
- **Layer:** unit
- **Content:** `SettingsStorageLayout.Create` refuses `application`, `profiles`, and `.profiles.lock` as lock or manifest names; `ResolveApplicationPath` resolves `<base>/application`; `ResolvePath` resolves `<base>/profiles/<storage name>` for a profile and `<base>` for null; `SettingsProfiles` creates, lists, renames, and deletes profiles (including `application`, `logs`, and a mapped long name with its `.name` sidecar) exclusively inside `<base>/profiles`, skips hidden and invalid folders inside `profiles`, and ignores top-level folders such as `webview` and `developer`. Catches top-level folders leaking into profiles or profile files written outside `profiles`.
- **State:** active · **Status:** ✅

### TEST-PROFILE-FOLDER-NI

- **Proves:** REQ-PROFILE-FOLDER
- **Class:** happy
- **Layer:** integration
- **Content:** `ni profile create`, `list`, `rename`, and `delete` and `ni settings set --scope application` operate on `<base>/profiles/<name>` and `<base>/application`; top-level folders such as `logs` and `webview` are not listed as profiles, and a profile named `application` works. Catches `ni` keeping the old top-level profile layout.
- **State:** active · **Status:** ✅

### TEST-PROFILE-FOLDER-START

- **Proves:** REQ-PROFILE-FOLDER
- **Class:** error
- **Layer:** integration
- **Content:** Starting the core with a file named `profiles` at the top of the settings base ends the start with exit code 1 and a message naming the path; starting with `--profile webview` when `webview` exists only at the top of the settings base refuses the start with exit code 2. Catches silent failure or reading top-level folders as profiles.
- **State:** active · **Status:** ✅

### TEST-PROFILE-FOLDER-UPGRADE

- **Proves:** REQ-PROFILE-FOLDER
- **Class:** boundary
- **Layer:** integration
- **Content:** Starting the core on an earlier layout with `active-profile.txt` and top-level profile folders (including a top-level folder `profiles` containing group files) leaves those top-level files byte-for-byte untouched, emits one Info message, and creates `profiles/default`. Catches silent migration or corruption of earlier folders.
- **State:** active · **Status:** ✅

### TEST-PROFILE-FOLDER

- **Proves:** REQ-PROFILE-FOLDER
- **Class:** happy
- **Layer:** UI
- **Content:** The sample starts on a settings folder holding `webview` and `developer` at the top; both the UI Profiles list and `profiles.list` show only `default`, and creating a profile named `application` succeeds under `profiles/application`. Catches host folders appearing as profiles in the UI.
- **State:** active · **Status:** ✅

### TEST-PROFILE-EXPLAINED

- **Proves:** REQ-PROFILE-EXPLAINED
- **Class:** happy
- **Layer:** UI
- **Content:** In English and in German, the sample's Profile tab shows the profile explanation naming shared plugins, dashboard, and command journal; the app menu's Profiles branch, active and inactive profile entries, Manage profiles, and the status bar profile item each show an explanatory tooltip beyond their label. In the minimal application (plugins off), the Profile tab explanation omits plugins. Catches unexplained profile controls or plugin references while plugins are off.
- **State:** active · **Status:** ✅
