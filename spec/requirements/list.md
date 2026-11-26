# List

The virtual list shows lists from empty to 64-bit row counts, while one writer keeps adding rows and several readers
read slices in parallel. Network Inspector's packet list is the reference workload.

## User stories

- As an end user, I scroll a list of 100 million packets smoothly while new packets arrive, and jump to any row.
    → REQ-LIST-SCALE, REQ-LIST-FLUID, REQ-LIST-GROW
- As an application developer, I hand the list a row source and a row template, so that I get scrolling, selection,
    columns, and copying without writing them. → REQ-LIST-SOURCE

### List

- **REQ-LIST-SCALE** — The list shall show up to 2^63 − 1 rows without an element whose height depends on the row
    count, with its own scrolling whose step and scroll bar work at every size.
  - **Done when:** The sample list with 10^10 rows scrolls by wheel, drag of the scroll bar thumb, and keys from the first
    to the last row; the page contains no element taller than 10,000 px.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/ListLayout.cs`](../../NetworkInspector.BaseApp/Lists/ListLayout.cs) `ListLayout.Move`, `ListLayout.Max`; [`NetworkInspector.BaseApp/Lists/VirtualList.razor.js`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor.js) `observe`; [`NetworkInspector.BaseApp/Lists/ListInput.cs`](../../NetworkInspector.BaseApp/Lists/ListInput.cs) `ListInput`
- **REQ-LIST-FLUID** — Scrolling shall never show an empty frame: rows not read yet show as placeholders of their final
    height, and every input shall be answered within 200 ms while the source grows by 1,000,000 rows per second.
  - **Done when:** The UI test flings the 100-million-row list on desktop and at 320 px with touch while it grows; every
    frame shows rows or placeholders, and the position answers each input within 200 ms.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/VirtualList.razor.js`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor.js) `observe` (local shift, acknowledgement); [`NetworkInspector.BaseApp/Lists/RowCache.cs`](../../NetworkInspector.BaseApp/Lists/RowCache.cs) `RowCache<TItem>`
- **REQ-LIST-SOURCE** — The list shall read rows from a row source by ranges asynchronously, with bounded parallel
    reads, read-ahead around the view, and only current data; a failed range shall show the reason on its rows with a
    retry.
  - **Done when:** A source that fails one range shows `Could not read rows: …` on those rows; Retry reads them.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/RowCache.cs`](../../NetworkInspector.BaseApp/Lists/RowCache.cs) `RowCache<TItem>.Cover`, `RowCache<TItem>.Pump`, `RowCache<TItem>.Retry`
- **REQ-LIST-STORE** — The system shall offer a growing store with 64-bit indexes in which one writer appends while any
    number of readers read slices in parallel without locks and without ever seeing a torn or unpublished row.
  - **Done when:** A test appends 100,000,000 rows from one thread while eight threads read random slices; every read row
    equals the written value and no reader blocks the writer.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Rows/GrowingStore.cs`](../../NetworkInspector.BaseApp.Core/Rows/GrowingStore.cs) `GrowingStore<T>.Append`, `GrowingStore<T>.Read`
- **REQ-LIST-GROW** — While rows are added the list shall keep the shown rows in place, or follow the end when the user
    is at the end; replacing all rows shall keep the selected item when the source can find it.
  - **Done when:** At the end the list follows new rows; scrolled up it stays on the same rows while the count grows; after
    a replace the selected item is still selected.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/ListController.cs`](../../NetworkInspector.BaseApp/Lists/ListController.cs) `ListController<TItem>.ApplyChange`; [`NetworkInspector.BaseApp/Lists/PendingChange.cs`](../../NetworkInspector.BaseApp/Lists/PendingChange.cs) `PendingChange`
- **REQ-LIST-SELECT-KEPT** — When the list's rows are replaced, the list shall keep every selected row whose item the
    source still finds, a selection of all rows shall stay all rows, and a selected item that left the list or was
    never read, so the source cannot find it, shall leave the selection with a note that says how many selected rows left (extends REQ-LIST-GROW).
  - **Done when:** On Messages while the sample emits a message every second, the user selects two entries with
    Ctrl and three more with Shift; ten seconds later the same five entries are selected; Ctrl+A stays all rows while new
    ones arrive; on Jobs with a running job the same holds.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/ListController.cs`](../../NetworkInspector.BaseApp/Lists/ListController.cs) `ListController<TItem>._Replace`, [`NetworkInspector.BaseApp/Lists/ListSelection.cs`](../../NetworkInspector.BaseApp/Lists/ListSelection.cs) `ListSelection.OfRows`
- **REQ-LIST-SELECTED-COUNT** — The list shall show how many rows are selected only while two or more are.
  - **Done when:** With no row and with one row selected no count shows; with two selected the list reads
    `2 selected`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/VirtualList.razor`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor) `VirtualList`
- **REQ-LIST-ROW-HEIGHT** — The list shall support rows of different heights: up to a row-count threshold it shall
    position by exact measured heights; above it, by measured heights near the view and the average height elsewhere,
    without reading all rows.
  - **Done when:** A list of 1,000 rows of mixed heights scrolls to the last row exactly; a list of 10^9 rows of mixed
    heights scrolls by thumb to the middle within 200 ms and shows rows without overlap or gaps.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/ListController.cs`](../../NetworkInspector.BaseApp/Lists/ListController.cs) `ListController<TItem>.Measure`; [`NetworkInspector.BaseApp.Core/Rows/MeasuredRowHeights.cs`](../../NetworkInspector.BaseApp.Core/Rows/MeasuredRowHeights.cs) `MeasuredRowHeights`
- **REQ-LIST-SELECT** — The list shall select a row by click, tap, and keys, ranges by Shift, single rows by Ctrl or
    Cmd, all rows by Ctrl+A, and offer, in a list whose owner asks for it, a go-to-row input that works at every size.
  - **Done when:** The user selects rows 5 to 9 with Shift, adds row 20 with Ctrl, goes to row 9,999,999,999, and selects
    it.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/ListSelection.cs`](../../NetworkInspector.BaseApp/Lists/ListSelection.cs) `ListSelection`; [`NetworkInspector.BaseApp/Lists/ListController.cs`](../../NetworkInspector.BaseApp/Lists/ListController.cs) `ListController<TItem>.Pick`, `ListController<TItem>.GoTo`
- **REQ-LIST-GOTO-OPT-IN** — The go-to-row input shall show only in a list whose owner asks for it, and such a list shall
    show the number of each row; the base pages Plugins, Commands, Jobs, and Messages shall not show it (limits
    REQ-LIST-SELECT).
  - **Done when:** Plugins, Commands, Jobs, and Messages show no go-to-row input at 1920 px and at 390 px; the sample's
    Lists page shows a number on each row and the input, and going to row 9,999,999,999 shows that number on the selected
    row.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/VirtualList.razor.cs`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor.cs) `VirtualList<TItem>`
- **REQ-LIST-COLUMNS** — The list shall show columns with a header, widths changeable by dragging and by keys, a sort
    request from the header that the owner handles, and a card form per row where columns do not fit.
  - **Done when:** The user widens column Time by dragging and by keys, clicks the Size header and the owner sorts; at
    320 px each row shows as a card.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/ListColumn.razor.cs`](../../NetworkInspector.BaseApp/Lists/ListColumn.razor.cs) `ListColumn<TItem>`; [`NetworkInspector.BaseApp/Lists/VirtualList.razor.cs`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor.cs) `VirtualList<TItem>.ContainerRule`; [`NetworkInspector.BaseApp/Lists/ListController.cs`](../../NetworkInspector.BaseApp/Lists/ListController.cs) `ListController<TItem>.ResizeColumn`
- **REQ-LIST-COPY** — The list shall copy the selected rows as text, bounded by a copy limit with the hit sentence.
  - **Done when:** The user copies five selected rows and pastes five lines; copying all of 10^10 rows shows the hit
    sentence naming the limit.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/VirtualList.razor.cs`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor.cs) `VirtualList<TItem>._CopySelectionAsync`; [`NetworkInspector.BaseApp/Clipboard/ClipboardWriter.cs`](../../NetworkInspector.BaseApp/Clipboard/ClipboardWriter.cs) `ClipboardWriter`
- **REQ-LIST-A11Y** — The list shall tell assistive technology the row count, each row's position, and the column headers,
    and stay usable when the owner styles rows freely.
  - **Done when:** An accessibility scan of the sample list finds row positions and headers; a restyled list keeps the
    focus ring.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/VirtualList.razor`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor) `VirtualList<TItem>`; [`NetworkInspector.BaseApp/Lists/ListAria.cs`](../../NetworkInspector.BaseApp/Lists/ListAria.cs) `ListAria`
- **REQ-LIST-MANY** — Ten growing lists on one page shall each meet the input time of REQ-LIST-FLUID.
  - **Done when:** The sample's ten-list page grows all lists; the UI test scrolls each and measures input answers within
    200 ms.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Lists/VirtualList.razor.cs`](../../NetworkInspector.BaseApp/Lists/VirtualList.razor.cs) `VirtualList<TItem>` (per-list controller, cache, and module)
