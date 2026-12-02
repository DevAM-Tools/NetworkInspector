// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

// The one clipboard read of the base. Security: the read happens only inside this button's own click listener and only for a
// trusted event with an active user activation, so a timer, a synthetic click(), or page script get "noUserAction". The bytes stay
// here until the server checked their length against ui.clipboardReadSize and asks for them with take(); a refusal drops them.
// Rejected: an exported readText() (any page script could call it on a timer). Sync: PasteButton.razor.cs (PasteBridge.Pasted,
// PasteRules status names).

import { desktopClipboard } from "../js/desktop-host.js";

const buttons = new WeakMap();

/** Attaches the click listener of one paste button. */
export function attach(button, bridge) {
  const entry = { bytes: null, pending: false, listener: null };
  entry.listener = async (event) => {
    // One paste at a time: the button is claimed before the first await and released only when this click's report has been
    // handled, so a click during a running read or report is ignored and a report never gets the bytes of a later click.
    if (entry.pending) {
      return;
    }

    entry.pending = true;
    entry.bytes = null;
    try {
      const activation = navigator.userActivation;
      if (!event.isTrusted || !activation || !activation.isActive) {
        await report(bridge, 'noUserAction', 0);
        return;
      }

      let result;
      try {
        // Desktop window: the native clipboard; the trusted-event checks above stay the gate in both hosts.
        const desktop = desktopClipboard();
        result = desktop ? await desktop.readText() : await navigator.clipboard.readText();
      } catch {
        await report(bridge, 'refused', 0);
        return;
      }

      if (result && typeof result === 'object' && typeof result.oversizedBytes === 'number') {
        // DesktopBridge pre-checked ui.clipboardReadSize without copying the huge text into WebView script memory.
        await report(bridge, 'ok', result.oversizedBytes);
        return;
      }

      entry.bytes = new TextEncoder().encode(typeof result === 'string' ? result : '');
      await report(bridge, 'ok', entry.bytes.length);
    } finally {
      // The server's answer to the report has taken or dropped the bytes (or the circuit is gone): forget them either way.
      entry.bytes = null;
      entry.pending = false;
    }
  };
  button.addEventListener('click', entry.listener);
  buttons.set(button, entry);

  // The button renders before this attach runs (one interop round trip later), and a click in between does nothing. The marker
  // tells a UI test or an agent driving the page that a click now reads the clipboard. Sync: PasteButton.razor (data-test=paste),
  // the [data-paste-ready=true] selectors in NetworkInspector.BaseApp.UiTest (LayoutTransferTests, DesktopPageTests,
  // ClipboardJourneyTests).
  button.dataset.pasteReady = 'true';
}

/** Hands the kept bytes over once (the server streams them) and forgets them. The button stays claimed until the click's report
 *  returns (the listener releases it), so a later click cannot start while this paste is still being handled. */
export function take(button) {
  const entry = buttons.get(button);
  const bytes = entry && entry.bytes ? entry.bytes : new Uint8Array(0);
  if (entry) {
    entry.bytes = null;
  }

  return bytes;
}

/** Forgets the kept bytes (the server refused them); the listener releases the button when the report returns. */
export function drop(button) {
  const entry = buttons.get(button);
  if (entry) {
    entry.bytes = null;
  }
}

/** Removes the click listener. */
export function detach(button) {
  const entry = buttons.get(button);
  if (entry) {
    button.removeEventListener('click', entry.listener);
    buttons.delete(button);
    delete button.dataset.pasteReady;
  }
}

/** Reports a status and waits for the server's handling; a gone circuit ends quietly. */
async function report(bridge, status, length) {
  try {
    await bridge.invokeMethodAsync('Pasted', status, length);
  } catch {
    // The circuit is gone: nothing to paste into.
  }
}
