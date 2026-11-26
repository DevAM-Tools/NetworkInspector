// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

// The fold of the status bar: the row stays one line. With every item at its natural width, the items of the highest priority stay
// while they fit (equal priorities: the earlier declared one first); the next item stays too, squeezed to the rest of the row with
// an ellipsis, when at least minSqueezeEm of room is left; the others hide. The item of the highest priority always stays: its
// max-width caps it at the row's width, so it always fits, its text cut with an ellipsis when the row is narrower than it.
// Behavior only: the hidden and data-squeeze attributes select what Styles/shell.css hides and
// shrinks. The row's width never depends on its items (flex basis 0 in the footer), so a measure cannot feed itself. Perf: one
// measure per resize of the row or change of its items (a text, an item that comes or goes), coalesced into one animation frame;
// nothing runs per frame otherwise and nothing crosses to the server. Sync: StatusBar.razor (data-priority, .ni-status-item),
// Styles/shell.css (.ni-status-row > [hidden], .ni-status-item[data-squeeze]).

const attached = new WeakMap();

/** The least room, in em of the row's font, worth showing a squeezed item in: less shows only an ellipsis. Internal tuning. */
const minSqueezeEm = 4;

/** The items of a row, in declaration order (the component renders them by priority). */
function itemsOf(root) {
  return [...root.querySelectorAll(':scope > .ni-status-item')];
}

/** The items ranked by priority descending, declaration order within equal priorities. */
function rank(items) {
  return items
    .map((item, index) => ({ item, index, priority: Number.parseInt(item.getAttribute('data-priority') || '0', 10) || 0 }))
    .sort((a, b) => (b.priority - a.priority) || (a.index - b.index));
}

/** Measures every item at its natural width and marks which stay, which squeeze, and which hide. */
function measure(entry) {
  entry.frame = 0;
  const { root } = entry;
  if (!root.isConnected) {
    return;
  }

  // Every item shows unsqueezed while measuring; the marks change within this task, so no frame paints the state between.
  const items = itemsOf(root);
  items.forEach((item) => {
    item.hidden = false;
    item.removeAttribute('data-squeeze');
  });
  const room = root.clientWidth;
  const style = getComputedStyle(root);
  const gap = parseFloat(style.columnGap) || 0;
  const least = (parseFloat(style.fontSize) || 0) * minSqueezeEm;
  const widths = new Map(items.map((item) => [item, item.getBoundingClientRect().width]));

  // Half a pixel of slack: subpixel layout must not drop an item that fits exactly.
  let used = 0;
  let kept = 0;
  let squeezed = null;
  for (const { item } of rank(items)) {
    const start = used + (kept > 0 ? gap : 0);
    if (start + widths.get(item) <= room + 0.5) {
      used = start + widths.get(item);
      kept++;
      continue;
    }

    if (room - start >= least) {
      squeezed = item;
      kept++;
    }

    break;
  }

  const shown = new Set(rank(items).slice(0, kept).map(({ item }) => item));
  items.forEach((item) => { item.hidden = !shown.has(item); });
  if (squeezed) {
    squeezed.setAttribute('data-squeeze', '');
  }
}

/** Schedules one measure in the next animation frame. */
function schedule(entry) {
  if (!entry.frame) {
    entry.frame = requestAnimationFrame(() => measure(entry));
  }
}

/** Starts the fold of the status row `root`. */
export function attach(root) {
  if (!root || attached.has(root)) {
    return;
  }

  const entry = { root, frame: 0, resize: null, items: null };
  entry.resize = new ResizeObserver(() => schedule(entry));
  entry.resize.observe(root);

  // An item that comes or goes, or a text that changes, changes the widths; the marks this module sets are attributes and do not
  // count.
  entry.items = new MutationObserver(() => schedule(entry));
  entry.items.observe(root, { childList: true, subtree: true, characterData: true });
  attached.set(root, entry);
  measure(entry);
}

/** Stops the fold of the status row `root`. */
export function detach(root) {
  const entry = root ? attached.get(root) : null;
  if (!entry) {
    return;
  }

  entry.resize.disconnect();
  entry.items.disconnect();
  if (entry.frame) {
    cancelAnimationFrame(entry.frame);
  }

  attached.delete(root);
}
