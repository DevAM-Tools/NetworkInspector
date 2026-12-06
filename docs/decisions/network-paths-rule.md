# Decision: Network paths opt-in rule on Windows

## Context

On Windows, probing or opening a UNC share (`\\server\share`), a mapped network drive, or a local symbolic link or
junction pointing to one can cause the operating system to contact the remote host and send the user's SMB credentials
or stall on an unreachable server. Applications built on `NetworkInspector.BaseApp` accept paths from settings files,
the file browser, plugin path lists, and agent commands (`files.list`, imports, exports, replay).

## Decision

1. **One switch in the application scope:** `access.networkPaths` (`SettingType.Bool`, immediate activation, off by
   default unless the application sets `CoreBuilder.NetworkPathsDefault = true`). Because it lives under `access.*`,
   agents (`rest`, `mcp`, `cli`, `replay`) cannot change or reset it.
2. **One Windows-only classifier in `NetworkInspector.BaseApp.Core`:** `NetworkPaths.IsNetworkPath` classifies UNC
   forms (`\\server\share`, `\\?\UNC\`, `\\.\UNC\`, `\??\UNC\`), unknown device namespaces (`\\?\Volume{...}`,
   `\\?\GLOBALROOT\...`, fail closed), mapped network drives (`DriveType.Network`), and local reparse points (junctions
   and symbolic links walked hop-by-hop up to 63 hops without contacting targets). Outside Windows, paths are treated as
   local without calling the probe.
3. **Rule before any file call:** `AgentFileAccess` enforces the rule first on every agent path regardless of
   `access.restrictAgentFiles`. `FileListing`, `FileBrowserRules.Check`, `FileBrowser`, and `SettingEditor` enforce it
   before any existence check or directory listing, routing every disk read through `IFileProbe` and `files.list`.
4. **Caller permission only narrows:** `FileBrowserParameters.Network` defaults to `NetworkPermission.FollowSwitch`. A
   window caller can narrow to `NetworkPermission.Deny` (refusing network paths even when the switch is on, including
   when an agent answers that popup). When an agent opens a file browser through `ui.popup.open`, `Network` is forced to
   `FollowSwitch`.
5. **Plugin scan enforcement through `PluginLoaderOptions.PathRefusal`:** `CoreBuilder` passes the network check into
   `PluginLoaderOptions.PathRefusal`, exempting the application's own declared plugin folders (and files directly inside
   them). `PluginScanner` asks `PathRefusal` before any disk call and records a `Failed` row for refused entries; cache-only
   entries stay unopened and produce no row.
6. **Settings folder exempt:** The base's own settings folder and log files never consult `access.networkPaths`, so an
   application whose settings folder lies on a network drive still starts with the switch off.

## Consequences

- Every network-path refusal uses one sentence naming the path and `access.networkPaths` (or `NetworkDenied` when a
  caller explicitly set `NetworkPermission.Deny`).
- Residual risk: a symbolic link, junction, or mapped network drive created by a process of the same user between the
  check and the subsequent open can pass the check; the classifier reads no target to avoid contacting remote hosts.
