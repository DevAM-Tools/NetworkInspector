// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

// The dashboard's browser half: it measures the dashboard and turns finished gestures into one bridge call each. It never decides
// the layout: the page computes the visible columns and the commands change the layout.
// Sync: argument order ↔ DashboardBridge (Measure, Move, Resize); the phone band ↔ html[data-band] and the ni:band event of
// wwwroot/shell.js (applyScale) and Styles/dashboard.css (@container ni-window, 46.5rem); the divider's layout width (--divider)
// ↔ DashboardView.DividerPx; the class names and data-* hooks ↔ DashboardPage.razor and WidgetFrame.razor.

/** Pointer travel in px before a header press becomes a drag. */
const DRAG_START = 6;

/** Divider travel in px per arrow key press. */
const KEY_STEP = 24;

/** Divider travel in px below which a press is a click, not a drag (a double click's own presses jitter by a pixel). */
const SPLIT_START = 2;

/** Controls inside a header that never start a drag; a popover in a header (the palette, the header menu) counts as one. */
const CONTROLS = "button, a, input, select, textarea, [role=button], [data-popover]";

/**
 * Opens a detached widget's window (a second open of the same name focuses it). Sync: DetachLauncher.
 * @param {string} url The address relative to the base URI.
 * @param {string} name The window name.
 * @returns {boolean} False when the browser blocked the window.
 */
export function openDetached(url, name) {
  const opened = window.open(url, name, "popup,width=1100,height=760");
  return opened !== null;
}

/**
 * Observes one dashboard until dispose.
 * @param {HTMLElement} dashboard The .ni-dash element.
 * @param {any} bridge The DotNetObjectReference of DashboardBridge.
 * @returns {{ dispose: () => void }} The handle.
 */
export function observe(dashboard, bridge) {
  let disposed = false;
  let frame = 0;
  let drag = null;
  let split = null;
  // Columns show outside the phone band (below it: one widget and the switcher). The band is the shell's (html[data-band]), so it
  // follows the UI scale; a document without it yet counts as wide, and the band event re-measures once it is set.
  const wide = { get matches() { return document.documentElement.dataset.band !== "phone"; } };

  // A call to the circuit; a closed circuit is no error here (the page goes away with it).
  const call = (name, ...args) => {
    if (!disposed) {
      bridge.invokeMethodAsync(name, ...args).catch(() => {});
    }
  };

  // 1. Measure: at most once per animation frame; the first one right away so the first interactive frame has the real width.
  const send = () => {
    const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
    call("Measure", dashboard.clientWidth, rem, !wide.matches);
  };
  const measure = () => {
    if (frame === 0 && !disposed) {
      frame = requestAnimationFrame(() => {
        frame = 0;
        send();
      });
    }
  };
  const resize = new ResizeObserver(measure);
  resize.observe(dashboard);
  window.addEventListener("ni:band", measure);
  // The UI scale lives in the style attribute of html (the root font size): a change re-measures the columns in rem.
  const scale = new MutationObserver(measure);
  scale.observe(document.documentElement, { attributes: true, attributeFilter: ["style"] });
  send();

  // The drop marker of a header drag: a 4 px accent bar before or after the column under the pointer.
  const marker = document.createElement("div");
  marker.className = "ni-drop-marker";
  marker.setAttribute("aria-hidden", "true");
  marker.hidden = true;
  dashboard.appendChild(marker);
  const place = (column, after) => {
    const box = column.getBoundingClientRect();
    const host = dashboard.getBoundingClientRect();
    marker.style.left = `${(after ? box.right : box.left) - host.left - 2}px`;
    marker.style.top = `${box.top - host.top}px`;
    marker.style.height = `${box.height}px`;
    marker.hidden = false;
  };
  const endDrag = () => {
    if (drag !== null) {
      drag.head.releasePointerCapture?.(drag.pointer);
      drag = null;
    }

    document.removeEventListener("keydown", onDragKey, true);
    marker.hidden = true;
  };

  // Escape during a header drag cancels it: the marker goes, the capture ends, and the pointer's release sends nothing. The
  // listener sits on the document for the drag only, because a press on a header leaves the focus outside the dashboard.
  const onDragKey = (event) => {
    if (event.key === "Escape" && drag !== null) {
      event.preventDefault();
      event.stopPropagation();
      endDrag();
    }
  };

  // 3. and 4. The divider: the widths, minimums, and shares of its two columns when a gesture starts.
  const pairOf = (divider) => {
    const left = divider.previousElementSibling;
    const right = divider.nextElementSibling;
    if (!left || !right || !left.matches(".ni-widget") || !right.matches(".ni-widget")) {
      return null;
    }

    const share = (column) => parseFloat(getComputedStyle(column).getPropertyValue("--share")) || 1;
    const min = (column) => parseFloat(getComputedStyle(column).minWidth) || 0;
    const leftShare = share(left);
    const rightShare = share(right);
    return {
      divider, left, right,
      leftPx: left.getBoundingClientRect().width, rightPx: right.getBoundingClientRect().width,
      minLeft: min(left), minRight: min(right), leftShare, rightShare, shares: leftShare + rightShare,
    };
  };

  // The new left width inside both minimums; the preview sets both shares, the bridge gets the left column's part of the pair.
  const apply = (pair, dx) => {
    const total = pair.leftPx + pair.rightPx;
    const leftPx = Math.min(Math.max(pair.leftPx + dx, pair.minLeft), total - pair.minRight);
    const part = leftPx / total;
    pair.left.style.setProperty("--share", String(pair.shares * part));
    pair.right.style.setProperty("--share", String(pair.shares * (1 - part)));
    return { changed: Math.abs(leftPx - pair.leftPx) >= 0.5, part };
  };
  const sendSplit = (pair, part) => call("Resize", pair.left.dataset.widgetId, pair.right.dataset.widgetId, part);

  const onDown = (event) => {
    if (event.button !== 0) {
      return;
    }

    const divider = event.target.closest(".ni-divider");
    if (divider && dashboard.contains(divider)) {
      const pair = pairOf(divider);
      if (pair) {
        split = { pair, x: event.clientX, pointer: event.pointerId, part: null, dx: 0 };
        divider.setPointerCapture(event.pointerId);
        event.preventDefault();
      }

      return;
    }

    // 2. A press on a header outside its controls may become a drag.
    const head = event.target.closest(".ni-widget-head");
    if (!head || !dashboard.contains(head) || event.target.closest(CONTROLS)) {
      return;
    }

    const column = head.closest(".ni-widget");
    drag = { id: column.dataset.widgetId, head, x: event.clientX, y: event.clientY, pointer: event.pointerId, active: false, target: null, after: false };
    head.setPointerCapture(event.pointerId);
    document.addEventListener("keydown", onDragKey, true);
  };

  const onMove = (event) => {
    if (split !== null && event.pointerId === split.pointer) {
      split.dx = event.clientX - split.x;
      split.part = apply(split.pair, split.dx).part;
      return;
    }

    if (drag === null || event.pointerId !== drag.pointer) {
      return;
    }

    if (!drag.active && Math.hypot(event.clientX - drag.x, event.clientY - drag.y) < DRAG_START) {
      return;
    }

    // The mark sits at the edge of the column under the pointer where the widget lands: its left edge over the left half, its right
    // edge over the right half. Over the dragged column itself, or outside every column, there is no mark and no target.
    drag.active = true;
    const under = document.elementFromPoint(event.clientX, event.clientY)?.closest(".ni-widget");
    if (under && dashboard.contains(under) && under.dataset.widgetId !== drag.id) {
      const box = under.getBoundingClientRect();
      drag.target = under.dataset.widgetId;
      drag.after = event.clientX > box.left + (box.width / 2);
      place(under, drag.after);
    } else {
      drag.target = null;
      marker.hidden = true;
    }
  };

  const onUp = (event) => {
    if (split !== null && event.pointerId === split.pointer) {
      const { pair, part, dx } = split;
      split.pair.divider.releasePointerCapture?.(event.pointerId);
      split = null;

      // A press that travelled less than SPLIT_START is a click (also each press of a double click): it restores the preview and
      // sends nothing, so a double click logs only its own resize.
      if (Math.abs(dx) < SPLIT_START) {
        pair.left.style.setProperty("--share", String(pair.leftShare));
        pair.right.style.setProperty("--share", String(pair.rightShare));
        return;
      }

      if (part !== null && Math.abs((part * (pair.leftPx + pair.rightPx)) - pair.leftPx) >= 0.5) {
        sendSplit(pair, part);
      }

      return;
    }

    if (drag !== null && event.pointerId === drag.pointer) {
      const { active, id, target, after } = drag;
      endDrag();

      // One Move per finished gesture; a press without movement sends nothing.
      if (active && target !== null) {
        call("Move", id, target, after);
      }
    }
  };

  // A double click on a divider gives both neighbors the same share of their pair: one Resize with the left part 0.5 (the bridge
  // takes the left column's part of the pair). A pair already even sends nothing.
  const onDoubleClick = (event) => {
    const divider = event.target.closest?.(".ni-divider");
    if (!divider || !dashboard.contains(divider)) {
      return;
    }

    const pair = pairOf(divider);
    if (!pair || Math.abs(pair.leftShare - pair.rightShare) <= pair.shares * 1e-9) {
      return;
    }

    event.preventDefault();
    pair.left.style.setProperty("--share", String(pair.shares / 2));
    pair.right.style.setProperty("--share", String(pair.shares / 2));
    sendSplit(pair, 0.5);
  };

  const onKey = (event) => {
    const divider = event.target.closest?.(".ni-divider");
    if (!divider || !dashboard.contains(divider) || (event.key !== "ArrowLeft" && event.key !== "ArrowRight")) {
      return;
    }

    event.preventDefault();
    const pair = pairOf(divider);
    if (pair) {
      // Each press that changes the width sends one Resize; a press at a minimum sends nothing.
      const { changed, part } = apply(pair, event.key === "ArrowLeft" ? -KEY_STEP : KEY_STEP);
      if (changed) {
        sendSplit(pair, part);
      }
    }
  };

  const onCancel = (event) => {
    if (split !== null && split.pointer === event.pointerId) {
      const { pair } = split;
      pair.left.style.setProperty("--share", String(pair.leftShare));
      pair.right.style.setProperty("--share", String(pair.rightShare));
      split = null;
    }

    if (drag !== null && drag.pointer === event.pointerId) {
      endDrag();
    }
  };

  dashboard.addEventListener("pointerdown", onDown);
  dashboard.addEventListener("pointermove", onMove);
  dashboard.addEventListener("pointerup", onUp);
  dashboard.addEventListener("pointercancel", onCancel);
  dashboard.addEventListener("keydown", onKey);
  dashboard.addEventListener("dblclick", onDoubleClick);

  return {
    dispose() {
      disposed = true;
      if (frame !== 0) {
        cancelAnimationFrame(frame);
      }

      resize.disconnect();
      scale.disconnect();
      window.removeEventListener("ni:band", measure);
      dashboard.removeEventListener("pointerdown", onDown);
      dashboard.removeEventListener("pointermove", onMove);
      dashboard.removeEventListener("pointerup", onUp);
      dashboard.removeEventListener("pointercancel", onCancel);
      dashboard.removeEventListener("keydown", onKey);
      dashboard.removeEventListener("dblclick", onDoubleClick);
      document.removeEventListener("keydown", onDragKey, true);
      marker.remove();
    },
  };
}
