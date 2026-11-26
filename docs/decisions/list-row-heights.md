<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — List positions anchored at a row, exact heights only below a threshold

**Status:** accepted

**Context:** A virtual list shows up to hundreds of millions of rows of a store that keeps growing, and rows may differ in
height (a wrapped text, a detail line). A scroll bar needs a fraction of the whole list; the exact fraction needs the sum of
every row height, which costs memory and time in proportion to the count and is mostly estimates anyway, because only the rows
near the view were ever rendered and measured.

**Decision:** A position is the row at the top and its offset (`ListPosition`), never a pixel total. `MeasuredRowHeights` is
exact up to `ExactThreshold` (100,000) rows: two Fenwick trees hold the measured heights and the count of measured rows, an
unmeasured row counts at the running average of all reports, and a fraction maps back by one descent of the trees
(O(log n)). Above the threshold the scroll bar maps `row / count`, and the heights of the last reported window (up to 4,096
rows) serve the rows near the view. `FixedRowHeights` keeps one height; its total is a double, exact below 2^53 px (Sync: the
precision note of `FixedRowHeights`).

The list (`VirtualList`) owns its scrolling on this model: the server holds the position, renders a window of at most 1,000
rows around it, and the browser module shifts the rendered rows at once by the pixels the server has not answered yet; an
answer carries the sequence number of the last input it processed, and the module drops what it acknowledged. No element
height depends on the count, so 2^63 − 1 rows scroll like 1,000. A replace of all rows keeps the reference item where the
source finds it again: the keyboard item when read, else the top row (the reading place), at the same pixel distance from
the view top; without it the selection is dropped and the view keeps its row index, so a list at its top stays at its top.

**Rejected:** A global sum of all heights for every count — memory and time per row of a list that may hold 10^8 rows, and its
value is an estimate beyond the measured rows · A fixed height only — rows of a different height would be cut or leave gaps ·
The framework `Virtualize` or native scrolling — both need a scroll space whose height grows with the count, which ends at the
browser's element limit (about 33.5 million px).

**Consequences:** Below the threshold the thumb follows the real heights. Above it the thumb moves by rows, so a part of tall
rows scrolls slower than its pixels; the list clamps the last page itself (`ListLayout.Max`). Invalid measurements (not
finite, outside 1 to 100,000 px) are skipped and counted. The list reports heights from the browser after each render (only
runs of read rows whose heights changed; the list refuses a report with a height outside 1 to 10,000 px or outside the
rendered window) and keeps the anchor row in place, so the rows on screen never jump when a report arrives.

**Enforced in:** `MeasuredRowHeights` in [MeasuredRowHeights.cs](../../NetworkInspector.BaseApp.Core/Rows/MeasuredRowHeights.cs),
`FixedRowHeights` in [RowHeights.cs](../../NetworkInspector.BaseApp.Core/Rows/RowHeights.cs),
`ListLayout` in [ListLayout.cs](../../NetworkInspector.BaseApp/Lists/ListLayout.cs), `ListController.ApplyChange` in
[ListController.cs](../../NetworkInspector.BaseApp/Lists/ListController.cs).
