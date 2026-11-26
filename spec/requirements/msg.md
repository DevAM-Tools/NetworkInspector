# Message

Messages tell the user what happened: errors, warnings, and information from the base, the application, and plugins.
Equal messages collapse into one entry with a count, so a storm of repeats stays cheap and readable.

### Message

- **REQ-MSG-EMIT** — The system shall let any code emit a message (type Error, Warning, or Info; source; text; optional
    exception) with one call from any thread without setup; equal messages (same type, source, text, and exception type and
    text) shall collapse into one entry with an exact count, first time, and last time.
  - **Done when:** A test emits the same warning 1,000 times from eight threads; the Messages page shows one entry with
    count 1,000 and both times.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Messages/MessageHub.cs`](../../NetworkInspector.BaseApp.Core/Messages/MessageHub.cs) `MessageHub.Emit`
- **REQ-MSG-REPEAT-CHEAP** — A repeat of an existing message shall not allocate and shall not notify the UI or write the
    log, except when the count reaches a power of two.
  - **Done when:** A test emits one message 100,000 times and measures zero allocated bytes after the first call and
    log lines only at counts 1, 2, 4, …, 65,536.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Messages/MessageHub.cs`](../../NetworkInspector.BaseApp.Core/Messages/MessageHub.cs) `MessageHub.Emit`, [`NetworkInspector.BaseApp.Core/Messages/MessageSlot.cs`](../../NetworkInspector.BaseApp.Core/Messages/MessageSlot.cs) `MessageSlot.TryHit`
- **REQ-MSG-LIMITS** — The system shall keep the entries in a ring buffer whose size the user sets (`messages.entries`):
    when it is full, a new entry replaces the oldest, with one Warning per trim run; the system shall bound the text size
    (shortened with a visible mark; the full text goes to the log file).
  - **Done when:** With the entry limit at 10, the 11th distinct message removes the oldest and one Warning names the
    limit; a 100 KiB text shows shortened with `… (shortened)`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Messages/MessageHub.cs`](../../NetworkInspector.BaseApp.Core/Messages/MessageHub.cs) `MessageHub.Emit`, [`NetworkInspector.BaseApp.Core/BaseAppLimits.cs`](../../NetworkInspector.BaseApp.Core/BaseAppLimits.cs) `BaseAppLimits.MessagesEntries`
- **REQ-MSG-HIGH-RATE** — The system shall accept messages at any input rate without a rate limit: every message shall
    be stored or counted, memory shall stay bounded by the ring buffer, no emitter shall wait for the UI, the log file,
    or a reader, the UI shall refresh at most ten times per second per window, and showing or paging the list shall cost
    time in proportion to the rows shown, not to the entries kept; a reader that pages while messages arrive shall see
    each kept entry once.
  - **Done when:** Eight threads emit 1,000,000 distinct messages with `messages.entries` at 10,000 while a reader pages
    the list from newest to oldest; the hub ends with exactly the newest 10,000 entries, the counts equal the entries
    kept plus the removed ones, the pages hold no entry twice and keep their order; in the UI the sample floods 100,000
    messages, the Messages page shows the newest entry on top within one second of the end, and scrolling stays smooth.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Messages/MessageHub.cs`](../../NetworkInspector.BaseApp.Core/Messages/MessageHub.cs) `MessageHub.Emit`, [`NetworkInspector.BaseApp.Core/Commands/ReadPaging.cs`](../../NetworkInspector.BaseApp.Core/Commands/ReadPaging.cs) `ReadPaging.TryPageByKey`
- **REQ-MSG-PAGE** — The system shall offer the base page Messages: a list newest first (by first arrival; a repeat
    raises count and last time without moving the entry) with type, count, times, source, and text; details with the
    exception; copy one entry; delete one entry; clear all with a confirmation; a counter of unseen errors and warnings
    on its page rail entry.
  - **Done when:** A plugin emits an error; the rail entry shows 1; the user opens Messages, sees the entry, copies it,
    deletes it, clears the rest after confirming, and the counter is gone.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/MessagesPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/MessagesPage.razor.cs) `MessagesPage`, [`NetworkInspector.BaseApp/Components/Pages/Lists/MessageRowSource.cs`](../../NetworkInspector.BaseApp/Components/Pages/Lists/MessageRowSource.cs) `MessageRowSource`, [`NetworkInspector.BaseApp/Components/Shared/ArmedClear.cs`](../../NetworkInspector.BaseApp/Components/Shared/ArmedClear.cs) `ArmedClear`
- **REQ-MSG-PAGE-ITEMS** — The Messages page shall show each message as an entry (narrows REQ-MSG-PAGE): the type as
    stripe and word; the count, current within one second while the entry is shown; first and latest arrival in one
    cell (one time when both are equal) with a tooltip naming both; the text over a muted source line; the instance
    badge; Copy and Delete as actions of its menu whose tooltips state what they do and keep. Its head shall carry a hint line with the
    order and counting rules, Copy all, and Clear all; an empty list shall say what appears there and that the rail
    entry counts errors and warnings; the details shall show the full text and the exception, with its stack trace when one was kept (REQ-MSG-STACK-OPT-IN); Copy
    and Copy all shall write one tab-separated line per message and answer with a toast that names the result.
  - **Done when:** The sample plugin emits an Error with an exception five times for counter 1; within one second the
    entry shows `Error`, count `5`, `first · latest`, the text over the source, and the badge of counter 1; the user
    copies it from its menu and reads the toast; Copy all puts one line per message on the clipboard; with stack traces on the details show the stack
    trace; Delete shows a toast that the next equal message starts a new entry; with no messages the page says what
    appears there.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Pages/MessagesPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/MessagesPage.razor.cs) `MessagesPage`; [`NetworkInspector.BaseApp/Lists/EntryList.razor.cs`](../../NetworkInspector.BaseApp/Lists/EntryList.razor.cs) `EntryList`
- **REQ-MSG-STACK-OPT-IN** — The system shall keep the stack trace of an exception given to a message only while the
    setting `messages.stackTraces` is on, which it is not by default; the exception's type and message shall be kept
    either way, and the log file shall keep the full stack trace either way.
  - **Done when:** With the default setting the sample plugin emits an Error with an exception: its details and
    `messages.list` show the type and message and no stack trace; the user turns the setting on in Settings, the next
    exception shows its stack trace, and the log file holds both stack traces.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Messages/MessageHub.cs`](../../NetworkInspector.BaseApp.Core/Messages/MessageHub.cs) `MessageHub`; [`NetworkInspector.BaseApp.Core/BaseSettings.cs`](../../NetworkInspector.BaseApp.Core/BaseSettings.cs) `BaseSettings.MessagesStackTraces`
- **REQ-MSG-RETURNED** — A message that arrives again after the user deleted its entry shall start a new entry marked
    `new`, with a tooltip saying it arrived again after a delete, and agents shall read the same mark; the system shall
    remember at most as many deleted messages as `messages.entries` holds entries.
  - **Done when:** The user deletes the entry `Sample failed`; the sample plugin emits it again; a new entry with count
    1 and the mark `new` is on top, and `messages.list` reads it as returned; a message never deleted carries no mark.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Messages/MessageHub.cs`](../../NetworkInspector.BaseApp.Core/Messages/MessageHub.cs) `MessageHub.TryDelete`, `MessageHub._Insert`, [`NetworkInspector.BaseApp/Components/Pages/MessagesPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/MessagesPage.razor.cs) `MessagesPage.EntryOf`
- **REQ-MSG-READ** — The system shall let agents read messages narrowed by types and exact source, newest first, paged.
  - **Done when:** An agent reads `messages.list` with `types: ["Error"]` and `source: "Sample Plugin"` and gets only that
    plugin's errors.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/Base/MessageCommands.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/MessageCommands.cs) `MessageCommandHandlers.ListAsync`

## Retired

- **REQ-MSG-PAGE-ENTRIES** — The Messages page shall show each message as an entry (narrows REQ-MSG-PAGE): the type as
    stripe and word; the count, current within one second while the entry is shown; first and latest arrival in one
    cell (one time when both are equal) with a tooltip naming both; the text over a muted source line; the instance
    badge; Copy and Delete as tools whose tooltips state what they do and keep. Its head shall carry a hint line with the
    order and counting rules, Copy all, and Clear all; an empty list shall say what appears there and that the rail
    entry counts errors and warnings; the details shall show the full text and the exception with its stack trace; Copy
    and Copy all shall write one tab-separated line per message and answer with a toast that names the result.
  - **State:** retired · **Replaced by:** REQ-MSG-PAGE-ITEMS · **Why:** owner feedback at Gate B (2026-11-25): actions move into the entry's menu and the stack trace is kept only by choice
- **REQ-MSG-RATE** — The system shall bound the intake of new distinct messages by one rate limit for all sources
    together; a new message above the rate shall not be stored but counted, the count shall show as one summary Warning
    entry that names the limit, and a repeat of a stored message shall never count against the rate.
  - **State:** retired · **Replaced by:** REQ-MSG-HIGH-RATE · **Why:** the owner wants every message accepted at high
    input rates and bounded by the ring buffer size, not dropped by a rate.
