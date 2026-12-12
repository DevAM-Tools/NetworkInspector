# Tests — Plugin

Cards that prove the generic plugin system: kinds, metadata scan, gate, paths, order, isolation, dependencies, host access, and limits.

### TEST-PLUGIN-KINDS

- **Proves:** REQ-PLUGIN-KINDS
- **Class:** happy
- **Layer:** unit
- **Content:** One `PluginLoader` gets kind `sample` (`PluginKind<ISamplePlugin, SamplePluginBuilder>`) and loads `Sample.Application.Plugin`; another gets `NetworkInspectorPlugins.Kind(registry)` with `IPlugin` and loads `HealthyTestPlugin` of `NetworkInspector.Plugins.Tests.TestPlugins`; both end `Loaded` and configured. The test reads every type, member, and string literal name in `NetworkInspector.Plugins.Abstractions` and `NetworkInspector.Plugins.Loader` and finds no `Sample`, `ISamplePlugin`, `IPlugin`, `IPluginBuilder`, or `NetworkInspector.Plugins.` name. Catches a loader that knows one application's kind.
- **Out:** a faked kind (TEST-PLUGIN-KINDS-FAKE)
- **State:** active · **Status:** ✅

### TEST-PLUGIN-KINDS-FAKE

- **Proves:** REQ-PLUGIN-KINDS
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** A test plugin assembly declares its own interface `Sample.Application.Contract.ISamplePlugin` and an entry type implementing it. The scan with kind `sample` lists it `skipped` naming kind `sample` as missing and never loads the assembly. Catches a kind matched by name only, which lets a plugin claim a kind it does not implement.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-NI-SAME-SYSTEM

- **Proves:** REQ-PLUGIN-NI-SAME-SYSTEM
- **Class:** happy
- **Layer:** integration
- **Content:** With `samples/Sample.Protocol` in the plugin paths, the test runs `ni plugins list` and sees `NetworkInspector.FileSources`, `NetworkInspector.StandardProtocols`, `NetworkInspector.Exporters`, `NetworkInspector.RandomSource`, and the sample protocol plugin, each with a license. It then runs `ni convert` on the sample protocol capture with that plugin configured and compares the output byte for byte with the output of the release before the change. Catches a second, Network Inspector-only load path or a parse change from the move.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-METADATA-ONLY

- **Proves:** REQ-PLUGIN-METADATA-ONLY
- **Class:** happy
- **Layer:** unit
- **Content:** `StaticCtorMarkerPlugin` of `NetworkInspector.Plugins.Tests.TestPlugins` carries `[PluginEntry("test.staticmarker", "Static marker", "…")]`, `[PluginRequiresHost("1.0.0")]`, informational version `1.2.3+abc`, and an embedded inventory; its static constructor writes `static-ctor-ran.txt` next to its assembly. `PluginLoader.Scan` for a host 1.4.0 lists it with name `test.staticmarker`, UI name, description, version `1.2.3`, required host `1.0.0 ≤ host`, kind, and its license, `AppDomain.CurrentDomain.GetAssemblies()` holds no assembly of that file, and `static-ctor-ran.txt` does not exist. Catches a scan that loads the assembly or runs plugin code to read identity or licenses.
- **Out:** a file that is not a .NET assembly — code test of the scan; an oversized resource (TEST-PLUGIN-LIMIT-METADATA)
- **State:** active · **Status:** ✅

### TEST-PLUGIN-METADATA-NO-ENTRY

- **Proves:** REQ-PLUGIN-METADATA-ONLY
- **Class:** absence
- **Layer:** unit
- **Content:** A public class implementing `ISamplePlugin` without `[PluginEntry]` is scanned. Its row is `skipped` with a reason naming the type and the missing `[PluginEntry]`, and the assembly is not loaded. Catches an entry type silently dropped or loaded to guess its identity.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-LIMIT-METADATA

- **Proves:** REQ-PLUGIN-METADATA-ONLY
- **Class:** boundary
- **Layer:** unit
- **Content:** With `plugins.metadataSize` at 64 KiB, a test plugin whose embedded `NetworkInspector.Licenses.json` is exactly 65,536 bytes scans with its licenses. A plugin whose resource is 65,537 bytes is refused before the resource is read whole, its row reason is the hit sentence naming `plugins.metadataSize`, and it is not admitted; with the limit `off` a 5 MiB resource scans. Catches an unbounded read of an untrusted file before acceptance, an off-by-one at the limit, or a silent cut.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-NO-EARLY-CODE

- **Proves:** REQ-PLUGIN-NO-EARLY-CODE
- **Class:** trust-boundary
- **Layer:** UI
- **Content:** `MarkerCtorPlugin` of `samples/Sample.Application.TestPlugins`, whose constructor writes `ctor-ran.txt` next to its assembly and which adds page `marker`, is in `plugins.paths`. Before acceptance `ctor-ran.txt` does not exist and the page rail has no `Marker` page; the user accepts, then `ctor-ran.txt` exists and `Marker` is in the page rail. Catches plugin code that runs before the user accepted its licenses.
- **Out:** plugin files over HTTP (TEST-PLUGIN-NO-EARLY-FILES)
- **State:** active · **Status:** ✅

### TEST-PLUGIN-NO-EARLY-FILES

- **Proves:** REQ-PLUGIN-NO-EARLY-CODE
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** The sample runs with `MarkerCtorPlugin`, which ships a static web asset `marker.js`. Before acceptance an HTTP GET of that asset's path is refused with 403 and `LicenseNotAccepted`; after `license.accept` the same GET returns the file. Catches plugin script served to the browser before acceptance.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-KIND-MATCH

- **Proves:** REQ-PLUGIN-KIND-MATCH
- **Class:** boundary
- **Layer:** unit
- **Content:** The loader of application `Sample Application` defines kind `sample` only. A plugin of kind `other` is listed `skipped: needs plugin kind other, which Sample Application does not define` and its assembly is not loaded; a plugin of kinds `sample` and `other` ends `Loaded` and its `Configure` ran once, for `sample`. Catches a plugin loaded for a kind nobody defines, or configured once per declared kind.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-PATHS

- **Proves:** REQ-PLUGIN-PATHS
- **Class:** happy
- **Layer:** UI
- **Content:** On Settings the user adds two folders, each holding one sample-kind test plugin, one more plugin file named directly, a third plugin in a subfolder of the first folder, and the missing path `<temp>/does-not-exist`, applies, and sees the restart notice. After a restart the Plugins page shows the plugins of both folders and of the file, no row for the plugin in the subfolder, and one `failed` row naming `<temp>/does-not-exist`; entering the relative path `plugins/x` is refused with a sentence naming `plugins/x`. Catches a missing path that stops the scan, a folder searched below its own level, a relative path resolved against the working folder, or a change that silently needs a restart.
- **Out:** a file reached twice (TEST-PLUGIN-PATHS-ONCE); a subfolder not searched, at the scan (TEST-PLUGIN-PATHS-NOT-RECURSIVE); before acceptance (TEST-PLUGIN-PATHS-BEFORE-ACCEPT); empty default — code test
- **State:** active · **Status:** ✅

### TEST-PLUGIN-PATHS-ONCE

- **Proves:** REQ-PLUGIN-PATHS
- **Class:** collection
- **Layer:** unit
- **Content:** `<temp>/a` holds `P.dll` and `Q.dll` directly. `plugins.paths` holds the folder `<temp>/a`, the file `<temp>/a/P.dll` itself, and the folder again with a trailing separator. The scan finds `P.dll` through the folder entries and through the file entry and inspects each of the two files once, giving exactly two rows, `P` and `Q`. Catches duplicate rows or a plugin started twice.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-PATHS-BEFORE-ACCEPT

- **Proves:** REQ-PLUGIN-PATHS
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** With the gate closed, `settings.set` with origin `rest` sets `plugins.paths` and `settings.apply` applies it, both `ok`. `settings.set` of `log.level` is refused with `LicenseNotAccepted`. Catches a plugin path that cannot be fixed before acceptance, or a gate hole for other settings.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-APP-FOLDER

- **Proves:** REQ-PLUGIN-APP-FOLDER
- **Class:** happy
- **Layer:** UI
- **Content:** The sample starts on a fresh settings folder with `plugins.paths` empty. The license popup lists the sample
    plugin and its private dependency before acceptance, and the plugin's constructor has not run. After acceptance the
    Plugins page lists the sample plugin `loaded` with origin `application`, its page is in the rail, and its branch is in
    the app menu. With one more plugin in `plugins.paths`, both load and the setting's plugin shows origin `setting`.
    Catches an application plugin that needs the setting, skips the license gate, or cannot be told apart.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-APP-FOLDER-RULES

- **Proves:** REQ-PLUGIN-APP-FOLDER
- **Class:** error
- **Layer:** integration
- **Content:** A test application ships two plugins in its own plugin folder: one that needs a newer host and one named like
    a plugin also found in `plugins.paths` with a higher version. The first is `skipped` with the host requirement; for
    the second the name rule applies as for any plugin (the higher version wins, the other is `skipped` naming it); a
    file in a subfolder of the application folder is not found. Catches application plugins that bypass the scan rules.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-LOAD-ORDER

- **Proves:** REQ-PLUGIN-LOAD-ORDER
- **Class:** collection
- **Layer:** unit
- **Content:** One built-in plugin plus folder `<temp>/z` with `A.dll` and folder `<temp>/m` with `B.dll` holding entry types `B.Second` and `B.First` are loaded; each writes `start <name>` and `stop <name>` to a shared list. The start lines are built-in, `B.First`, `B.Second`, `A`; the stop lines are the exact reverse. Catches an order taken from file system enumeration or a stop order that is not reversed.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-ISOLATION

- **Proves:** REQ-PLUGIN-ISOLATION
- **Class:** error
- **Layer:** unit
- **Content:** `StaticCtorThrowsPlugin`, `ConfigureThrowsPlugin` (adds a source kind, then throws), `StartThrowsPlugin`, a plugin whose contribution throws at `Commit`, and a plugin that adds a source kind and then calls `Commit` on its own builder inside `Configure` load next to `HealthyTestPlugin`. Each failing plugin is `failed` with a one-line reason holding no newline and no `   at ` (the early committer's reason says that `Commit` is the application's call), none of its contributions exists in the registry, and the healthy plugin is `Loaded` with its contributions published. Catches a half-published plugin, a plugin that publishes itself before the application decided, a stack trace shown to the user, or one failure that takes others down.
- **Out:** a hanging start, stop, or configure (TEST-PLUGIN-LIMIT-START, TEST-PLUGIN-LIMIT-STOP, TEST-PLUGIN-LIMIT-CALL); a throwing or hanging call after start (TEST-PLUGIN-CALLS-GUARDED); settings of a failed plugin kept editable — unclear against all or nothing, raised to the owner
- **State:** active · **Status:** ✅

### TEST-PLUGIN-LIMIT-START

- **Proves:** REQ-PLUGIN-ISOLATION
- **Class:** boundary
- **Layer:** unit
- **Content:** With `plugins.startTimeout` at 1 s, a plugin whose `StartAsync` finishes after 0.5 s ends `Loaded`. `HangingPlugin` hanging in `StartAsync` ends `failed` after about 1 s with the hit sentence naming `plugins.startTimeout`, and the next plugin still starts; with the limit `off` a start of 1.5 s ends `Loaded`. Run with [NotInParallel]. Catches a hung start that blocks the application start.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-LIMIT-STOP

- **Proves:** REQ-PLUGIN-ISOLATION
- **Class:** boundary
- **Layer:** unit
- **Content:** With `plugins.stopTimeout` at 1 s, a plugin whose `StopAsync` finishes after 0.5 s stops without a message. `HangingPlugin` hanging in `StopAsync` is left after about 1 s with one message holding the hit sentence naming `plugins.stopTimeout`, and the plugins before it in reverse order still stop; a blocking synchronous callback registered on `Stopping` does not delay stop past `plugins.stopTimeout`; with the limit `off` a stop of 1.5 s is awaited. Run with [NotInParallel]. Catches an exit that never ends or a synchronous `Stopping` callback blocking the supervisor.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-LIMIT-CALL

- **Proves:** REQ-PLUGIN-ISOLATION
- **Class:** boundary
- **Layer:** unit
- **Content:** With `plugins.callTimeout` at 1 s, a plugin whose `Configure` takes 0.5 s ends `Loaded`. A plugin whose `Configure` blocks forever ends `failed` after about 1 s with the hit sentence naming `plugins.callTimeout` and nothing of it is committed; with the limit `off` a `Configure` of 1.5 s ends `Loaded`. Run with [NotInParallel]. Catches one hung plugin call that blocks the other plugins.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-PRIVATE-DEPS

- **Proves:** REQ-PLUGIN-PRIVATE-DEPS
- **Class:** happy
- **Layer:** unit
- **Content:** Two test plugins ship private library `Test.PrivateLib` in version 1.0.0 and 2.0.0; both load, and each reports the version its own `Test.PrivateLib` returns, while both resolve the application's `NetworkInspector.Plugins.Abstractions` to the shared copy. A plugin built against `NetworkInspector.Plugins.Abstractions` 2.0.0 while the application provides 1.0.0 is `failed` with `built against … 2.0.0, this application provides 1.0.0`, and its constructor marker file does not exist. Catches version collisions between plugins and a newer-contract plugin that fails late with a type load error.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-HOST-ACCESS

- **Proves:** REQ-PLUGIN-HOST-ACCESS
- **Class:** happy
- **Layer:** unit
- **Content:** The sample plugin with UI name `Sample plugin` loads in a composed core. Through its context and builder it reads its setting, emits an Info message, starts a job, and runs `sample.counter.add`; it also gets a data folder below the settings folder and a `Stopping` token that is cancelled on stop. The message source and the job owner are `Sample plugin`, and the counter grew by the added value. Catches a plugin that needs a path around its context or is reported under the wrong name.
- **Out:** reaching the base around the context — compile-time (internal `CoreBuilderAccess` constructor), checked by review
- **State:** active · **Status:** ✅

### TEST-PLUGIN-PAGE

- **Proves:** REQ-PLUGIN-PAGE
- **Class:** happy
- **Layer:** UI
- **Content:** The sample runs with `Sample.Application.Plugin`, `MarkerCtorPlugin`, a plugin of kind `other`, and a missing path. The user opens Plugins and sees one row per found plugin in load order with UI name, name, version, required host, kinds, path, state with reason, license, contribution counts, and load time; an agent reads `plugins.list` over REST and gets the same rows with equal values. Catches a plugin hidden from the list or fields that differ between the page and agents.
- **Out:** the transient states `waiting` and `starting` — code tests of `PluginHost.Rows`
- **State:** active · **Status:** ✅

### TEST-PLUGIN-PAGE-ENTRIES

- **Proves:** REQ-PLUGIN-PAGE-ROWS
- **Class:** happy
- **Layer:** UI
- **Content:** The sample runs with its plugin. At 1920 × 1080 the head shows the pre-scan summary and Plugin paths. The sample
    plugin's entry shows `Sample plugin` and its version over its path, whose tooltip holds the full path, its kinds,
    a stripe and the word `loaded` in the loaded colour, its license, a summary such as `1 page · 4 commands · 1 action`,
    and its load time. Expanding it in place shows its contributions and the fields the entry leaves out (name, required
    host, origin, fault count). Plugin paths opens Settings on the Application tab with the plugin group open and the
    `plugins.paths` row in view. At 390 × 844 the entry is a card of at most three lines and the page does not scroll
    sideways. Catches a twelve-column table, a path without its full text, and a Plugin paths tool that only opens the
    page.
- **State:** retired · **Replaced by:** TEST-PLUGIN-PAGE-ROWS · **Why:** the plugin details moved into the details panel.

### TEST-PLUGIN-PAGE-REASON

- **Proves:** REQ-PLUGIN-PAGE-ROWS
- **Class:** error
- **Layer:** UI
- **Content:** `plugins.paths` holds a test plugin whose start throws `missing setting x` and a `.dll` without a plugin entry
    point. The first shows `failed` in the failure colour and a line of its own that names the failed start and `missing setting x`; the
    second shows `skipped` and why. A reason of 2,000 characters is cut to one line with its full text in the tooltip
    and in the details. Catches a reason glued to the state word or lost.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-PAGE-PLURAL

- **Proves:** REQ-PLUGIN-PAGE-ROWS
- **Class:** boundary
- **Layer:** UI
- **Content:** Test plugins with no contribution, with one page, and with two pages and one command show `no contributions`,
    `1 page`, and `2 pages · 1 command`; with the language German the summary uses the German singular and plural.
    Catches `1 pages`, raw kind ids, and an untranslated summary.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-CONTRIBUTIONS-NAMED

- **Proves:** REQ-PLUGIN-CONTRIBUTIONS-NAMED
- **Class:** happy
- **Layer:** UI
- **Content:** The user opens the details of the sample plugin: under the heading for commands with its count stand
    `sampleplugin.greet` with its one-line description and the other commands; under actions `Say hello to this counter`;
    under menu entries `Say hello`; under pages `Plugin page`; under Welcome content one entry. An agent reads the same
    contributions with the same names and descriptions over REST. Catches contributions shown as counts only and an
    agent list that differs from the page.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-CONTRIBUTIONS-KINDS

- **Proves:** REQ-PLUGIN-CONTRIBUTIONS-NAMED
- **Class:** collection
- **Layer:** integration
- **Content:** A test plugin adds exactly one contribution of every kind (command, page, popup, widget, settings group, status
    field, status item, app menu entry, app menu submenu, action, subject kind, close line, Welcome content, texts) and a second test plugin
    adds two commands. `plugins.list` returns fourteen kinds with count 1 for the first, each with a name and a
    description that is not just the id, and one kind with count 2 for the second. Catches a kind that the base does not
    count, such as menu entries, status items, or Welcome content.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-CONTRIBUTIONS-HOSTILE

- **Proves:** REQ-PLUGIN-CONTRIBUTIONS-NAMED
- **Class:** trust-boundary
- **Layer:** UI
- **Content:** A test plugin declares an action whose description is `<script>alert(1)</script>` followed by 5,000 characters.
    The plugin's details show the description as characters, complete and wrapped, the page does not scroll sideways,
    and no dialog opens. Catches plugin text rendered as markup or without bound.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-PATHS-NOT-RECURSIVE

- **Proves:** REQ-PLUGIN-PATHS
- **Class:** absence
- **Layer:** unit
- **Content:** `Test.Direct` is written to `<temp>/a/plugin-1.0.0.dll`, `Test.Nested` to `<temp>/a/b/plugin-1.0.0.dll`, `Test.Deep` to `<temp>/a/b/c/plugin-1.0.0.dll`, and a directory `<temp>/a/Fake.dll` is created. With the paths `[<temp>/a]` the scan has exactly one plugin row, `Test.Direct`, and inspected one file; with `[<temp>/a, <temp>/a/b]` it has `Test.Direct` and `Test.Nested` but not `Test.Deep`; with the file `<temp>/a/b/c/plugin-1.0.0.dll` named directly it has `Test.Deep`. Catches a folder search that descends into subfolders (a deep tree read at every start, private dependencies inspected as plugins) or a directory taken for a file.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-NAMES-BOUNDARY

- **Proves:** REQ-PLUGIN-NAMES-VALID
- **Class:** boundary
- **Layer:** unit
- **Content:** One folder holds generated plugins, each with one value at its edge. Names of 256 characters (`a.` then `b` repeated) are admitted and of 257 are `skipped` with `invalid [PluginEntry]: the name '…' is not 1–256 characters of dot-separated identifiers`; `Bad Name` and `bad..name` are `skipped` with the same rule. UI names of 100 characters are admitted; 101 characters, empty, and one holding a tab are `skipped` with `the UI name`, the tab written as `\u0009`. Descriptions of 1,000 characters, empty, and `line one\r\nline two` are admitted; 1,001 characters is `skipped` with `the description holds 1001 characters; the most is 1000`; one holding U+0007 is `skipped` with `the control character U+0007`. Two valid plugins with different names but the same UI name and description are both admitted. Catches an off-by-one at a length, a control character let through, a uniqueness rule applied to UI names or descriptions, or a reason that shows the raw control character.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-IDENTITY-HOSTILE

- **Proves:** REQ-PLUGIN-NAMES-VALID, REQ-PLUGIN-METADATA-ONLY
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** With `plugins.metadataSize` at 64 KiB, a generated plugin whose name has 70,000 characters is `failed` with the hit sentence naming `plugins.metadataSize` and its attribute is never decoded. A plugin whose name has 5,000 characters, one whose UI name is `a\nb` followed by an escape character and `[31m`, and one whose `[PluginRequiresHost]` minimum has 10,000 characters are each `skipped`, every reason is shorter than 400 characters and holds no character below U+0020, and the assembly of none of them is loaded. Catches a hostile attribute that is decoded without a bound, a reason that repeats a stranger's text whole or forges a log line, or an assembly loaded to read its identity.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-NAMES-VALID

- **Proves:** REQ-PLUGIN-NAMES-VALID
- **Class:** error
- **Layer:** unit
- **Content:** Generated plugins `Bad Name`, one with a UI name holding a tab, and one with a 1,001-character description are scanned and loaded together with the valid plugins `Test.Same.A` and `Test.Same.B`, which share the UI name `Same UI name` and one description. The three broken plugins are each `Skipped` with the rule they break and are not loaded; `Test.Same.A` and `Test.Same.B` are both `Loaded` with their contributions. Catches an invalid identity that loads, or a UI name or description treated as a key.
- **Out:** the edges of each rule (TEST-PLUGIN-NAMES-BOUNDARY); hostile values (TEST-PLUGIN-IDENTITY-HOSTILE)
- **State:** active · **Status:** ✅

### TEST-PLUGIN-HOST-VERSION

- **Proves:** REQ-PLUGIN-HOST-VERSION
- **Class:** error
- **Layer:** unit
- **Content:** A loader for application `Sample Application` 1.4.0 scans a generated plugin with `[PluginRequiresHost("2.0.0")]` and one with the informational version `1.0`, and direct `SemanticVersion` construction is tested at and above the 256-character canonical limit. The first is `Skipped: needs Sample Application 2.0.0 or newer, this is 1.4.0` and its row shows the requirement `2.0.0 ≤ host`; the second is `Skipped: version '1.0' is not a semantic version`; after `LoadAsync` both stay `Skipped` and neither assembly is in `AppDomain.CurrentDomain.GetAssemblies()`; and constructing a `SemanticVersion` whose canonical text exceeds 256 characters throws `ArgumentException`. Catches a plugin loaded for a host it cannot run on, a version compared as text, or a constructed version that parsing refuses.
- **Out:** the edges of the requirement (TEST-PLUGIN-HOST-VERSION-BOUNDS); no requirement (TEST-PLUGIN-HOST-VERSION-ABSENT)
- **State:** active · **Status:** ✅

### TEST-PLUGIN-HOST-VERSION-BOUNDS

- **Proves:** REQ-PLUGIN-HOST-VERSION
- **Class:** boundary
- **Layer:** unit
- **Content:** With host 2.0.0 a plugin needing at least 2.0.0 is admitted and one needing 2.0.1 is `skipped`; one with `MaximumExclusive` 2.0.0 is `skipped` with `older than 2.0.0, this is 2.0.0` and one with 2.0.1 is admitted; a range from 2.0.0 up to 3.0.0 shows `2.0.0 ≤ host < 3.0.0`. With host `2.0.0-beta.1` a plugin needing 2.0.0 is `skipped` (a pre-release host ranks below its release) and one needing `2.0.0-alpha` is admitted. A minimum of `2`, and a maximum that is not above its minimum, are `skipped` naming the value. Catches an off-by-one at either bound, an inclusive maximum, or a special rule for pre-release hosts.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-HOST-VERSION-ABSENT

- **Proves:** REQ-PLUGIN-HOST-VERSION
- **Class:** absence
- **Layer:** unit
- **Content:** A generated plugin without `[PluginRequiresHost]` is scanned for hosts 0.0.1 and 99.0.0; both times it is admitted and its requirement text is empty. Catches a missing attribute read as "needs the newest host" or as a failure.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-NAME-UNIQUE

- **Proves:** REQ-PLUGIN-NAME-UNIQUE
- **Class:** happy
- **Layer:** unit
- **Content:** Application `Sample Application` 2.5.0 scans a folder holding `Test.Healthy` in versions 1.2.0, 1.10.0, 2.0.0, and 2.1.0, the last with `[PluginRequiresHost("3.0.0")]`, and a file that carries the name of the built-in `Test.Selection.BuiltIn` (`SelectionBuiltInPlugin`) in version 9.0.0. After `LoadAsync` 2.0.0 is `Loaded`; 1.2.0 and 1.10.0 are `Skipped` with `superseded by Test.Healthy 2.0.0 at ` and the path of 2.0.0; 2.1.0 is `Skipped: needs Sample Application 3.0.0 or newer, this is 2.5.0`; the file named like the built-in is `Skipped: a built-in plugin has this name` and the built-in is `Loaded`. Catches two plugins of one name loading, a version chosen by file order or by text, or a host-incompatible newest version hiding a working one.
- **Out:** the order rules at their edges (TEST-PLUGIN-NAME-UNIQUE-ORDER); the counts (TEST-PLUGIN-NAME-UNIQUE-COUNT); built-in against a newer file (TEST-PLUGIN-NAME-UNIQUE-BUILTIN)
- **State:** active · **Status:** ✅

### TEST-PLUGIN-NAME-UNIQUE-ORDER

- **Proves:** REQ-PLUGIN-NAME-UNIQUE
- **Class:** boundary
- **Layer:** unit
- **Content:** Four names, each with its own files in one folder. `Test.Order.Num` 1.9.0 and 1.10.0: 1.10.0 wins (numeric, not text, order). `Test.Order.Pre` 1.0.0-rc.1 and 1.0.0: 1.0.0 wins. `Test.Order.PreNum` 2.0.0-beta.2 and 2.0.0-beta.11: beta.11 wins. `Test.Order.Tie` 3.0.0 in `a.dll` and 3.0.0+other in `b.dll`: `a.dll` wins and `b.dll` is `Skipped: the same version was found first at ` and the path of `a.dll`. Every loser names its winner. Catches a lexical comparison, a pre-release ranked above its release, build metadata that breaks a tie, or an unstable pick between equal versions.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-NAME-UNIQUE-COUNT

- **Proves:** REQ-PLUGIN-NAME-UNIQUE
- **Class:** collection
- **Layer:** unit
- **Content:** One scan holds the name `Test.Count.One` once, `Test.Count.Two` twice (1.0.0 and 1.1.0), `Test.Count.Five` five times (1.0.0 to 1.4.0 in shuffled file order), and `Test.Case` and `test.case` (1.0.0 and 2.0.0); a name with no file has no row. Exactly one row per name is `Waiting`, the highest version of each; the four losers of `Five`, the one of `Two`, and the 1.0.0 of the case pair are `Skipped` naming their winner; rows stay in load order; `PluginScan.Admitted` holds four plugins; the winner and a loser carry different license inventories and `AdmittedLicenses()` holds only the winners' entries. Catches an off-by-one with zero, one, two, or many candidates, a case-sensitive name key, or a superseded plugin's license counted as admitted.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-NAME-UNIQUE-BUILTIN

- **Proves:** REQ-PLUGIN-NAME-UNIQUE
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** A folder holds files named `Test.Selection.BuiltIn` and `TEST.SELECTION.BUILTIN` in version 99.0.0 and a built-in `SelectionBuiltInPlugin` of that name in the version of the test assembly. After the load the built-in is `Loaded` and its instance is the one the loader created from the built-in type; both files are `Skipped: a built-in plugin has this name`, their assemblies are not in `AppDomain.CurrentDomain.GetAssemblies()`, and none of their contributions is published. Catches a file in a plugin folder that replaces a plugin the application ships, by a higher version or by another letter case.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-CALLS-GUARDED

- **Proves:** REQ-PLUGIN-CALLS-GUARDED
- **Class:** error
- **Layer:** unit
- **Content:** A `PluginGuard` has the call limit at 1 s and `plugins.abandonedCalls` at 2. For plugin `Test.Guarded` a callback that throws gives a failed result with its reason and one report naming `Test.Guarded`; a callback that waits on a gate gives `TimedOut` after about 1 s, and the next callback of the plugin returns at once; a second hung callback is `TimedOut` too (two abandoned); the third call is `Refused` at once with a reason naming `plugins.abandonedCalls` and `Test.Guarded`, and `PluginFaulted` was raised once for the plugin; the callbacks of `Test.Bystander` succeed throughout. Releasing the gate returns the abandoned count to 0. Catches a plugin callback that throws into the application, blocks a caller for good, or keeps taking calls after it hung twice.
- **Out:** the command queue, status item, and page wiring in the base core and the sample's guarded-calls plugins — proved where those are built; reporting once per key (TEST-PLUGIN-CALLS-GUARDED-ONCE); the counter under concurrency (TEST-PLUGIN-CALLS-COUNTER)
- **State:** active · **Status:** ✅

### TEST-PLUGIN-CALLS-GUARDED-ONCE

- **Proves:** REQ-PLUGIN-CALLS-GUARDED
- **Class:** error
- **Layer:** unit
- **Content:** `TryCall` of a callback that throws three times for `Test.Guarded` and contributor `status item` calls `report` once and `FaultCount` is 3; contributor `menu entry` of the same plugin reports once more; contributor `status item` of plugin `Test.Other` reports once; plugin name `TEST.GUARDED` counts with `Test.Guarded`. A callback that throws `OutOfMemoryException` propagates out of `TryCall` and no report is made. `TryCall<T>` returns `false` with the default value when the callback throws and `true` with its value when it returns. Blank names and null delegates throw `ArgumentException` or `ArgumentNullException`. Catches an Error line per refresh from a status item that always throws, an out-of-memory condition swallowed, or a value used after a failed call.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-CALLS-COUNTER

- **Proves:** REQ-PLUGIN-CALLS-GUARDED
- **Class:** concurrency
- **Layer:** unit
- **Content:** With `plugins.abandonedCalls` at 1,000, 64 threads start one hanging call each for `Test.Guarded` (call limit 1 s); when all are `TimedOut` the abandoned count is exactly 64. After the gate is released the count reaches 0 within 5 s and is never negative. With the limit at 8, 64 concurrent hanging calls give at least 8 and fewer than 65 `TimedOut`, the rest `Refused`, `PluginFaulted` is raised exactly once, and the count again ends at 0. Catches a lost increment or decrement, a counter that drifts, or a fault event raised more than once.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-LIMIT-ABANDONED

- **Proves:** REQ-PLUGIN-CALLS-GUARDED
- **Class:** boundary
- **Layer:** unit
- **Content:** With `plugins.abandonedCalls` at 2 and the call limit at 1 s, two hanging calls are accepted and `TimedOut`; the third is `Refused` with the hit sentence naming `plugins.abandonedCalls` and `Limit: 2`; after one abandoned call ends the count is 1 and a new call is accepted. With the limit `off` six hanging calls are all accepted and none is refused. The default is 8 and the range 1 to 1,000: 0 and 1,001 are refused by the settings. Run with [NotInParallel]. Catches an off-by-one at the limit, a refusal without the key in the sentence, or an off limit that still refuses.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-PAGE-ROWS

- **Proves:** REQ-PLUGIN-PAGE-ROWS
- **Class:** happy
- **Layer:** UI
- **Content:** The user selects the sample plugin on Plugins and opens its details. One group per contribution kind shows, each set apart from the next and headed by its kind and count (`Commands · 4`); a command shows its name and, below it, its description of 300 characters complete on several lines; closing the group Commands leaves the other groups open; the remaining fields follow the groups. The entry itself shows name and version over its path, `loaded`, and `1 page` in its summary; a failing test plugin shows `failed` with its reason on a line of its own; Plugin paths opens Settings with the `plugins.paths` row in view. Catches contributions as one unbroken run of lines and a description that is cut with no way to read it.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-PAGE-MANY

- **Proves:** REQ-PLUGIN-PAGE-ROWS
- **Class:** collection
- **Layer:** UI
- **Content:** A test plugin adds 500 commands, one of them with a name of 128 characters without a space (the longest command name), and 50 settings. Its details open within one second at 1280 px and at 390 px, the groups Commands and Settings read `500` and `50`, the panel scrolls up and down only, the long name wraps, and closing Commands brings Settings into view without a scroll through 500 lines. Catches details that freeze or bury the later groups under a long one.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-ENABLE

- **Proves:** REQ-PLUGIN-ENABLE
- **Class:** happy
- **Layer:** UI
- **Content:** The sample turns plugins on with `EnablePlugins`, defines kind `sample`, and adds its application plugin folder. On a fresh settings folder the Plugins page appears in the rail, Settings shows the Plugins group with `plugins.paths` and the five plugin limits, About lists the Plugins row, `plugins.list` and `app.status` (`plugins.settled`) answer, and after license acceptance the sample plugin loads with its page and app-menu branch. Catches a switch that drops a plugin part when turned on.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-ENABLE-REQUIRED

- **Proves:** REQ-PLUGIN-ENABLE
- **Class:** absence
- **Layer:** unit
- **Content:** The test walks the public members of `CoreBuilder` and `BaseApplicationBuilder` and every public type they return recursively inside `NetworkInspector.*`. No public method named `AddKind`, `AddBuiltIn`, `AddApplicationFolder`, or `AddPluginKind`, and no public property of type `CorePluginSetup` or `PluginSetup` exists outside `CorePluginSetup` and `PluginSetup`. Catches a plugin declaration path left reachable without calling `EnablePlugins`.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-ENABLE-NO-KIND

- **Proves:** REQ-PLUGIN-ENABLE
- **Class:** error
- **Layer:** unit
- **Content:** Calling `EnablePlugins()` twice on a `CoreBuilder` or `BaseApplicationBuilder` returns the same setup; calling `EnablePlugins()` on both builders in either order wraps the same `CorePluginSetup`; calling `EnablePlugins()` after build throws `InvalidOperationException`. Building a `CoreBuilder` with `EnablePlugins()` and no `AddKind` returns exit code 1 with the sentence naming `EnablePlugins` and `AddKind` without creating files in the settings folder; building a `BaseApplicationBuilder` with `EnablePlugins()` and no `AddKind` throws `InvalidOperationException` with the same sentence. Catches an opt-in without kinds that silently runs an empty plugin host.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-OFF-SET

- **Proves:** REQ-PLUGIN-OFF
- **Class:** error
- **Layer:** integration
- **Content:** Starting the minimal application with `--set plugins.paths=[]` exits with code 2 naming `plugins.paths` as unknown. Against a running minimal application, `settings.set` for `plugins.paths` over REST is refused with `InvalidParameters` naming `plugins.paths` as unknown. Catches a plugin setting registered while plugins are off.
- **State:** active · **Status:** ✅

### TEST-PLUGIN-OFF-SURFACES

- **Proves:** REQ-PLUGIN-OFF
- **Class:** absence
- **Layer:** UI
- **Content:** A temporary settings folder contains a stored `application/plugins.json` pointing at `MarkerCtorPlugin`. The minimal application starts on that folder, accepts licenses, and is inspected across every surface: the marker file does not exist and no `plugin-scan-cache` folder was created; the page rail has no `plugins` entry; Settings has no Plugins group or plugin limits; About has no Plugins row; `plugins.list` is unknown; `app.status` omits `plugins.settled`; `GET /_plugins/test.marker/marker.js` returns 404; `application/plugins.json` is byte-for-byte unchanged even after changing and applying another application setting. Catches any plugin surface, file read, or setting overwrite while plugins are off.
- **State:** active · **Status:** ✅


### TEST-PLUGIN-NETWORK-PATHS

- **Proves:** REQ-PLUGIN-NETWORK-PATHS
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** On Windows with `access.networkPaths` off, a configured network plugin path and a discovered network `.dll` link record `Failed` rows naming `access.networkPaths` while healthy local plugins still load and zero disk calls touch refused paths on the recording seam; the application's own plugin folder stays exempt; a cache-only network entry stays unopened and produces no row. Catches plugin scanning contacting network shares at startup.
- **State:** active · **Status:** ✅
