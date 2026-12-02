<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Custom instructions

## Trust-boundary limits

The mechanism is the packages `NetworkInspector.Limits` (declaration, value, live holder, unit parts, hit sentence, duplicate
check) and `NetworkInspector.Settings` (a limit as a setting). The rules below are the policies of NetworkInspector with their
values; the reasons and the rejected options are in [`docs/decisions/limits-policy.md`](docs/decisions/limits-policy.md).

- Declare every limit at a trust boundary as one `LimitDefinition` in the catalog class of its project
  (`CoreLimits`, `SourcesLimits`, …). Do not declare a limit as a bare `const`, `long` option, or settings attribute.
- Make every limit secure by default: active, finite, and generous for the reference machine of 8 logical processors and 16 GB
  of memory. A default is one fixed number chosen for that machine; whoever needs more changes the setting. Size per-item limits
  at least 4× the largest item of ordinary work, and table sizes and durations at least 10×.
- Never derive a default from the memory or the processors of the machine. Check each catalog in one test with
  `LimitCatalog.Check(All)` (duplicate keys).
- Give every limit a hard range and allow `off`, for every limit, including the protection of the stack: keep `allowOff` of the
  `LimitDefinition` at its default `true`. Fill all seven texts of `LimitTexts`: title, description, reason, benefit, smaller
  values with an example, larger values with an example, off effect.
- Pick the unit from `LimitUnits` (`Count`, `Bytes`, `Duration`). When none fits, compose a `TableUnit` from a `UnitWordSet` once,
  next to the limits that use it; never write a unit into a text or a key by hand.
- Name a limit `group.lowerCamelName` without a unit word; the unit belongs to the value (`maxEntrySize`, not `maxEntryBytes`).
- Expose every limit to the user: `RegisterLimit` in the settings, `RegisterLimitOption` for source and format options,
  `[LimitSetting]` for protocol fields. The user changes it with the settings file, `ni settings set`, and `--set`. Every
  front end may change every limit; the definition makes no distinction by origin.
- Read a limit in a loop through its live holder (`Limit.Ceiling`, from `manager.GetLiveLimit(key)`), once per decision.
- Report every hit with the `HitMessage` extension of `CoreLimitPolicy`, which adds the `ni` change hint to
  `LimitMessages.HitMessage`. Never truncate, drop, or clamp data silently.
- Keep a bound as a constant only when it is a format fact, internal tuning, or a display rule. Write that reason as a
  comment at the constant.
- Add the limit to its catalog `All`; the limits reference `docs/limits.md` is generated from the catalogs and lists it once it
  exists. Until then the catalog is the register. Add the tests at the limit, one above, `off`, and the default.
- Test projects use constants; they need no limits.

## Packing

- ❗ Produce packages only with `dotnet pack` (project or solution). A build never packs: do not set `GeneratePackageOnBuild`, because `dotnet pack` would then skip its own build and package stale binaries from `bin/<Configuration>`.
- ❗ Never use `dotnet pack --no-build`; a target in `Directory.Build.targets` rejects it (`NIPACK001`).
- Keep the clean-before-pack rules in `Directory.Build.targets` (pack of one project: its bin and obj of the configuration, its own package) and `Directory.Solution.targets` (solution pack: bin and obj of every non-test project once before anything builds, because the SDK builds every project before it packs any; and the package folder of the current version).
- Hook a step that must run before the package is written through the SDK property `BeforePack`. A `BeforeTargets="Pack"` hook runs after the package was written, because MSBuild runs `DependsOnTargets` first.
- Never write `--` inside an XML comment in a props or targets file; MSBuild rejects the file.

## Invariant text

- Write every interpolated string that formats a number, a GUID, or another culture-dependent value as `Invariant($"…")` from `InvariantStringHelper` (`using static`). The package is a reference of every .NET 6+ project through `Directory.Build.targets`.
- In a project that sets ReferenceInvariantStringHelper to false (NetworkInspector.Limits, NetworkInspector.Jobs, NetworkInspector.Licensing, NetworkInspector.Licensing.Build) use string.Create(CultureInfo.InvariantCulture, $"…"): those packages list no formatting dependency.

## Test runs

The default run is `dotnet test --solution NetworkInspector.slnx -c Release`. The mechanism (priority, free processors,
module slots, run guard) lives in [`NetworkInspector.Testing.TestRun/`](NetworkInspector.Testing.TestRun/); the reasons are in
[`docs/decisions/test-run-isolation.md`](docs/decisions/test-run-isolation.md); the commands are in the
[README](README.md#build-from-source).

- ❗ Build every test of the default run so the machine stays usable and the run can repeat any number of times while the
  person works. The test does not show a window, take the focus, change the clipboard, play a sound, build or restore a
  project, start a browser with a window, read or set an environment variable, change a machine setting, open a host
  network capture interface, or leave a file
  outside the build output and `artifacts/` after the run. The run guard fails a test that shows a window, takes the foreground, changes the
  clipboard, starts a build, or raises the priority. The other rules have no guard: check them in review.
- Build a new test without a window first: in the test process, on the headless Avalonia platform
  (`NetworkInspector.BaseApp.Desktop.Tests`), or in headless Edge (`NetworkInspector.BaseApp.UiTest`).
- Pass a test setting as a test parameter (`--test-parameter name=value`, read with `TestParameters.TryGet`), never as an
  environment variable.
- Create temporary folders in tests only with `TestRunTemp.CreateFolder(prefix)`, and use `TestRunTemp.Root` where a test
  needs the temporary folder; never `Directory.CreateTempSubdirectory`, `Path.GetTempPath()`, or `Path.GetTempFileName()`
  (`TestCodeHygieneTests` fails on them).
- Start every application process of a test with `CreateNoWindow = true`, `UseShellExecute = false`, its own `--settings-path`,
  and `--no-browser` for a start.
- ❗ Put a test that cannot follow the default-run rule into a gate tier: `[Explicit]`, `[Property("Gate", "release")]`, a
  `<remarks>` that names what disturbs, and a row in the trigger table below. Never weaken the default-run rule to keep such a
  test in the default run.

| Tier | What it does to the machine | Who starts it |
|------|-----------------------------|---------------|
| Default run | Nothing the person notices | The agent, at every `Verify` |
| Build gate | `dotnet build`, `restore`, or a project created from packed packages: takes processors and memory for minutes, no window | The agent, on demand, without asking |
| Window gate | A real desktop window with WebView2 takes the screen and the focus | ❗ Only after the person says go in that moment; ask in chat first |

- ❗ When a change touches a trigger path, run the gated classes of that row on demand before ✅, one class at a time:
  `dotnet test --project <test project> -c Release --treenode-filter "/*/*/<Class>/*"`. Do not wait for the release for
  this run. A window gate the person has not cleared yet goes under **Needs you** in the run report, with the command.
- Run every gated class at the release: `--treenode-filter "/**[Gate=release]"` (README § Build From Source).
- Pass the test options (`--treenode-filter`, `--report-trx`, `--results-directory`, `--test-parameter`) straight after
  `dotnet test --project … -c Release`, without a `--` before them; this overrides the command forms of `tech-tunit.md` and
  `tech-playwright.md`. With `--`, `dotnet test --project NetworkInspector.BaseApp.UiTest/…` stops before the run with
  `Specifying a directory for 'dotnet test' should be via '--project' or '--solution'` (German SDK: `Die Angabe eines
  Verzeichnisses …`).

| Change touches | Run | Tier |
|----------------|-----|------|
| `NetworkInspector.BaseApp.Desktop/**`, `samples/Sample.Application/app.manifest`, the Avalonia or WebView2 version in `Directory.Packages.props` | `RealWebViewTests`, `StateLocationDesktopTests` (`NetworkInspector.BaseApp.UiTest`) | Window |
| `NetworkInspector.Licensing/**`, `NetworkInspector.Licensing.Build/**`, `NetworkInspector.Licensing.Tests/Fixtures/**` | `LicenseBuildTests`, `SampleInventoryTests` (`NetworkInspector.Licensing.Tests`) | Build |
| `NetworkInspector.BaseApp.Core/Texts/**`, `NetworkInspector.BaseApp.Core.Tests/Fixtures/TypedTexts/**` | `TypedTextsBuildTests` (`NetworkInspector.BaseApp.Core.Tests`) | Build |
| `docs/plugins/guide.md` § 14, `samples/Sample.Application.Plugin/**`, `samples/Sample.Application.Plugin.Greeting/**` | `PluginGuideTests` (`NetworkInspector.BaseApp.Tests`) | Build |
| `NetworkInspector.BaseApp/README.md` § Quickstart, `Directory.Build.targets`, `Directory.Solution.targets`, `Directory.Packages.props`, the `.csproj` of a packed base project | `PackagesGateTests` (`NetworkInspector.BaseApp.UiTest`), after `dotnet pack NetworkInspector.slnx -c Release` | Build |

## Line length

- The line length of this project is 160 characters, not the 130 of the workflow kit. `build_property.csc_max_line_length` in
  `.editorconfig` sets it and CSC001 enforces it. Wrap a line at 160; do not shorten the existing ones to 130.

## Host network privacy

The host machine's network (including `localhost` / loopback traffic and real host adapter lists) is private. Anyone who builds
or runs `dotnet test` must be able to do so without capturing, persisting, logging, or exposing live host network data. Sync:
[`TestCodeHygieneTests.cs`](NetworkInspector.BaseApp.Tests/TestRun/TestCodeHygieneTests.cs) · [`README.md`](README.md#build-from-source) ·
[`docs/domain/live-capture.md`](docs/domain/live-capture.md).

- ❗ Never capture, record, persist, log, or expose real host network traffic or `localhost` (`127.0.0.1` / `::1`) packets
  during `dotnet build`, `dotnet pack`, `dotnet test` (default or explicit), or any AI agent session.
- ❗ Never open a real OS capture interface (`Npcap` / `libpcap`) from any test project or agent command, and never add
  `[Explicit]` or release-gate tests that capture real host or loopback network traffic. Every live-capture test runs strictly
  in-memory against deterministic `IPcapNative` and `IOsNetworkInterfaceProvider` test doubles (`TryOpenCore`,
  `TryListInterfacesCore`, `CliIo.InterfaceProbe`); never call `LiveSource.TryOpen`, `LiveSource.TryListInterfaces`,
  `LiveSource.IsAvailable`, or `LibPcapNative.Instance` from test projects
  (`TestCodeHygieneTests.TestCodeNeverCapturesRealHostNetworkTraffic` enforces this across all test projects).
- ❗ Keep all captured traffic strictly local in production code too: never import packet-injection APIs (`pcap_sendpacket`,
  `pcap_inject`) or outbound network/telemetry clients (`System.Net.Http`, sockets) in `NetworkInspector.Sources.Live`.
- ❗ Never include real host adapter metadata, MAC/IP addresses, or captured live packet bytes in test outputs, log files,
  artifacts, or prompts/transcripts shared with agents.
