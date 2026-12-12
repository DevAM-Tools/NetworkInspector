// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Clipboard;

/// <summary>Writes text to the clipboard of the person's window; one instance per circuit.</summary>
/// <param name="js">The circuit's JavaScript runtime.</param>
/// <remarks>Thread safety: per circuit, used on its context. The text never travels back: there is no read here; reads
/// are only
/// <see cref="PasteButton"/>'s, inside a trusted user event. The module is <c>clipboard.js</c>, the one write function
/// every copy
/// of the base shares.</remarks>
internal sealed class ClipboardWriter(IJSRuntime js) : IAsyncDisposable
{
    /// <summary>The module URL. Sync: the import of <c>shell.js</c>.</summary>
    internal const string ModuleUrl = "./_content/NetworkInspector.BaseApp/clipboard.js";

    /// <summary>The import, started by the first write.</summary>
    private Task<IJSObjectReference>? _Import;

    /// <summary>Writes <paramref name="text"/>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>False when the browser refused (no focus, permission) or the window is gone.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    internal async ValueTask<bool> TryWriteAsync(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            if (_Import is null || _Import.IsCanceled || _Import.IsFaulted)
            {
                _Import = js.InvokeAsync<IJSObjectReference>("import", ModuleUrl).AsTask();
            }

            IJSObjectReference module = await _Import.ConfigureAwait(true);
            return await module.InvokeAsync<bool>("writeText", cancellationToken, text).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or OperationCanceledException)
        {
            // The window closed or the call was cancelled: nothing was written.
            return false;
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_Import is not { IsCompletedSuccessfully: true })
        {
            return;
        }

        try
        {
            IJSObjectReference module = await _Import.ConfigureAwait(false);
            await module.DisposeAsync().ConfigureAwait(false);
        }
        catch (JSDisconnectedException)
        {
            // The circuit is gone: nothing left to release.
        }
    }
}
