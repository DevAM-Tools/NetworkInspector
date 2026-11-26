// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

// The browser side of VirtualList: input becomes queued bridge calls, rendered rows shift at once by the pixels not yet answered,
// and the server's answer (data-seq) drops what it acknowledged. The server owns the position; this module never decides a row.
// Sync: data-probes ↔ VirtualList.razor (VirtualList._ProbesFlag); function and argument order ↔ ListBridge (Scroll, Jump, Press, Pick, Menu, Measure, ResizeColumn, RowTip); key names ↔
// ListInput.TryReadKey; modifier bits ↔ ListInput.ReadModifiers; the data-seq protocol ↔ ListController.Acknowledged; data-col-widths
// and data-col-mins (px) ↔ VirtualList._ColumnPx; --ni-cols ↔ VirtualList._ColumnsCss and Styles/lists.css.

const TAP_SLOP = 6;            // px a pointer may move and still be a tap
const LONG_PRESS = 500;        // ms a touch is held for the row menu
const MOMENTUM_START = 0.3;    // px/ms a released pan needs for momentum
const MOMENTUM_DECAY = 325;    // ms time constant of the momentum decay
const MOMENTUM_STOP = 0.02;    // px/ms below which momentum stops
const FRAME_CAP = 50;          // ms a momentum frame step may cover at most
const SAMPLE_WINDOW = 100;     // ms of pan samples the release speed uses
const MENU_GUARD = 1000;       // ms after a long-press menu during which the browser's own contextmenu event is ignored

/** The modifier bits of an event: Shift 1, Toggle (Ctrl or Cmd) 2, Alt 4. */
function modifierBits(event) {
  return (event.shiftKey ? 1 : 0) | (event.ctrlKey || event.metaKey ? 2 : 0) | (event.altKey ? 4 : 0);
}

/** The list key name of a keyboard event, or null for a key the list leaves alone. */
function keyName(event) {
  const toggle = event.ctrlKey || event.metaKey;
  if (toggle && (event.key === 'a' || event.key === 'A')) {
    return 'SelectAll';
  }

  if (toggle && (event.key === 'c' || event.key === 'C')) {
    return 'Copy';
  }

  switch (event.key) {
    case 'ArrowUp': return 'Up';
    case 'ArrowDown': return 'Down';
    case 'PageUp': return 'PageUp';
    case 'PageDown': return 'PageDown';
    case 'Home': return 'Home';
    case 'End': return 'End';
    case ' ': return 'Space';
    case 'Enter': return 'Enter';
    default: return null;
  }
}

/** Starts the module of one list; returns its handle. One closure per list, no globals. */
export function observe(list, bridge) {
  const viewport = list.querySelector('.ni-list-viewport');
  const track = list.querySelector('.ni-list-track');
  const thumb = list.querySelector('.ni-list-thumb');
  const coarse = window.matchMedia('(pointer: coarse)');
  const abort = new AbortController();
  const on = (target, type, handler, options) => target.addEventListener(type, handler, { ...options, signal: abort.signal });
  const queue = [];   // calls not sent yet
  const sent = [];    // calls sent and not acknowledged
  let sequence = 0;
  let inFlight = false;
  let stopped = false;
  let localShare = null;
  let gesture = null;
  let drag = null;
  let momentum = 0;
  let swallowClick = false;
  let menuAt = -Infinity;
  let sizes = '';

  // Probe output for UI tests (data-pending, ni-list-ack) only when the run turned it on: the server renders data-probes from
  // WebRegistrations.ListProbes, which is fixed for the run, so one read at the start holds.
  const probes = list.dataset.probes === 'true';

  // Measuring: the view height, the fixed row height (0 while no row is rendered), and the root font size.
  const viewHeight = () => viewport.clientHeight;
  const rem = () => parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
  const rowPx = () => {
    if (list.dataset.heights !== 'fixed') {
      return 0;
    }

    // A read row: a placeholder takes the height the server last learned, a card its natural height.
    const row = list.querySelector('.ni-list-row[data-state="ready"]') || list.querySelector('.ni-list-row[data-index]');
    return row ? row.getBoundingClientRect().height : 0;
  };
  const lineHeight = () => parseFloat(getComputedStyle(list).lineHeight) || 16;

  /** Sends the next queued call; one call in flight, first in first out. */
  function pump() {
    if (inFlight || stopped || queue.length === 0) {
      return;
    }

    const call = queue.shift();
    call.seq = ++sequence;
    sent.push(call);
    inFlight = true;
    send(call).then(() => {
      inFlight = false;
      pump();
    }, () => {
      // The circuit is gone: nothing is sent afterwards.
      stopped = true;
      inFlight = false;
    });
  }

  /** The bridge call of one queued input. */
  function send(call) {
    const view = viewHeight();
    const row = rowPx();
    const root = rem();
    switch (call.kind) {
      case 'scroll': return bridge.invokeMethodAsync('Scroll', call.seq, call.px, view, row, root);
      case 'jump': return bridge.invokeMethodAsync('Jump', call.seq, call.share, view, row, root);
      case 'press': return bridge.invokeMethodAsync('Press', call.seq, call.key, call.times, call.mods);
      case 'pick': return bridge.invokeMethodAsync('Pick', call.seq, call.row, call.mods);
      case 'measure': return bridge.invokeMethodAsync('Measure', call.seq, call.row, call.heights);
      case 'resize': return bridge.invokeMethodAsync('ResizeColumn', call.seq, call.column, call.width);
      default: return bridge.invokeMethodAsync('Menu', call.seq, call.row, call.x, call.y);
    }
  }

  /** Queues an input: scrolls merge, equal presses merge into times, a jump drops queued scrolls and jumps. */
  function enqueue(call) {
    if (stopped) {
      return;
    }

    const last = queue[queue.length - 1];
    if (call.kind === 'scroll' && last && last.kind === 'scroll') {
      last.px += call.px;
      last.time = Math.min(last.time, call.time);
    } else if (call.kind === 'press' && last && last.kind === 'press' && last.key === call.key && last.mods === call.mods) {
      last.times += 1;
      last.time = Math.min(last.time, call.time);
    } else if (call.kind === 'jump') {
      for (let i = queue.length - 1; i >= 0; i--) {
        if (queue[i].kind === 'scroll' || queue[i].kind === 'jump') {
          call.time = Math.min(call.time, queue[i].time);
          queue.splice(i, 1);
        }
      }

      queue.push(call);
    } else {
      queue.push(call);
    }

    place();
    pump();
  }

  /** Reports the sizes when they changed (a scroll of 0 px carries them). */
  function reportSizes() {
    const now = `${viewHeight()}|${rowPx()}|${rem()}`;
    if (now !== sizes) {
      sizes = now;
      enqueue({ kind: 'scroll', px: 0, time: performance.now() });
    }
  }

  /** Places the rendered rows: the server's anchor and offset minus the pixels not yet answered, kept inside the rendered rows. */
  function place() {
    const rows = list.querySelector('.ni-list-window');
    if (rows) {
      let pending = 0;
      for (const call of sent) {
        pending += call.kind === 'scroll' ? call.px : 0;
      }

      for (const call of queue) {
        pending += call.kind === 'scroll' ? call.px : 0;
      }

      const anchor = rows.querySelector(`[data-index="${list.dataset.anchor}"]`);
      const offset = parseFloat(list.dataset.offset || '0') || 0;
      let y = -(anchor ? anchor.offsetTop : 0) - offset - pending;

      // Never show blank space: the window's top stays at or above the view top, its bottom at or below the view bottom.
      const view = viewHeight();
      y = Math.min(0, Math.max(y, Math.min(0, view - rows.offsetHeight)));
      rows.style.setProperty('--ni-y', `${y}px`);
    }

    // Probe: the calls not answered yet (the server never renders this attribute, so a render keeps it).
    if (probes) {
      list.dataset.pending = String(sent.length + queue.length);
    }

    placeThumb();
  }

  /** Places the thumb from the server's share (or the share being dragged). */
  function placeThumb() {
    const height = track.clientHeight;
    const share = localShare ?? (parseFloat(list.dataset.share || '0') || 0);
    const length = Math.min(height, Math.max(coarse.matches ? 44 : 24, (parseFloat(list.dataset.thumb || '0') || 0) * height));
    thumb.style.height = `${length}px`;
    thumb.style.transform = `translateY(${Math.max(0, share * (height - length))}px)`;
    return length;
  }

  /** Drops acknowledged calls, reports their latency, and places the rows before the paint. */
  function acknowledge() {
    const acknowledged = parseInt(list.dataset.seq || '0', 10);
    while (sent.length > 0 && sent[0].seq <= acknowledged) {
      const call = sent.shift();
      if (call.kind === 'resize') {
        clearPreview();
      }

      // Probe: the latency of each answered call.
      if (probes) {
        list.dispatchEvent(new CustomEvent('ni-list-ack', { detail: { seq: call.seq, kind: call.kind, latency: performance.now() - call.time } }));
      }
    }

    if (localShare !== null && !drag && !sent.some((call) => call.kind === 'jump') && !queue.some((call) => call.kind === 'jump')) {
      localShare = null;
    }

    // A new UI scale changes the row height without resizing the view: the sizes are compared after every answer.
    reportSizes();
    measure();
    place();
  }

  // Measured heights (measured mode): after each answer the rendered rows that are read are measured, and each contiguous run whose
  // heights differ from the last report is sent once. The reported heights are forgotten when the rows are replaced (generation).
  const measured = new Map();
  let measuredGeneration = '';
  function measure() {
    if (list.dataset.heights !== 'measured' || stopped) {
      return;
    }

    if (list.dataset.generation !== measuredGeneration || measured.size > 8192) {
      measured.clear();
      measuredGeneration = list.dataset.generation;
    }

    let run = null;
    const flush = () => {
      if (run && run.changed) {
        enqueue({ kind: 'measure', row: run.first, heights: run.heights, time: performance.now() });
      }

      run = null;
    };
    for (const row of list.querySelectorAll('.ni-list-window > .ni-list-row')) {
      if (row.dataset.state !== 'ready') {
        flush();
        continue;
      }

      const height = row.getBoundingClientRect().height;
      const index = row.dataset.index;
      const changed = Math.abs((measured.get(index) ?? -1) - height) > 0.25;
      measured.set(index, height);
      if (!run) {
        run = { first: index, heights: [], changed: false };
      }

      run.heights.push(height);
      run.changed = run.changed || changed;
    }

    flush();
  }

  const mutations = new MutationObserver(acknowledge);
  mutations.observe(list, { attributes: true, attributeFilter: ['data-seq', 'data-anchor', 'data-offset', 'data-share', 'data-first'] });
  mutations.observe(viewport, { childList: true, subtree: true });
  const resizes = new ResizeObserver(() => {
    reportSizes();
    place();
  });
  resizes.observe(viewport);
  on(coarse, 'change', placeThumb);

  // The view never scrolls natively: when the browser scrolls it anyway (find in page, scrollIntoView of a row, a focus move), the
  // distance becomes a scroll step of the list and the native offset goes back to 0, so the rows stay where the browser put them.
  on(viewport, 'scroll', () => {
    const dy = viewport.scrollTop;
    if (dy === 0) {
      return;
    }

    viewport.scrollTop = 0;
    enqueue({ kind: 'scroll', px: dy, time: performance.now() });
  });

  // Wheel: pixels as given, lines × line height, pages × view; Ctrl+wheel is zoom and stays the browser's.
  on(list, 'wheel', (event) => {
    if (event.ctrlKey) {
      return;
    }

    event.preventDefault();
    const scale = event.deltaMode === 1 ? lineHeight() : event.deltaMode === 2 ? viewHeight() : 1;
    const px = event.deltaY * scale;
    if (px !== 0) {
      enqueue({ kind: 'scroll', px, time: event.timeStamp });
    }
  }, { passive: false });

  /** Stops a running momentum. */
  function stopMomentum() {
    cancelAnimationFrame(momentum);
    momentum = 0;
  }

  /** Continues a released pan with a decaying speed (px/ms, positive = toward the end). */
  function startMomentum(speed) {
    let velocity = speed;
    let last = performance.now();
    const frame = (now) => {
      const step = Math.min(FRAME_CAP, now - last);
      last = now;
      velocity *= Math.exp(-step / MOMENTUM_DECAY);
      if (Math.abs(velocity) < MOMENTUM_STOP) {
        momentum = 0;
        return;
      }

      enqueue({ kind: 'scroll', px: velocity * step, time: now });
      momentum = requestAnimationFrame(frame);
    };
    momentum = requestAnimationFrame(frame);
  }

  // Pointer on rows: a tap or click picks, a touch or pen pan moves rows, a held touch opens the menu. A mouse never drags rows.
  on(list, 'pointerdown', (event) => {
    if (event.target.closest('.ni-list-track, .ni-list-head') || event.target.closest('button, input, a')) {
      return;
    }

    list.focus({ preventScroll: true });
    stopMomentum();
    if (event.pointerType === 'mouse' && event.button !== 0) {
      return;
    }

    const row = event.target.closest('.ni-list-row');
    gesture = {
      id: event.pointerId, type: event.pointerType, x: event.clientX, y: event.clientY, lastY: event.clientY,
      samples: [{ t: event.timeStamp, y: event.clientY }], moved: false, menu: false,
      row: row ? row.dataset.index : null, mods: modifierBits(event), timer: 0,
    };
    if (event.pointerType !== 'mouse') {
      list.setPointerCapture(event.pointerId);
      const held = gesture;
      held.timer = setTimeout(() => {
        if (gesture === held && !held.moved && held.row !== null) {
          held.menu = true;
          swallowClick = true;
          menuAt = performance.now();
          enqueue({ kind: 'menu', row: held.row, x: held.x, y: held.y, time: performance.now() });
        }
      }, LONG_PRESS);
    }
  });

  on(list, 'pointermove', (event) => {
    if (!gesture || gesture.id !== event.pointerId) {
      return;
    }

    if (!gesture.moved && Math.hypot(event.clientX - gesture.x, event.clientY - gesture.y) > TAP_SLOP) {
      gesture.moved = true;
      clearTimeout(gesture.timer);
    }

    if (gesture.type === 'mouse' || !gesture.moved) {
      return;
    }

    const dy = event.clientY - gesture.lastY;
    gesture.lastY = event.clientY;
    gesture.samples.push({ t: event.timeStamp, y: event.clientY });
    while (gesture.samples.length > 2 && event.timeStamp - gesture.samples[0].t > SAMPLE_WINDOW) {
      gesture.samples.shift();
    }

    if (dy !== 0) {
      enqueue({ kind: 'scroll', px: -dy, time: event.timeStamp });
    }
  });

  const endGesture = (event, cancelled) => {
    if (!gesture || gesture.id !== event.pointerId) {
      return;
    }

    const ended = gesture;
    gesture = null;
    clearTimeout(ended.timer);
    if (cancelled || ended.menu) {
      return;
    }

    if (!ended.moved) {
      if (ended.row !== null) {
        enqueue({ kind: 'pick', row: ended.row, mods: ended.mods, time: event.timeStamp });
      }

      return;
    }

    // Momentum from the speed of the last 100 ms, measured with the events' own time stamps.
    const first = ended.samples[0];
    const last = ended.samples[ended.samples.length - 1];
    const span = last.t - first.t;
    const speed = span > 0 ? -(last.y - first.y) / span : 0;
    if (ended.type !== 'mouse' && Math.abs(speed) >= MOMENTUM_START) {
      startMomentum(speed);
    }
  };
  on(list, 'pointerup', (event) => endGesture(event, false));
  on(list, 'pointercancel', (event) => endGesture(event, true));

  // The click after a long-press menu is swallowed, so it neither picks nor reaches the menu.
  on(list, 'click', (event) => {
    if (swallowClick) {
      swallowClick = false;
      event.preventDefault();
      event.stopPropagation();
    }
  }, { capture: true });

  // Right click (and the browser's own long-press event shortly after ours) opens the row menu.
  on(list, 'contextmenu', (event) => {
    event.preventDefault();
    if (performance.now() - menuAt < MENU_GUARD) {
      return;
    }

    const row = event.target.closest('.ni-list-row');
    enqueue({ kind: 'menu', row: row ? row.dataset.index : '', x: event.clientX, y: event.clientY, time: event.timeStamp });
  });

  // A double click on a row is Enter on that row (its first click picked it), only when the owner listens (data-enter).
  // Sync: VirtualList.OnEnter (the page's Enter handler), DetailsPanel (Enter and double click open the details).
  on(list, 'dblclick', (event) => {
    const target = event.target instanceof Element ? event.target : null;
    const row = target ? target.closest('.ni-list-row') : null;
    if (!row || !list.contains(row) || list.dataset.enter !== 'true' || target.closest('button, a, input, [data-list-more]')) {
      return;
    }

    event.preventDefault();
    enqueue({ kind: 'press', key: 'Enter', times: 1, mods: 0, time: event.timeStamp });
  });

  // The More button of a card ([data-list-more], one listener for every row): the same row menu as a right click, placed below the
  // button. Sync: VirtualList.razor and EntryList.razor (data-list-more).
  on(list, 'click', (event) => {
    const more = event.target instanceof Element ? event.target.closest('[data-list-more]') : null;
    const row = more ? more.closest('.ni-list-row') : null;
    if (!row || !list.contains(row)) {
      return;
    }

    event.preventDefault();
    event.stopPropagation();
    const box = more.getBoundingClientRect();
    enqueue({ kind: 'menu', row: row.dataset.index, x: box.left, y: box.bottom, time: event.timeStamp });
  });

  // Thumb: an own drag that keeps the grab offset; a press in the track jumps there.
  on(thumb, 'pointerdown', (event) => {
    event.preventDefault();
    event.stopPropagation();
    list.focus({ preventScroll: true });
    thumb.setPointerCapture(event.pointerId);
    drag = { id: event.pointerId, grab: event.clientY - thumb.getBoundingClientRect().top };
  });
  on(thumb, 'pointermove', (event) => {
    if (!drag || drag.id !== event.pointerId) {
      return;
    }

    jumpTo(event.clientY - drag.grab, event.timeStamp);
  });
  const endDrag = (event) => {
    if (drag && drag.id === event.pointerId) {
      drag = null;
    }
  };
  on(thumb, 'pointerup', endDrag);
  on(thumb, 'pointercancel', endDrag);
  on(track, 'pointerdown', (event) => {
    if (event.target === thumb) {
      return;
    }

    event.preventDefault();
    list.focus({ preventScroll: true });
    jumpTo(event.clientY - placeThumb() / 2, event.timeStamp);
  });

  /** Jumps so the thumb's top is at a client y. */
  function jumpTo(top, time) {
    const box = track.getBoundingClientRect();
    const room = box.height - placeThumb();
    localShare = room > 0 ? Math.min(1, Math.max(0, (top - box.top) / room)) : 0;
    enqueue({ kind: 'jump', share: localShare, time });
  }

  // Column resize: a drag on a header's separator previews the widths at once (on the view and the header, so the server's next
  // render of the root does not undo it) and sends one ResizeColumn on release; keys on the focused separator change the width
  // by one rem, Home and End go to the minimum and the widest the view allows. Sync: data-col-widths, data-col-mins (px) and
  // --ni-cols ↔ VirtualList.razor.cs (_ColumnPx, _ColumnsCss).
  let resize = null;
  const pxList = (text) => (text || '').split(' ').filter((part) => part.length > 0).map(Number);
  const headerOf = (column) => list.querySelector(`.ni-list-colhead[data-column="${column}"]`);
  function widest(column) {
    const minimums = pxList(list.dataset.colMins);
    const row = list.querySelector('.ni-list-headrow');
    let others = 0;
    minimums.forEach((minimum, index) => {
      others += index === column ? 0 : minimum;
    });
    return Math.max(minimums[column] || 1, (row ? row.clientWidth : viewport.clientWidth) - others);
  }

  function clampWidth(column, width) {
    const minimum = pxList(list.dataset.colMins)[column] || 1;
    return Math.min(widest(column), Math.max(minimum, width));
  }

  function preview(column, width) {
    const widths = pxList(list.dataset.colWidths);
    const minimums = pxList(list.dataset.colMins);
    widths[column] = width;
    const template = widths.map((value, index) => index === widths.length - 1
      ? `minmax(${minimums[index]}px, 1fr)`
      : `minmax(${minimums[index]}px, ${value}px)`).join(' ');
    viewport.style.setProperty('--ni-cols', template);
    const head = list.querySelector('.ni-list-head');
    if (head) {
      head.style.setProperty('--ni-cols', template);
    }
  }

  function clearPreview() {
    viewport.style.removeProperty('--ni-cols');
    const head = list.querySelector('.ni-list-head');
    if (head) {
      head.style.removeProperty('--ni-cols');
    }
  }

  function resizeTo(column, width, time) {
    const clamped = clampWidth(column, width);
    preview(column, clamped);
    enqueue({ kind: 'resize', column, width: clamped, time });
  }

  on(list, 'pointerdown', (event) => {
    const handle = event.target.closest('.ni-list-colresize');
    if (!handle) {
      return;
    }

    event.preventDefault();
    const column = Number(handle.dataset.column);
    const header = headerOf(column);
    handle.setPointerCapture(event.pointerId);
    resize = { id: event.pointerId, column, x: event.clientX, start: header ? header.getBoundingClientRect().width : 0, width: null };
  });
  on(list, 'pointermove', (event) => {
    if (!resize || resize.id !== event.pointerId) {
      return;
    }

    resize.width = clampWidth(resize.column, resize.start + (event.clientX - resize.x));
    preview(resize.column, resize.width);
  });
  const endResize = (event) => {
    if (!resize || resize.id !== event.pointerId) {
      return;
    }

    const ended = resize;
    resize = null;
    if (ended.width !== null) {
      resizeTo(ended.column, ended.width, event.timeStamp);
    }
  };
  on(list, 'pointerup', endResize);
  on(list, 'pointercancel', endResize);
  on(list, 'keydown', (event) => {
    const handle = event.target instanceof Element ? event.target.closest('.ni-list-colresize') : null;
    if (!handle) {
      return;
    }

    const column = Number(handle.dataset.column);
    const header = headerOf(column);
    const now = header ? header.getBoundingClientRect().width : 0;
    const step = rem();
    const target = event.key === 'ArrowRight' ? now + step
      : event.key === 'ArrowLeft' ? now - step
        : event.key === 'Home' ? 0
          : event.key === 'End' ? Number.MAX_SAFE_INTEGER
            : null;
    if (target === null) {
      return;
    }

    event.preventDefault();
    resizeTo(column, target, event.timeStamp);
  });

  // Keys on the focused list (not on the go-to input or a Retry button); Alt combinations pass through.
  on(list, 'keydown', (event) => {
    if (event.target !== list || event.altKey) {
      return;
    }

    if (event.key === 'ContextMenu' || (event.key === 'F10' && event.shiftKey)) {
      event.preventDefault();
      const active = list.querySelector('.ni-list-row[data-active="true"]');
      const box = (active || list).getBoundingClientRect();
      enqueue({ kind: 'menu', row: active ? active.dataset.index : '', x: box.left, y: box.bottom, time: event.timeStamp });
      return;
    }

    // Enter belongs to the list only when its owner listens (data-enter); otherwise it keeps its default.
    const key = keyName(event);
    if (key === null || (key === 'Enter' && list.dataset.enter !== 'true')) {
      return;
    }

    event.preventDefault();
    enqueue({ kind: 'press', key, times: 1, mods: modifierBits(event), time: event.timeStamp });
  });

  // The tooltip layer of shell.js asks a row's tip through the list element (one function per list, none per row); it is called
  // only when a row tip shows. Sync: tipOf in shell.js (__niRowTip), ListBridge.RowTip.
  list.__niRowTip = (row) => bridge.invokeMethodAsync('RowTip', String(row ?? ''));

  reportSizes();
  place();
  return {
    /** Ends the module: listeners and observers go, nothing is sent afterwards. */
    dispose() {
      delete list.__niRowTip;
      stopped = true;
      stopMomentum();
      abort.abort();
      mutations.disconnect();
      resizes.disconnect();
    },

    /** Focuses the list (after go-to). */
    focusList() {
      list.focus({ preventScroll: true });
    },
  };
}
