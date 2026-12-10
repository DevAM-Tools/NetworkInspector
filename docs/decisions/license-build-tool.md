<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — The license inventory is collected by a console tool that the build targets start

**Status:** accepted

**Context:** An application and every plugin must carry the licenses of everything they ship, determined at build time,
offline, and without a hand-kept list, so the plugin scan can read them without running plugin code and a person can accept
exactly that set. The facts come from the restore output (`project.assets.json`), the nuspecs in the package folders, and the
project files of the referenced projects. The work needs JSON, XML, and file reads that an MSBuild task could do too.

**Decision:** The package `NetworkInspector.Licensing.Build` ships MSBuild targets and a small console tool. The targets gather
the project facts into three TSV files and start the tool with `dotnet exec` when an input changed; the tool walks the closure,
determines license, holder, and text of every entry, writes `NetworkInspector.Licenses.json`, and the targets embed it as a
resource. Unknown facts fail the build (`NILIC001` to `NILIC005`). Every project of this repository answers the fact targets
through the root `Directory.Build.targets`; a project collects only when it sets `NiLicenseInRepo`.

**Rejected:** An MSBuild task — it needs `Microsoft.Build.Utilities.Core` as a dependency that must match the MSBuild of every
build machine and is loaded into the build process · A hand-kept list — it goes stale with every package update and cannot be
checked · Reading the texts from the package cache at build time — the paths are machine specific (see
[bundled-assets.md](bundled-assets.md)).

**Consequences:** A process start per build whose inputs changed (an up-to-date build skips it). The fact targets are imported
into every project of the repository. The MSBuild targets are the primary build contract; `LicenseBuildCli.Run` exposes the
same `collect` command line for in-process callers and tests.

**Enforced in:** `LicenseCollector` in [LicenseCollector.cs](../../NetworkInspector.Licensing.Build/LicenseCollector.cs),
[NetworkInspector.Licensing.Build.targets](../../NetworkInspector.Licensing.Build/build/NetworkInspector.Licensing.Build.targets),
`LicenseBuildTests` in [LicenseBuildTests.cs](../../NetworkInspector.Licensing.Tests/LicenseBuildTests.cs).
