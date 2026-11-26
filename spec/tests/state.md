# Tests — State

Cards that prove the one UI state shared by every window and agent, late windows, and the refresh cost.

### TEST-STATE-SHARED

- **Proves:** REQ-STATE-SHARED
- **Class:** happy
- **Layer:** UI
- **Content:** Windows A and B show the sample. Window A opens About (a page longer than the window, so its page area scrolls). Window B shows About and an agent's `ui.state` read names page `about` and holds the sample's own state part; scrolling A's page area by 500 px leaves B at 0, and a popover opened in A does not open in B. Catches state kept per window or view details shared across windows.
- **Out:** changes outside commands (TEST-STATE-COMMANDS-ONLY).
- **State:** active · **Status:** ✅

### TEST-STATE-COMMANDS-ONLY

- **Proves:** REQ-STATE-SHARED
- **Class:** error
- **Layer:** unit
- **Content:** `UiStateStore` holds a part the sample added with `AddPart`. `Set` called outside a command handler throws and leaves value and version unchanged; `ui.navigate` changes the open page and raises its version by one; `ReadJson` holds the sample's part. Catches state changed past the command pipeline, where no window or agent hears of it.
- **State:** active · **Status:** ✅

### TEST-STATE-LATE-WINDOW

- **Proves:** REQ-STATE-LATE-WINDOW
- **Class:** happy
- **Layer:** UI
- **Content:** The state has theme light, UI scale 120 %, and page Jobs. A new browser context with JavaScript disabled loads `/`. The HTML it receives carries `data-theme="light"` and font size 120 % on `html` and shows the Jobs heading. Catches a late window that paints the default theme, size, or page first.
- **State:** active · **Status:** ✅

### TEST-STATE-REFRESH-COST

- **Proves:** REQ-STATE-REFRESH-COST
- **Class:** boundary
- **Layer:** UI
- **Content:** Windows A and B show the Counter page, and a test hook changes the counter 10,000 times per second for 3 s. Each window's render count, read from a test hook of the Counter page, rises by at most 31 (30 deliveries at 0.1 to 3.0 s plus one trailing delivery), and the final value shows within one second of the last change. With window A's connection blocked, window B's value keeps advancing at least once per second and lags the counter by less than one second. Catches a render per change or a slow window that holds back another.
- **Out:** unchanged and hidden views (TEST-STATE-REFRESH-COALESCE).
- **State:** active · **Status:** ✅

### TEST-STATE-REFRESH-COALESCE

- **Proves:** REQ-STATE-REFRESH-COST
- **Class:** boundary
- **Layer:** unit
- **Content:** `UiStateStore.Watch` runs with a fake time provider. 10,000 sets of one part within one simulated second call the watcher at most 10 times and the last call carries the final value; a set of another part calls it 0 times, and so does a set after the watch is disposed (hidden view). With no change pending, no timer is armed. Catches a refresh per change, refresh work for unchanged or hidden views, or a lost final value.
- **State:** active · **Status:** ✅
