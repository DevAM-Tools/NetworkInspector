# Tests — List

Cards that prove the virtual list, its row sources, and the growing store, from empty lists to 10^10 rows.

### TEST-LIST-SCALE

- **Proves:** REQ-LIST-SCALE
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's Lists page is set to 10,000,000,000 rows (`Rows in the list`) at 1920 x 1080. The journey presses End,
    then Home, drags the scroll bar thumb to the bottom and back to the top, then turns the wheel one notch. End and the
    thumb at the bottom show row 10,000,000,000 as the last visible row, Home and the thumb at the top show row 1 first,
    one notch moves the first visible row by the same count as a native 1,000-row reference list (± 1 row), and no element
    of the page has a bounding height above 10,000 px. Catches a scroll space that grows with the row count, a step that
    scales with size, and an overflow of the row index near the end.
- **Out:** 0, 1, and 2 rows (TEST-LIST-SCALE-EMPTY); forged position reports from the browser (TEST-LIST-REPORT-TRUST).
- **State:** active · **Status:** ✅

### TEST-LIST-SCALE-EMPTY

- **Proves:** REQ-LIST-SCALE
- **Class:** collection
- **Layer:** UI
- **Content:** The sample's Lists page is set to 0, then 1, then 2 rows. At 0 rows the list shows its empty text, no row
    and no scroll bar thumb, and End, Page Down, and the wheel change nothing; at 1 row End and Home both show row 1; at 2
    rows End shows row 2 as the last visible row with no blank row below it. Catches a position one row past the end, a
    division by zero in the thumb size, and a thumb on an empty list.
- **State:** active · **Status:** ✅

### TEST-LIST-REPORT-TRUST

- **Proves:** REQ-LIST-SCALE
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** A list position input over a source of 1,000 rows receives forged browser reports: row -1, row
    9,223,372,036,854,775,807, offset `NaN`, offset -1e308, a viewport height of 100,000 px with 1 px rows, and a sequence
    number older than the last acknowledged one. Each report is clamped to a position inside rows 0 to 999 or refused
    without an exception, no range beyond the count is read, and the stale sequence number changes nothing. Catches an
    overflow in a double-to-long cast and reads driven by values the browser can forge.
- **State:** active · **Status:** ✅

### TEST-LIST-FLUID

- **Proves:** REQ-LIST-FLUID
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's growing list holds 100,000,000 rows and grows by 1,000,000 rows per second; the test runs with
    `[NotInParallel]`. At 1920 x 1080 the journey sends 20 wheel events per second for 3 s and drags the thumb with one
    `pointermove` per frame for 1 s; at 320 x 568 in a touch context it flings with CDP `Input.dispatchTouchEvent`
    (touchStart, 30 touchMove with explicit timestamps, touchEnd). A per-animation-frame sample inside the page finds every
    frame covered top to bottom by rows or placeholders of their final height (each row top within 0.5 px of the previous
    bottom), and every input is acknowledged by the list within 200 ms of its event `timeStamp`. Catches empty frames
    while rows are read, placeholders that jump when rows arrive, and a server round trip that lags behind the finger.
- **Out:** ten lists at once (TEST-LIST-MANY).
- **State:** active · **Status:** ✅

### TEST-LIST-SOURCE

- **Proves:** REQ-LIST-SOURCE
- **Class:** error
- **Layer:** UI
- **Content:** The sample's faulty source fails rows 100 to 109 with the reason `disk gone` and reads all other rows. The
    journey scrolls rows 95 to 115 into view, then heals the source and clicks Retry on row 100. Before Retry rows 100 to
    109 show `Could not read rows: disk gone` with a Retry button while rows 95 to 99 and 110 to 115 show their data; after
    Retry rows 100 to 109 show their data. Catches a failed range that stays blank or spinning, a failure that spreads to
    neighboring rows, and a Retry that reads nothing.
- **Out:** read-ahead around the view: code test of `RowCache` in Step 23 (a view of rows 1,000 to 1,050 requests the
    ranges before and after it); stale reads (TEST-LIST-SOURCE-CURRENT); the parallel-read bound (TEST-LIST-LIMIT-READS).
- **State:** active · **Status:** ✅

### TEST-LIST-SOURCE-CURRENT

- **Proves:** REQ-LIST-SOURCE
- **Class:** concurrency
- **Layer:** unit
- **Content:** A `RowCache<long>` reads from a source whose reads wait on a gate; a read of rows 0 to 99 of generation 1 is in
    flight when the source replaces all rows (generation 2) and the view jumps to row 5,000. The gate opens. The cache
    drops the generation-1 rows, cancels the read of the left range, and serves rows 0 to 99 only from a new read of
    generation 2. Catches old rows shown after a replace and reads for ranges the view already left.
- **State:** active · **Status:** ✅

### TEST-LIST-LIMIT-READS

- **Proves:** REQ-LIST-SOURCE
- **Class:** boundary
- **Layer:** unit
- **Content:** A `RowCache<long>` needs 8 ranges from a source whose reads wait on a gate. With `ui.listReadsParallel` at
    its default 4, exactly 4 reads are in flight and the fifth starts only when one ends; at 1, exactly 1; at `off`, all 8
    are in flight at once; the value 65 is refused by the settings problem sentence naming `ui.listReadsParallel` and its
    range 1 to 64. Catches an unbounded read flood from fast scrolling and an off value that still caps.
- **State:** active · **Status:** ✅

### TEST-LIST-STORE

- **Proves:** REQ-LIST-STORE
- **Class:** concurrency
- **Layer:** unit
- **Content:** One writer thread appends 100,000,000 values to a `GrowingStore<int>`, row i holding `i % 2,147,483,629 + 1`
    (never 0), while eight reader threads read random slices of 1 to 10,000 rows below the `Count` they just read; the
    test carries the slow marker and runs with `[NotInParallel]`. Every value read equals the written one, no read
    returns a default 0, and the writer's time with eight readers stays within 1.5 times its time alone (best of up to five
    rounds, ending at the first round within the bound, each measuring alone and with readers right after each other, so
    both halves see the same load of the machine). Catches unpublished rows seen by readers, a wrong chunk or directory index across the 1,526 chunks, and a
    lock or wait that lets readers block the writer.
- **Out:** indexes at 2^32 and above need 4 GiB of rows: code test of the chunk and directory index split in Step 15;
    torn rows of a multi-word type (TEST-LIST-STORE-TORN).
- **State:** active · **Status:** ✅

### TEST-LIST-STORE-TORN

- **Proves:** REQ-LIST-STORE
- **Class:** concurrency
- **Layer:** unit
- **Content:** One writer appends 10,000,000 rows of a 16-byte struct `(long A, long B)` with `B = ~A` to a `GrowingStore`
    while eight readers read slices and the indexer `this[long]` below the current `Count`. Every row read satisfies
    `B == ~A` and `A` equals its index. Catches a `Count` published before the row is fully written.
- **State:** active · **Status:** ✅

### TEST-LIST-GROW

- **Proves:** REQ-LIST-GROW
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's growing list grows by 1,000,000 rows per second and the user is at the end; the test runs with
    `[NotInParallel]`. The last visible row rises with the count in three samples 300 ms apart; after one wheel notch up
    the first visible row index and its top stay unchanged while the count grows by at least 1,000,000; End resumes
    following. The user selects row 42, the sample's `Reverse order` replaces all rows, and the same item is still
    selected and visible at the same height in the view. Catches rows that drift while rows are added, a follow mode that
    never stops or never resumes, and a selection lost on replace.
- **Out:** count and generation pairing under growth (TEST-LIST-GROW-CONSISTENT).
- **State:** active · **Status:** ✅

### TEST-LIST-GROW-CONSISTENT

- **Proves:** REQ-LIST-GROW
- **Class:** concurrency
- **Layer:** unit
- **Content:** A `GrowingStoreRowSource<long>` with a notify interval of 10 ms wraps a store that one writer fills at
    1,000,000 rows per second for 300 ms, with one replace in the middle; four readers call `ReadAsync` for ranges taken
    from the latest `Changed` notice. Every `RowSourceChange` has a count not below the previous one of its generation,
    never pairs a new count with an old generation, and no read returns rows at or beyond the count it was asked under.
    Catches a count and generation that pair wrongly and reads past the published count.
- **State:** active · **Status:** ✅

### TEST-LIST-SELECT-KEPT

- **Proves:** REQ-LIST-SELECT-KEPT
- **Class:** collection
- **Layer:** unit
- **Content:** A list controller of 1,000 rows has rows 5 to 9 selected by Shift and row 20 by Ctrl, with row 20 active. A replace that adds 3 rows at the top keeps the same items selected at rows 8 to 12 and 23 and the active item active; a replace that drops the item of row 6 leaves it out of the selection; a selection of all rows is all rows of the new count. A Shift range over rows 0 to 50,000 of which only the first 200 were read keeps the read rows it still finds and the list says how many selected rows left. Catches a selection that collapses to one row and rows dropped without a word.
- **State:** active · **Status:** ✅

### TEST-LIST-SELECT-KEPT-PAGE

- **Proves:** REQ-LIST-SELECT-KEPT
- **Class:** happy
- **Layer:** UI
- **Content:** On Messages the user selects two entries with Ctrl; then the sample emits ten messages, each after the list shows the previous one (a new generation, waited for by condition, no sleep); after them both are still selected and Copy puts both lines on the clipboard seam; on Jobs with a running job the same holds for two jobs. Catches a page whose refresh drops the selection.
- **State:** active · **Status:** ✅

### TEST-LIST-SELECTED-COUNT

- **Proves:** REQ-LIST-SELECTED-COUNT
- **Class:** boundary
- **Layer:** UI
- **Content:** With no row selected and with one row selected the list shows no count; with two it reads `2 selected`; back to one, the count is gone. Catches a count that says what the highlight shows.
- **State:** active · **Status:** ✅

### TEST-LIST-ROW-HEIGHT

- **Proves:** REQ-LIST-ROW-HEIGHT
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's mixed-height list shows rows of one, two, and three text lines; the test runs with
    `[NotInParallel]`. With 1,000 rows, End shows row 1,000 with its bottom within 0.5 px of the view bottom; with
    1,000,000,000 rows, a thumb drag to the middle shows rows around row 500,000,000 (± 1 %) within 200 ms, each row top
    within 0.5 px of the previous bottom. Catches an exact mode that misses the last row, an estimate mode that reads every
    row, and overlaps or gaps between rows of different heights.
- **Out:** forged measured heights (0, negative, `NaN`, 10^9 px): code test of the `MeasuredRowHeights.Report` guard in
    Step 15; the switch at the threshold (TEST-LIST-ROW-HEIGHT-THRESHOLD).
- **State:** active · **Status:** ✅

### TEST-LIST-ROW-HEIGHT-THRESHOLD

- **Proves:** REQ-LIST-ROW-HEIGHT
- **Class:** boundary
- **Layer:** unit
- **Content:** A `MeasuredRowHeights(20)` receives reports for every row: rows 0 to 49,999 at 20 px and rows 50,000 onward
    at 40 px. At a count of 100,000 (`MeasuredRowHeights.ExactThreshold`) and a 1,000 px viewport, `FromScrollFraction(0.5)`
    returns row 62,487 with offset 20 px (the exact sum); at 100,001 rows it returns row 50,000 ± 1 (`row / count`). Catches
    an off-by-one at the threshold and an exact sum computed above it.
- **State:** active · **Status:** ✅

### TEST-LIST-SELECT

- **Proves:** REQ-LIST-SELECT
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's Lists page shows 10,000,000,000 rows. The user clicks row 5, Shift-clicks row 9, Ctrl-clicks row
    20 (Cmd on macOS), types 9,999,999,999 into the go-to input, presses Enter and Space, then presses Ctrl+A; at 320 x 568
    a tap selects row 3. Rows 5 to 9 and 20 carry `aria-selected="true"` after the clicks, row 9,999,999,999 is in view,
    focused, and selected after go-to, the selection count reads 10,000,000,000 after Ctrl+A, and the tap selects only row
    3. Catches ranges that lose a row, a go-to that fails above 2^53 or 2^31, and touch that cannot select.
- **Out:** go-to of 0 or beyond the count: code test of the go-to input in Step 23.
- **State:** active · **Status:** ✅

### TEST-LIST-COLUMNS

- **Proves:** REQ-LIST-COLUMNS
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's Lists page shows columns No., Time, Size, Description of the frame, and Info at 1920 x 1080. The user drags the right edge
    of the Time header 80 px to the right, focuses that edge and presses ArrowRight once, then clicks the Size header; at
    320 x 568 the page is opened again. Time widens by 80 px ± 1 and then by one key step, the sample receives the sort
    request and shows the smallest Size first with `aria-sort="ascending"` on the header, and at 320 px every row shows as
    a card with label and value pairs and no horizontal page scroll. Catches resizing that works only by mouse, a sort the
    list does itself instead of the owner, and clipped columns on a phone.
- **State:** active · **Status:** ✅

### TEST-LIST-COPY

- **Proves:** REQ-LIST-COPY
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's Lists page shows 10,000,000,000 rows and the browser context grants clipboard read. The user
    selects rows 5 to 9 and presses Ctrl+C, then presses Ctrl+A and Ctrl+C. The clipboard holds five lines equal to the
    `CopyText` of rows 5 to 9 in order; the copy of all rows shows the hit sentence naming `ui.copyRows`,
    10,000,000,000 rows, and the limit 10,000, and leaves the clipboard unchanged. Catches a copy in click order, a
    silently cut copy, and an attempt to build 10^10 lines.
- **Out:** at, over, and off of the limit (TEST-LIST-LIMIT-COPY).
- **State:** active · **Status:** ✅

### TEST-LIST-LIMIT-COPY

- **Proves:** REQ-LIST-COPY
- **Class:** boundary
- **Layer:** UI
- **Content:** The sample starts with `--set ui.copyRows=5`, then again with `--set ui.copyRows=off`. With 5, copying 5
    selected rows puts 5 lines on the clipboard and copying 6 rows shows the hit sentence naming `ui.copyRows`, 6 rows,
    and the limit 5, with the clipboard unchanged; with `off`, copying 20,000 rows (above the default 10,000) puts 20,000
    lines on the clipboard. Catches an off-by-one at the limit and an off that still bounds.
- **State:** active · **Status:** ✅

### TEST-LIST-A11Y

- **Proves:** REQ-LIST-A11Y
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's Lists page shows 10,000,000,000 rows with columns, and its styled-list variant uses an
    application stylesheet that sets row backgrounds, borders, and `outline: none` on rows. With the list scrolled to row
    5,000,000,000, a Playwright ARIA snapshot (no extra scanner) finds the list's accessible name and one `columnheader`
    per column, and the attributes read with `GetAttributeAsync` show `data-count` 10000000000 and `aria-rowcount`
    `-1` (browsers keep the row count as a 32-bit value, so a count above 2,147,483,647 is announced as unknown); the active
    row's `aria-description` reads `Row 5,000,000,001 of 10,000,000,000`, and rows above 2,147,483,647 carry no
    `aria-rowindex`. On a list of 1,000 rows the same reads show `aria-rowcount` 1000 and `aria-rowindex` equal to each
    rendered row's position. In the styled variant the focused row still shows a visible focus ring after ArrowDown. Catches
    positions that restart at 1 per rendered window, a row count that is not a value assistive technology can hold,
    and owner styles that remove the focus ring.
- **State:** active · **Status:** ✅

### TEST-LIST-MANY

- **Proves:** REQ-LIST-MANY
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's Ten lists page grows all ten lists by 1,000,000 rows per second each; the test runs with
    `[NotInParallel]`. The journey scrolls each list by five wheel notches and five Page Down presses. Every input of every
    list is acknowledged within 200 ms of its event `timeStamp`, measured inside the page. Catches a shared reader or
    render path that serializes the lists and per-list work that grows with the number of lists.
- **State:** active · **Status:** ✅

### TEST-LIST-GOTO-OPT-IN

- **Proves:** REQ-LIST-GOTO-OPT-IN
- **Class:** absence
- **Layer:** UI
- **Content:** At 1920 px and at 390 px the pages Plugins, Commands, Jobs, and Messages show no go-to-row input and no row numbers. The Lists page of the sample shows a number on each row and the input; going to row 9,999,999,999 selects the row that shows that number. Catches a go-to-row input on a list whose rows have no number.
- **State:** active · **Status:** ✅

### TEST-LIST-GOTO-NUMBERS

- **Proves:** REQ-LIST-GOTO-OPT-IN
- **Class:** boundary
- **Layer:** UI
- **Content:** A list with go-to-row grows from 10 to 1,000,000 rows while the user reads it: every shown row carries its number, the number column widens without cutting digits, row 1 and the last row can be reached by the input, and 0 and a number above the count are refused with the allowed range. Catches numbers that are cut or drift from the row they name.
- **State:** active · **Status:** ✅
