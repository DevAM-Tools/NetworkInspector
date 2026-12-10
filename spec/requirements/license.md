# License

Before an application does anything else, the user accepts the licenses of everything it ships and of the configured
plugins. The base determines and reports licenses; it judges none.

## User stories

- As an end user, I see every license the application and its plugins bring, accept once, and am not asked again until
    something changes. → REQ-LICENSE-HASH, REQ-LICENSE-MARKER
- As an agent, I read the license hash and accept it explicitly, so that a headless start becomes usable.
    → REQ-LICENSE-AGENT-ACCEPT

### License

- **REQ-LICENSE-BUILD-INVENTORY** — The build shall determine, offline and without a hand-kept list, the license
    inventory of everything the application ships: the application, its project and package dependencies including
    transitive ones, the .NET runtime parts, and bundled assets; build-only and test-only dependencies shall not appear.
    Each entry carries kind, name, version, license, holder, license text, link, and required by.
  - **Done when:** The sample builds; its inventory lists `Avalonia` and a transitive dependency of it with license,
    holder, and text, the .NET runtime, JetBrains Mono, and Lucide; `TUnit` and `CSharpStyleChecker` are absent.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing.Build/LicenseCollector.cs`](../../NetworkInspector.Licensing.Build/LicenseCollector.cs) `LicenseCollector`
- **REQ-LICENSE-BUILD-FAILS** — The build shall fail when a license, holder, or license text of a shipped entry cannot be
    determined, naming the entry, the version, the missing fact, and where to state it; a stated fact shall hold for the
    named version only; a license file reference leading outside the package folder shall fail the build and read nothing.
  - **Done when:** A test project references a package without license facts; the build fails with the package name,
    version, `holder`, and the override file name; after the override for that version is added the build passes.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing.Build/LicenseCollector.cs`](../../NetworkInspector.Licensing.Build/LicenseCollector.cs) `LicenseCollector.Run`
- **REQ-LICENSE-PLUGIN-INVENTORY** — The build of a plugin shall embed the license inventory of the plugin and its
    private dependencies in the plugin assembly; the application shall list it without running plugin code; a plugin
    without embedded inventory shall be listed with license `not stated` and one Warning.
  - **Done when:** The sample plugin's private dependency appears in the licenses on About under the plugin before
    acceptance; a plugin built without the build package shows `not stated` and one Warning naming it.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/LicenseEntries.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/LicenseEntries.razor.cs) `LicenseEntries`, [`NetworkInspector.BaseApp.Core/PluginHosting/PluginHost.cs`](../../NetworkInspector.BaseApp.Core/PluginHosting/PluginHost.cs) `PluginHost.Attach`
- **REQ-LICENSE-HASH** — The system shall compute at every start a SHA-256 hash over the set of entries of the
    application inventory and of the inventories of all admitted plugins, from kind, name, version, license, holder, and
    normalized text only; order, machine, operating system, language, theme, settings, profile, plugin folder, and start
    mode shall not change it.
  - **Done when:** Two starts with the plugin folder moved, the language switched, and `--no-ui` instead of the browser
    show the same hash; adding a plugin or changing one license text changes the hash.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Licensing/LicenseHash.cs`](../../NetworkInspector.Licensing/LicenseHash.cs) `LicenseHash.Compute`
- **REQ-LICENSE-MARKER** — The system shall remember an acceptance as one marker file per hash below the settings folder
    in use, written whole or not at all, holding only the hash; every valid marker shall count; other files shall never
    be touched; an invalid marker shall ask again with one Warning; a marker that cannot be written shall unlock this run
    only, with one Warning naming the folder.
  - **Done when:** After accept the folder holds `accepted-<hash>.txt` with one line `sha256 <hash>`; the next start opens
    without asking; an emptied marker asks again; with a read-only folder the run unlocks and the next start asks again.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Licenses/LicenseMarker.cs`](../../NetworkInspector.BaseApp.Core/Licenses/LicenseMarker.cs) `LicenseMarker`, [`NetworkInspector.BaseApp.Core/Licenses/LicenseGate.cs`](../../NetworkInspector.BaseApp.Core/Licenses/LicenseGate.cs) `LicenseGate`
- **REQ-LICENSE-GATE** — Until acceptance the system shall refuse every page, command, and read with
    `LicenseNotAccepted`, except those the base and the application declare reachable: the license reads and accept,
    the status, the plugin list, the command catalog, the UI state and page list, the appearance switches (theme, text
    size, language) and the language list, the plugin paths setting, About with the licenses, help, and version.
  - **Done when:** Before acceptance an agent runs `messages.list` and gets `LicenseNotAccepted` (HTTP 403, exit code 1);
    it reads the license list and the plugin paths setting successfully.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/CommandPipeline.cs`](../../NetworkInspector.BaseApp.Core/Commands/CommandPipeline.cs) `CommandPipeline._TryRefuseEarly`, [`NetworkInspector.BaseApp.Core/Commands/Base/SettingsCommands.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/SettingsCommands.cs) `SettingsCommandHandlers.ReadAsync`
- **REQ-LICENSE-ACCEPT-EFFECT** — An acceptance by any route (window, agent, start option, another process of the same
    installation) shall write the marker, open the gate for every window and client without reconnecting, close the
    license popup in every window, load and start the plugins, and record one Info message.
  - **Done when:** Two windows show the license popup; an agent accepts; both popups close within one second, the
    plugins' pages appear, and one Info message `Licenses accepted (sha256 …)` exists.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs) `Shell`, [`NetworkInspector.BaseApp/Components/Shell/LicensePopup.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/LicensePopup.razor.cs) `LicensePopup`
- **REQ-LICENSE-AGENT-ACCEPT** — The system shall let an agent accept only through one explicit operation that carries
    the hash it read (REST, MCP, command line `license accept <hash>`, start option `--accept-licenses <hash>`); an outdated
    hash shall be refused with `InvalidState` naming both hashes; a start with `--accept-licenses` and an outdated hash
    shall exit with code 1 and that sentence.
  - **Done when:** An agent reads the hash over REST, accepts with it, and gets success; a second agent accepting with an
    old hash gets `InvalidState` with both hashes.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Licenses/LicenseGate.cs`](../../NetworkInspector.BaseApp.Core/Licenses/LicenseGate.cs) `LicenseGate.AcceptAsync`
- **REQ-LICENSE-POPUP-ACCEPT** — The system shall show, in every window until acceptance, a license popup above everything
    that lists every entry, scrolls, and offers one action, Accept; until acceptance the window shall show nothing else
    and the popup shall not close by Escape or by a click outside it.
  - **Done when:** The user starts the sample with a fresh settings folder and sees the popup with Accept as its
    only button; Escape and a click outside leave it open; the user accepts and the shell opens.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/LicensePopup.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/LicensePopup.razor.cs) `LicensePopup`; [`NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs) `Shell`
- **REQ-LICENSE-POPUP-SUMMARY** — The license popup shall start with a summary line (the number of entries and the
    licenses with their counts, most frequent first) and list the entries in the same form as About (REQ-LICENSE-LIST), each
    opening on demand to its required by and text (narrows REQ-LICENSE-POPUP-ACCEPT).
  - **Done when:** Before acceptance the popup reads the number of entries and `MIT` with its count first; the user
    opens the entry `Avalonia`, reads its holder in the entry and its text, and accepts.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/LicensePopup.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/LicensePopup.razor.cs) `LicensePopup`, [`NetworkInspector.BaseApp/Components/Shared/LicenseEntries.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/LicenseEntries.razor.cs) `LicenseEntries.SummaryOf`
- **REQ-LICENSE-POPUP-FILL** — The license popup shall fill the whole window on a phone (below 744 layout px) and the
    window less a narrow margin on larger windows, so its list shows cards on a phone and the About table on wide
    windows; on a phone the popup header shall scroll with the list while Accept stays pinned at the bottom, and the
    popup shall provide the same text filter as About so entries can be searched before acceptance (narrows
    REQ-LICENSE-POPUP-ACCEPT, REQ-LICENSE-POPUP-SUMMARY).
  - **Done when:** At 390 × 844 and 320 × 568 the popup fills the viewport with no outer margin, scrolling moves the
    header while Accept stays in view, and typing `avalonia` narrows the popup list; at 1440 × 900 and 3840 × 2160 the
    popup fills the window less its narrow margin, shows the aligned table, and caps opened license text to reading
    width.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/LicensePopup.razor`](../../NetworkInspector.BaseApp/Components/Shell/LicensePopup.razor) `LicensePopup`, [`NetworkInspector.BaseApp/Styles/overlays.css`](../../NetworkInspector.BaseApp/Styles/overlays.css) `.ni-license-popup`
- **REQ-LICENSE-LIST** — About shall list every inventory entry grouped by application, components, runtime, assets,
    and plugins (a plugin's dependencies under it); each entry shall show its name, version, license, copyright holder,
    and link, and open on demand to required by and the license text wrapped to the width; where these columns fit, the
    list shall be a table with one heading row and columns of one width for all entries, else each entry a card with the
    name in full as its title and the other values named below it; a cut value shows in full in a tooltip; a text field
    shall filter the list and say how many entries match; an empty value shows as `—`; the inventory hash shows once;
    the address and the page id `licenses` open About at this part.
  - **Done when:** At 1440 px the user reads the headings `Name`, `Version`, `License`, `Copyright holder`, and
    `Link` above the entries, types `avalonia`, reads how many entries match, opens `Avalonia`, and sees the MIT text
    wrapped without broken lines; an entry without a link shows `—`; at 390 px `Avalonia.Controls.WebView` shows in
    full as a card title with its version, license, and holder named below it, and the page does not scroll sideways;
    `ui.navigate` to `licenses` shows this part.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/LicenseEntries.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/LicenseEntries.razor.cs) `LicenseEntries`
- **REQ-LICENSE-CARD-FULL** — In the card form of the license list, each card shall show its link at the end of the
    name's line, and its version, license, and copyright holder in full below the name; text shall wrap to the width and
    never be cut, each line shall be only as high as its text, and a package name shall wrap after a dot before wrapping
    inside a word (narrows REQ-LICENSE-LIST).
  - **Done when:** At 390 × 844 and 320 × 568, in the popup and on About, every card places its link at the end of the
    name's line and displays version, license, and copyright holder in full without ellipsis or clipping, a dotted
    package name wraps after a dot rather than mid-word, each fact line is only as tall as its text, and the page does
    not scroll sideways.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/LicenseEntries.razor`](../../NetworkInspector.BaseApp/Components/Shared/LicenseEntries.razor) `LicenseEntries`, [`NetworkInspector.BaseApp/Styles/pages.css`](../../NetworkInspector.BaseApp/Styles/pages.css) `.ni-license-line`
- **REQ-LICENSE-INVENTORY-BROKEN** — The system shall keep the gate closed and refuse every acceptance when the
    application's own inventory is missing or unreadable, with one Error naming the problem.
  - **Done when:** A test application with a damaged embedded inventory starts; the popup shows the problem, Accept is
    disabled with the reason, and an agent accept gets `InvalidState`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/LicensePopup.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/LicensePopup.razor.cs) `LicensePopup`, [`NetworkInspector.BaseApp.Core/Licenses/LicenseGate.cs`](../../NetworkInspector.BaseApp.Core/Licenses/LicenseGate.cs) `LicenseGate`

## Retired

- **REQ-LICENSE-COMPONENTS** — About shall list every inventory entry grouped by application, components, runtime,
    assets, and plugins (a plugin's dependencies under it), one compact line per entry with name, version, and license,
    each opening in place to holder, link, required by, and the license text wrapped to the width; a text field shall
    narrow the list and say how many entries match; an empty value shows as `—`; a long value wraps without widening the
    page; the inventory hash shows once; the address and the page id `licenses` open About at this part.
  - **State:** retired · **Replaced by:** REQ-LICENSE-LIST · **Why:** names were cut on a narrow viewport, the wide line had no headings, and the holder showed only when opened
- **REQ-LICENSE-POPUP** — The system shall show, in every window until acceptance, a license popup above everything
    that lists every entry, scrolls, starts with focus on Decline, and offers Accept and Decline; Decline closes it in that
    window only and shows a notice with a way to read the licenses and to reopen the popup.
  - **State:** retired · **Replaced by:** REQ-LICENSE-POPUP-ACCEPT · **Why:** one button is enough; closing the tab or stopping the program refuses acceptance
- **REQ-LICENSE-PAGE** — The system shall offer the base page Licenses, reachable before and after acceptance, listing
    every entry grouped by application, components, runtime, assets, and plugins, with each license text readable.
  - **State:** retired · **Replaced by:** REQ-LICENSE-PAGE-TABLE · **Why:** fields were unlabelled and the layout broke on odd or empty values
- **REQ-LICENSE-PAGE-TABLE** — The system shall offer the base page Licenses, reachable before and after acceptance,
    listing every entry grouped by application, components, runtime, assets, and plugins, as a table with the column
    headers Name, Version, License, Holder, Link, and Required by that turns into one labelled card per entry where the
    columns do not fit; an empty value shows as `—`, a long value wraps without widening the page, each license text is
    readable and wrapped to the width, and the inventory hash shows once.
  - **State:** retired · **Replaced by:** REQ-LICENSE-COMPONENTS · **Why:** program information and licenses belong together on About; the table of 44 entries took about 3,000 px
