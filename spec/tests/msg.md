# Tests — Message

Cards that prove the message requirements: emit and collapse, cheap repeats, limits, the Messages page, and agent reads.

### TEST-MSG-EMIT

- **Proves:** REQ-MSG-EMIT
- **Class:** happy
- **Layer:** UI
- **Content:** A test plugin of `samples/Sample.Application.TestPlugins` emits the Warning `Disk slow` from source `Burst Plugin` 125 times on each of eight threads at start. Playwright opens Messages and sees exactly one row for it with count 1,000, a first time, and a last time not earlier than the first. Catches equal messages shown as separate rows or a count lost on the way to the page.
- **Out:** exact counts under insert races (TEST-MSG-EMIT-CONCURRENT); which fields make messages equal (TEST-MSG-EMIT-EQUALITY)
- **State:** active · **Status:** ✅

### TEST-MSG-EMIT-CONCURRENT

- **Proves:** REQ-MSG-EMIT
- **Class:** concurrency
- **Layer:** unit
- **Content:** A new `MessageHub` with a fake `TimeProvider` receives, released together by a barrier, 10,000 emits of Warning `Disk slow` from source `Burst` and 10,000 emits of Error `Port closed` from source `Net` on each of eight threads. `Read()` returns exactly two entries with counts 80,000 each, first time equal to the earliest and last time equal to the latest fake time. Catches a lost increment, a duplicate entry from two first inserts racing, or a torn last time.
- **State:** active · **Status:** ✅

### TEST-MSG-EMIT-EQUALITY

- **Proves:** REQ-MSG-EMIT
- **Class:** boundary
- **Layer:** unit
- **Content:** Starting from Warning `Disk slow` from source `Burst` without exception, five emits each change one key field: type Error, source `Burst2`, text `Disk slow!`, an `IOException("x")`, and then an `IOException("y")`. `Read()` returns six entries with count 1 each, and emitting each of the six again raises its count to 2. Catches a key that ignores a field, compares exception messages loosely, or confuses no exception with an exception.
- **State:** active · **Status:** ✅

### TEST-MSG-REPEAT-CHEAP

- **Proves:** REQ-MSG-REPEAT-CHEAP
- **Class:** boundary
- **Layer:** unit
- **Content:** A `MessageHub` with a `LogFile` on a temporary folder receives one Info message, then the same message 99,999 more times, in several measured rounds. The smallest round shows zero bytes from `GC.GetAllocatedBytesForCurrentThread`, `Changed` fired 17 times, and the log file holds lines only at counts 1, 2, 4, …, 65,536. Catches an allocation, a UI notice, or a log line on every repeat.
- **State:** active · **Status:** ✅

### TEST-MSG-LIMITS

- **Proves:** REQ-MSG-LIMITS
- **Class:** boundary
- **Layer:** unit
- **Content:** A `MessageHub` with `messages.entries` at 10 receives 11 distinct messages: the oldest is gone, and exactly one Warning names `messages.entries`. A 100 KiB text appears in `Read()` shortened, ending with `… (shortened)` and with `Shortened` true, while the log file holds the full 100 KiB text. Catches unbounded growth, a silent trim, or a lost full text.
- **Out:** at, over, and off per limit (TEST-MSG-LIMIT-ENTRIES, TEST-MSG-LIMIT-TEXT)
- **State:** active · **Status:** ✅

### TEST-MSG-LIMIT-ENTRIES

- **Proves:** REQ-MSG-LIMITS
- **Class:** boundary
- **Layer:** unit
- **Content:** With `messages.entries` at 10, ten distinct messages are all kept and no Warning appears; an eleventh removes the oldest by first time and emits one Warning naming `messages.entries` and 10, and five more distinct messages in the same trim run add no second Warning. With the limit `off`, 20,000 distinct messages are all kept. Catches an off-by-one, the wrong entry removed, or a Warning per removal.
- **State:** active · **Status:** ✅

### TEST-MSG-LIMIT-TEXT

- **Proves:** REQ-MSG-LIMITS
- **Class:** boundary
- **Layer:** unit
- **Content:** With `messages.textSize` at 256 B, a text of exactly 256 UTF-8 bytes is kept whole and a 257-byte text is shortened with `… (shortened)`. A text whose 256-byte cut falls inside the emoji `😀` is cut before the emoji. With the limit `off`, a 1 MiB text is kept whole. Catches an off-by-one or a cut that splits a character.
- **State:** active · **Status:** ✅

### TEST-MSG-PAGE

- **Proves:** REQ-MSG-PAGE
- **Class:** happy
- **Layer:** UI
- **Content:** The sample plugin emits the Error `Sample failed` with an exception and one Info; the Messages entry of the page rail shows 1. The user opens Messages, sees both newest first with type, count, times, source, and text, opens the error's details and sees the exception, and copies the entry (the clipboard holds its text). The user deletes the error, clears the rest with the two presses of Clear all, and the list is empty and the rail counter is gone. Catches a missing part or action, or a counter that does not follow seen and deleted entries.
- **Out:** cancelling the armed clear (TEST-UI-ARMED-CLEAR-CANCEL)
- **State:** active · **Status:** ✅

### TEST-MSG-PAGE-ENTRIES

- **Proves:** REQ-MSG-PAGE-ITEMS
- **Class:** happy
- **Layer:** UI
- **Content:** At 1920 × 1080 the sample plugin emits the Error `Sample failed` with an exception five times for counter 1 and
    one Info without instance. The error's entry shows a stripe and the word `Error` in the error colour, count `5`,
    `first · latest` in one cell whose tooltip names both arrivals, the text over the muted source `Sample plugin`, and
    the badge `1 Front door`; the Info shows one time, its text over its source, and no badge. The head shows the hint
    line, Copy all, and Clear all. Copy in the error's menu puts one tab-separated line with type, count, both times, source,
    and text on the clipboard (the context grants clipboard read) and shows a toast naming the copy; Copy all puts two
    lines, newest first. With `messages.stackTraces` on, the details panel shows the full text, the exception, and its stack trace. Delete removes the
    entry and its toast says that the next equal message starts a new entry. Each action of the entry's menu has a tooltip that states what it does.
    Catches an entry without its state mark, a missing part, a copy without its toast, and details without the stack trace.
- **State:** active · **Status:** ✅

### TEST-MSG-PAGE-ENTRIES-COUNT

- **Proves:** REQ-MSG-PAGE-ITEMS
- **Class:** boundary
- **Layer:** UI
- **Content:** Messages is open and shows the Warning `w` with count 3. An agent emits `w` 1,000 more times, so the hub notifies
    the page only at the powers of two; within one second after the last emit the entry shows `1,003`, and the latest
    arrival is the time of the last emit. The same with the page closed and opened again shows `1,003` at once. Catches
    a count that stays at the last power of two while the entry is in view.
- **State:** active · **Status:** ✅

### TEST-MSG-PAGE-ENTRIES-PHONE

- **Proves:** REQ-MSG-PAGE-ITEMS
- **Class:** boundary
- **Layer:** UI
- **Content:** At 390 × 844 with touch, each entry of the five messages of TEST-MSG-PAGE-ENTRIES is a card of at most three
    lines that names its type in a word; Copy and Delete are reachable in each card through its More button, which has a
    40 × 40 px target; the page does not scroll sideways. Catches a phone form that drops the type word, the tools,
    or the badge, or that widens the page.
- **State:** active · **Status:** ✅

### TEST-MSG-PAGE-EMPTY

- **Proves:** REQ-MSG-PAGE-ITEMS
- **Class:** absence
- **Layer:** UI
- **Content:** After Clear all, Messages shows a sentence that says new messages appear here and that the Messages entry of the
    rail counts errors and warnings; Copy all and Clear all are disabled and their tooltips give the reason. Catches an
    empty box and tools that act on nothing.
- **State:** active · **Status:** ✅

### TEST-MSG-PAGE-HOSTILE

- **Proves:** REQ-MSG-PAGE-ITEMS
- **Class:** trust-boundary
- **Layer:** UI
- **Content:** A test plugin emits an Error whose text is `<img src=x onerror=alert(1)>` followed by 5,000 characters, from
    the source `<b>src</b>`, with an exception whose message holds `</pre><script>`. The entry shows the text as
    characters, cut to one line with a tooltip of at most 600 characters and the note that the text continues; the
    source shows literally; with stack traces on, the details panel shows the exception and the stack trace as text; no dialog opens and no
    element is added to the page. Catches markup from a plugin rendered as HTML and an unbounded tooltip.
- **State:** active · **Status:** ✅

### TEST-MSG-STACK-OPT-IN

- **Proves:** REQ-MSG-STACK-OPT-IN
- **Class:** happy
- **Layer:** integration
- **Content:** With the default settings a thrown exception is emitted: the entry keeps the exception's type and message, its stack trace is empty in `messages.list` and in the details, and the log file line holds the stack. The setting `messages.stackTraces` is turned on: the next thrown exception keeps its stack trace; turned off again, the next one keeps none; equal messages still collapse into one entry across the switch. Catches stack frames with paths and user names shown by default.
- **State:** active · **Status:** ✅

### TEST-MSG-RETURNED

- **Proves:** REQ-MSG-RETURNED
- **Class:** happy
- **Layer:** UI
- **Content:** The sample plugin emits the Error `Sample failed`. The user deletes its entry. The plugin emits it again: a new
    entry with count 1 and the mark `new` is on top, and the mark's tooltip says the message arrived again after it was
    deleted. `messages.list` over REST reads this entry as returned and every other entry as not returned. A message
    that was never deleted shows no mark. Catches a returned message that looks like the old entry or like a first
    arrival.
- **State:** active · **Status:** ✅

### TEST-MSG-RETURNED-BOUND

- **Proves:** REQ-MSG-RETURNED
- **Class:** boundary
- **Layer:** unit
- **Content:** A hub with `messages.entries` at 10, its minimum, receives eleven different messages one after another, and
    each is deleted right after it arrives, oldest first. All eleven arrive again: the ten most recently deleted return
    marked, the first deletion returns unmarked, and the hub remembers no more than ten deleted messages at any time. With
    `messages.entries` off, 10,000 deletions are all remembered. Catches a memory of deletions that grows without the
    ring's bound or forgets one too early.
- **State:** active · **Status:** ✅

### TEST-MSG-RETURNED-CONCURRENT

- **Proves:** REQ-MSG-RETURNED
- **Class:** concurrency
- **Layer:** unit
- **Content:** The Warning `w` exists; one thread deletes its entry while eight threads emit `w` 10,000 times each. Afterwards
    the hub holds exactly one entry `w`, marked returned when it was created after the delete, and its count plus the
    count of the deleted entry equals 80,000 plus the count before. Repeated 100 times. Catches two new entries for one
    message and a lost or doubled count around a delete.
- **State:** active · **Status:** ✅

### TEST-MSG-READ

- **Proves:** REQ-MSG-READ
- **Class:** happy
- **Layer:** integration
- **Content:** The hub holds an Error and a Warning from source `Sample Plugin`, an Error from `Other Plugin`, and an Error from `Sample Plugin 2`. An agent calls `POST /api/commands/messages.list` with `{"types":["Error"],"source":"Sample Plugin"}` and gets only the one Error of `Sample Plugin`; with `{"types":["Error","Warning"]}` it gets the four entries newest first. Catches a prefix or case-insensitive source match, an ignored type filter, or a wrong order.
- **Out:** an unknown type value (closed choice, TEST-CMD-STRICT-CASES); paging (TEST-AGENT-SAME-READS); paging during a
    flood (TEST-MSG-HIGH-RATE-PAGING)
- **State:** active · **Status:** ✅

### TEST-MSG-HIGH-RATE

- **Proves:** REQ-MSG-HIGH-RATE
- **Class:** concurrency
- **Layer:** unit
- **Content:** A `MessageHub` with `messages.entries` at 10,000, a fake `TimeProvider`, and a `LogFile` on a temporary folder receives, released together by a barrier, 125,000 distinct Info messages on each of eight threads (texts unique per thread and index, 1,000,000 in all). Afterwards `Read()` holds exactly 10,000 entries with the 10,000 highest ids (the one Warning from source `messages` naming `messages.entries` entered with the first trim and was overwritten by the flood since; the Messages page shows the removal through `Counts.Removed`, TEST-MSG-HIGH-RATE-UI). No text appears twice; ids are strictly decreasing from row 0; `Counts.Infos` equals the kept Info entries and `Counts.Removed` plus the kept entries equals every distinct message emitted (1,000,001 with the Warning). No thread threw, and, after the log file is disposed, its message lines plus the lost lines it reported equal the 1,000,001 entries inserted. Catches a lost or doubled entry under racing inserts, a ring that keeps the wrong end, counters that drift, or an emitter that fails because the log queue is full.
- **Out:** a reader during the flood (TEST-MSG-HIGH-RATE-PAGING); a live change of the size (TEST-MSG-RING-RESIZE); the UI (TEST-MSG-HIGH-RATE-UI)
- **State:** active · **Status:** ✅

### TEST-MSG-HIGH-RATE-PAGING

- **Proves:** REQ-MSG-HIGH-RATE
- **Class:** concurrency
- **Layer:** integration
- **Content:** With `messages.entries` at 100,000 and `agent.pageRows` at 500, four threads emit distinct Info messages `f {thread} {i}` without pause while an agent pages `messages.list` from the newest entry to the end, cursor by cursor, and a second reader takes `MessageHub.View()` and reads rows 0–49 in a loop. Every cursor is accepted (no `The cursor … changed since` answer while messages arrive); the paged ids are strictly decreasing, no id appears twice, and the walk ends with a page without cursor; every row a `View` returned is a kept or a since-removed entry with the id the view expects, and a row that the ring overwrote after the view was taken is never returned (the read returns fewer rows). Each `View()` and each page call returns while the emitters run. Catches a cursor bound to the list version (refused at every arrival), a page that repeats or skips kept entries, a view that returns an overwritten slot as an older row, or a reader that blocks emitters.
- **State:** active · **Status:** ✅

### TEST-MSG-RING-RESIZE

- **Proves:** REQ-MSG-LIMITS, REQ-MSG-HIGH-RATE
- **Class:** boundary
- **Layer:** unit
- **Content:** A hub with `messages.entries` at 10 holds `m 1` … `m 10`. A view taken now reads 10 rows. The live value is lowered to 5: the next distinct message `m 11` leaves exactly `m 7` … `m 11` (the newest five) and one Warning naming `messages.entries`, while the view taken before still reads its 10 rows unchanged. The value is raised to 20: twenty more distinct messages are all kept with the five before up to 20 entries in all, newest first. With `off`, 20,000 distinct messages are kept in one ring that grows. `Counts.Removed` grows by the number of entries each trim removed. Catches a resize that keeps the oldest, a view broken by a resize, or a ring that cannot grow after a shrink.
- **State:** active · **Status:** ✅

### TEST-MSG-HIGH-RATE-UI

- **Proves:** REQ-MSG-HIGH-RATE, REQ-MSG-PAGE
- **Class:** happy
- **Layer:** UI
- **Content:** The sample runs with `messages.entries` at 50,000 and the Messages page open. An agent runs `test.messages.emit` with `count` 25,000 on each of `threads` 4 (100,000 distinct Info messages `flood {thread} {i}`). While it runs, the page's render counter (`data-render-count` of the list) grows by at most eleven per second, and a scroll by mouse wheel moves the list within one frame budget of 100 ms per step. Within one second after the command answers, row 0 shows the newest `flood` message, the list holds 50,000 rows, the note above the list reads `<n> older messages were removed; the list keeps the newest 50 000 (messages.entries).` with n at least 50,001 (the start messages and the trim Warning add to it), and the rail badge of Messages is empty (Infos never count, and the open page marked the trim Warning seen). Catches a page that re-renders per message, a list that reads every entry per refresh, or an emitter blocked by the UI.
- **State:** active · **Status:** ✅

### TEST-MSG-RATE

- **Proves:** REQ-MSG-RATE
- **Class:** happy
- **Layer:** unit
- **Content:** A `MessageHub` with `messages.rate` at 100, `messages.entries` at 10,000, and a fake `TimeProvider` receives 10,000 distinct Info messages `m 1` … `m 10000` from source `Flood` without the clock moving. `Read()` holds exactly `m 1` … `m 100`. After the fake clock advances by 1 s, `Read()` holds those 100 plus exactly one Warning from source `Messages` with the text `9 900 messages were not stored: more than 100 new messages per second (messages.rate)`, and `Counts.Dropped` is 9,900. Emitting `m 1` again raises its count to 2 and `Dropped` stays 9,900. A second hub with `messages.rate` off stores all 10,000. Catches a bucket that is not shared by all sources, a summary with a wrong count or without the key, a repeat that is counted, or an off switch that still drops.
- **Out:** exactly at the rate and refill (TEST-MSG-RATE-BOUNDARY); eight emitters (TEST-MSG-RATE-CONCURRENT); repeats at an empty bucket (TEST-MSG-RATE-REPEAT); exemptions and the once-per-second summary (TEST-MSG-RATE-SUMMARY); the limit at its range ends (TEST-MSG-LIMIT-RATE)
- **State:** retired · **Status:** ⬜

### TEST-MSG-RATE-BOUNDARY

- **Proves:** REQ-MSG-RATE
- **Class:** boundary
- **Layer:** unit
- **Content:** With `messages.rate` at 5 and a fake clock, five distinct messages are stored at one instant and the sixth is dropped (`Dropped` 1). After 199 ms the next distinct message is still dropped; after 1 ms more (200 ms in all, exactly one token) one more is stored and the next is dropped. After 10 s without emits only five distinct messages are stored and the sixth is dropped, so the bucket never holds more than the rate. Catches an off-by-one at the rate, a refill that loses a fraction or rounds up, or a bucket that grows past its capacity while idle.
- **State:** retired · **Status:** ⬜

### TEST-MSG-RATE-CONCURRENT

- **Proves:** REQ-MSG-RATE
- **Class:** concurrency
- **Layer:** unit
- **Content:** With `messages.rate` at 100 and a fixed fake clock, eight threads released together by a barrier each emit 1,000 distinct messages (8,000 in all, texts unique per thread and index). `Read()` holds exactly 100 entries (no text twice), `Counts.Dropped` is exactly 7,900, and after the clock advances by 1 s the summary reads `7 900 messages were not stored: more than 100 new messages per second (messages.rate)`. Catches a token spent twice by two racing inserts, a lost drop count, or a duplicate entry.
- **State:** retired · **Status:** ⬜

### TEST-MSG-RATE-REPEAT

- **Proves:** REQ-MSG-RATE, REQ-MSG-REPEAT-CHEAP
- **Class:** absence
- **Layer:** unit
- **Content:** With `messages.rate` at 1, one Info message takes the only token. The same message is then emitted 100,000 times at the empty bucket: its count is 100,001, `Counts.Dropped` is 0, no summary entry exists, and the smallest of several measured rounds shows zero bytes from `GC.GetAllocatedBytesForCurrentThread`. One different new message in the same instant is dropped (`Dropped` 1). Catches a repeat that takes a token, is counted as dropped, or allocates because the rate was added.
- **State:** retired · **Status:** ⬜

### TEST-MSG-RATE-SUMMARY

- **Proves:** REQ-MSG-RATE
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** With `messages.rate` at 2 and a fake clock, two Info messages are stored. Then an Error `Port closed` from `Net`, an Info, and a Warning from source `Messages` whose text equals a summary sentence are emitted: all three are dropped (`Dropped` 3), so no type and no source is exempt. After 1 s exactly one Warning from `Messages` reads `3 messages were not stored: more than 2 new messages per second (messages.rate)` and is not counted in `Dropped`; the forged message is not in the list. At the same instant four distinct messages arrive: two are stored, two dropped; after 500 ms the summary still reads 3, and after 1 s more it is replaced by one entry reading `2 messages were not stored: more than 2 new messages per second (messages.rate)` (never two summary entries, at most one change per second; `Dropped` 5). In a later window exactly one distinct message is dropped and the summary reads `1 message was not stored: more than 2 new messages per second (messages.rate)` (singular for one, plural for every other count; `Dropped` 6). Catches an exemption by type or source, a summary that is itself dropped or counted, a second summary entry, a summary updated more than once per second, or a grammar slip for one message.
- **State:** retired · **Status:** ⬜

### TEST-MSG-LIMIT-RATE

- **Proves:** REQ-MSG-RATE
- **Class:** boundary
- **Layer:** unit
- **Content:** The definition `messages.rate` has default 200, minimum 1, maximum 1,000,000, allows `off`, and carries seven non-empty texts; 0 and 1,000,001 are refused with the range sentence. At 1 the first distinct message is stored and the second dropped; at 1,000,000 20,000 distinct messages are all stored; with `off` 20,000 distinct messages are stored, no summary entry appears, and the fake clock has no armed timer. Lowering the live value from 200 to 100 on a full bucket allows 100 further distinct messages at the next emit, not 200; switching from `off` to 50 starts with a full bucket of 50. Catches a limit with a wrong range, a hit without effect, a bucket that ignores a live change, or an off switch that still counts.
- **State:** retired · **Status:** ⬜
