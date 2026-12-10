# Tests — License

Cards that prove the license inventory at build, the hash, the acceptance marker, the gate, the routes to accept, and the license UI.

### TEST-LICENSE-BUILD-INVENTORY

- **Proves:** REQ-LICENSE-BUILD-INVENTORY
- **Class:** happy
- **Layer:** integration
- **Content:** The test runs `dotnet build samples/Sample.Application -c Release` with the network off and reads `obj/Release/net10.0/NetworkInspector.Licenses.json`. It lists `Avalonia` and one of its transitive dependencies with license, holder, and text, `Microsoft.NETCore.App` with holder `.NET Foundation and Contributors`, `JetBrains Mono`, and `Lucide`; no entry is `TUnit` or `CSharpStyleChecker`. Catches a hand-kept list, a missing transitive package, or build-only and test-only packages in the inventory.
- **State:** active · **Status:** ✅

### TEST-LICENSE-BUILD-FAILS

- **Proves:** REQ-LICENSE-BUILD-FAILS
- **Class:** error
- **Layer:** integration
- **Content:** Fixture project `NetworkInspector.Licensing.Tests/Fixtures/MissingFacts` references local package `Ni.Test.NoHolder` 1.0.0, whose `.nuspec` has a license expression but no `copyright` and no `authors`. The build fails with `NILIC001: Ni.Test.NoHolder 1.0.0: holder unknown. State it in licenses.overrides.json.`; after an override for `Ni.Test.NoHolder` 1.0.0 with a holder is added to `licenses.overrides.json`, the build passes and the entry carries that holder. Catches a shipped entry with an unknown fact that passes silently.
- **State:** active · **Status:** ✅

### TEST-LICENSE-BUILD-OVERRIDE-VERSION

- **Proves:** REQ-LICENSE-BUILD-FAILS
- **Class:** boundary
- **Layer:** integration
- **Content:** The override in `licenses.overrides.json` names `Ni.Test.NoHolder` 1.0.0, and the fixture now references `Ni.Test.NoHolder` 1.0.1. The build fails with `NILIC001: Ni.Test.NoHolder 1.0.1: holder unknown.`. Catches an override that carries over to a version nobody checked.
- **State:** active · **Status:** ✅

### TEST-LICENSE-BUILD-FILE-ESCAPE

- **Proves:** REQ-LICENSE-BUILD-FAILS
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** Local package `Ni.Test.Escape` 1.0.0 declares `<license type="file">../../outside.txt</license>`, and `outside.txt` exists with the text `SECRET-OUTSIDE`. The build fails with an error naming `Ni.Test.Escape` 1.0.0 and the license file path, and no file under `obj/` contains `SECRET-OUTSIDE`. Catches a hostile package that reads files outside its folder into the inventory.
- **State:** active · **Status:** ✅

### TEST-LICENSE-PLUGIN-INVENTORY

- **Proves:** REQ-LICENSE-PLUGIN-INVENTORY
- **Class:** happy
- **Layer:** UI
- **Content:** The sample runs with `Sample.Application.Plugin` and a test plugin built with `NiLicenseCollect` `false` in `plugins.paths`, licenses not accepted. The user reads the license list of the license popup and sees, under group Plugins, the sample plugin with its private library dependency and its license; the other plugin shows license `not stated`, and Messages holds one Warning naming it. Catches plugin licenses that need plugin code to be read or a missing inventory that passes unnoticed.
- **Out:** shared assemblies left out (TEST-LICENSE-PLUGIN-SHARED-EXCLUDED)
- **State:** active · **Status:** ✅

### TEST-LICENSE-PLUGIN-SHARED-EXCLUDED

- **Proves:** REQ-LICENSE-PLUGIN-INVENTORY
- **Class:** absence
- **Layer:** integration
- **Content:** The test builds the fixture `Fixtures/PluginWithShared` with `NiLicenseKind` `Plugin`, which references `Fixtures/SharedContract` with `Private=false` and one private package. Its embedded `NetworkInspector.Licenses.json` holds the plugin and the private package, and holds no `SharedContract` entry and no entry of that project's closure. Catches a plugin inventory that repeats or claims the application's shared assemblies.
- **State:** active · **Status:** ✅

### TEST-LICENSE-HASH

- **Proves:** REQ-LICENSE-HASH
- **Class:** happy
- **Layer:** integration
- **Content:** The sample starts with `Sample.Application.Plugin` in folder `<temp>/p1`, language `en`, in browser mode, and the test reads the hash from `license.read`. A second start with the plugin moved to `<temp>/p2`, language `de`, and `--no-ui` reads the same hash; a start with one more plugin, one with one more plugin built without an inventory (`NiLicenseCollect` `false`, shown as license `not stated`), and one with a plugin whose license text differs by one word, each read a hash different from the first. Catches a hash that depends on paths, language, or start mode, or that misses a real license change, including a plugin that states nothing.
- **Out:** order, line ends, and length framing (TEST-LICENSE-HASH-STABLE)
- **State:** active · **Status:** ✅

### TEST-LICENSE-HASH-STABLE

- **Proves:** REQ-LICENSE-HASH
- **Class:** boundary
- **Layer:** unit
- **Content:** `LicenseHash.Compute` gets the same three entries in two orders, and once with texts using CRLF, trailing spaces, and trailing empty lines instead of LF; all give the same 64 lowercase hex characters. Entries whose name and version are (`ab`, `c`) and (`a`, `bc`) give different hashes, and changing `Link` or `RequiredBy` leaves the hash unchanged. Catches a hash that depends on order or line ends, or a concatenation that two different entries share.
- **State:** active · **Status:** ✅

### TEST-LICENSE-MARKER

- **Proves:** REQ-LICENSE-MARKER
- **Class:** happy
- **Layer:** unit
- **Content:** A core composed over settings folder `<temp>/s` accepts; `<temp>/s/licenses/accepted-<hash>.txt` holds exactly `sha256 <hash>` plus one line feed, and a second composition opens with the gate `Accepted`. With the marker emptied the next composition is `Closed` with one Warning; with `licenses` read-only, accept gives `AcceptedThisRunOnly` and one Warning naming the folder, and the next composition is `Closed`. Catches an acceptance that is not remembered, a damaged marker that counts, or a write failure that blocks the run.
- **Out:** other files and older markers (TEST-LICENSE-MARKER-OTHERS); two writers (TEST-LICENSE-MARKER-CONCURRENT)
- **State:** active · **Status:** ✅

### TEST-LICENSE-MARKER-OTHERS

- **Proves:** REQ-LICENSE-MARKER
- **Class:** collection
- **Layer:** unit
- **Content:** `<temp>/s/licenses` holds a valid marker of an older hash, a valid marker of the current hash, and `notes.txt`. The composition opens with the gate `Accepted`; after a further accept every file in the folder has its previous content and time stamp. Catches a cleanup that deletes other markers or foreign files.
- **State:** active · **Status:** ✅

### TEST-LICENSE-MARKER-CONCURRENT

- **Proves:** REQ-LICENSE-MARKER
- **Class:** concurrency
- **Layer:** unit
- **Content:** Two compositions over the same settings folder accept the same hash at the same moment, 50 rounds. Both answers are success, the folder holds one `accepted-<hash>.txt` with exact content, and no `*.tmp` file is left. Catches a torn marker or a failure when the marker already exists.
- **State:** active · **Status:** ✅

### TEST-LICENSE-GATE

- **Proves:** REQ-LICENSE-GATE
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** The sample runs with licenses not accepted. `POST /api/commands/messages.list` answers 403 with code `LicenseNotAccepted`, and `<app> run messages.list --attach` exits 1 with that code; `POST /api/commands/license.read` and `settings.read` of the plugin paths group answer 200. Catches a command or read that runs before acceptance, or a gate that blocks the license reads.
- **Out:** every command of the catalog (TEST-LICENSE-GATE-CATALOG)
- **State:** active · **Status:** ✅

### TEST-LICENSE-GATE-CATALOG

- **Proves:** REQ-LICENSE-GATE
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** With the gate closed, the test runs every registered base command with valid parameters through `CommandPipeline` with origin `rest`. Exactly the commands declared reachable before acceptance run; every other answers `LicenseNotAccepted` and its handler was not called; `ui.navigate` to `messages` is refused and to `licenses` runs. Catches a command that forgot its gate declaration.
- **State:** active · **Status:** ✅

### TEST-LICENSE-ACCEPT-EFFECT

- **Proves:** REQ-LICENSE-ACCEPT-EFFECT
- **Class:** happy
- **Layer:** UI
- **Content:** Two browser windows show the license popup, with `Sample.Application.Plugin` configured. An agent runs `license.accept` over REST with the read hash; both popups close within one second without a reload, the plugin's page appears in the page rail, and Messages holds one Info `Licenses accepted (sha256 …)`. Run with [NotInParallel]. Catches an acceptance that only reaches the accepting client or does not start the plugins.
- **Out:** acceptance by another process (TEST-LICENSE-ACCEPT-OTHER-PROCESS)
- **State:** active · **Status:** ✅

### TEST-LICENSE-ACCEPT-OTHER-PROCESS

- **Proves:** REQ-LICENSE-ACCEPT-EFFECT
- **Class:** concurrency
- **Layer:** unit
- **Content:** Composition A over settings folder `<temp>/s` waits with the gate `Closed`; composition B over the same folder accepts the same hash. A's gate turns `Accepted` without any call on A, raises `Changed` once, loads its plugins, and records one Info `Licenses accepted (sha256 …)`. Catches an installation where a second process stays locked after the user accepted elsewhere.
- **State:** active · **Status:** ✅

### TEST-LICENSE-AGENT-ACCEPT

- **Proves:** REQ-LICENSE-AGENT-ACCEPT
- **Class:** happy
- **Layer:** integration
- **Content:** An agent reads the hash with `license.read` over REST and runs `license.accept` with it: success. A second agent runs MCP `accept_licenses` with the hash read before one plugin was added and gets `InvalidState` naming both hashes. On fresh settings folders `<app> license accept <hash>` exits 0 and a start with `--accept-licenses <hash>` opens with the gate `Accepted` and no popup. Catches an accept route that skips the hash or accepts an outdated set.
- **Out:** an accept without a valid hash (TEST-LICENSE-AGENT-NO-IMPLICIT)
- **State:** active · **Status:** ✅

### TEST-LICENSE-AGENT-NO-IMPLICIT

- **Proves:** REQ-LICENSE-AGENT-ACCEPT
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** With the gate closed, `license.accept` with origin `mcp` runs without `hash`, with 63 hex characters, and with the hash in upper case, and `run_command` of `messages.list` runs with `confirm` true. The three accepts answer `InvalidParameters` naming `hash`, the `messages.list` call answers `LicenseNotAccepted` (the gate is checked before parameters), the gate stays `Closed`, and no marker is written. Catches an implicit or malformed acceptance by an agent.
- **State:** active · **Status:** ✅

### TEST-LICENSE-POPUP

- **Proves:** REQ-LICENSE-POPUP-ACCEPT
- **Class:** happy
- **Layer:** UI
- **Content:** The user starts the sample with licenses not accepted: the popup lies above the shell with Accept as its only button and a list that scrolls to its last entry; Escape, a click outside the popup, and a click on the rail neither close it nor open a page. Accept opens the shell; a second window opened before shows the shell after its next render. The popup's text promises no page before acceptance. Catches a way around the gate and a leftover Decline.
- **State:** active · **Status:** ✅

### TEST-LICENSE-POPUP-SUMMARY

- **Proves:** REQ-LICENSE-POPUP-SUMMARY
- **Class:** happy
- **Layer:** UI
- **Content:** The sample starts with licenses not accepted. The popup's first line names the number of entries and the
    licenses with their counts, `MIT` with the highest count first; the entries show in the same form as on About
    (REQ-LICENSE-LIST). The user reads the holder of `Avalonia` as `license.read`
    names it, opens the entry, reads its text, closes it, and accepts. At 390 × 844 the popup does not scroll sideways and Accept stays
    reachable. Catches a box of unstructured text lines and a popup that differs from About.
- **State:** active · **Status:** ✅

### TEST-LICENSE-POPUP-FILL

- **Proves:** REQ-LICENSE-POPUP-FILL
- **Class:** boundary
- **Layer:** UI
- **Content:** At 390 × 844 and at 320 × 568 the license popup fills the full viewport width and height without outer margin, scrolling down moves the popup header while Accept stays visible in the viewport, and typing `avalonia` into the popup filter narrows the list with its match count. At 1440 × 900 and at 3840 × 2160 the popup fills the window less its narrow margin, displays the aligned multi-column table with headings, and bounds opened license text blocks to reading width without horizontal scroll. Catches a fixed narrow popup column on wide monitors, wasted outer padding on phones, and missing search before acceptance.
- **State:** active · **Status:** ✅

### TEST-LICENSE-PAGE

- **Proves:** REQ-LICENSE-LIST
- **Class:** happy
- **Layer:** UI
- **Content:** Before acceptance the user reads the license popup's list and finds the groups application, components, runtime, assets, and
    plugins; the sample plugin's private library stands under the plugin. The user opens `Avalonia` in place and sees its
    holder as `license.read` names it and the MIT text wrapped to the width. After acceptance About shows the same list.
    Catches a license list that is incomplete, unreadable, or gated.
- **Out:** the compact form (TEST-LICENSE-PAGE-TABLE) and odd values (TEST-LICENSE-PAGE-ODD-VALUES).
- **State:** active · **Status:** ✅

### TEST-LICENSE-PAGE-TABLE

- **Proves:** REQ-LICENSE-LIST
- **Class:** happy
- **Layer:** UI
- **Content:** At 1440 × 900 and at 1920 × 1080 About shows the headings `Name`, `Version`, `License`, `Copyright holder`, and `Link` above the entries, and for each column the left edges of its values are equal over all entries; a long holder is cut with an ellipsis and its tooltip shows it in full; opening `Avalonia` shows its required by and the MIT text wrapped. The popup shows the same table at the same width. Catches a table without headings and columns that size per entry.
- **State:** active · **Status:** ✅

### TEST-LICENSE-LIST-CARD

- **Proves:** REQ-LICENSE-LIST
- **Class:** boundary
- **Layer:** UI
- **Content:** At 390 × 844 and at 320 × 568, in the popup and on About, `Avalonia.Controls.WebView` stands in full as the title of its card, with its version, license, and holder named below it; the heading row takes no visual height; the page does not scroll sideways. Catches names cut on a phone or a table leaking sideways below its minimum width.
- **State:** active · **Status:** ✅

### TEST-LICENSE-CARD-FULL

- **Proves:** REQ-LICENSE-CARD-FULL
- **Class:** boundary
- **Layer:** UI
- **Content:** At 390 × 844 and at 320 × 568, in the popup and on About, every card places its link at the end of the name's line, shows version, license, and copyright holder completely below the name without truncation or ellipsis, keeps each fact line only as high as its wrapped text, and wraps a dotted package name after a dot before breaking inside a word. Catches truncated holders, versions, or licenses on phones, inflated row heights, and mid-word breaks on dotted names.
- **State:** active · **Status:** ✅

### TEST-LICENSE-PAGE-ODD-VALUES

- **Proves:** REQ-LICENSE-LIST
- **Class:** boundary
- **Layer:** UI
- **Content:** A test inventory holds an entry without link and without required-by, one with a 256-character name without
    spaces, one whose version is `0.0.0-alpha.1+build.5`, and one whose license text has hard line breaks every 40
    characters. At 320 × 568 and at 1920 × 1080 the long name stands in full as the card title at 320 × 568 and
    is cut in its column with the complete name in its tooltip at 1920 × 1080; opened, the absent values show `—`, the version shows in full, the long name wraps, and the text
    wraps as paragraphs without ragged short lines; the page never scrolls sideways. Catches a layout that breaks on odd
    or empty values.
- **State:** active · **Status:** ✅

### TEST-LICENSE-COMPONENTS-NARROW

- **Proves:** REQ-LICENSE-LIST
- **Class:** collection
- **Layer:** UI
- **Content:** The user types `avalonia`: the list shows the matching entries in their groups and says how many of all entries
    match; `zzz` shows a sentence that no entry matches and a way to clear; `mit` matches by license as well as by name;
    clearing shows all entries. Catches a filter that hides groups' headings wrongly or ends in an empty box.
- **State:** active · **Status:** ✅

### TEST-LICENSE-COMPONENTS-ADDRESS

- **Proves:** REQ-LICENSE-LIST
- **Class:** happy
- **Layer:** UI
- **Content:** The address `/licenses` and `ui.navigate` with page `licenses` over REST each show About scrolled to the
    components; the rail marks About as the current page and lists no page named Licenses. Catches old links that end on
    an unknown page.
- **State:** active · **Status:** ✅

### TEST-LICENSE-INVENTORY-BROKEN

- **Proves:** REQ-LICENSE-INVENTORY-BROKEN
- **Class:** error
- **Layer:** UI
- **Content:** A test application embeds a `NetworkInspector.Licenses.json` that is cut in the middle of an entry. On start the popup shows the problem, Accept is disabled with the reason as its tooltip, Messages holds one Error naming the problem, and an agent's `license.accept` with the shown hash answers `InvalidState`. Catches an acceptance of an inventory the application cannot read.
- **Out:** a missing resource (TEST-LICENSE-INVENTORY-MISSING)
- **State:** active · **Status:** ✅

### TEST-LICENSE-INVENTORY-MISSING

- **Proves:** REQ-LICENSE-INVENTORY-BROKEN
- **Class:** absence
- **Layer:** unit
- **Content:** A core is composed for an application assembly without the resource `NetworkInspector.Licenses.json`. The gate state is `Broken`, `BrokenReason` names `NetworkInspector.Licenses.json`, one Error is in the hub, and `AcceptAsync` with the shown hash answers `InvalidState` and writes no marker. Catches a missing inventory treated as an empty one that can be accepted.
- **State:** active · **Status:** ✅

### TEST-LICENSE-LIMIT-INVENTORY

- **Proves:** REQ-LICENSE-INVENTORY-BROKEN
- **Class:** boundary
- **Layer:** unit
- **Content:** With `licenses.inventorySize` at 64 KiB, an application inventory of exactly 65,536 bytes reads and the gate is `Closed`, ready to accept. An inventory of 65,537 bytes gives gate `Broken` with the hit sentence naming `licenses.inventorySize`, without reading past the limit; with the limit `off` a 20 MiB inventory reads. Catches an unbounded read of the embedded inventory or an off-by-one at the limit.
- **State:** active · **Status:** ✅
