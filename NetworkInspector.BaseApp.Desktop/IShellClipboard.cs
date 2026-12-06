// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>The text clipboard one window's page reaches through the bridge: the operating system clipboard in a real
/// run
/// (<see cref="WindowClipboard"/>), an in-memory one in the shell's tests, so a test never writes the person's
/// clipboard.</summary>
/// <remarks>UI thread only.</remarks>
/// <seealso cref="DesktopBridge"/>
/// <seealso cref="IDesktopPlatform.CreateClipboard"/>
internal interface IShellClipboard
{
    /// <summary>Puts a text on the clipboard.</summary>
    /// <param name="text">The text.</param>
    /// <returns>A task.</returns>
    Task SetTextAsync(string text);

    /// <summary>Reads the clipboard's text.</summary>
    /// <returns>The text, or null when the clipboard holds none.</returns>
    Task<string?> TryGetTextAsync();
}

/// <summary>The operating system clipboard of one window (Avalonia's <see cref="TopLevel.Clipboard"/>).</summary>
/// <param name="window">The window.</param>
/// <remarks>UI thread only. A window without a clipboard (none on this platform) fails each call, so the page gets a
/// failed answer.</remarks>
internal sealed class WindowClipboard(TopLevel window) : IShellClipboard
{
    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The platform offers no clipboard.</exception>
    public async Task SetTextAsync(string text) =>
        await _Clipboard().SetTextAsync(text).ConfigureAwait(true);

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The platform offers no clipboard.</exception>
    public async Task<string?> TryGetTextAsync() =>
        await _Clipboard().TryGetTextAsync().ConfigureAwait(true);

    /// <summary>The window's clipboard.</summary>
    /// <returns>The clipboard.</returns>
    /// <exception cref="InvalidOperationException">The platform offers none.</exception>
    private IClipboard _Clipboard() => window.Clipboard
        ?? throw new InvalidOperationException("The platform offers no clipboard.");
}
