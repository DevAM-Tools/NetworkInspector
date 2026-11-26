// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

// The narrow bar's browser half: keeps one window's narrowing in that tab's session storage, so a reload of the window keeps it and
// another window (its own tab or browser context) never sees it. It stores and returns the text as it is; the component parses it
// and drops what its facets do not offer. Storage the browser refuses (a private window, a full quota, a sandbox) means no
// persistence and no error: the narrowing lives until the next reload. It also hands the component the shell's tooltip hide, so
// the Filter tool's press can hide the tip that would cover the text box it opens on a phone.
// Sync: NarrowBar.razor.cs (read, write, hideTip; the stored JSON shape is the component's own, Serialize and Restore).

// The shell's module: the same address as the script tag of Tooltip.razor and ShellScript's import (this file is served at
// _content/NetworkInspector.BaseApp/Components/Shared/), so the import shares the one tooltip state of the document.
// Sync: wwwroot/shell.js (hideTip).
export { hideTip } from '../../shell.js';

/** The key prefix; the page id follows. Sync: NarrowBar.razor.cs (summary: ni.narrow.{PageId}), README § Lists (narrow bar). */
const PREFIX = 'ni.narrow.';

/**
 * Reads the stored narrowing of a page in this tab.
 * @param {string} pageId The page id.
 * @returns {string | null} The stored text, or null when nothing is stored or the storage is refused.
 */
export function read(pageId) {
  try {
    return window.sessionStorage.getItem(PREFIX + pageId);
  } catch {
    // Storage refused: nothing to restore.
    return null;
  }
}

/**
 * Stores the narrowing of a page in this tab, or removes it.
 * @param {string} pageId The page id.
 * @param {string | null} json The narrowing's stored text, or null to remove it (an empty narrowing).
 */
export function write(pageId, json) {
  try {
    if (json === null || json === undefined || json === '') {
      window.sessionStorage.removeItem(PREFIX + pageId);
    } else {
      window.sessionStorage.setItem(PREFIX + pageId, json);
    }
  } catch {
    // Storage refused or full: the narrowing stays in the window until its next reload.
  }
}
