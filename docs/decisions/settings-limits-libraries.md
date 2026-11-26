<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — Settings and limits are two libraries that know nothing of NetworkInspector

**Status:** accepted

**Context:** A settings manager (typed values, text and JSON forms, sparse files, safe saving, profiles) and a limit
infrastructure (declaration, value, hit sentence) are needed by many projects of the maintainer, not only by
`NetworkInspector.Core`. Inside Core they would carry NetworkInspector's names: the lock and manifest file names
(`.ni-settings.lock`, `.ni-settings-owned`), the reserved folders (`logs`, `plugins`, …), the application folder
`NetworkInspector`, and a hit sentence that says `ni settings set`. Every release of `ni` writes those two file names, so a
renamed file would strand the files an earlier release owned. The settings need the name rules that the protocol layer also
uses, and the limits need one of those name rules for the check of a key.

**Decision:** Two packages in this repository, and Core uses both.

| Project | References | Holds |
|---------|------------|-------|
| `NetworkInspector.Limits` | none | Limit definition, value, live holder, duplicate check, unit seam; the optional `Utility` namespace with unit parts and the hit sentence |
| `NetworkInspector.Settings` | Limits | Manager, values, codecs, persistence, merge, profiles, storage names, layout, name rules, errors |
| `NetworkInspector.Core` | Values, Settings, Limits | The protocol stack; `SettingScope`, `CoreSettingsLayout`, `CoreLimitPolicy`, and its own limits in `CoreLimits` |

Everything that is NetworkInspector's is a parameter of the application:

- **A layout, required.** `SettingsStorageLayout` (application name, reserved folders, lock file name, manifest name) is
  required by every manager that persists and by every profile and path function. `CoreSettingsLayout` keeps the names of
  every release of `ni`; a test (`SettingsDiskCompatTests`) loads and saves a folder of the previous release with it. A manager
  that persists cannot be created without a layout, because a default would let a first adopter strand files by changing it
  later.
- **A hit hint, required.** `LimitMessages.HitMessage` (namespace `Utility`) takes the sentence that says how a user changes the
  limit; the `ni` sentence is the extension `CoreLimitPolicy.HitMessage`, and a base application uses `BaseAppLimits.HitMessage`.
- **No machine values.** The library reads neither the memory nor the processors of the machine and has no reference machine or
  memory budget: a default is one fixed number that the application chose for the machine it sized the application for
  ([`limits-policy.md`](limits-policy.md)). The unit of a value is a seam (`ILimitUnit`) with composable parts
  ([`limit-units.md`](limit-units.md)).
- **Own names and errors.** `SettingNames` holds the grammar of setting, group, and UI names; the settings have their own
  error family, including `InvalidUiNameSettingsException`; the registration errors of the stack builder stay in Core. The two
  copies of the name grammar are kept in step by a `Sync:` pair and `NameGrammarSyncTests`. The limit key rule stands on its
  own; the reserved group `default` is refused where a limit becomes a setting (`Setting.FromLimit`, `RegisterLimit`).
- **`SettingScope` stays in Core.** The manager does not use it, and a session is an idea of the host.
- **Limits are declared by their owner.** Each component declares its own limits as `LimitDefinition`s (`CoreLimits`,
  `SettingsLimits`, `PluginLimits`, `JobsLimits`, `BaseAppLimits`, the limits of each protocol); there is no shared catalog.

**Rejected:**
- One package: an adopter of only limits would take the persistence.
- An open value type so that limits are an add-on of the settings: costs the compact setting value and adds complexity.
- Settings in Core: every other project of the maintainer would have to reference the protocol stack for a settings file.
- Neutral default names with a migration of existing folders: touches the folder of every user.
- A layout in a static or an optional parameter: global state, or silent stranding of files.
- Moving the registration errors of the stack builder into the settings: they are shared with the protocols.
- One shared name class for settings and protocols: a cycle between the layers.
- Access control by origin inside the library: which front end may change which limit is a decision of each application.

**Consequences:** The libraries build and test without any NetworkInspector project, and their READMEs and guides run as tests.
The plugin contract assembly references the settings library and, through it, the limits library. A plugin folder may ship its
own copy of either library: the plugin loader binds every assembly of the application to the default load context, so the plugin
gets the application's copy. The Settings library takes the maintainer's `InvariantStringHelper` package as a dependency; the
Limits library has no dependency.
The limits of the settings library itself (the largest file, the deepest nesting, the wait for the folder lock, the most group
files, the longest value text) are `LimitDefinition`s in `SettingsLimits`, with secure finite defaults (64 MiB, depth 64, 2 s,
1,024 files, 1,048,576 characters) and `off` as the only way to remove one. The manager takes their starting values as
`SettingsLimitValues` at construction, because the first file is read before any setting exists, and enforces through a live
`Limit` per limit. A manager on which the application calls `RegisterOwnLimits` also offers them as settings of the group
`settings`: it reads `settings.json` first, so a stored value bounds every other file, and the constructor value is the start
value that a sparse save compares against. Registration is opt-in because the short-lived managers of a request must not list
the limits of the loader. `ni` calls `RegisterOwnLimits` on its application manager, so the five limits are settings of the
application scope (`ni settings get|set|reset|list|describe`, file `application/settings.json`), and the generic `--set
key=value` overrides any setting for one run. A `--set` for a loader limit has to bound the very first file, so `ni` gives the
manager the value of the override at construction, loads, and only then registers the limits (`RegisterOwnLimits(defaults)`
takes the normal defaults, so the override never becomes a default); the stored values of the other limits apply after the load,
and the override is applied again. The profile managers load with the values in effect.
`Limit` is the read side of a live value and `LimitWriter` the only way to change it, so a component that may read a limit
(`IReadOnlySettingsManager.GetLiveLimit`) cannot switch a protection off.

**Enforced in:** [`NetworkInspector.Settings/SettingsStorageLayout.cs`](../../NetworkInspector.Settings/SettingsStorageLayout.cs),
[`NetworkInspector.Core/Settings/CoreSettingsLayout.cs`](../../NetworkInspector.Core/Settings/CoreSettingsLayout.cs),
[`NetworkInspector.Limits/LimitDefinition.cs`](../../NetworkInspector.Limits/LimitDefinition.cs), and the assembly tests
`AssemblyReferencesTests` of both test projects (referenced assemblies, `InternalsVisibleTo`).
