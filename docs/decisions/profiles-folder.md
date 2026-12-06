<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision: Profiles folder and application settings root

## Context

Profile folders previously sat directly under the settings base alongside application-owned folders such as `application`,
`logs`, `licenses`, `run`, `plugins-data`, and `journal`. Every non-profile folder at the top had to be listed in
`SettingsStorageLayout.ReservedFolderNames`. Any folder created at the top by a host, desktop WebView (`webview`),
sample page (`developer`), or future component that was not in that list appeared as a profile that users could switch
to or delete.

Applications also had only a folder name under the user's application data folder (`ApplicationIdentity.SettingsFolderName`),
with no way to choose an explicit full settings folder unless `--settings-path` was passed on the command line.

## Decision

1. **Profiles live only under `<settings-base>/profiles/<storage-name>`.**
   - `SettingsStorageLayout.ProfilesFolderName` is `"profiles"` beside `ApplicationFolderName` (`"application"`).
   - `SettingsStorageLayout.Create(applicationName, lockFileName, ownedManifestFileName)` takes no reserved folder list;
     `ReservedFolderNames` is removed.
   - Lock and manifest names equal to `application`, `profiles`, or `.profiles.lock` (ignoring case) are refused at
     layout creation.
   - `SettingsManagerFactory.ResolveApplicationPath` resolves `<base>/application`;
     `SettingsManagerFactory.ResolvePath` resolves `<base>/profiles/<storage-name>` when a profile name is given and
     `<base>` when no profile name is given.
   - `SettingsProfiles` operates inside `<base>/profiles` (profile folders, `.name` sidecars, and hidden `.work-*`
     folders) while keeping `.profiles.lock` at the top of `<base>`.
   - Nothing at the top of `<base>` is a profile; every syntactically valid profile name (including `application`,
     `logs`, `webview`) is allowed inside `profiles/`.
   - Both BaseApp applications and `ni` (`CoreSettingsLayout`) use this layout.
2. **No automatic migration.**
   - Earlier top-level profile folders stay untouched and unread.
   - When `active-profile.txt` exists at the top while `profiles/` contains no listable profile, BaseApp emits one
     `Info` message and opens a fresh `profiles/default` profile.
   - If `<base>/profiles` exists as a file, BaseApp refuses the start with exit code 1 naming the path.
3. **Configurable settings root.**
   - `CoreBuilder.UseSettingsFolder(fullPath)` lets an application choose an explicit fully qualified settings folder
     (exposed read-only via `CoreBuilder.SettingsFolder` for the web host's verb runner).
   - Precedence is `--settings-path` > `UseSettingsFolder` > `<AppData>/<SettingsFolderName>`.
   - Relative or empty paths are refused immediately at `UseSettingsFolder`; unusable paths fail the start with exit
     code 1.
   - Attach records (`run`) and desktop WebView data remain below the identity's default settings folder.

## Rejected options

- **Per-application reserved folder lists:** Every application and plugin would have to keep the reserved list in sync
  with every top-level folder it or its host creates; any omission leaks a host folder as a profile.
- **Automatic one-time migration of top-level folders:** Distinguishing genuine user profiles from arbitrary top-level
  folders (`webview`, `developer`, temporary host folders) risks moving host data into `profiles/`.

## Consequences

- Breaking storage layout change relative to releases that stored profiles at the top of the settings base; running an
  earlier release against the new layout is unsupported.
- `CoreBuilder.SettingsFolder` is public read-only so `NetworkInspector.BaseApp` can resolve the same settings root as
  `NetworkInspector.BaseApp.Core` without `InternalsVisibleTo`.
