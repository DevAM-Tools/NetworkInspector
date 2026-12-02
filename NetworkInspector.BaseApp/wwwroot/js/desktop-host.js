// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

// Desktop window guards and the clipboard bridge. Inert unless the document runs in the desktop window (html data-host).
// Sync: NetworkInspector.BaseApp.Desktop/DesktopBridge.cs (op names, answer signature); NetworkInspector.BaseApp/Hosting/
// DesktopHostMarker.cs (data-host).

const isDesktop = document.documentElement.dataset.host === "desktop";

/** Bridge request timeout. Internal tuning, not a limit: a native answer takes milliseconds; a lost one must not hang. */
const answerTimeoutMs = 10000;

/** True for a key the WebView would turn into a browser action: reload, find, back and forward, zoom, print, save, source. */
export function isBrowserKey(e) {
  const mod = e.ctrlKey || e.metaKey;
  switch (e.key) {
    case "F5": case "F3": case "BrowserBack": case "BrowserForward": case "BrowserRefresh": case "BrowserSearch":
      return true;
    case "ArrowLeft": case "ArrowRight":
      return e.altKey && !mod;
    case "r": case "R": case "f": case "F": case "g": case "G": case "p": case "P": case "s": case "S": case "u": case "U":
    case "+": case "=": case "-": case "_": case "0":
      return mod;
    default:
      return false;
  }
}

/** Installs the guards: capture phase, preventDefault only, so the application's own key and menu handlers still run. */
function installGuards() {
  window.addEventListener("keydown", (e) => { if (isBrowserKey(e)) { e.preventDefault(); } }, { capture: true });
  window.addEventListener("contextmenu", (e) => e.preventDefault(), { capture: true });
  window.addEventListener("wheel", (e) => { if (e.ctrlKey || e.metaKey) { e.preventDefault(); } }, { capture: true, passive: false });

  // Mouse buttons 3 and 4 navigate back and forward on release.
  window.addEventListener("mouseup", (e) => { if (e.button === 3 || e.button === 4) { e.preventDefault(); } }, { capture: true });
}

let nextId = 1;
const waiting = new Map();

/** Sends one bridge request; resolves with the answer text, rejects on failure or timeout. */
function request(op, text) {
  const id = nextId++;
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => {
      waiting.delete(id);
      reject(new Error("The desktop clipboard did not answer."));
    }, answerTimeoutMs);
    waiting.set(id, { resolve, reject, timer });
    window.invokeCSharpAction(JSON.stringify(text === undefined ? { op, id } : { op, id, text }));
  });
}

/** Called by the host through InvokeScript. */
function answer(id, ok, text, oversizedBytes) {
  const entry = waiting.get(id);
  if (!entry) {
    return;
  }

  waiting.delete(id);
  clearTimeout(entry.timer);
  if (ok) {
    entry.resolve(oversizedBytes !== null && oversizedBytes !== undefined ? { oversizedBytes } : text);
  } else {
    entry.reject(new Error("The desktop clipboard refused the request."));
  }
}

/** The clipboard of the desktop window, or null in a browser (clipboard.js then uses navigator.clipboard). */
export function desktopClipboard() {
  if (!isDesktop || typeof window.invokeCSharpAction !== "function") {
    return null;
  }

  return {
    writeText: (text) => request("clipboard.write", String(text)),

    // Read only inside a user action, as navigator.clipboard.readText requires in a browser.
    readText: () => navigator.userActivation && !navigator.userActivation.isActive
      ? Promise.reject(new Error("Paste needs a user action."))
      : request("clipboard.read"),
  };
}

if (isDesktop) {
  window.niDesktop = Object.freeze({ answer });
  installGuards();
}
