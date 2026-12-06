# Page

A page is a declaration plus a view. The base pages use the same contract as application and plugin pages.

### Page

- **REQ-PAGE-CONTRACT** — The system shall let the application and plugins declare pages with id, title, icon, menu
    place, badge, typed parameters, enabled state with reason, and whether the page is reachable before license
    acceptance; the application shall name its start page and may hide any base page except About.
  - **Done when:** The sample declares page `counter` with parameter `instance`, names it the start page, and hides
    Commands; after start `counter` opens and Commands is not on the page rail.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/PageHost.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/PageHost.razor.cs) `PageHost`, [`NetworkInspector.BaseApp/BaseApplication.cs`](../../NetworkInspector.BaseApp/BaseApplication.cs) `PageBuilder.AddView`
- **REQ-PAGE-DYNAMIC** — The system shall let the application and plugins add and remove their own pages while running;
    menus, agent page lists, and deep links follow in every window; an open page that is removed shall be replaced by the
    start page with a notice naming it; the start page cannot be removed.
  - **Done when:** The sample removes page `counter-2` while two windows show it; both show the start page and the notice
    `Page Counter 2 was removed`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/PageHost.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/PageHost.razor.cs) `PageHost._FollowShared`, [`NetworkInspector.BaseApp.Core/CoreBuilder.cs`](../../NetworkInspector.BaseApp.Core/CoreBuilder.cs) `CoreBuilder._ReturnToStart`
- **REQ-PAGE-NAVIGATE** — The system shall navigate by command with typed page parameters and by deep link; an unknown or
    hidden page shall answer `InvalidParameters` naming `page` and listing the page ids; a middle click on a menu entry
    shall open a new tab.
  - **Done when:** An agent runs `ui.navigate` with page `counter` and instance `2`; every window shows Counter 2; page
    `nope` answers `InvalidParameters` listing the page ids; `/counter?instance=2` opens the same page.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/PageHost.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/PageHost.razor.cs) `PageHost._NavigateAsync`, [`NetworkInspector.BaseApp/Components/Shell/PageQuery.cs`](../../NetworkInspector.BaseApp/Components/Shell/PageQuery.cs) `PageQuery.TryToJson`
- **REQ-PAGE-FAULT** — A page that fails to render shall show a card with the reason and `Try again`, and the rest of the
    shell shall keep working.
  - **Done when:** The test plugin's failing page shows the card; the menu still navigates; `Try again` renders it again.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/PageFaultCard.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/PageFaultCard.razor.cs) `PageFaultCard`, [`NetworkInspector.BaseApp/Components/Pages/PageHost.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/PageHost.razor.cs) `PageErrorBoundary`
- **REQ-PAGE-WELCOME** — The system shall offer Welcome: the display name as heading, the application's and the
    plugins' content, and a card telling agents how to connect.
  - **Done when:** Welcome shows `Sample Application`, the sample plugin's content, and the agent card with the address.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/WelcomePage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/WelcomePage.razor.cs) `WelcomePage`
- **REQ-PAGE-ABOUT-CARD** — The system shall offer About as one page with a program card (name, version, runtime and
    system, start mode, license state with the short hash written once, the application's rows, plugin counts and each
    plugin's state), Copy info with a preview of exactly the copied text and a sentence naming what is never copied
    (paths, user and machine names, tokens), the application's own license with its text, and the components of
    REQ-LICENSE-LIST; a failure reason in the copied text shall not carry a path.
  - **Done when:** The user opens About from the rail, reads `sha256` once in the license row and the sample's
    license text, opens the preview, and copies; the clipboard equals the preview, holds version and runtime, and holds
    no token, no user name, and no path, also not from a failed test plugin whose reason names its file.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs) `Shell`; [`NetworkInspector.BaseApp/Components/Shared/LicenseEntries.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/LicenseEntries.razor.cs) `LicenseEntries`
- **REQ-PAGE-DESCRIPTION** — Pages shall be able to declare an optional localized description; every base page (including
    the dashboard page when enabled) shall carry one in English and German; the page rail shall show title and
    description as the entry's tooltip in both collapsed and expanded states (and in the drawer), while disabled pages
    keep their disabled reason; `ui.pages` shall expose each page's English description.
  - **Done when:** A UI test walks every base page entry in the rail (collapsed and expanded, English and German) and
    the sample's `counter` page, checks each tooltip shows title and description, and reads the English descriptions via
    `ui.pages`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Ui/Pages.cs`](../../NetworkInspector.BaseApp.Core/Ui/Pages.cs) `PageDeclaration.Description`, `BasePages.All`; [`NetworkInspector.BaseApp/Components/Shell/PageRail.razor.cs`](../../NetworkInspector.BaseApp/Components/Shell/PageRail.razor.cs) `PageRail._TipFor`; [`NetworkInspector.BaseApp.Core/Commands/Base/UiCommands.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/UiCommands.cs) `PageItem.Description`
## Retired

- **REQ-PAGE-ABOUT** — The system shall offer About as one page, reachable before license acceptance, with a program card
    (name, version, runtime and system, start mode, license state with the short hash written once, the application's
    rows, plugin counts and each plugin's state), Copy info with a preview of exactly the copied text and a sentence
    naming what is never copied (paths, user and machine names, tokens), the application's own license with its text,
    and the components of REQ-LICENSE-COMPONENTS; a failure reason in the copied text shall not carry a path.
  - **State:** retired · **Replaced by:** REQ-PAGE-ABOUT-CARD · **Why:** owner feedback at Gate B (2026-11-25): before acceptance only the license popup shows (REQ-LICENSE-POPUP-ACCEPT), so About is no longer reachable then
- **REQ-PAGE-WELCOME-ABOUT** — The system shall offer Welcome (display name as heading, application and plugin content,
    a card telling agents how to connect) and About (version, application rows, runtime, start mode, license state with a
    link to Licenses, and copyable program information without secrets).
  - **State:** retired · **Replaced by:** REQ-PAGE-WELCOME, REQ-PAGE-ABOUT · **Why:** the owner bundles the program
    information and the licenses on About (2026-11-20); Welcome is unchanged and gets its own entry.
