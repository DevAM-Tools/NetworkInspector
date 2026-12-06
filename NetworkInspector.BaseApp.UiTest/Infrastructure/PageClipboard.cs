// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>The clipboard of the test browser as an in-page stand-in: <c>navigator.clipboard.writeText</c> and
/// <c>readText</c> keep
/// their text in the origin's <c>localStorage</c>, shared by every page of the browser context, so a journey never
/// writes the
/// person's clipboard.</summary>
/// <remarks>Why: the headless browser writes the operating system clipboard, which overwrote what the person copied
/// during a run. The
/// stand-in keeps the page's own rule: the base still reads only inside a user action (<c>navigator.userActivation</c>
/// is the real
/// one). Stateless; thread-safe.</remarks>
internal static class PageClipboard
{
    /// <summary>The storage key of the stand-in's text. Sync: the key in <see cref="_InitScript"/>.</summary>
    private const string _Key = "__niClipboard";

    /// <summary>The script that replaces the clipboard before any page script runs. Sync: <see cref="_Key"/>.</summary>
    private const string _InitScript = """
        (() => {
          const key = '__niClipboard';
          const clipboard = Object.freeze({
            writeText: async (text) => { localStorage.setItem(key, String(text)); },
            readText: async () => localStorage.getItem(key) ?? '',
          });
          Object.defineProperty(Navigator.prototype, 'clipboard', { get: () => clipboard, configurable: true });
        })();
        """;

    /// <summary>Installs the stand-in on every page the context opens from now on.</summary>
    /// <param name="context">The browser context; call before the first navigation.</param>
    /// <returns>A task.</returns>
    public static Task InstallAsync(IBrowserContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.AddInitScriptAsync(_InitScript);
    }

    /// <summary>The text the page wrote last.</summary>
    /// <param name="page">A page of the context.</param>
    /// <returns>The text; empty when nothing was written.</returns>
    public static Task<string> ReadAsync(IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.EvaluateAsync<string>("() => navigator.clipboard.readText()");
    }

    /// <summary>Waits until the stand-in holds a text that is not empty, then returns it (after a test emptied it with
    /// <see cref="WriteAsync"/> and clicked a tool that copies).</summary>
    /// <param name="page">A page of the context.</param>
    /// <returns>The text.</returns>
    /// <remarks>Why a synchronous check of the storage: an async predicate returns a promise, which the wait may take
    /// as true at
    /// once, so the read could come before the page's own write and return the emptied text under load.</remarks>
    public static async Task<string> WaitForTextAsync(IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        _ = await page.WaitForFunctionAsync("(key) => (localStorage.getItem(key) ?? '').length > 0", _Key);
        return await ReadAsync(page);
    }

    /// <summary>Puts a text on the stand-in, as if the person had copied it.</summary>
    /// <param name="page">A page of the context.</param>
    /// <param name="text">The text.</param>
    /// <returns>A task.</returns>
    public static async Task WriteAsync(IPage page, string text)
    {
        ArgumentNullException.ThrowIfNull(page);
        _ = await page.EvaluateAsync("(text) => navigator.clipboard.writeText(text)", text);
    }
}
