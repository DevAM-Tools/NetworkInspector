<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — A tooltip lives only while its target is pointed at

**Status:** accepted

**Context:** The base shows one tooltip below the element under the pointer. The project's web rules ask that a tooltip stay
open while the pointer rests on the tooltip itself, so a person can move onto a long tooltip to read it. A tooltip that takes
the pointer covers the next control: in rails, menus, and tool rows the next control lies directly below the tooltip, and it
could not be clicked until the pointer left the tooltip again.

**Decision:** A tooltip opens on hover and on keyboard focus of its target, closes with `Escape`, and hides as soon as the
pointer leaves the target. The tooltip never takes the pointer (`pointer-events: none`), so the control below it always takes
the next click. This is a deliberate exception to the "stays open while pointed at" rule of the web rules (owner, 2026-11-23).

**Rejected:** The tooltip takes the pointer with a short grace time — it blocks the next control of every menu and list ·
The tooltip stays while the pointer is inside its area but lets clicks through — two tooltips compete for the same pointer and
the owner wants the simple rule.

**Consequences:** Text in a tooltip cannot be selected or read while the pointer moves away from its target. A text that must
stay readable belongs in the element itself or in the details panel, not only in a tooltip.

**Enforced in:** `initTooltips` in [shell.js](../../NetworkInspector.BaseApp/wwwroot/shell.js), `.ni-tip` in
[foundation.css](../../NetworkInspector.BaseApp/Styles/foundation.css).
