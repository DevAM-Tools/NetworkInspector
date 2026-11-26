<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — The base component sheet is one layer that every application rule wins over

**Status:** accepted

**Context:** Applications built on the base must be able to adopt the base look, adjust it, or replace it. Blazor's scoped
`.razor.css` bundles cannot be layered and cannot be swapped for another sheet, and selectors of low specificity still lose or
win by accident against application rules of the same specificity.

**Decision:** The base component styles are embedded files (`NetworkInspector.BaseApp/Styles/*.css`) served as one sheet
`/_base/base.css` inside `@layer ni-base { … }`. Every unlayered rule of an application wins over every base rule, whatever its
specificity. The values come from the token sheet `/_base/tokens.css` (`StyleValues`), which stays when an application replaces
the component sheet (`StyleBuilder.ReplaceStylesheet`).

**Rejected:** Scoped bundles for base components — neither layered nor replaceable · Low-specificity selectors (`:where(…)`) —
order and specificity accidents remain · A theme switch by swapping whole sheets — the first frame would flash.

**Consequences:** Base components have no `.razor.css` files; their classes start with `.ni-`. Every length, color, and duration in
`Styles/*.css` is a `var(--…)` token (a test scans the served sheets). Breakpoints are literal query conditions (custom
properties cannot drive a query), kept in step with the `StyleValues` constants by a `Sync:` pair.
The breakpoints are `@container ni-window (min-width: …rem)` queries against the window container on `body`, so the layout bands
follow the UI scale ([README § Style values](../../NetworkInspector.BaseApp/README.md#style-values)).

**Enforced in:** `BaseStylesheet` and `StyleAssets` in [StyleAssets.cs](../../NetworkInspector.BaseApp/Styling/StyleAssets.cs),
`StyleBuilder` in [StyleBuilder.cs](../../NetworkInspector.BaseApp/Styling/StyleBuilder.cs).
