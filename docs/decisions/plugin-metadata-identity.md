<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — A plugin's identity and licenses come from metadata

**Status:** accepted

**Context:** An application lists its plugins with their licenses before a person accepts them, and no plugin code may run
before that acceptance: a constructor or a static constructor could do anything with the person's rights. The former
contract asked the plugin for its identity through the property `IPlugin.Info`, so listing a plugin meant loading its
assembly and running its constructor, and its licenses were texts typed by hand in code that drifted from the packages the
plugin really shipped.

**Decision:** A plugin's identity is the attribute `[PluginEntry(name, uiName, description)]` on its entry type, its
version is the assembly's informational version without the `+build` suffix, its host requirement is the optional
`[PluginRequiresHost]`, and its licenses are the inventory `NetworkInspector.Licenses.json` that
`NetworkInspector.Licensing.Build` embeds at build. The scan reads all of them with `System.Reflection.Metadata` from the
file, matching the attributes by namespace and name and the kind interfaces by namespace, name, and defining assembly.

**Rejected:** Running minimal plugin code (a static method or the constructor) — it is the code that must not run before
acceptance · Mono.Cecil — a new dependency for what `System.Reflection.Metadata` of the runtime already reads · A manifest
file next to the assembly — it can drift from the binary it describes · Licenses typed in code — they drift from the
shipped packages.

**Consequences:** No identity is computed at run time; a plugin cannot choose its name by configuration. A plugin's own
attribute type of the same name in another namespace is ignored. The metadata read of one file is bounded by the limit
`plugins.metadataSize`. A kind the application does not define is named in the skip reason by convention from its
interface name, because the scan sees only the name. A plugin built without the build package is listed with the license
`not stated`.

**Enforced in:** `PluginMetadataReader` in
[PluginMetadataReader.cs](../../NetworkInspector.Plugins.Loader/Scanning/PluginMetadataReader.cs), `KindMatcher` in
[KindMatcher.cs](../../NetworkInspector.Plugins.Loader/Scanning/KindMatcher.cs).
