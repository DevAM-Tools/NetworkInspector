// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Clipboard;

/// <summary>
/// A button that reads the clipboard only when the person clicks it, bounded by <c>ui.clipboardReadSize</c>, and hands
/// the text to
/// <see cref="Pasted"/>.
/// </summary>
/// <remarks>
/// Security: threat — page script or a forged bridge call reading the person's clipboard without their action, or a
/// huge paste
/// exhausting memory. Mitigation — the read exists only inside the trusted click listener of this button
/// (<c>event.isTrusted</c>
/// and <c>navigator.userActivation.isActive</c>); the bytes stay in the browser until the server checked the reported
/// length
/// against the live limit, then travel as one bounded stream decoded with a strict UTF-8 decoder. Rejected — an
/// exported
/// <c>readText()</c> (any page script could call it on a timer). Residual risk — a plugin page can render a paste
/// button and ask the
/// person to click it.
/// Sync: <c>PasteButton.razor.js</c> (<c>attach</c>, <c>take</c>, <c>drop</c>, <c>detach</c>, the status names,
/// the <c>data-paste-ready</c> marker set once the listener is attached).
/// </remarks>
/// <example><code>&lt;PasteButton Pasted="_OnPastedAsync" /&gt;</code></example>
public sealed partial class PasteButton : IAsyncDisposable
{
    /// <summary>The module URL (collocated module of the Razor class library).</summary>
    private const string _ModuleUrl = "./_content/NetworkInspector.BaseApp/Clipboard/PasteButton.razor.js";

    /// <summary>Cancels a running read when the button goes away.</summary>
    private readonly CancellationTokenSource _Cancel = new();

    /// <summary>The button.</summary>
    private ElementReference _Button;

    /// <summary>The module.</summary>
    private IJSObjectReference? _Module;

    /// <summary>The bridge reference.</summary>
    private DotNetObjectReference<PasteBridge>? _Bridge;

    /// <summary>The problem of the last paste, or null.</summary>
    private string? _Problem;

    /// <summary>Whether the button was disposed.</summary>
    private bool _Disposed;

    /// <summary>Receives the pasted text. Required.</summary>
    [Parameter, EditorRequired]
    public EventCallback<string> Pasted { get; set; }

    /// <summary>The visible label and accessible name; null uses the base text Paste.</summary>
    [Parameter]
    public string? Label { get; set; }

    /// <summary>The script runtime.</summary>
    [Inject]
    private IJSRuntime _Js { get; set; } = null!;

    /// <summary>The composition (the live limit).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's toasts.</summary>
    [Inject]
    private ToastService _Toasts { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The label shown.</summary>
    private string _Label => Label is not null
        ? Label
        : _Texts.Current.Paste;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_Disposed)
        {
            return;
        }

        _Disposed = true;
        await _Cancel.CancelAsync().ConfigureAwait(true);

        // Detach the listener, release the module, then the bridge reference: each in its own try for a gone circuit.
        await _TryAsync(() => _Module is null
            ? ValueTask.CompletedTask
            : _Module.InvokeVoidAsync("detach", _Button)).ConfigureAwait(true);
        await _TryAsync(() => _Module?.DisposeAsync() ?? ValueTask.CompletedTask).ConfigureAwait(true);
        _Bridge?.Dispose();
        _Cancel.Dispose();
    }

    /// <summary>Handles the status the click listener reported; reads the bytes only after the checks.</summary>
    /// <param name="status"><c>ok</c>, <c>noUserAction</c>, or <c>refused</c>.</param>
    /// <param name="length">The UTF-8 byte length of the clipboard text.</param>
    /// <returns>A task.</returns>
    internal async Task OnPastedAsync(string? status, long length)
    {
        if (_Disposed || _Module is null)
        {
            return;
        }

        // Security: the browser's length is checked against the live limit here again; the browser value is not
        // trusted.
        Limit limit = _Composition.Settings.View(SettingScopeId.Application).GetLiveLimit(BaseAppLimits
            .UiClipboardReadSize.Key)!; // Non-null: core limit.
        BaseTexts texts = _Texts.Current;
        if (!PasteRules.TryAccept(status, length, limit, texts, out string? problem))
        {
            await _TryAsync(() => _Module.InvokeVoidAsync("drop", _Button)).ConfigureAwait(true);
            _ShowProblem(problem);
            return;
        }

        string? text = await _ReadAsync((int)length, texts).ConfigureAwait(true);
        if (text is null || _Disposed)
        {
            return;
        }

        _Problem = null;
        StateHasChanged();
        await Pasted.InvokeAsync(text).ConfigureAwait(true);
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender || !RendererInfo.IsInteractive)
        {
            return;
        }

        try
        {
            _Module = await _Js.InvokeAsync<IJSObjectReference>("import", _Cancel.Token, _ModuleUrl).ConfigureAwait(true);
            if (_Disposed)
            {
                return;
            }

            _Bridge = DotNetObjectReference.Create(new PasteBridge(this));
            await _Module.InvokeVoidAsync("attach", _Cancel.Token, _Button, _Bridge).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or OperationCanceledException)
        {
            // The window closed during the start.
        }
    }

    /// <summary>Runs a script call; a gone circuit or a cancelled call ends quietly.</summary>
    /// <param name="call">The call.</param>
    /// <returns>A task.</returns>
    private static async Task _TryAsync(Func<ValueTask> call)
    {
        try
        {
            await call().ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The circuit is gone: nothing to read or release.
        }
    }

    /// <summary>Streams the kept bytes from the browser, bounded by the checked length, and decodes them
    /// strictly.</summary>
    /// <param name="length">The checked length.</param>
    /// <param name="texts">The texts.</param>
    /// <returns>The text, or null after a problem (shown).</returns>
    private async Task<string?> _ReadAsync(int length, BaseTexts texts)
    {
        byte[] bytes = new byte[length];
        int read = 0;
        try
        {
            IJSStreamReference stream = await _Module!.InvokeAsync<IJSStreamReference>("take", _Cancel.Token, _Button)
                .ConfigureAwait(true);
            await using (stream.ConfigureAwait(true))
            {
                // The stream's bound is the length the server accepted: a browser that sends more fails the read.
                Stream body = await stream.OpenReadStreamAsync(maxAllowedSize: Math.Max(length, 1), _Cancel.Token)
                    .ConfigureAwait(true);
                await using (body.ConfigureAwait(true))
                {
                    int chunk;
                    while (read < length && (chunk = await body.ReadAsync(bytes.AsMemory(read), _Cancel.Token)
                        .ConfigureAwait(true)) > 0)
                    {
                        read += chunk;
                    }
                }
            }
        }
        catch (Exception exception) when (exception is JSException
            or JSDisconnectedException
            or IOException
            or InvalidOperationException
            or TaskCanceledException or OperationCanceledException)
        {
            _ShowProblem(texts.ClipboardReadFailed);
            return null;
        }

        if (!PasteRules.TryDecode(bytes.AsSpan(0, read), length, texts, out string? text, out string? problem))
        {
            _ShowProblem(problem);
            return null;
        }

        return text;
    }

    /// <summary>Shows a problem as a toast and next to the button.</summary>
    /// <param name="problem">The sentence.</param>
    private void _ShowProblem(string problem)
    {
        _Problem = problem;
        _Toasts.Show(problem, ToastKind.Warning);
        StateHasChanged();
    }
}

/// <summary>The click listener's entry point of one paste button. Not meant for direct use: public because the
/// JavaScript interop
/// invokes only public types; the constructor is internal. Sync: <c>PasteButton.razor.js</c>.</summary>
/// <remarks>Thread safety: stateless; the interop calls it on the circuit's synchronization context.</remarks>
public sealed class PasteBridge
{
    /// <summary>The button.</summary>
    private readonly PasteButton _Button;

    /// <summary>Creates the bridge.</summary>
    /// <param name="button">The button.</param>
    internal PasteBridge(PasteButton button)
    {
        ArgumentNullException.ThrowIfNull(button);
        _Button = button;
    }

    /// <summary>The status of one click; every argument is untrusted.</summary>
    /// <param name="status"><c>ok</c>, <c>noUserAction</c>, or <c>refused</c>.</param>
    /// <param name="length">The UTF-8 byte length.</param>
    /// <returns>A task.</returns>
    [JSInvokable]
    public Task Pasted(string? status, long length) => _Button.OnPastedAsync(status, length);
}

/// <summary>The server checks of a paste: status, length against the live limit, and strict UTF-8.</summary>
/// <remarks>Stateless; thread-safe. The one home of the paste decisions (<see cref="PasteButton"/> calls it).</remarks>
internal static class PasteRules
{
    /// <summary>The status of a read from a trusted click.</summary>
    internal const string Ok = "ok";

    /// <summary>The status of a click without a user action (a timer, a synthetic click, page script).</summary>
    internal const string NoUserAction = "noUserAction";

    /// <summary>The strict decoder: an invalid byte sequence throws instead of becoming a replacement
    /// character.</summary>
    private static readonly UTF8Encoding _Strict = new(encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    /// <summary>Decides whether the bytes of a click may be read.</summary>
    /// <param name="status">The reported status.</param>
    /// <param name="length">The reported UTF-8 length.</param>
    /// <param name="limit">The live <c>ui.clipboardReadSize</c>.</param>
    /// <param name="texts">The texts.</param>
    /// <param name="problem">The sentence to show when refused.</param>
    /// <returns><see langword="true"/> when the bytes may be read.</returns>
    internal static bool TryAccept(string? status, long length, Limit limit, BaseTexts texts, [NotNullWhen(
        false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(limit);
        ArgumentNullException.ThrowIfNull(texts);
        // An empty clipboard is its own reason: there is nothing to read, and a read of zero bytes would end as a
        // failed read.
        problem = status switch
        {
            Ok when length < 0 || length > Array.MaxLength => texts.ClipboardReadFailed,
            Ok when length == 0 => texts.ClipboardEmpty,
            Ok when length > limit.Ceiling => BaseAppLimits.HitMessage(limit, Invariant($"Pasting {length:N0} bytes")),
            Ok => null,
            NoUserAction => texts.PasteNeedsUserAction,
            _ => texts.ClipboardReadFailed,
        };
        return problem is null;
    }

    /// <summary>Decodes the streamed bytes strictly.</summary>
    /// <param name="bytes">The bytes read.</param>
    /// <param name="expected">The accepted length.</param>
    /// <param name="texts">The texts.</param>
    /// <param name="text">The text when the method returns <see langword="true"/>.</param>
    /// <param name="problem">The sentence when it returns <see langword="false"/>.</param>
    /// <returns><see langword="false"/> for a length that differs from the accepted one or invalid UTF-8.</returns>
    internal static bool TryDecode(ReadOnlySpan<byte> bytes, long expected, BaseTexts texts, [NotNullWhen(
        true)] out string? text,
        [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(texts);
        text = null;
        if (bytes.Length != expected)
        {
            problem = texts.ClipboardReadFailed;
            return false;
        }

        try
        {
            text = _Strict.GetString(bytes);
            problem = null;
            return true;
        }
        catch (DecoderFallbackException)
        {
            problem = texts.PasteInvalidText;
            return false;
        }
    }
}
