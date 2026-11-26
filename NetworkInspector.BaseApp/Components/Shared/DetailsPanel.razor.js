// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

// The details panel's browser half: the divider previews a drag by setting --details-share on the root and sends one Resize when the
// drag ends or per arrow key; Escape inside the open panel or its list sends Close; after a close the focus goes back to the list.
// The focus stays where the person put it when the panel opens: the list stays usable above the panel at every width, so nothing
// has to move it into the panel. It never decides the layout: listpages.css lays out the split from data-open and --details-share,
// and the component stores the share by command. No polling, no resize listener. It also keeps one window's maximized panel in that
// tab's session storage, so a reload of the window keeps it and another window never sees it. It names the list's form on the root
// (data-heading while the list shows a heading row), because the list's table form is a container query on the list that the
// split's own rule cannot see; the floor itself stays in the CSS.
// Sync: DetailsPanel.razor (classes, data-open, data-maximized, the inline --details-share), DetailsPanel.razor.cs (Resize, Close,
// readMaximized, writeMaximized; MIN, MAX, and DEFAULT ↔ DetailsShareRules), Styles/listpages.css (the divider's track is --divider;
// the fallback of --details-share ↔ DEFAULT).

/** The smallest and largest share of the panel. Sync: DetailsShareRules.Min, DetailsShareRules.Max. */
const MIN = 0.15;
const MAX = 0.85;

/** The share of a page without a stored one: half the height. Sync: DetailsShareRules.Default, the fallback of --details-share in
 *  Styles/listpages.css. */
const DEFAULT = 0.5;

/** The key prefix of a maximized panel in the tab's session storage; the page id follows. Sync: DetailsPanel.razor.cs (summary:
 *  ni.details.maximized.{PageId}). */
const MAXIMIZED = 'ni.details.maximized.';

/** Share change per arrow key press. */
const KEY_STEP = 0.05;

/** Divider travel in px below which a press is a click, not a drag. */
const SPLIT_START = 2;

/** Elements whose own Escape wins over the panel's (a popover, a menu, a dialog inside the root). */
const OWN_ESCAPE = '[data-popover], [role=menu], [role=dialog]';

/**
 * Observes one details panel until dispose.
 * @param {HTMLElement} root The .ni-details-split element.
 * @param {any} bridge The DotNetObjectReference of the DetailsPanel component.
 * @returns {{ focusList: () => void, dispose: () => void }} The handle.
 */
export function observe(root, bridge) {
  let disposed = false;
  let drag = null;
  let before = null;

  // A call to the circuit; a closed circuit is no error here (the component goes away with it).
  const call = (name, ...args) => {
    if (!disposed) {
      bridge.invokeMethodAsync(name, ...args).catch(() => {});
    }
  };

  const clamp = (share) => Math.min(Math.max(share, MIN), MAX);
  const isOpen = () => root.dataset.open === 'true';

  // The shown share: the preview of a drag or key, else the stored one the component rendered inline.
  const shareNow = () => {
    const value = parseFloat(root.style.getPropertyValue('--details-share'));
    return Number.isFinite(value) ? clamp(value) : DEFAULT;
  };

  // The preview: the root's custom property and the divider's value for assistive technology; the component's next render writes
  // the same values once the command stored the share.
  const preview = (divider, share) => {
    root.style.setProperty('--details-share', String(share));
    divider.setAttribute('aria-valuenow', String(Math.round(share * 100)));
  };

  // The share for a pointer at clientY: the panel's height below the divider's middle over the height both share (the root without
  // the divider's track, --divider), as the grid sizes the panel row.
  const shareAt = (clientY) => {
    const box = root.getBoundingClientRect();
    const track = parseFloat(getComputedStyle(root).getPropertyValue('--divider')) || 0;
    const room = box.height - track;
    return room > 0 ? clamp((box.bottom - clientY - (track / 2)) / room) : shareNow();
  };

  const dividerOf = (event) => {
    const target = event.target instanceof Element ? event.target : null;
    const divider = target ? target.closest('.ni-details-divider') : null;
    return divider && divider.parentElement === root ? divider : null;
  };

  // Drag: pointer capture on the divider, a preview per move, one Resize on release (a press that travelled less than SPLIT_START
  // is a click: it restores the shown share and sends nothing).
  const onDown = (event) => {
    const divider = dividerOf(event);
    if (!divider || event.button !== 0) {
      return;
    }

    drag = { divider, pointer: event.pointerId, y: event.clientY, start: shareNow(), share: null };
    divider.setPointerCapture(event.pointerId);
    event.preventDefault();
  };

  const onMove = (event) => {
    if (drag === null || event.pointerId !== drag.pointer) {
      return;
    }

    drag.share = shareAt(event.clientY);
    preview(drag.divider, drag.share);
  };

  const onUp = (event) => {
    if (drag === null || event.pointerId !== drag.pointer) {
      return;
    }

    const { divider, y, start, share } = drag;
    drag = null;
    divider.releasePointerCapture?.(event.pointerId);
    if (share === null || Math.abs(event.clientY - y) < SPLIT_START) {
      preview(divider, start);
      return;
    }

    if (share !== start) {
      call('Resize', share);
    }
  };

  const onCancel = (event) => {
    if (drag !== null && event.pointerId === drag.pointer) {
      preview(drag.divider, drag.start);
      drag = null;
    }
  };

  // Keys: ArrowUp and ArrowDown on the divider change the share by KEY_STEP (one Resize per press that changes it); Escape inside
  // the open root closes the panel unless a popover, menu, or dialog handled or owns it.
  const onKey = (event) => {
    const divider = dividerOf(event);
    if (divider && (event.key === 'ArrowUp' || event.key === 'ArrowDown')) {
      event.preventDefault();
      const start = shareNow();
      const share = clamp(Math.round((start + (event.key === 'ArrowUp' ? KEY_STEP : -KEY_STEP)) * 100) / 100);
      if (share !== start) {
        preview(divider, share);
        call('Resize', share);
      }

      return;
    }

    const target = event.target instanceof Element ? event.target : null;
    if (event.key !== 'Escape' || event.defaultPrevented || !isOpen() || (target && target.closest(OWN_ESCAPE))) {
      return;
    }

    event.preventDefault();
    call('Close');
  };

  // The open state: remember the focus when the panel opens, so a close can give it back where the root holds no list of its own.
  const opened = new MutationObserver(() => {
    if (isOpen()) {
      before = document.activeElement;
    }
  });
  opened.observe(root, { attributes: true, attributeFilter: ['data-open'] });

  // The list's form: a heading row shows only where the list's table fits (a container query on the list), and only then does the
  // list's floor hold it (Styles/listpages.css, data-heading). A width change is what switches the form, and it resizes the list
  // slot, so one ResizeObserver on the slot re-reads the form; setting the same value again changes nothing, so the resize that the
  // new floor causes ends there. Perf: one query and one layout read per resize of the slot.
  const slot = root.querySelector(':scope > .ni-details-list');
  const nameForm = () => {
    const heading = slot ? slot.querySelector('.ni-entry-headrow') : null;
    const shown = heading !== null && heading.getClientRects().length > 0;
    if ((root.dataset.heading === 'true') !== shown) {
      if (shown) {
        root.dataset.heading = 'true';
      } else {
        delete root.dataset.heading;
      }
    }
  };
  const form = slot && typeof ResizeObserver === 'function' ? new ResizeObserver(nameForm) : null;
  form?.observe(slot);

  root.addEventListener('pointerdown', onDown);
  root.addEventListener('pointermove', onMove);
  root.addEventListener('pointerup', onUp);
  root.addEventListener('pointercancel', onCancel);
  root.addEventListener('keydown', onKey);

  return {
    /** After a close: focuses the list inside the root, else (an application's own list) the element focused before the open. */
    focusList() {
      const list = root.querySelector(':scope > .ni-details-list .ni-list');
      if (list) {
        list.focus({ preventScroll: true });
      } else if (before && before.isConnected && before !== document.body) {
        before.focus({ preventScroll: true });
      }

      before = null;
    },

    /** Ends the module: listeners and the observer go, nothing is sent afterwards. */
    dispose() {
      disposed = true;
      opened.disconnect();
      form?.disconnect();
      root.removeEventListener('pointerdown', onDown);
      root.removeEventListener('pointermove', onMove);
      root.removeEventListener('pointerup', onUp);
      root.removeEventListener('pointercancel', onCancel);
      root.removeEventListener('keydown', onKey);
    },
  };
}

/**
 * Reads whether the panel of a page is maximized in this tab.
 * @param {string} pageId The page id.
 * @returns {boolean} True when it was left maximized; false when not, nothing is stored, or the storage is refused.
 */
export function readMaximized(pageId) {
  try {
    return window.sessionStorage.getItem(MAXIMIZED + pageId) === 'true';
  } catch {
    // Storage refused (a private window, a sandbox): nothing to restore.
    return false;
  }
}

/**
 * Stores whether the panel of a page is maximized in this tab; not maximized removes the key.
 * @param {string} pageId The page id.
 * @param {boolean} maximized Whether it is maximized.
 */
export function writeMaximized(pageId, maximized) {
  try {
    if (maximized) {
      window.sessionStorage.setItem(MAXIMIZED + pageId, 'true');
    } else {
      window.sessionStorage.removeItem(MAXIMIZED + pageId);
    }
  } catch {
    // Storage refused or full: the state stays in the window until its next reload.
  }
}
