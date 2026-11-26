# State

One UI state is shared by every window and agent: what one changes, all see. Only view details that make no sense
elsewhere stay per window.

### State

- **REQ-STATE-SHARED** — The system shall keep one UI state for all windows and agents (open page with parameters, open
    popups, theme, UI scale, language, dashboard layout and widget states), change it only by commands, let agents read
    it, and let the application add typed parts; per window stay only unfolded menus, scroll positions, popovers,
    tooltips, toasts, and the license popup.
  - **Done when:** Window A opens Jobs; window B and an agent's `ui.state` read show Jobs; scrolling in A does not move B.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Ui/UiStateStore.cs`](../../NetworkInspector.BaseApp.Core/Ui/UiStateStore.cs) `UiStateStore`, [`NetworkInspector.BaseApp/Components/Shell/ShellSession.cs`](../../NetworkInspector.BaseApp/Components/Shell/ShellSession.cs) `ShellSession`
- **REQ-STATE-LATE-WINDOW** — A window opened later shall paint the current state from its first frame.
  - **Done when:** With theme light and page Jobs, a new window's first painted frame shows Jobs in light.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/App.razor.cs`](../../NetworkInspector.BaseApp/Components/App.razor.cs) `App`
- **REQ-STATE-REFRESH-COST** — The system shall coalesce change notices to at most ten refreshes per second per view, do
    no refresh work for unchanged or hidden views, and let no slow window hold back another.
  - **Done when:** A test changes the counter 10,000 times per second; each window renders at most ten times per second;
    a window with a blocked connection does not delay the other window's updates.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shell/RefreshCoalescer.cs`](../../NetworkInspector.BaseApp/Components/Shell/RefreshCoalescer.cs) `RefreshCoalescer.Signal`
