// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

// The behavior of the shell: tooltips, menu links, focus traps, menus, the context menu, toasts, copy, appearance (with the
// shown UI scale and the layout band of the window), and the reconnect notice. One module per document: the script tag of
// Tooltip.razor starts the delegated listeners with the document; ShellScript imports the same URL, so both share this state.
// CSS owns layout; this file owns behavior and names the band (html[data-band]) that the CSS container queries also follow.

import { writeText } from "./clipboard.js";

// Tooltips: one element per document serves every [data-tip] element and every text cut with an ellipsis: no per-element
// handler, so a long list pays nothing per row. Hover waits --tip-delay, keyboard focus shows at once, touch waits --long-press
// and hides 1.5 s after release.
// A cut text needs no mark: when the pointer rests (or focus arrives), the target is the nearest marked element, else the nearest
// of the node and its next three ancestors whose computed text-overflow is ellipsis and whose content is wider than its box.
// Perf: no element carries a handler or an attribute for it; the check runs when the pointer crosses into an element or focus
// arrives and reads the computed style and two layout values of at most four elements.
// Every tip is bounded to tipChars characters and tipLines lines; a longer text ends with a line break and the note that the
// text continues, which ShellScript.SetTipNoteAsync writes into data-more of #ni-tip in the window's language.
// Computed tips: an element with data-tip-source asks the window (ShellCallbacks.TipText) when its tip shows, and a row of a list
// with data-tip-rows asks the list (ListBridge.RowTip through the list element's __niRowTip); the answer shows only while the same
// target is still wanted (the pointer left or focus moved: nothing). A list with keyboard focus shows the tip of its active row
// (aria-activedescendant) and follows it while keys move it.

/** The most characters a tip shows. Sync: Components/Shared/TooltipBound.cs (Characters). */
const tipChars = 600;

/** The most lines a tip shows. Sync: Components/Shared/TooltipBound.cs (Lines). */
const tipLines = 12;

/** How many ancestors above the pointer's node the cut-text detection checks (the cell around a text span, for example). */
const cutDepth = 3;

let timer = 0;
let hideTimer = 0;
let current = null;

/** Whether a pointer is pressed: focus that a press moves shows no descendant's tip, because the pointer names the target. */
let pressing = false;

/** Whether the last input was a key (not a pointer press): only then does a moved active row of a focused list show its tip. */
let byKeyboard = false;

/** Whether the shown (or awaited) tip came from keyboard focus or keys: only focus leaving, Escape, or a real pointer move onto
 *  another target hides it. */
let fromKeys = false;

/** Where the pointer last moved (client px), from pointermove; null before the first move. */
let lastMove = null;

/** The element the pointer currently rests on (null when the pointer left). */
let hovered = null;

/** A menu entry or Exit control whose tooltip was shown by touch long press; the trailing click is swallowed so it does not run. */
let touchTipTarget = null;
let touchSwallowTimer = 0;

/** The target whose computed tip is awaited; an answer for another target (or after hide) is dropped. */
let wanted = null;

/** Watches aria-activedescendant of the focused element while it has focus (one observer per document). */
let activeWatch = null;

/** Reads a duration token (ms or s) from the root, in milliseconds. */
function duration(name, fallback) {
  const text = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
  if (text.endsWith('ms')) {
    return parseFloat(text);
  }

  if (text.endsWith('s')) {
    return parseFloat(text) * 1000;
  }

  return fallback;
}

/** Whether an element's text is cut by an ellipsis now: styled to ellipsize and its content wider than its box. */
function isCut(element) {
  return element.scrollWidth > element.clientWidth && getComputedStyle(element).textOverflow === 'ellipsis';
}

/** A computed answer as a tip text: a string stays, anything else (null, a failed call) becomes no tip. */
function asked(call) {
  return call.then((answer) => (typeof answer === 'string' ? answer : ''), () => '');
}

/** The fact tooltip of an entry list fact ([data-fact-index]): the entry at that position of the data-fact-tips JSON array on its
 *  own entry list's root, or '' when the list has none, the entry is no string, or the attribute is no array. Sync:
 *  Lists/EntryList.razor (data-fact-tips, data-fact-index) and EntryList.FactTips. */
function factTipOf(element) {
  const index = Number(element.getAttribute('data-fact-index'));
  // The nearest entry list decides: a list without tips inside the expanded part of another list must not borrow its tips.
  const raw = element.closest('.ni-entry-list')?.getAttribute('data-fact-tips');
  if (!raw || !Number.isInteger(index) || index < 0) {
    return '';
  }

  try {
    const tips = JSON.parse(raw);
    return Array.isArray(tips) && typeof tips[index] === 'string' ? tips[index] : '';
  } catch {
    return '';
  }
}

/** The tip text of an element: its own text while truncated ([data-tip-overflow] or a detected cut text; a fact of an entry list
 *  shows its fact tooltip while it is not cut), its data-tip, the window's answer for its data-tip-source, for a card's More
 *  button ([data-list-more]) the data-more-tip of its list, or for a list row the list's row tip (else its first cut cell). A
 *  computed text is a promise of the text. */
function tipOf(element) {
  if (element.hasAttribute('data-tip-overflow')) {
    // The cut text wins: the person first needs the part the ellipsis hides; the fact's meaning comes when it shows whole.
    if (element.scrollWidth > element.clientWidth) {
      return element.textContent;
    }

    return element.hasAttribute('data-fact-index') ? factTipOf(element) : '';
  }

  if (element.hasAttribute('data-tip')) {
    return element.getAttribute('data-tip') || '';
  }

  if (element.hasAttribute('data-tip-source')) {
    return callbacks ? asked(callbacks.invokeMethodAsync('TipText', element.getAttribute('data-tip-source') || '')) : '';
  }

  if (element.matches('[data-list-more]')) {
    // The More button of a list card: the one text on its list root, never an attribute per row. Sync: VirtualList.razor
    // (data-more-tip), EntryList.razor (data-list-more), and the icon-only check of NetworkInspector.BaseApp.UiTest A11yScan.
    const list = element.closest('[data-more-tip]');
    return list ? list.getAttribute('data-more-tip') || '' : '';
  }

  if (element.matches('.ni-list-row[data-index]')) {
    // Sync: __niRowTip is set by VirtualList.razor.js (observe) on a list rendered with data-tip-rows.
    const list = element.closest('[data-tip-rows]');
    if (list && typeof list.__niRowTip === 'function') {
      return asked(list.__niRowTip(element.dataset.index));
    }

    const cut = cutInside(element);
    return cut ? cut.textContent : '';
  }

  return isCut(element) ? element.textContent : '';
}

/** The element whose tip shows for an event target: the nearest marked element, else the nearest cut text of the node and its
 *  next cutDepth ancestors, else the row under it in a list with row tips; null when there is none. */
function targetOf(node) {
  if (!(node instanceof Element)) {
    return null;
  }

  let marked = node.closest('[data-tip], [data-tip-overflow], [data-tip-source]');
  while (marked && marked.hasAttribute('data-tip-overflow') && !tipOf(marked)) {
    marked = marked.parentElement
      ? marked.parentElement.closest('[data-tip], [data-tip-overflow], [data-tip-source]')
      : null;
  }

  if (marked) {
    return marked;
  }

  // Perf: the More button of a list card takes its text from the list root (data-more-tip), so no row carries a tip attribute.
  const more = node.closest('[data-list-more]');
  if (more && more.closest('[data-more-tip]')) {
    return more;
  }

  let element = node;
  for (let level = 0; element && level <= cutDepth; level++) {
    if (isCut(element)) {
      return element;
    }

    element = element.parentElement;
  }

  // Perf: one attribute on the list, none on its rows; the row is found only now, when the pointer crosses into it.
  const row = node.closest('.ni-list-row[data-index]');
  return row && row.closest('[data-tip-rows]') ? row : null;
}

/** The active row of a focused element that names one (aria-activedescendant of a list), or null. */
function activeRowOf(element) {
  const id = element instanceof Element ? element.getAttribute('aria-activedescendant') : null;
  return id ? document.getElementById(id) : null;
}

/** The first cut text inside `element` in document order, for keyboard focus on an element without a tip of its own (a list,
 *  a menu entry around its label); null when none is cut. Cost: one walk of the focused element's subtree per focus. */
function cutInside(element) {
  if (!(element instanceof Element)) {
    return null;
  }

  for (const inner of element.querySelectorAll('*')) {
    if (inner.hasAttribute('data-tip-overflow') ? inner.scrollWidth > inner.clientWidth : isCut(inner)) {
      return inner;
    }
  }

  return null;
}

/** Bounds a tip text to tipChars characters and tipLines lines; a cut text ends with a line break and `note`.
 *  Invariant: the cut never splits a surrogate pair, so the tip never shows half a character. */
function boundTip(text, note) {
  let end = Math.min(text.length, tipChars);
  let lines = 1;
  for (let index = 0; index < end; index++) {
    if (text.charCodeAt(index) === 10 && ++lines > tipLines) {
      end = index;
      break;
    }
  }

  if (end >= text.length) {
    return text;
  }

  const last = text.charCodeAt(end - 1);
  if (last >= 0xd800 && last <= 0xdbff) {
    end--;
  }

  return `${text.slice(0, end)}\n${note}`;
}

/** Writes the note that ends a bounded tip (data-more of #ni-tip), in the window's language; called by ShellScript when the
 *  language applies. */
export function setTipNote(text) {
  const tip = document.getElementById('ni-tip');
  if (tip) {
    tip.setAttribute('data-more', String(text ?? ''));
  }
}

/** Shows the tip of `target` below it (above when it does not fit), clamped 6 px inside the viewport.
 *  Security: the text goes in as textContent, never as markup, so a tip of an element's text or of data-tip cannot inject. */
function show(target, text = tipOf(target)) {
  if (!text) {
    return;
  }

  // A computed text shows when it arrives, and only while the same target is still wanted.
  if (typeof text !== 'string') {
    wanted = target;
    text.then((answer) => {
      if (wanted === target) {
        wanted = null;
        place(target, answer);
      }
    });
    return;
  }

  place(target, text);
}

/** Whether two DOMRect-like boxes overlap (positive intersection area). */
function boxesOverlap(a, b) {
  return !(a.right <= b.left || a.left >= b.right || a.bottom <= b.top || a.top >= b.bottom);
}

/** Places a tooltip for an entry inside a menu list or drawer so it never overlaps its entry or open submenu. */
function placeMenuTip(target, box, size, margin) {
  const drawer = target.closest('.ni-drawer');
  const menu = target.closest('[role="menu"]');
  const vw = window.innerWidth;
  const vh = window.innerHeight;
  const clampTop = (t) => Math.max(margin, Math.min(t, vh - size.height - margin));
  const clampLeft = (l) => Math.max(margin, Math.min(l, vw - size.width - margin));
  if (menu && !drawer) {
    const mBox = menu.getBoundingClientRect();
    const sub = target.getAttribute('aria-expanded') === 'true'
      ? target.parentElement?.querySelector(':scope > [role="menu"]:not([hidden])')
      : null;
    const subBox = sub ? sub.getBoundingClientRect() : null;
    const rightFirst = !(subBox && subBox.left >= mBox.left);
    const sides = rightFirst ? ['right', 'left'] : ['left', 'right'];
    const baseTop = clampTop(box.top);
    for (const side of sides) {
      const left = side === 'right' ? mBox.right + margin : mBox.left - size.width - margin;
      if (left < margin || left + size.width > vw - margin) {
        continue;
      }

      const cand = { left, top: baseTop, right: left + size.width, bottom: baseTop + size.height };
      if (!boxesOverlap(cand, box) && !boxesOverlap(cand, mBox) && (!subBox || !boxesOverlap(cand, subBox))) {
        return { top: baseTop, left };
      }
    }

    // Neither side fits cleanly: place below or above the menu list, avoiding the entry and any open submenu.
    const left = clampLeft(mBox.left);
    const candidates = [mBox.bottom + margin, mBox.top - size.height - margin];
    for (const top of candidates) {
      if (top < margin || top + size.height > vh - margin) {
        continue;
      }

      const cand = { left, top, right: left + size.width, bottom: top + size.height };
      if (!boxesOverlap(cand, box) && (!subBox || !boxesOverlap(cand, subBox))) {
        return { top, left };
      }
    }

    const fallbackTop = box.bottom + margin + size.height <= vh - margin
      ? box.bottom + margin
      : clampTop(box.top - size.height - margin);
    return { top: fallbackTop, left: clampLeft(box.left) };
  }

  if (drawer) {
    const dBox = drawer.getBoundingClientRect();
    const rightLeft = dBox.right + margin;
    if (rightLeft + size.width <= vw - margin) {
      return { top: clampTop(box.top), left: rightLeft };
    }

    let top = box.bottom + margin;
    if (top + size.height > vh - margin) {
      top = box.top - size.height - margin;
    }

    return { top: clampTop(top), left: clampLeft(box.left + (box.width - size.width) / 2) };
  }

  return null;
}

/** Puts `text` into the tip and places it at `target`; an empty text shows nothing. */
function place(target, text) {
  const tip = document.getElementById('ni-tip');
  if (!tip || !text) {
    return;
  }

  // The size is read after the text is in and the box sits at the origin, so the old place cannot narrow it.
  tip.textContent = boundTip(text, tip.getAttribute('data-more') || '…');
  tip.style.top = '0px';
  tip.style.left = '0px';
  tip.hidden = false;
  const box = target.getBoundingClientRect();
  const size = tip.getBoundingClientRect();
  const margin = 6;
  const menuPos = placeMenuTip(target, box, size, margin);
  if (menuPos) {
    tip.style.top = `${menuPos.top}px`;
    tip.style.left = `${menuPos.left}px`;
  } else {
    let top = box.bottom + margin;
    if (top + size.height > window.innerHeight - margin) {
      top = box.top - size.height - margin;
    }

    const left = Math.min(Math.max(margin, box.left + (box.width - size.width) / 2), window.innerWidth - size.width - margin);
    tip.style.top = `${Math.max(margin, top)}px`;
    tip.style.left = `${Math.max(margin, left)}px`;
  }

  target.setAttribute('aria-describedby', 'ni-tip');
  current = target;
}

/** Hides the tip and clears the description link. */
function hide() {
  clearTimeout(timer);
  clearTimeout(hideTimer);
  wanted = null;
  fromKeys = false;
  const tip = document.getElementById('ni-tip');
  if (tip) {
    tip.hidden = true;
  }

  if (current) {
    current.removeAttribute('aria-describedby');
    current = null;
  }
}

/** Hides the shown tip and drops a pending one, for a control whose press opens content where its tip would cover it (the
 *  Filter tool of NarrowBar on a phone). The tip shows again on the next hover or focus as usual.
 *  Sync: Components/Shared/NarrowBar.razor.js (re-exports it), NarrowBar.razor.cs (_ToggleOpenAsync). */
export function hideTip() {
  hide();
}

/** Follows the active row of the focused `element` (its aria-activedescendant): when a key moved it, the tip shows the new
 *  row's tip (its row tip, else its first cut cell); a row a pointer picked shows nothing here (the pointer names its target).
 *  Null stops following. Cost: one attribute observer on the focused element only. */
function watchActive(element) {
  if (!activeWatch) {
    activeWatch = new MutationObserver((records) => {
      const owner = records[0].target;
      if (!byKeyboard || document.activeElement !== owner) {
        return;
      }

      const row = activeRowOf(owner);
      hide();
      if (row) {
        fromKeys = true;
        show(row);
      }
    });
  }

  activeWatch.disconnect();
  if (element instanceof Element) {
    activeWatch.observe(element, { attributes: true, attributeFilter: ['aria-activedescendant'] });
  }
}

/** Whether a pointer boundary event comes from the pointer moving, not from the page changing under a resting pointer: the
 *  browser also sends pointerover and pointerout when a re-render replaces the element under the pointer, at the place of the
 *  last move. Boundary events come before the pointermove of the same move, so the last move is still the old place then. */
function pointerMoved(event) {
  return lastMove === null || lastMove.x !== event.clientX || lastMove.y !== event.clientY;
}

/** Starts the delegated listeners of the tooltip layer once per document. */
export function initTooltips(root) {
  if (root.__niTips) {
    return;
  }

  root.__niTips = true;
  root.addEventListener('pointermove', (event) => {
    lastMove = { x: event.clientX, y: event.clientY };
  }, { capture: true, passive: true });

  // A tip that keys showed stays when the page changes under a resting pointer (a list re-renders the row under it); only a
  // real move onto another target replaces it, so a keyboard user does not lose the tip because the mouse happens to rest there.
  root.addEventListener('pointerover', (event) => {
    if (event.pointerType !== 'touch') {
      hovered = event.target instanceof Element ? event.target : null;
    }

    if (event.pointerType === 'touch' || (fromKeys && !pointerMoved(event))) {
      return;
    }

    const target = targetOf(event.target);
    if (!target || target === current) {
      return;
    }

    hide();
    timer = setTimeout(() => show(target), duration('--tip-delay', 350));
  });
  root.addEventListener('pointerout', (event) => {
    if (!event.relatedTarget) {
      hovered = null;
    }

    if (fromKeys && !pointerMoved(event)) {
      return;
    }

    const target = targetOf(event.target);
    if (target && !target.contains(event.relatedTarget)) {
      hide();
    }
  });
  // A press moves focus between pointerdown and pointerup: remember it, so that focus shows only the element's own tip.
  root.addEventListener('pointerdown', () => {
    pressing = true;
    byKeyboard = false;
  }, { capture: true, passive: true });
  root.addEventListener('pointerup', () => {
    pressing = false;
  }, { capture: true, passive: true });
  root.addEventListener('pointercancel', () => {
    pressing = false;
  }, { capture: true, passive: true });

  // Keyboard focus on an element without a tip of its own shows the tip of its active row (a list), else its first cut text,
  // so a cut text inside a focusable element (a list, a menu entry) is readable without a pointer.
  root.addEventListener('focusin', (event) => {
    // A pointer-shown tip stays while the pointer still rests on its target and script moves non-keyboard focus
    // (for example clicking a menu branch moves focus to its submenu's first entry).
    const restsOnTip = !pressing && !fromKeys && current && hovered && current.contains(hovered)
      && !(event.target instanceof Element && event.target.matches(':focus-visible'));
    if (restsOnTip) {
      watchActive(event.target);
      return;
    }

    let target = targetOf(event.target);
    let text = target ? tipOf(target) : '';
    if (!text && !pressing) {
      const row = activeRowOf(event.target);
      const rowText = row ? tipOf(row) : '';
      const inner = rowText ? row : cutInside(event.target);
      if (inner) {
        target = inner;
        text = rowText || tipOf(inner);
      }
    }

    hide();
    watchActive(event.target);

    // Focus the browser does not show as keyboard focus (:focus-visible) shows no tip unless a press moved it: a closed drawer,
    // popup, or menu gives the focus back to its trigger by script, and after a pointer action no pointer rests on that trigger,
    // so no pointer move could hide its tip again. The browser's rule is used, not a flag of this module, because it also
    // knows focus that script moved after a key.
    if (target && text && (pressing || event.target.matches(':focus-visible'))) {
      fromKeys = !pressing;
      show(target, text);
    }
  });
  root.addEventListener('focusout', () => {
    watchActive(null);
    hide();
  });
  root.addEventListener('keydown', (event) => {
    byKeyboard = true;
    if (event.key === 'Escape') {
      hide();
    }
  });
  root.addEventListener('touchstart', (event) => {
    const target = targetOf(event.target);
    touchTipTarget = null;
    clearTimeout(touchSwallowTimer);
    hide();
    if (target) {
      timer = setTimeout(() => {
        show(target);
        // Swallow the trailing click on menu entries and Exit only; list rows use long press for their context menu.
        if (target.matches('[role^="menuitem"], .ni-menu-entry, [data-test="rail-exit"]')) {
          touchTipTarget = target;
        }
      }, duration('--long-press', 500));
    }
  }, { passive: true });
  root.addEventListener('touchend', () => {
    clearTimeout(timer);
    hideTimer = setTimeout(hide, 1500);
    if (touchTipTarget) {
      touchSwallowTimer = setTimeout(() => {
        touchTipTarget = null;
      }, 800);
    }
  }, { passive: true });
  root.addEventListener('click', (event) => {
    if (!touchTipTarget) {
      return;
    }

    const hit = event.target instanceof Element
      && (touchTipTarget === event.target || touchTipTarget.contains(event.target));
    if (hit) {
      event.preventDefault();
      event.stopImmediatePropagation();
      touchTipTarget = null;
      clearTimeout(touchSwallowTimer);
    }
  }, true);
}


// ---------------------------------------------------------------------------------------------------------------------------
// Callbacks into the window's circuit (ShellCallbacks). One registration per document; a newer one replaces the older.

let callbacks = null;

/** Hands the window's callbacks to the module. */
export function register(reference) {
  callbacks = reference;
}

/** Releases the callbacks before the reference is disposed. */
export function unregister() {
  callbacks = null;
}

/** Calls one callback; a gone circuit or a missing registration does nothing. */
function call(name, ...args) {
  if (!callbacks) {
    return;
  }

  callbacks.invokeMethodAsync(name, ...args).catch(() => { });
}

/** Releases the module's per-circuit state; the document-level listeners live as long as the document. */
export function dispose() {
  callbacks = null;
}

// ---------------------------------------------------------------------------------------------------------------------------
// Appearance: the static frame of App.razor cannot re-render, so later changes reach html here.

// The UI scale and the layout band of this window. The profile holds the chosen scale; a window too narrow for it shows the
// largest step that keeps 320 layout px (the requirement's floor), so a scale chosen on a big screen never makes a phone unusable.
// The band is the window width in layout px (window px ÷ shown scale) against BANDS; html[data-band] names it for scripts, tests,
// and agents, and the CSS bands are @container ni-window queries in rem, which follow the same root font size.

/** The band starts in layout px, widest first; below the last one the window is a phone.
 *  Sync: @container ni-window (min-width: …rem) of Styles/*.css (744 = 46.5rem, 1920 = 120rem) and the band constants of
 *  Styling/StyleValues.cs. */
const BANDS = [['ultrawide', 2560], ['desktop', 1920], ['notebook', 1280], ['tablet', 744]];

/** The scale the profile holds, in percent; set by setAppearance, read once from the server-rendered html style at start. */
let chosenScale = 100;

/** The scale this window shows now, in percent (chosenScale or the cap below it). */
let currentShown = 100;

/** The largest step of 10 % (90 at least) that keeps 320 layout px at `width` (window px), never above `chosen`.
 *  Example: 390 px with 200 % chosen shows 120 % (390 ÷ 1.2 = 325 layout px). The floor 90 is the smallest scale of the list. */
function shownScale(chosen, width) {
  const fit = Math.max(90, Math.floor(width / 32) * 10);
  return Math.min(chosen, fit);
}

/** Applies the shown scale and the band to html, fills the Settings notes, and raises `ni:band` on window when the band
 *  changed. Cost: two writes at most (only changed values), one query of the notes; runs per resize and per appearance change. */
function applyScale() {
  const root = document.documentElement;
  const shown = shownScale(chosenScale, window.innerWidth);
  currentShown = shown;

  // Perf: a write of the same value would still queue a style mutation (the dashboard observes html's style).
  const size = `${shown}%`;
  if (root.style.fontSize !== size) {
    root.style.fontSize = size;
  }

  const layout = window.innerWidth * 100 / shown;
  const band = (BANDS.find(([, from]) => layout >= from) || ['phone'])[0];
  if (root.dataset.band !== band) {
    root.dataset.band = band;
    window.dispatchEvent(new CustomEvent('ni:band', { detail: band }));
  }

  fillScaleNotes(chosenScale, shown);
}

/** Whether this window is at least `px` layout px wide (window px ÷ shown scale): the script form of a band query. */
function layoutAtLeast(px) {
  return window.innerWidth * 100 / currentShown >= px;
}

/** Fills every scale note ([data-scale-note], its sentence in data-template with {0} = the shown and {1} = the chosen scale):
 *  shown with the filled sentence while this window shows less than the chosen scale, else hidden. Without arguments it uses
 *  the current values (ShellScript.FillScaleNotesAsync after a note rendered).
 *  Security: the sentence goes in as textContent, never as markup. Sync: Components/Shared/SettingEditor.razor (the note). */
export function fillScaleNotes(chosen = chosenScale, shown = currentShown) {
  for (const note of document.querySelectorAll('[data-scale-note]')) {
    if (shown < chosen) {
      note.textContent = (note.getAttribute('data-template') || '').replace('{0}', `${shown} %`).replace('{1}', `${chosen} %`);
      note.hidden = false;
    } else {
      note.hidden = true;
    }
  }
}

/** Starts the scale once per document: the chosen scale from the server-rendered html style (App.razor writes the profile's),
 *  then one passive resize listener. Invariant: runs before applyScale ever wrote the shown scale, so the style still holds the
 *  chosen one; a later circuit (register again) must not read it, because then it holds the shown one. */
function initScale() {
  chosenScale = parseFloat(document.documentElement.style.fontSize) || 100;
  window.addEventListener('resize', applyScale, { passive: true });
  applyScale();
}

/** Sets data-theme and lang on html and the chosen UI scale; applyScale writes the shown scale (the root font size every rem
 *  length follows) and the band. */
export function setAppearance(theme, scalePercent, language) {
  const root = document.documentElement;
  root.setAttribute('data-theme', theme === 'light' ? 'light' : 'dark');
  chosenScale = Number(scalePercent) || 100;
  applyScale();
  root.setAttribute('lang', language || 'en');
}

// ---------------------------------------------------------------------------------------------------------------------------
// Menu links: real anchors, so middle and modified clicks open a new tab natively; a plain primary click becomes ui.navigate
// once the circuit is up (before that the link navigates natively to /<id>, which paints the page).

/** Starts the delegated click listener of the menu entries once per document. */
export function initMenuLinks(root) {
  if (root.__niMenuLinks) {
    return;
  }

  root.__niMenuLinks = true;
  root.addEventListener('click', (event) => {
    const entry = event.target instanceof Element ? event.target.closest('.ni-menu-entry') : null;
    if (!entry || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) {
      return;
    }

    if (document.querySelector(".ni-shell[data-interactive='true']") || entry.getAttribute('aria-disabled') === 'true') {
      event.preventDefault();
    }
  }, true);
}

// ---------------------------------------------------------------------------------------------------------------------------
// Focus traps: a stack; the top one keeps Tab inside, closes on Escape (and on a press outside for popovers and context menus),
// and returns focus to its trigger when released. Kinds: popover, contextmenu, drawer, modal (Escape asks the popup layer),
// gate (no Escape action: the license popup is answered by a button).

const traps = [];

// The last element that had focus: a popup frame that becomes top makes the layer below inert, which blurs the opener before the
// trap starts, so the trap falls back to this element as its return target.
let lastFocused = null;
document.addEventListener('focusin', (event) => {
  if (event.target instanceof HTMLElement && event.target !== document.body) {
    lastFocused = event.target;
  }
}, true);

/** The focusable controls inside an element, in tab order. */
function focusables(element) {
  return [...element.querySelectorAll('a[href], button, input, select, textarea, [tabindex]:not([tabindex="-1"])')]
    .filter((node) => !node.hasAttribute('disabled') && !node.closest('[hidden]') && node.getClientRects().length > 0);
}

/** Focuses the first control of a trap: [data-autofocus] first, else the first focusable, else the element itself. */
function focusFirst(element) {
  const target = element.querySelector('[data-autofocus]') || focusables(element)[0] || element;
  if (target === element && !element.hasAttribute('tabindex')) {
    element.setAttribute('tabindex', '-1');
  }

  target.focus();
}

/** Traps focus inside `element`; `trigger` (or the popover's trigger, or the focused element) gets focus back on release. */
export function trapFocus(element, trigger, kind) {
  if (!element) {
    return;
  }

  releaseDetached();
  let back = trigger || null;

  // The drawer makes the shell body inert, which blurs its button before this call: the button is named here instead.
  if (!back && kind === 'drawer') {
    back = document.querySelector('.ni-drawer-button button');
  }

  if (!back && kind === 'popover') {
    back = popoverTrigger(element.getAttribute('data-popover'));
  }

  // A popover is placed next to its trigger before it takes focus, so focusing never scrolls the page to its unplaced box.
  if (kind === 'popover') {
    anchorPopover(element, back);
  }

  const active = document.activeElement && document.activeElement !== document.body ? document.activeElement : lastFocused;
  traps.push({ element, trigger: back || active, kind });
  focusFirst(element);
}

/** The shown trigger of a popover: a tool folded into its row's More menu is hidden in the row, so the row's More button stands in
 *  for it, and a tool of a narrow widget header (the row hidden, the tools in the header menu) has the header menu's button
 *  (placement and the return of focus). Sync: Components/Shared/ToolRow.razor (data-tool-row, data-test=tools-more; each tool is
 *  the trigger of the popover of its id), Dashboard/WidgetFrame.razor (data-tool-scope, data-tool-stand-in). */
function popoverTrigger(id) {
  if (!id) {
    return null;
  }

  const triggers = [...document.querySelectorAll(`[data-popover-trigger="${CSS.escape(id)}"]`)];
  const shown = triggers.find((node) => node.getClientRects().length > 0);
  if (shown) {
    return shown;
  }

  // The row's More button while it shows; else, in a widget header whose tools sit in the header menu (the row hidden), the menu's
  // button (data-tool-scope, data-tool-stand-in; Dashboard/WidgetFrame.razor).
  const tools = triggers.length > 0 ? triggers[0].closest('[data-tool-row]') : null;
  const more = tools && tools.querySelector(':scope > .ni-tool-row-more > [data-test="tools-more"]');
  if (more && more.getClientRects().length > 0) {
    return more;
  }

  const scope = triggers.length > 0 ? triggers[0].closest('[data-tool-scope]') : null;
  const standIn = scope && scope.querySelector('[data-tool-stand-in]');
  if (standIn && standIn.getClientRects().length > 0) {
    return standIn;
  }

  return more || triggers[0] || null;
}

/** Ends the trap of `element` and restores focus to its trigger. */
export function releaseFocus(element) {
  const index = traps.findIndex((trap) => trap.element === element);
  if (index >= 0) {
    const [trap] = traps.splice(index, 1);
    restore(trap);
  }

  releaseDetached();
}

/** Ends every trap whose element left the document (a popover or menu that closed) and restores focus. */
export function releaseDetached() {
  for (let i = traps.length - 1; i >= 0; i--) {
    if (!traps[i].element.isConnected) {
      const [trap] = traps.splice(i, 1);
      restore(trap);
    }
  }

  if (anchored && !anchored.element.isConnected) {
    stopAnchoring();
  }
}

// Popover placement: one open popover per window (PopoverService), so one follow state.
let anchored = null;        // { element, trigger } while a popover is open
let anchorFrame = 0;        // the pending animation frame of a re-placement, or 0

/** Places an open popover next to its trigger and re-places it on scroll and resize until it leaves the document.
 *  Sync: Styles/overlays.css .ni-popover (hidden until data-placed, the placement classes). */
function anchorPopover(element, trigger) {
  stopAnchoring();
  placePopover(element, trigger);
  anchored = { element, trigger };

  // Perf: one capture listener sees the scroll of every scroll box (scroll does not bubble); both exist only while a popover is
  // open, so a window without one pays nothing.
  document.addEventListener('scroll', onAnchorMove, true);
  window.addEventListener('resize', onAnchorMove);
}

/** Coalesces scroll and resize into one placement per animation frame. The popover's own scroll moves nothing it is placed
 *  by, so it re-places nothing: a person scrolling a long popover list keeps the place they scrolled to. */
function onAnchorMove(event) {
  if (anchorFrame !== 0 || (anchored && event && event.type === 'scroll' && event.target instanceof Node
    && anchored.element.contains(event.target))) {
    return;
  }

  anchorFrame = requestAnimationFrame(() => {
    anchorFrame = 0;
    if (!anchored || !anchored.element.isConnected) {
      stopAnchoring();
      return;
    }

    placePopover(anchored.element, anchored.trigger);
  });
}

/** Ends the following of the current popover. */
function stopAnchoring() {
  anchored = null;
  if (anchorFrame !== 0) {
    cancelAnimationFrame(anchorFrame);
    anchorFrame = 0;
  }

  document.removeEventListener('scroll', onAnchorMove, true);
  window.removeEventListener('resize', onAnchorMove);
}

/** Reads a length custom property of the root in pixels: px as is, rem through the root's font size; 0 when unset. */
function rootPixels(name) {
  const style = getComputedStyle(document.documentElement);
  const value = style.getPropertyValue(name).trim();
  const number = parseFloat(value);
  if (!Number.isFinite(number)) {
    return 0;
  }

  return value.endsWith('rem') ? number * parseFloat(style.fontSize) : number;
}

/** One placement: the side with room (the preferred side first), a height cap, start or end alignment, clamped into the window,
 *  written relative to the containing block (an ancestor with transform, filter, contain, or container-type moves the origin of
 *  position: fixed). Returns the side, 'below' or 'above'. */
function placePopover(element, trigger) {
  // Invariant: the margin to the window edges and the gap to the trigger are the tokens --space-8 and --space-4.
  const margin = rootPixels('--space-8');
  const gap = rootPixels('--space-4');
  const width = window.innerWidth;
  const height = window.innerHeight;

  // A popover without a trigger is a bug of its owner; it still shows, centered near the top, so it stays closable.
  const box = trigger && trigger.isConnected
    ? trigger.getBoundingClientRect()
    : new DOMRect(width / 2, margin, 0, 0);

  // Measure at the containing block's origin with no height cap: the box there is the origin and the natural size at once.
  // Lifting the cap drops the popover's own scroll position, so it is kept and set again after the new cap (a re-placement on
  // a page scroll or resize leaves a scrolled list where the person left it).
  const scrolled = element.scrollTop;
  element.style.maxHeight = '';
  element.style.left = '0px';
  element.style.top = '0px';
  const natural = element.getBoundingClientRect();

  // The preferred side when the popover fits there, else the side with more room.
  const roomBelow = height - box.bottom - gap - margin;
  const roomAbove = box.top - gap - margin;
  let side;
  if (element.classList.contains('ni-popover-above')) {
    side = natural.height <= roomAbove || roomAbove >= roomBelow ? 'above' : 'below';
  } else {
    side = natural.height <= roomBelow || roomBelow >= roomAbove ? 'below' : 'above';
  }

  // No side fits: cap the height at the room of the chosen side; the popover scrolls its own content (overflow-y in the CSS).
  const room = Math.max(0, side === 'below' ? roomBelow : roomAbove);
  const shown = Math.min(natural.height, room);
  if (natural.height > room) {
    element.style.maxHeight = `${room}px`;
    element.scrollTop = scrolled;
  }

  // Start-aligned in the left half of the window, end-aligned in the right half, then moved inside the margins.
  const startAligned = box.left + box.width / 2 <= width / 2;
  let left = startAligned ? box.left : box.right - natural.width;
  left = Math.min(Math.max(left, margin), Math.max(margin, width - margin - natural.width));
  const top = side === 'below' ? box.bottom + gap : box.top - gap - shown;

  element.style.left = `${left - natural.left}px`;
  element.style.top = `${top - natural.top}px`;
  element.dataset.placed = side;
  return side;
}

/** Returns focus to a released trap's trigger when focus is lost or still inside the trap. */
function restore(trap) {
  const active = document.activeElement;
  const lost = !active || active === document.body || !active.isConnected || trap.element.contains(active);
  if (!lost) {
    return;
  }

  focusWhenOperable(trap, 0);
}

/** Focuses a released trap's trigger once it is operable: the inert mark of the layer below can leave a render later than the
 *  popup, so a few short retries (at most 1 s) wait for it; a trigger that left the document gives the page area instead. */
function focusWhenOperable(trap, attempt) {
  if (trap.trigger && trap.trigger.isConnected) {
    if (!trap.trigger.closest('[inert]')) {
      trap.trigger.focus();
      return;
    }

    if (attempt < 20) {
      setTimeout(() => focusWhenOperable(trap, attempt + 1), 50);
      return;
    }
  }

  if (trap.kind === 'modal') {
    const page = document.getElementById('ni-page');
    if (page) {
      page.focus();
    }
  }
}

/** The top trap that is still in the document. */
function topTrap() {
  releaseDetached();
  return traps.length > 0 ? traps[traps.length - 1] : null;
}

/** What Escape does for a trap kind. */
function escape(trap) {
  switch (trap.kind) {
    case 'popover':
      call('ClosePopover');
      break;
    case 'contextmenu':
      call('CloseContextMenu');
      break;
    case 'drawer':
      call('CloseDrawer');
      break;
    case 'modal':
      call('CancelRequested');
      break;
    default:
      break;
  }
}

/** Starts the document-level listeners of the traps, the context menu, visibility, and the drawer band once. */
function initDocument(root) {
  if (root.__niShell) {
    return;
  }

  root.__niShell = true;
  root.addEventListener('keydown', (event) => {
    const trap = topTrap();
    if (event.key === 'Escape' && trap) {
      event.preventDefault();
      escape(trap);
      return;
    }

    if (event.key === 'Tab' && trap) {
      const list = focusables(trap.element);
      if (trap.kind === 'contextmenu') {
        event.preventDefault();
        call('CloseContextMenu');
        return;
      }

      if (list.length === 0) {
        event.preventDefault();
        return;
      }

      const first = list[0];
      const last = list[list.length - 1];
      if (event.shiftKey && (document.activeElement === first || !trap.element.contains(document.activeElement))) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && (document.activeElement === last || !trap.element.contains(document.activeElement))) {
        event.preventDefault();
        first.focus();
      }

      return;
    }

    // ContextMenu key and Shift+F10 open the context menu of the focused element with data-ctx.
    if (event.key === 'ContextMenu' || (event.key === 'F10' && event.shiftKey)) {
      const target = event.target instanceof Element ? event.target.closest('[data-ctx]') : null;
      if (target) {
        event.preventDefault();
        const box = target.getBoundingClientRect();
        call('OpenContextMenu', target.getAttribute('data-ctx'), box.left, box.bottom, ensureId(target));
      }
    }
  });

  root.addEventListener('pointerdown', (event) => {
    const trap = topTrap();
    if (!trap || (trap.kind !== 'popover' && trap.kind !== 'contextmenu') || trap.element.contains(event.target)) {
      return;
    }

    // A press on the popover's own trigger is left to its click, which toggles the popover closed.
    if (trap.trigger && trap.trigger.contains(event.target)) {
      return;
    }

    escape(trap);
  }, true);

  root.addEventListener('contextmenu', (event) => {
    const target = event.target instanceof Element ? event.target.closest('[data-ctx]') : null;
    if (!target) {
      return;
    }

    event.preventDefault();
    call('OpenContextMenu', target.getAttribute('data-ctx'), event.clientX, event.clientY, ensureId(target));
  });

  // Long press on touch opens the context menu (no hover and no right button there).
  let press = 0;
  root.addEventListener('touchstart', (event) => {
    const target = event.target instanceof Element ? event.target.closest('[data-ctx]') : null;
    clearTimeout(press);
    if (!target || event.touches.length !== 1) {
      return;
    }

    const touch = event.touches[0];
    press = setTimeout(() => call('OpenContextMenu', target.getAttribute('data-ctx'), touch.clientX, touch.clientY, ensureId(target)),
      duration('--long-press', 500));
  }, { passive: true });
  root.addEventListener('touchend', () => clearTimeout(press), { passive: true });
  root.addEventListener('touchmove', () => clearTimeout(press), { passive: true });

  root.addEventListener('visibilitychange', () => call('SetVisible', root.visibilityState === 'visible'));

  // The drawer belongs to the phone band only: leaving it (a wider window or a smaller scale) closes it, so it cannot reappear on
  // shrink. Sync: the band event of applyScale.
  window.addEventListener('ni:band', (event) => {
    if (event.detail !== 'phone') {
      call('CloseDrawer');
    }
  });
}

let nextId = 0;

/** The id of an element, set once when it has none (the context menu returns focus to it). */
function ensureId(element) {
  if (!element.id) {
    nextId += 1;
    element.id = `ni-ctx-${nextId}`;
  }

  return element.id;
}

// ---------------------------------------------------------------------------------------------------------------------------
// Menus: WAI-ARIA menubar and menu. Roving focus; ArrowLeft/Right between roots; Enter, Space, ArrowDown open a root and focus
// its first item; ArrowUp/Down move; ArrowRight opens a nested menu; ArrowLeft and Escape close one level and return focus; Tab
// closes all. One branch per level is open. From 744 layout px a nested menu flies out beside its item (placeSubmenu); the
// drawer's app menu (data-menu-inline) unfolds inline, one level at a time, and ArrowDown walks on from its last shown item into the
// drawer's pages (walkDrawerPages). Opening and moving are pure script (no round trip); a
// leaf's click runs its command in C#.

/** The items of a menu level, without those of nested menus. */
function itemsOf(menu) {
  return [...menu.children].flatMap((child) => child.matches('[role^="menuitem"]')
    ? [child]
    : [...child.querySelectorAll(':scope > [role^="menuitem"]')]);
}

/** Opens the submenu of an item after closing the open one of its level, places a fly-out beside the item (placeSubmenu), and
 *  focuses its first item (a hover, and a click or a tap in the drawer's inline menu, open without moving the focus: `focusFirst`
 *  false). Returns false for an item without a submenu. */
function openSubmenu(item, focusFirst = true) {
  const submenu = item.parentElement.querySelector(':scope > [role="menu"]');
  if (!submenu) {
    return false;
  }

  closeSiblings(item);
  submenu.hidden = false;
  item.setAttribute('aria-expanded', 'true');
  if (submenu.classList.contains('ni-context-submenu') || submenu.classList.contains('ni-menu-flyout')) {
    placeSubmenu(submenu, item);
  }

  const first = itemsOf(submenu)[0];
  if (first && focusFirst) {
    first.focus();
  }

  return true;
}

/** Places an open fly-out submenu beside its item and inside the window: to the right of the item, on the left when the right
 *  side lacks room, and moved up by what would leave the bottom (never above the top margin). Below 744 layout px every submenu
 *  shows inline below its item and keeps its place. Two kinds share these decisions and differ only in how they are written:
 *  - a context submenu (ni-context-submenu) is position: absolute beside its group (Styles/overlays.css): the left side is the class
 *    ni-context-flip, the move up its top;
 *  - an app-menu submenu (ni-menu-flyout) is position: fixed (Styles/shell.css), so no parent list clips it and the levels can fly
 *    out side by side: its left and top are written relative to the containing block (body, the ni-window container), whose origin
 *    is measured as placePopover does, and a list taller than the window gets a max-height and scrolls.
 *  Measured after it shows: a hidden submenu has no box. Cost: two to three layout reads per opening, none while open (a fly-out does
 *  not follow a resize; the next opening places it again).
 *  Sync: 744 ↔ the tablet entry of BANDS and the 46.5rem queries of Styles/overlays.css and Styles/shell.css; ContextMenu.razor and
 *  Components/Shell/AppMenu.razor (the classes). */
function placeSubmenu(list, item) {
  const fixed = list.classList.contains('ni-menu-flyout');
  list.classList.remove('ni-context-flip');
  list.style.top = '';
  list.style.left = '';
  list.style.maxHeight = '';
  if (!layoutAtLeast(744)) {
    return;
  }

  // Where the list would stand on the right side: a context submenu stands there already; a fly-out is measured at the containing
  // block's origin (the box there is the origin and the natural size at once) and moved beside the item, its first entry in line
  // with the item (the list's padding and border above it).
  const margin = 6;
  let box;
  let origin = null;
  let anchor = null;
  if (fixed) {
    list.style.left = '0px';
    list.style.top = '0px';
    origin = list.getBoundingClientRect();
    anchor = item.getBoundingClientRect();
    const style = getComputedStyle(list);
    const inset = (parseFloat(style.paddingTop) || 0) + (parseFloat(style.borderTopWidth) || 0);
    box = new DOMRect(anchor.right, anchor.top - inset, origin.width, origin.height);
  } else {
    box = list.getBoundingClientRect();
  }

  // The left side when the right one lacks room; up by what leaves the bottom.
  const flip = box.right > window.innerWidth - margin;
  const overflow = box.bottom - (window.innerHeight - margin);
  const shift = overflow > 0 ? Math.min(overflow, Math.max(0, box.top - margin)) : 0;
  if (!fixed) {
    if (flip) {
      list.classList.add('ni-context-flip');
    }

    if (shift > 0) {
      list.style.top = `${parseFloat(getComputedStyle(list).top) - shift}px`;
    }

    return;
  }

  // A fly-out: the side, kept inside the margins; a list taller than the window is capped and scrolls its own entries.
  let left = flip ? anchor.left - box.width : anchor.right;
  left = Math.min(Math.max(left, margin), Math.max(margin, window.innerWidth - margin - box.width));
  const room = window.innerHeight - 2 * margin;
  let top = box.top - shift;
  if (box.height > room) {
    list.style.maxHeight = `${Math.max(0, room)}px`;
    top = margin;
  }

  list.style.left = `${left - origin.left}px`;
  list.style.top = `${top - origin.top}px`;
}

/** Opens a context submenu on hover after --tip-delay (fly-out band only; touch opens by tap), and closes the open sibling
 *  submenus when the pointer rests on another entry. Starts once per menu element. */
function initContextHover(element) {
  if (element.__niHover) {
    return;
  }

  element.__niHover = true;
  let timer = 0;
  element.addEventListener('pointerover', (event) => {
    const item = event.target instanceof Element ? event.target.closest('[role^="menuitem"]') : null;
    // Sync: 744 ↔ the tablet entry of BANDS (the fly-out band of placeSubmenu).
    if (!item || event.pointerType === 'touch' || !layoutAtLeast(744)) {
      return;
    }

    clearTimeout(timer);
    timer = setTimeout(() => {
      if (!item.isConnected) {
        return;
      }

      if (item.getAttribute('aria-haspopup') === 'menu') {
        if (item.getAttribute('aria-expanded') !== 'true') {
          openSubmenu(item, false);
        }
      } else {
        closeSiblings(item);
      }
    }, duration('--tip-delay', 350));
  });
  element.addEventListener('pointerleave', () => clearTimeout(timer));
}

/** Closes the submenus of every sibling of an item. */
function closeSiblings(item) {
  const level = item.closest('[role="menu"], [role="menubar"]');
  if (!level) {
    return;
  }

  for (const sibling of itemsOf(level)) {
    if (sibling !== item) {
      closeSubmenu(sibling);
    }
  }
}

/** Closes the submenu of an item and every menu below it. */
function closeSubmenu(item) {
  const submenu = item.parentElement ? item.parentElement.querySelector(':scope > [role="menu"]') : null;
  if (!submenu) {
    return;
  }

  submenu.querySelectorAll('[role="menu"]').forEach((menu) => { menu.hidden = true; });
  submenu.querySelectorAll('[aria-expanded="true"]').forEach((node) => node.setAttribute('aria-expanded', 'false'));
  submenu.hidden = true;
  item.setAttribute('aria-expanded', 'false');
}

/** Closes every open submenu of a menu root. */
function closeAll(root) {
  root.querySelectorAll('[role="menu"]').forEach((menu) => {
    if (menu !== root) {
      menu.hidden = true;
    }
  });
  root.querySelectorAll('[aria-expanded="true"]').forEach((node) => node.setAttribute('aria-expanded', 'false'));
}

/** Moves focus within one level. */
function move(item, step) {
  const level = item.closest('[role="menu"], [role="menubar"]');
  const items = itemsOf(level);
  const index = items.indexOf(item);
  const next = items[(index + step + items.length) % items.length];
  if (next) {
    if (level.getAttribute('role') === 'menubar') {
      items.forEach((node) => node.setAttribute('tabindex', node === next ? '0' : '-1'));
    }

    next.focus();
  }

  return next;
}

/** Keeps the focus inside an inline menu (the drawer's app menu) when a re-render removes the focused item: the application took
 *  away a live entry or a whole live branch (the last counter of Sample ▸ Counters) while the person stood on it. On each focusin
 *  the root remembers the data-menu keys from the focused item up to its top-level branch; when a change of the tree leaves the
 *  focused item out of the document and the focus nowhere else, the deepest remembered key still present gets the focus, and an
 *  ancestor branch stays open (it is, unless the re-render replaced it). A person who moved the focus elsewhere keeps it there.
 *  Invariant: Blazor renders each branch closed and never rewrites aria-expanded or hidden when the values of its render did not
 *  change, so the open branches survive a re-render; only a removed or a new node changes. The observer and the listener live on
 *  the root and go with it when the drawer closes (the root leaves the document; a later change disconnects the observer).
 *  Cost: one look at the remembered item per change of the tree; a query per remembered key only when the item went away.
 *  Sync: Components/Shell/AppMenu.razor (data-menu-inline, data-menu keys). */
function keepMenuFocus(root) {
  let focused = null;
  let keys = [];
  root.addEventListener('focusin', (event) => {
    const item = event.target instanceof Element ? event.target.closest('[data-menu]') : null;
    if (!item) {
      return;
    }

    // Deepest first: the item, then each branch whose list holds it, up to the top level.
    focused = item;
    keys = [];
    for (let node = item; node;) {
      keys.push(node.getAttribute('data-menu'));
      const level = node.closest('[role="menu"]');
      node = level && level !== root && level.parentElement ? level.parentElement.querySelector(':scope > [data-menu]') : null;
    }
  });
  root.addEventListener('focusout', (event) => {
    // A move to another element outside the tree ends the keeping; a lost focus (no related target: the item left the document)
    // does not.
    if (event.relatedTarget instanceof Element && !root.contains(event.relatedTarget)) {
      focused = null;
    }
  });

  const observer = new MutationObserver(() => {
    if (!root.isConnected) {
      observer.disconnect();
      return;
    }

    // Only a focus that went with its item: a removed element leaves the focus on body.
    const active = document.activeElement;
    if (!focused || focused.isConnected || (active && active !== document.body)) {
      return;
    }

    // Security: a key is the application's path text; CSS.escape keeps a quote or a bracket in it from breaking the selector.
    for (let index = 0; index < keys.length; index++) {
      const node = root.querySelector(`[data-menu="${CSS.escape(keys[index])}"]`);
      if (!node) {
        continue;
      }

      if (index > 0 && node.getAttribute('aria-expanded') !== 'true') {
        openSubmenu(node, false);
      }

      node.focus();
      return;
    }
  });
  observer.observe(root, { childList: true, subtree: true });
}

/** The shown items of an inline menu in document order: the items of a closed branch sit in a hidden list and are left out. */
function shownItems(root) {
  return [...root.querySelectorAll('[role^="menuitem"]')].filter((item) => !item.closest('[hidden]'));
}

/** The shown page entries of the drawer that holds an inline menu, in document order; empty outside a drawer. */
function drawerPages(root) {
  const drawer = root.closest('.ni-drawer');
  return drawer ? [...drawer.querySelectorAll('.ni-menu-entry')].filter((entry) => entry.getClientRects().length > 0) : [];
}

/** Lets the arrow keys walk on from the drawer's menu into its pages, as one list: ArrowDown on the last shown menu item moves to
 *  the first page (menuKey), ArrowDown and ArrowUp move between the pages, and ArrowUp on the first page returns to the last shown
 *  menu item. The pages are links, not menu items, so this listener lives on the drawer, once per drawer element (the drawer and
 *  its menu render anew with each opening). Sync: Components/Shell/Shell.razor (.ni-drawer), PageRail.razor (.ni-menu-entry). */
function walkDrawerPages(root) {
  const drawer = root.closest('.ni-drawer');
  if (!drawer || drawer.__niPageWalk) {
    return;
  }

  drawer.__niPageWalk = true;
  drawer.addEventListener('keydown', (event) => {
    const entry = event.target instanceof Element ? event.target.closest('.ni-menu-entry') : null;
    if (!entry || (event.key !== 'ArrowDown' && event.key !== 'ArrowUp')) {
      return;
    }

    const pages = drawerPages(root);
    const index = pages.indexOf(entry);
    if (index < 0) {
      return;
    }

    // The last page keeps the focus on ArrowDown: the walk ends there, as a list does, and the Exit control below is a Tab away.
    event.preventDefault();
    if (event.key === 'ArrowDown') {
      if (index + 1 < pages.length) {
        pages[index + 1].focus();
      }
    } else if (index > 0) {
      pages[index - 1].focus();
    } else {
      const items = shownItems(root);
      if (items.length > 0) {
        items[items.length - 1].focus();
      }
    }
  });
}

/** Starts the keys and pointer behavior of a menu bar or a menu once; an inline menu (data-menu-inline) also keeps its focus
 *  (keepMenuFocus) and walks on into the drawer's pages (walkDrawerPages). */
export function initMenu(root, focusFirstItem) {
  if (!root) {
    return;
  }

  if (!root.__niMenu) {
    root.__niMenu = true;
    root.addEventListener('keydown', (event) => menuKey(root, event));
    root.addEventListener('click', (event) => {
      const item = event.target instanceof Element ? event.target.closest('[role^="menuitem"]') : null;
      if (!item || !root.contains(item)) {
        return;
      }

      // A deferred opener (the app menu's button, data-menu-defer): C# rebuilds the tree first and then opens or closes it through
      // openMenuRoot, so the menu never shows the tree of an earlier opening.
      if (item.hasAttribute('data-menu-defer')) {
        return;
      }

      // A branch toggles; opening closes the open branch of its level (openSubmenu). In an inline menu (the drawer's app menu,
      // data-menu-inline) a click or a tap leaves the focus on the branch, so the person sees the level unfold under the finger;
      // Enter and the arrow keys move into it (menuKey).
      if (item.getAttribute('aria-haspopup') === 'menu') {
        if (item.getAttribute('aria-expanded') === 'true') {
          closeSubmenu(item);
        } else {
          openSubmenu(item, !root.hasAttribute('data-menu-inline'));
        }

        return;
      }

      // A leaf: C# runs its command; the menu closes and focus returns to the root's opener. An inline menu stays as it is: the
      // drawer closes with the leaf.
      if (root.hasAttribute('data-menu-inline')) {
        return;
      }

      closeAll(root);
      const opener = root.querySelector(':scope > li > [role="menuitem"][tabindex="0"]');
      if (root.getAttribute('role') === 'menubar' && opener) {
        opener.focus();
      }
    });
    root.addEventListener('focusout', (event) => {
      if (!root.contains(event.relatedTarget) && !root.hasAttribute('data-menu-inline')) {
        closeAll(root);
      }
    });
    if (root.hasAttribute('data-menu-inline')) {
      keepMenuFocus(root);
      walkDrawerPages(root);
    }
  }

  if (focusFirstItem) {
    const first = itemsOf(root)[0];
    if (first) {
      first.focus();
    }
  }
}

/** Opens the menu of a root's deferred opener (data-menu-defer) after C# rendered the rebuilt tree, and focuses its first item;
 *  with `toggle`, an open menu closes instead and focus stays on the opener. Sync: AppMenu.razor(.cs) (data-menu-defer) and
 *  ShellScript.OpenMenuRootAsync. */
export function openMenuRoot(root, toggle) {
  const opener = root ? root.querySelector('[data-menu-defer]') : null;
  if (!opener) {
    return;
  }

  if (toggle && opener.getAttribute('aria-expanded') === 'true') {
    closeSubmenu(opener);
    opener.focus();
    return;
  }

  openSubmenu(opener);
}

/** One key inside a menu bar or menu. */
function menuKey(root, event) {
  const item = event.target instanceof Element ? event.target.closest('[role^="menuitem"]') : null;
  if (!item) {
    return;
  }

  // The keys that open a deferred opener leave the opening to C# (see the click handler); preventing them also stops the click a
  // key would cause, so C# hears the key only once.
  if (item.hasAttribute('data-menu-defer') && (event.key === 'Enter' || event.key === ' ' || event.key === 'ArrowDown')) {
    event.preventDefault();
    return;
  }

  const level = item.closest('[role="menu"], [role="menubar"]');
  const inBar = level.getAttribute('role') === 'menubar';
  const parentItem = level.getAttribute('role') === 'menu' && level.parentElement
    ? level.parentElement.querySelector(':scope > [role^="menuitem"]')
    : null;
  switch (event.key) {
    case 'ArrowRight':
      event.preventDefault();
      if (inBar) {
        move(item, 1);
      } else if (!openSubmenu(item)) {
        // In a root's menu, ArrowRight on a leaf moves to the next root and opens it.
        const barItem = root.getAttribute('role') === 'menubar' ? topItem(root, item) : null;
        if (barItem) {
          closeSubmenu(barItem);
          openSubmenu(move(barItem, 1));
        }
      }

      break;
    case 'ArrowLeft':
      event.preventDefault();
      if (inBar) {
        move(item, -1);
      } else if (parentItem && parentItem.closest('[role="menu"]')) {
        closeSubmenu(parentItem);
        parentItem.focus();
      } else if (parentItem && root.getAttribute('role') === 'menubar') {
        closeSubmenu(parentItem);
        openSubmenu(move(parentItem, -1));
      }

      break;
    case 'ArrowDown':
      event.preventDefault();
      if (inBar) {
        openSubmenu(item);
      } else if (root.hasAttribute('data-menu-inline') && shownItems(root).at(-1) === item && drawerPages(root).length > 0) {
        // The drawer's menu and its pages read as one list: past the last shown menu item the walk goes on to the first page.
        drawerPages(root)[0].focus();
      } else {
        move(item, 1);
      }

      break;
    case 'ArrowUp':
      event.preventDefault();
      if (!inBar) {
        move(item, -1);
      }

      break;
    case 'Enter':
    case ' ':
      if (item.getAttribute('aria-haspopup') === 'menu') {
        event.preventDefault();
        openSubmenu(item);
      }

      break;
    case 'Escape':
      if (parentItem) {
        event.preventDefault();
        event.stopPropagation();
        closeSubmenu(parentItem);
        parentItem.focus();
      }

      break;
    case 'Tab':
      if (!root.hasAttribute('data-menu-inline')) {
        closeAll(root);
      }

      break;
    default:
      break;
  }
}

/** The root item of the menu bar an item sits under. */
function topItem(root, item) {
  let node = item;
  while (node) {
    const level = node.closest('[role="menu"], [role="menubar"]');
    if (!level) {
      return null;
    }

    if (level.getAttribute('role') === 'menubar') {
      return node;
    }

    node = level.parentElement ? level.parentElement.querySelector(':scope > [role^="menuitem"]') : null;
  }

  return null;
}

/** Places a context menu at client coordinates inside the viewport (flipped left or up near an edge), traps focus in it, focuses
 *  its first item (a header line or a text block is no item), and starts the hover opening of its submenus; focus returns to the
 *  element with `returnFocusId`. */
export function openContextMenu(element, clientX, clientY, returnFocusId) {
  if (!element) {
    return;
  }

  const margin = 6;
  const box = element.getBoundingClientRect();
  let left = clientX;
  let top = clientY;
  if (left + box.width > window.innerWidth - margin) {
    left = Math.max(margin, clientX - box.width);
  }

  if (top + box.height > window.innerHeight - margin) {
    top = Math.max(margin, window.innerHeight - box.height - margin);
  }

  element.style.left = `${left}px`;
  element.style.top = `${top}px`;
  const back = returnFocusId ? document.getElementById(returnFocusId) : null;
  trapFocus(element, back, 'contextmenu');
  initMenu(element, true);
  initContextHover(element);
}

// ---------------------------------------------------------------------------------------------------------------------------
// Tabs (settings page): roving tabindex and arrow keys.

/** Starts the arrow keys of a tab list once. */
export function initTabs(element) {
  if (!element || element.__niTabs) {
    return;
  }

  element.__niTabs = true;
  element.addEventListener('keydown', (event) => {
    const tabs = [...element.querySelectorAll('[role="tab"]')];
    const index = tabs.indexOf(document.activeElement);
    if (index < 0) {
      return;
    }

    let next = -1;
    if (event.key === 'ArrowRight') {
      next = (index + 1) % tabs.length;
    } else if (event.key === 'ArrowLeft') {
      next = (index - 1 + tabs.length) % tabs.length;
    } else if (event.key === 'Home') {
      next = 0;
    } else if (event.key === 'End') {
      next = tabs.length - 1;
    }

    if (next >= 0) {
      event.preventDefault();
      tabs[next].focus();
      tabs[next].click();
    }
  });
}

/**
 * Scrolls the first row of the one open group of a settings panel into view, only as far as needed. A link to Settings opens
 * only its group, so the open group is the link's group; finding it by its expanded head keeps the link's text out of every
 * selector. Sync: the class names of SettingsPage.razor and ShellScript.ScrollToOpenGroupAsync.
 */
export function scrollToOpenGroup(panel) {
  const head = panel?.querySelector('.ni-settings-group-head[aria-expanded="true"]');
  const row = head?.closest('.ni-settings-group')?.querySelector('.ni-settings-row');
  row?.scrollIntoView({ block: 'nearest' });
}

/**
 * Scrolls the part with the id partId below root to the top of its scroll area: a page opened at a part (About at licenses) shows
 * that part first. The id is the page's own constant, escaped all the same. Sync: ShellScript.ScrollToPartAsync.
 */
export function scrollToPart(root, partId) {
  root?.querySelector('#' + CSS.escape(partId))?.scrollIntoView({ block: 'start' });
}

// ---------------------------------------------------------------------------------------------------------------------------
// Toast and copy.

let toastTimer = 0;

/** Shows one toast in this window; a newer toast replaces the shown one. */
export function showToast(text, kind) {
  const toast = document.getElementById('ni-toast');
  if (!toast) {
    return;
  }

  clearTimeout(toastTimer);
  toast.textContent = text;
  toast.className = `ni-toast ni-toast-${kind || 'info'}`;
  toast.hidden = false;
  toastTimer = setTimeout(() => { toast.hidden = true; }, duration('--toast-time', 2600));
}

/** Copies text through the one clipboard write. */
export function copyText(text) {
  return writeText(text);
}

// ---------------------------------------------------------------------------------------------------------------------------
// Start and reconnect: Blazor starts here (App.razor loads it with autostart off) and reconnects on its own after sleep or a
// dropped connection: up to 1000 retries, 1 s rising to 5 s. The notice shows "Reconnecting…" while retrying; a failed probe of
// /_base/alive while the browser is online means the process is gone, so it shows the ended text. A rejected circuit reloads the
// page, which paints the current state. State names: blazor.web.js of ASP.NET Core 10 (show, hide, retrying, failed, rejected,
// paused, resume-failed).

/** Shows the reconnect notice in one of its two texts, or hides it. */
function reconnectView(element, mode) {
  if (!element) {
    return;
  }

  element.hidden = mode === 'hidden';
  element.textContent = mode === 'ended'
    ? element.getAttribute('data-ended') || ''
    : element.getAttribute('data-reconnecting') || '';
  element.setAttribute('data-state', mode);
}

/** Probes the host; true when it answered. */
async function alive() {
  try {
    const response = await fetch('/_base/alive', { cache: 'no-store' });
    return response.status === 204;
  } catch {
    return false;
  }
}

/** Watches the reconnect states of the notice element. */
export function initReconnect(element) {
  if (!element || element.__niReconnect) {
    return;
  }

  element.__niReconnect = true;
  element.addEventListener('components-reconnect-state-changed', async (event) => {
    const state = event.detail ? event.detail.state : '';
    if (state === 'hide') {
      reconnectView(element, 'hidden');
      return;
    }

    if (state === 'rejected') {
      location.reload();
      return;
    }

    reconnectView(element, 'reconnecting');
    if (navigator.onLine && !(await alive())) {
      reconnectView(element, 'ended');
    }
  });
}

/** Whether the primary pointer is coarse (touch). Sync: Components/Shell/ShellScript.cs (IsCoarsePointerAsync). */
export function isCoarsePointer() {
  return typeof window !== 'undefined' && typeof window.matchMedia === 'function'
    && window.matchMedia('(pointer: coarse)').matches;
}

/** Keeps aria-disabled select controls focusable via Tab with their tooltip while preventing dropdown activation. */
function initAriaDisabledSelects(root) {
  root.addEventListener('mousedown', (event) => {
    if (event.target instanceof HTMLSelectElement && event.target.getAttribute('aria-disabled') === 'true') {
      event.preventDefault();
      event.target.focus();
    }
  }, true);
  root.addEventListener('keydown', (event) => {
    if (event.target instanceof HTMLSelectElement && event.target.getAttribute('aria-disabled') === 'true'
      && event.key !== 'Tab' && event.key !== 'Escape') {
      event.preventDefault();
    }
  }, true);
}

/** Starts Blazor once with the reconnect options. */
function startBlazor() {
  if (window.__niBlazorStarted || typeof Blazor === 'undefined') {
    return;
  }

  window.__niBlazorStarted = true;
  Blazor.start({
    circuit: {
      reconnectionOptions: {
        maxRetries: 1000,
        retryIntervalMilliseconds: (previousAttempts) => Math.min(1000 * (previousAttempts + 1), 5000),
      },
    },
  });
}

initTooltips(document);
initMenuLinks(document);
initDocument(document);
initAriaDisabledSelects(document);
initScale();
initReconnect(document.getElementById('components-reconnect-modal'));
startBlazor();
