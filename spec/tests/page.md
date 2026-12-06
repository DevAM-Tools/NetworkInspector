# Tests — Page

Cards that prove the page contract, pages added and removed while running, navigation, page faults, Welcome, and About.

### TEST-PAGE-CONTRACT

- **Proves:** REQ-PAGE-CONTRACT
- **Class:** happy
- **Layer:** UI
- **Content:** The sample declares page `counter` with parameter `instance`, names it the start page, and hides `commands`; the licenses are accepted. After the start, `/` opens Counter at `/counter`, the page rail has no Commands entry, and `ui.pages` lists no `commands`. The `counter` row of `ui.pages` carries its title, icon, menu place, and parameter `instance`. Catches an ignored start page or a hidden page still offered.
- **Out:** refused hides and disabled pages (TEST-PAGE-CONTRACT-REFUSED); pages before license acceptance (TEST-PAGE-CONTRACT-GATE).
- **State:** active · **Status:** ✅

### TEST-PAGE-CONTRACT-REFUSED

- **Proves:** REQ-PAGE-CONTRACT
- **Class:** error
- **Layer:** unit
- **Content:** `PageRegistry.Hide` runs for `about`, and a sample page is declared disabled with the reason `Counter stopped`. The hide is refused with an error naming the page and `Visible` keeps About. The `ui.pages` row of the disabled page says disabled with `Counter stopped`, and `ui.navigate` to it is refused with that reason. Catches a hidden About page, and with it hidden licenses, or a disabled page that opens without its reason.
- **State:** active · **Status:** ✅

### TEST-PAGE-CONTRACT-GATE

- **Proves:** REQ-PAGE-CONTRACT
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** The license gate is closed. `ui.pages` lists only pages declared reachable before acceptance, among them About, and `ui.navigate` to `counter` answers `LicenseNotAccepted` while `ui.navigate` to `licenses` shows About's licenses. After `license.accept` with the shown hash, `ui.navigate` to `counter` succeeds. Catches pages of the application or plugins reachable before acceptance.
- **State:** active · **Status:** ✅

### TEST-PAGE-DYNAMIC

- **Proves:** REQ-PAGE-DYNAMIC
- **Class:** happy
- **Layer:** UI
- **Content:** The sample has added page `counter-2` titled Counter 2, and windows A and B show it. The sample removes the page. Both windows show the start page with the notice `Page Counter 2 was removed`, the menu of both windows loses the entry, and `ui.pages` no longer lists it; after the sample adds it again, the deep link `/counter-2` opens it. Catches a window left on a removed page or menus and page lists that do not follow.
- **Out:** refused removals (TEST-PAGE-DYNAMIC-REFUSED); parallel changes (TEST-PAGE-DYNAMIC-CONCURRENT).
- **State:** active · **Status:** ✅

### TEST-PAGE-DYNAMIC-REFUSED

- **Proves:** REQ-PAGE-DYNAMIC
- **Class:** error
- **Layer:** unit
- **Content:** `PageRegistry` holds start page `counter` owned by `Sample Application` and a page owned by the sample plugin. `TryRemove` of `counter` is refused with a sentence naming the start page; `TryRemove` of the plugin's page with owner `Sample Application`, and of `settings` by the application, is refused naming the owner. The registry is unchanged and `PagesChanged` is not raised. Catches a removed start page or a page removed by someone else.
- **State:** active · **Status:** ✅

### TEST-PAGE-DYNAMIC-CONCURRENT

- **Proves:** REQ-PAGE-DYNAMIC
- **Class:** concurrency
- **Layer:** unit
- **Content:** Four tasks add and remove 1,000 distinct pages each while two tasks enumerate `PageRegistry.Visible` in a loop. Every snapshot is a consistent list without duplicates in menu order; at the end the list holds exactly the pages that were added and not removed, and `PagesChanged` was raised once per successful change. Catches a torn copy-on-write list or a lost update.
- **State:** active · **Status:** ✅

### TEST-PAGE-NAVIGATE

- **Proves:** REQ-PAGE-NAVIGATE
- **Class:** happy
- **Layer:** UI
- **Content:** Windows A and B show the sample. An agent runs `ui.navigate` with page `counter` and parameters `{"instance":2}`; both windows show Counter 2; page `nope` answers `InvalidParameters` naming `page` and listing the page ids. A new browser context opening `/counter?instance=2` shows Counter 2, and a middle click on the About menu entry opens a new tab at `/about`. Catches navigation that reaches one window only, an unknown page without the list of ids, or a dead deep link.
- **Out:** wrong parameters and hidden pages (TEST-PAGE-NAVIGATE-PARAMS).
- **State:** active · **Status:** ✅

### TEST-PAGE-NAVIGATE-PARAMS

- **Proves:** REQ-PAGE-NAVIGATE
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** The sample hides `commands`. `ui.navigate` runs with page `counter` and `{"instance":"two"}`, with page `counter` and an unknown parameter `x`, and with page `commands`. Each answers `InvalidParameters` naming `instance`, `x`, or `page` (with the list of page ids), and the open page and the state version stay unchanged. Catches untyped page parameters or a hidden page reachable by command.
- **State:** active · **Status:** ✅

### TEST-PAGE-FAULT

- **Proves:** REQ-PAGE-FAULT
- **Class:** error
- **Layer:** UI
- **Content:** A test plugin of `samples/Sample.Application.TestPlugins` adds a page that throws on its first render only. Opening it shows a card with the reason and `Try again`; the app menu still navigates to About and back. `Try again` renders the page again and its content shows. Catches a page error that ends the session or leaves no way to retry.
- **State:** active · **Status:** ✅

### TEST-PAGE-WELCOME-ABOUT

- **Proves:** REQ-PAGE-ABOUT-CARD
- **Class:** happy
- **Layer:** UI
- **Content:** Licenses are accepted and the sample plugin is loaded. The user opens About from the rail: the program card shows
    name, version, runtime and system, start mode, the license state with `sha256` written once before the short hash,
    the application's rows, and the plugin counts with each plugin's state. The preview of Copy info shows the text and
    a sentence that paths, user and machine names, and tokens are never copied. Copy info puts exactly the preview's text
    on the clipboard (the context grants clipboard read) with a toast. The application's license card shows the sample's
    license text, and the components follow. Catches `sha256 sha256`, a copy that differs from its preview, and a
    missing license card.
- **State:** active · **Status:** ✅

### TEST-PAGE-WELCOME

- **Proves:** REQ-PAGE-WELCOME
- **Class:** happy
- **Layer:** UI
- **Content:** Welcome shows the heading `Sample Application`, the sample's and the sample plugin's content, and the agent card
    with the loopback address the host printed. Catches a Welcome without the application's or the plugins' content.
- **State:** active · **Status:** ✅

### TEST-PAGE-ABOUT-PRIVATE

- **Proves:** REQ-PAGE-ABOUT-CARD
- **Class:** trust-boundary
- **Layer:** UI
- **Content:** The sample runs with the token on, with `--settings-path` in a folder named after the user, and with a test
    plugin whose start fails with a reason that names its full file path. The copied text holds the plugin's line with
    its state and its reason without any part of that path, and holds no token, start key, user name, machine name,
    settings path, or plugin path. Catches a copy that leaks a path through a failure reason or a secret through a row.
- **State:** active · **Status:** ✅

### TEST-PAGE-ABOUT-BEFORE-ACCEPT

- **Proves:** REQ-LICENSE-POPUP-ACCEPT
- **Class:** absence
- **Layer:** UI
- **Content:** The licenses are not accepted. The user clicks About and Settings in the rail and opens the address of About: the popup stays above everything and no page opens; after Accept the same click opens About. Catches a page reachable past the gate.
- **State:** active · **Status:** ✅

### TEST-PAGE-DESCRIPTION

- **Proves:** REQ-PAGE-DESCRIPTION
- **Class:** happy
- **Layer:** UI
- **Content:** With the sample running, the test walks every base rail entry (Welcome, Dashboard, Messages, Jobs, Commands, Plugins, Settings, About) and the sample's `counter` page in both collapsed and expanded rail states, in English and in German: each tooltip carries the localized title on line 1 and a non-empty localized description on line 2, and `ui.pages` returns each page's English description. Catches missing page descriptions, tooltips omitted when expanded, or untranslated German descriptions.
- **State:** active · **Status:** ✅
