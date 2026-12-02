# Solution and Build Configuration

Load when `Directory.Build.props`, `Directory.Build.targets`, `Directory.Packages.props`, `GlobalUsings.cs`, `*.csproj`/`*.props`/`*.targets`, NuGet pack/release, or NU1900–NU1904 is in scope (Section 4.7). SSOT for MSBuild properties, CPM, CSharpStyleChecker, InvariantStringHelper, and .NET dependency mechanics.

## File Layout

Repo root: `Directory.Build.props`, `Directory.Packages.props`, `Directory.Build.targets` (when needed), `.editorconfig` (`root = true`). Project root (no namespace): `GlobalUsings.cs`.

## GlobalUsings.cs

Group `global using` directives under comment headers ordered `System.*` → `Microsoft.*` → third-party → internal:
```csharp
// System
global using System;
global using System.Threading;

// Microsoft
global using Microsoft.Extensions.Logging;
```

## Directory.Build.props

| Property | Value |
|----------|-------|
| `TargetFramework` / `TargetFrameworks` | `net10.0` (multi-target includes `net10.0`; source generators: `netstandard2.0`) |
| `LangVersion` / `Nullable` / `ImplicitUsings` | `14` / `enable` / `enable` |
| `TreatWarningsAsErrors` / `EnableNETAnalyzers` / `EnforceCodeStyleInBuild` | `true` / `true` / `true` |
| `AnalysisLevel` / `GenerateDocumentationFile` | `10-recommended` / `true` |
| `NoWarn` / `WarningsNotAsErrors` | Omit globally; user approval + template below only (`WarningsAsErrors`: optional per ID) |
| `Deterministic` / `ContinuousIntegrationBuild` / `DebugType` | `true` / `true` on Release or `CI` / `embedded` or `portable` (consistent) |

Enable `CA2007` (`ConfigureAwait`) in library project `.editorconfig` (enabling is not a suppression):
```ini
# src/MyLibrary/.editorconfig — library code configures every await (tech-csharp.md § Async)
[*.cs]
dotnet_diagnostic.CA2007.severity = error
```

### Raising a diagnostic to error

- Raise diagnostics per ID in root `.editorconfig` under `[*.cs]` (no approval needed).
- ❗ Never raise by group (`dotnet_analyzer_diagnostic.severity`, `category-*.severity`, higher `AnalysisLevel`/`AnalysisMode`) — switches on unchosen rules.
- Raise `IDE0005` (unnecessary using; `/review` still checks `GlobalUsings.cs` gaps & order) and unused-code diagnostics (`IDE0051`, `IDE0052`, `IDE0059`, `IDE0060`) with `dotnet_code_quality_unused_parameters = all` (`CS0168/0169/0219/0414/0649` are already errors under `TreatWarningsAsErrors`):
```ini
dotnet_diagnostic.IDE0005.severity = error
dotnet_diagnostic.IDE0051.severity = error
dotnet_diagnostic.IDE0052.severity = error
dotnet_diagnostic.IDE0059.severity = error
dotnet_diagnostic.IDE0060.severity = error
dotnet_code_quality_unused_parameters = all
```
- Delete unused members, parameters, or variables with their call-site arguments, doc tags, and tests (discard via `out _`, `_ = Call()`; name param `_` only when delegate/interface requires it and document; remove reflection-only fields and register explicitly).
- Approved MSBuild `<NoWarn>` template (one comment per ID: **Id**, **Why**, **Why global**, user approved):
```xml
<!-- Id: CS1591. Why: {why inapplicable}. Why global: {why not method/file/pragma}. User approved. -->
<NoWarn>$(NoWarn);CS1591</NoWarn>
```

### IDE naming (`IDE1006`)

❗ Never use `NoWarn` for `IDE1006` (leaves IDE squiggles) and never drop `_` from `_PascalCase`. Suppress in root `.editorconfig` under `[*.cs]` with global suppression fields:
```ini
# Id: IDE1006. Why: default IDE naming rejects '_' on private members; CSharpStyleChecker requires _PascalCase. Why global: every private member; NoWarn leaves IDE squiggles; pragma per member is not viable. User approved.
dotnet_diagnostic.IDE1006.severity = none
```

### Versioning & Metadata (on-request)

Put one `VersionPrefix` in `Directory.Build.props` for lockstep packages, or per packable `.csproj` (omit from `Directory.Build.props`) for independent release lines. Ask user for `VersionSuffix`, `Company`, `Authors`, `Copyright`, `Description`, `PackageLicenseExpression`, `PackageProjectUrl`, `RepositoryUrl` when publishing.

### Release packages

❗ Enforce one Release pack path (`dotnet pack src/{Project}/{Project}.csproj -c Release` → `artifacts/release/{PackageId}.{version}.nupkg`):
- Never set `GeneratePackageOnBuild` (builds overwrite released `.nupkg`; tools fail `MSB3030` before publish) and never pass `-o` (unchecked second copy).
- Empty `$(OutDir)` on `BeforeBuild` (never `BeforeTargets="Build"`, which runs after compile!) when `_IsPacking=true` (keep `obj/`; `dotnet clean` misses stale files), and empty `$(PublishDir)` before tool publish (SDK globs it).
- Fail Debug pack, `--no-build`, and non-CLI pack (`_IsPacking != true`), and delete any prior `.nupkg` for the same version before packing.
- Inspect `.nupkg` zip contents before pushing (nuget.org versions are immutable). For local restore tests from `artifacts/release/`, pass both `RestoreAdditionalProjectSources` and a private `RestorePackagesPath` so `~/.nuget/packages` cannot serve stale builds.

```xml
<!-- Directory.Build.targets -->
<PropertyGroup Condition="'$(PackageId)' != ''">
  <IsPackable>true</IsPackable>
  <PackageOutputPath>$(MSBuildThisFileDirectory)artifacts\release\</PackageOutputPath>
</PropertyGroup>
<Target Name="CleanToolPublishDir" BeforeTargets="PrepareForPublish" Condition="'$(PackAsTool)' == 'true'">
  <RemoveDir Directories="$(PublishDir)" />
</Target>
<Target Name="CleanOutputBeforePack" BeforeTargets="BeforeBuild" Condition="'$(_IsPacking)' == 'true' and '$(OutDir)' != ''">
  <RemoveDir Directories="$(OutDir)" />
</Target>
<Target Name="RequireReleasePackPath" BeforeTargets="GenerateNuspec" Condition="'$(PackageId)' != ''">
  <Error Condition="'$(Configuration)' != 'Release'" Text="$(PackageId): Release only. Run: dotnet pack $(MSBuildProjectFullPath) -c Release" />
  <Error Condition="'$(NoBuild)' == 'true'" Text="$(PackageId): --no-build would pack old files. Run: dotnet pack $(MSBuildProjectFullPath) -c Release" />
  <Error Condition="'$(_IsPacking)' != 'true'" Text="$(PackageId): pack only through dotnet CLI. Run: dotnet pack $(MSBuildProjectFullPath) -c Release" />
  <Delete Files="$(PackageOutputPath)$(PackageId).$(PackageVersion).nupkg;$(PackageOutputPath)$(PackageId).$(PackageVersion).snupkg" />
</Target>
```

```text
Wrong: dotnet build -c Release && push old .nupkg · dotnet pack --no-build -o out/
Right: dotnet pack src/ExitPointGaps/ExitPointGaps.csproj -c Release → artifacts/release/ExitPointGaps.1.1.2.nupkg
```

## CPM (`Directory.Packages.props`) & `.csproj`

- Enable `ManagePackageVersionsCentrally`, `CentralPackageTransitivePinningEnabled`, and `CentralPackageFloatingVersionsEnabled` = `true`. Declare `<PackageVersion Include="..." Version="..." />` in `Directory.Packages.props` and versionless `<PackageReference Include="..." />` in `.csproj` (without CPM, put `Version` on `PackageReference`).
- In `.csproj`, set only project-specific properties (`OutputType`, `RootNamespace`, `AssemblyName`), relative `ProjectReference`s, and versionless `PackageReference`s; omit duplicates of `Directory.Build.props`.

## CSharpStyleChecker & InvariantStringHelper

- **CSharpStyleChecker `3.*` (`3.1.0`+):** reference in every SDK-style consumer (`netstandard2.0` or `net5.0`+, including generators). Bundles `CSharpStyleChecker.CodeFixes` and `ExitPoints` (no second package, no `PrivateAssets`/`IncludeAssets`; opt out only via `ApplyCSharpStyleChecker=false`). ❗ Build every touched project with the checker enabled and read all checker output for touched files (filtering on guessed lines misses errors). Formatting: [`tech-csharp.md` § Line length and formatting](tech-csharp.md#line-length-and-formatting).
- **InvariantStringHelper `1.*`:** mandatory on every `net6.0`+ SDK-style project that interpolates strings (never `netstandard2.0` analyzers/generators). Add `global using static InvariantStringHelper.InvariantText;` in `GlobalUsings.cs` third-party group.

## Dependencies (.NET mechanics)

Never add `PackageReference`, `PackageVersion`, or `ProjectReference` before Section 4.7 approval; after approval add `PackageVersion` first, then versionless `PackageReference`:
```xml
<!-- Directory.Packages.props --> <PackageVersion Include="TUnit" Version="1.*" />
<!-- Project .csproj -->          <PackageReference Include="TUnit" />
```

## Vulnerable packages

`TreatWarningsAsErrors` turns NuGet Audit NU1901–NU1904 into restore failures. Fix the package, never the warning:
1. Run `dotnet list path/App.slnx package --vulnerable --include-transitive`.
2. Direct package: bump `PackageVersion` to lowest patched version (patched version of an existing dependency needs no new-dependency approval).
3. Transitive package: trace via `dotnet nuget why path/App.slnx {package-id}`; bump parent if patched, else pin via `PackageVersion` only (`CentralPackageTransitivePinningEnabled`) with a comment stating parent, advisory ID, NU code, and version rationale.
4. Verify step 1 outputs empty, then build and test.

- No patch in current major → Decision class (Section 4.16: major upgrade, remove, replace, or last-resort per-advisory suppress deleted once patched).
- ❗ Never silence audit (`NuGetAudit=false`, raised `NuGetAuditLevel`, `NuGetAuditMode=direct`, NU190x in `NoWarn`/`WarningsNotAsErrors`).
- `NU1900` = audit data fetch error: retry per Section 4.14; still failing → blocker (`tech-reporting.md`).
```xml
<!-- Id: GHSA-xxxx-xxxx-xxxx (NU1903). Why: {unreachable}. No patched version as of {version}. User approved. -->
<NuGetAuditSuppress Include="https://github.com/advisories/GHSA-xxxx-xxxx-xxxx" />
```

## Commands & Copyright Header

```bash
dotnet build path/App.slnx -c Release
dotnet test --solution path/App.slnx -c Release --no-build  # full run; scoped: tech-tunit.md
dotnet pack path/Proj/Proj.csproj -c Release                # sole release path (§ Release packages)
```

Exact text from `COPYRIGHT` in native comment: `.cs`/`.razor.cs` `// {copyright}` · `.css`/`.razor.css` `/* {copyright} */` · `.razor` `@* {copyright} *@` · `.md`/`.html` `<!-- {copyright} -->`.
