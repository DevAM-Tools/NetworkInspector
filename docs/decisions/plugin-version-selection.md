<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — Plugins carry semantic versions, and one plugin per name is selected by version

**Status:** accepted

**Context:** Plugin folders collect several builds of one plugin over time, a copy of a built-in can land in a plugin folder,
and a plugin built for one application version can break on another. The application must decide which file of a name
loads, before any plugin code runs, and the decision must not depend on how a file system orders a folder. The owner asked
for semantic versions of plugins and host, a host requirement per plugin, unique names, the highest version winning
across majors, and free UI names and descriptions.

**Decision:** A plugin's version is its assembly's informational version, which must be a SemVer 2.0 version, read from
metadata only. A plugin may require a range of host versions (`[PluginRequiresHost(minimum, MaximumExclusive = maximum)]`),
checked against the application's own semantic version. Names are unique ignoring case. Among the files of one name the
host check comes first, then a built-in plugin wins, then the highest version (major, minor, patch; a pre-release below its
release), then the first in load order. UI names and descriptions are free text validated by rule and never unique.

**Rejected:** The first file wins — it depends on the folder order · The newest file date — it changes with a copy · The
highest minor within the host's major only — the owner asked for a higher major to win too · A version table in a
manifest — it can drift from the binary · Unique UI names — the owner: they may repeat like protocol and field names.

**Consequences:** A plugin that needs a newer host never hides one that fits. A file cannot replace a built-in. Every
loser is a row with a reason that names the winner. A version that is not semantic (`1.0`) is refused, so every plugin
project sets a three-part version.

**Enforced in:** `SemanticVersion` in [SemanticVersion.cs](../../NetworkInspector.Plugins.Abstractions/SemanticVersion.cs),
`HostRequirement` in [HostRequirement.cs](../../NetworkInspector.Plugins.Loader/Scanning/HostRequirement.cs),
`PluginSelection` in [PluginSelection.cs](../../NetworkInspector.Plugins.Loader/Scanning/PluginSelection.cs).
