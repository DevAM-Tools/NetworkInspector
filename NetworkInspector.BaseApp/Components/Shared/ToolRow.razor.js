// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

// The fold of a tool row: when the tools do not fit, those of the lowest priority hide (equal priorities: the later declared one
// first) until the rest and the More button fit, and the More button shows; the row reports the hidden ids to its component, whose
// More menu lists them from its data. Behavior only: the hidden attribute selects what Styles/shell.css hides. The row's width never
// depends on its tools (flex basis 0), so a measure cannot feed itself. Perf: one measure per resize of the row or change of its
// tools, coalesced into one animation frame; nothing runs per frame otherwise, and the report crosses to the server only when the
// hidden set changed. Sync: ToolRow.razor (data-tool, data-priority, .ni-tool-row-more), ToolRow.razor.cs (ToolRowBridge.Folded),
// ToolOrder.cs (the same rank), Styles/shell.css (.ni-tool-row > [hidden]).

const attached = new WeakMap();

/** The tool buttons of a row, in declaration order. */
function toolsOf(root) {
  return [...root.querySelectorAll(':scope > [data-tool]')];
}

/** The tools ranked as ToolOrder.Fold ranks them: priority descending, declaration order within equal priorities. */
function rank(tools) {
  return tools
    .map((tool, index) => ({ tool, index, priority: Number.parseInt(tool.getAttribute('data-priority') || '0', 10) || 0 }))
    .sort((a, b) => (b.priority - a.priority) || (a.index - b.index));
}

/** Measures the tools with every one shown and hides the lowest ranked ones that do not fit, keeping room for the More button. */
function measure(entry) {
  entry.frame = 0;
  const { root, more } = entry;
  if (!root.isConnected) {
    return;
  }

  // Every tool and the More button show while measuring; the marks change within this task, so no frame paints the state between.
  const tools = toolsOf(root);
  tools.forEach((tool) => { tool.hidden = false; });
  more.hidden = false;
  const room = root.clientWidth;
  const gap = parseFloat(getComputedStyle(root).columnGap) || 0;
  const ranked = rank(tools);
  const widths = new Map(tools.map((tool) => [tool, tool.getBoundingClientRect().width]));
  const button = more.getBoundingClientRect().width;

  // Half a pixel of slack: subpixel layout must not fold a tool that fits exactly.
  let all = gap * Math.max(0, tools.length - 1);
  widths.forEach((width) => { all += width; });
  let keep = tools.length;
  if (all > room + 0.5) {
    keep = 0;
    let used = 0;
    for (const { tool } of ranked) {
      const next = used + (keep > 0 ? gap : 0) + widths.get(tool);
      if (next + gap + button > room + 0.5) {
        break;
      }

      used = next;
      keep++;
    }
  }

  const folded = new Set(ranked.slice(keep).map(({ tool }) => tool));
  tools.forEach((tool) => { tool.hidden = folded.has(tool); });
  more.hidden = folded.size === 0;
  report(entry, ranked.slice(keep).map(({ tool }) => tool.getAttribute('data-tool')));
}

/** Sends the hidden ids to the component when they changed since the last report. */
function report(entry, ids) {
  const key = ids.join('\n');
  if (key === entry.reported) {
    return;
  }

  entry.reported = key;
  entry.bridge.invokeMethodAsync('Folded', ids).catch(() => {
    // The circuit is gone: the row leaves with the page.
  });
}

/** Schedules one measure in the next animation frame. */
function schedule(entry) {
  if (!entry.frame) {
    entry.frame = requestAnimationFrame(() => measure(entry));
  }
}

/** Starts the fold of one tool row: `root` is the row, `bridge` the component's ToolRowBridge. */
export function attach(root, bridge) {
  const more = root ? root.querySelector(':scope > .ni-tool-row-more') : null;
  if (!more || !bridge || attached.has(root)) {
    return;
  }

  const entry = { root, more, bridge, reported: '', frame: 0, resize: null, tools: null };
  entry.resize = new ResizeObserver(() => schedule(entry));
  entry.resize.observe(root);

  // A tool that appears or leaves changes the widths; the hidden marks this module sets are attributes and do not count.
  entry.tools = new MutationObserver(() => schedule(entry));
  entry.tools.observe(root, { childList: true });
  attached.set(root, entry);
  measure(entry);
}

/** Stops the fold of one tool row. */
export function detach(root) {
  const entry = root ? attached.get(root) : null;
  if (!entry) {
    return;
  }

  entry.resize.disconnect();
  entry.tools.disconnect();
  if (entry.frame) {
    cancelAnimationFrame(entry.frame);
  }

  attached.delete(root);
}
