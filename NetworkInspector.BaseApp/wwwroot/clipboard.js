// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

// The one clipboard write of the base: every copy (About, token, messages, list rows) ends here, so the desktop window routes this
// one function to the system clipboard. Sync: NetworkInspector.BaseApp/Clipboard/ClipboardWriter.cs (the bool contract).

import { desktopClipboard } from "./js/desktop-host.js";

/** Writes `text` to the clipboard; false when it was refused (no permission, no secure context, no focus, the desktop bridge said
 *  no). In the desktop window through the native clipboard (WebView permission prompts differ per engine). */
export async function writeText(text) {
  try {
    const desktop = desktopClipboard();
    if (desktop) {
      await desktop.writeText(text);
      return true;
    }

    await navigator.clipboard.writeText(text);
    return true;
  } catch {
    return false;
  }
}
