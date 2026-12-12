<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# NetworkInspector.Licensing.Build

Build-time license inventory for .NET applications and plugins. At every build whose inputs changed, the package determines
license, holder, and text (including companion `NOTICE*`, `THIRD-PARTY*`, and `PATENTS*` files) of every shipped package,
project, framework, and declared asset offline from the restore output, embeds them as the resource
`NetworkInspector.Licenses.json` (read it with `LicenseInventory.TryReadEmbedded` of `NetworkInspector.Licensing`), and
emits a companion `THIRD-PARTY-NOTICES.txt` next to the build and publish output (disable with
`<NiLicenseEmitNotices>false</NiLicenseEmitNotices>`). A fact that cannot be determined fails the build.

## Install

```xml
<PackageReference Include="NetworkInspector.Licensing.Build" Version="0.22.0" />
```

The package is a development dependency (`PrivateAssets="all"` is automatic): it never appears in your own inventory and
never flows to your consumers. Your project is an entry of its own inventory, so state its facts:

```xml
<PropertyGroup>
  <Authors>Example</Authors>
  <PackageLicenseExpression>MIT</PackageLicenseExpression>
  <Copyright>Copyright (c) 2026 Example</Copyright>
</PropertyGroup>
```

<!-- Sync: NetworkInspector.Licensing.Tests/Fixtures/Directory.Build.props (the facts every fixture states) and LicensedApp/LicensedApp.csproj (built by LicenseBuildTests). -->

## Kinds

`NiLicenseKind` is `Application` for an executable, `Component` for a library, or `Plugin`. An application gets one `runtime`
entry per shared framework (`Microsoft.NETCore.App`, `Microsoft.AspNetCore.App`); its version is the framework band of the
target framework (`10.0`), never a patch version, so a rebuild on another machine keeps the license hash. A plugin's
dependencies have the kind `pluginDependency`.

## Plugins

A `ProjectReference` with `Private="false"` is provided by the host at run time: the application's inventory covers it, so the
plugin's inventory leaves it and its closure out. Do not ship those files with the plugin; copies in the plugin folder are
ignored by the loader.

## What counts as shipped

The collector walks direct package and project references and their dependencies breadth-first. Private runtime packages count in the project that consumes them. A package that ships no file (`runtime`, `native`, `runtimeTargets`, `resource`, or `contentFiles`, excluding `_._` placeholders and design-only `contentFiles` entries with `buildAction: None` and `copyToOutput: false`), such as an analyzer or a build-only package, is not listed, but its dependencies are.

## Assets

Files that are no package, such as a font, are declared with their facts:

```xml
<ItemGroup>
  <NiLicenseAsset Include="assets/font-license.txt" Name="Some Font" Version="2.0" License="OFL-1.1" Holder="Copyright (c) Font Author" />
</ItemGroup>
```

The collector follows shipped project references transitively. A library declares its bundled font once. The host lists assets of host-provided libraries, and plugins omit those assets.

## Overrides

When a package does not state a fact, state it in `licenses.overrides.json` next to the project (or set
`NiLicenseOverridesFile`). An override holds for its exact version only; a new version must be checked again.

```json
{ "formatVersion": 1, "overrides": [ { "name": "Some.Package", "version": "1.2.3",
  "license": "MIT", "holder": "Some Author", "textFile": "licenses/Some.Package.txt", "link": null } ] }
```

`textFile` is relative to the override file and must lie in a `licenses/` folder next to it (a changed text there rebuilds the
inventory; a text elsewhere fails the build with NILIC003). A fact that is `null` keeps what the package states.

Microsoft.NETCore.App and Microsoft.AspNetCore.App use their framework band and bundled attribution. Other frameworks need
a version-specific override matching the resolved targeting pack.

## Errors

| Code | Meaning | Fix |
|------|---------|-----|
| NILIC001 | `{name} {version}: {license, holder, or text} unknown` | State the fact in `licenses.overrides.json` (for your own project: set `PackageLicenseExpression` or `Copyright`) |
| NILIC002 | A package's license file path leaves the package folder; nothing is read | Report the package; state its text with an override |
| NILIC003 | An input cannot be read (assets file, facts files, overrides, a text above 16 MiB, an inventory above 16 MiB) | Restore again, or fix the named file |
| NILIC004 | A declared asset misses a fact or its text file | Complete the `NiLicenseAsset` item |
| NILIC005 | The license tool was not found | Restore the package again |

A failed run deletes the old inventory, so a stale one is never embedded.

## Turn off

`<NiLicenseCollect>false</NiLicenseCollect>` turns the collection off (test projects have it off already).

## Build and test

```text
dotnet build NetworkInspector.Licensing.Build/NetworkInspector.Licensing.Build.csproj -c Release
dotnet test --project NetworkInspector.Licensing.Tests/NetworkInspector.Licensing.Tests.csproj -c Release
dotnet pack NetworkInspector.Licensing.Build/NetworkInspector.Licensing.Build.csproj -c Release
```

## Documentation

[Architecture: Licensing.Build](../docs/architecture.md#licensingbuild) · [Decision: license build tool](../docs/decisions/license-build-tool.md) ·
[Bundled assets](../docs/decisions/bundled-assets.md)

## License

MIT. See the license in the repository root. The standard license texts under `texts/` are the texts of their licenses from
the SPDX license list data.
