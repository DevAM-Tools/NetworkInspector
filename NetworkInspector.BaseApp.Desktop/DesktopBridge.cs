// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>The page's way to the operating system clipboard in the desktop window: the page posts a JSON request through the
/// WebView's <c>invokeCSharpAction</c>, the bridge answers through <c>window.niDesktop.answer(id, ok, text)</c>.</summary>
/// <remarks>UI thread only (Avalonia objects are thread-affine, so every await keeps the context: <c>ConfigureAwait(true)</c>).
/// Security: the window shows only the application's own pages (navigation guard), so requests come from the application's scripts
/// and from accepted plugins, which run with the user's rights in the process anyway. Rejected: a native user-gesture check (the
/// WebView reports no gestures to the host); the page script reads only inside a user action instead
/// (<c>navigator.userActivation.isActive</c>). Residual risk: an accepted plugin script can read the clipboard without a gesture in
/// the desktop window. The read limit <c>ui.clipboardReadSize</c> stays enforced by the server where the pasted text arrives.
/// Sync: NetworkInspector.BaseApp/wwwroot/js/desktop-host.js (<c>request</c>, <c>answer</c>, the op names).</remarks>
/// <param name="webView">The window's web view (the answers run as script in its page).</param>
/// <param name="clipboard">The window's text clipboard (the operating system's in a run, in memory in the shell's tests).</param>
internal sealed class DesktopBridge(IShellWebView webView, IShellClipboard clipboard)
{
    /// <summary>Handles one message of the page; unknown or malformed messages are answered with a failure.</summary>
    /// <param name="body">The raw message; may be null.</param>
    public void OnMessage(string? body)
    {
        if (!BridgeMessage.TryParse(body, out BridgeMessage? message, out long id))
        {
            _ = _AnswerAsync(id, ok: false, text: null);
            return;
        }

        _ = _HandleAsync(message);
    }

    /// <summary>Runs one clipboard request and answers it.</summary>
    /// <param name="message">The request.</param>
    /// <returns>A task.</returns>
    private async Task _HandleAsync(BridgeMessage message)
    {
        bool ok;
        string? text = null;
        try
        {
            switch (message.Op)
            {
                case BridgeMessage.WriteOp:
                    await clipboard.SetTextAsync(message.Text ?? string.Empty).ConfigureAwait(true);
                    ok = true;
                    break;
                default:
                    text = await clipboard.TryGetTextAsync().ConfigureAwait(true);
                    ok = text is not null;
                    break;
            }
        }
        catch (InvalidOperationException)
        {
            // The platform offers no clipboard: the page gets a failed answer and shows its own message.
            ok = false;
        }

        await _AnswerAsync(message.Id, ok, text).ConfigureAwait(true);
    }

    /// <summary>Calls the page's answer function; the text is a JSON string literal, which is a safe JavaScript literal.</summary>
    /// <param name="id">The request id (0 is ignored by the page).</param>
    /// <param name="ok">Whether the request succeeded.</param>
    /// <param name="text">The read text, or null.</param>
    /// <returns>A task.</returns>
    private async Task _AnswerAsync(long id, bool ok, string? text)
    {
        string literal = JsonSerializer.Serialize(text, BridgeJsonContext.Default.String);
        string okLiteral = ok
            ? "true"
            : "false";
        await webView.ExecuteScriptAsync(Invariant($"window.niDesktop && window.niDesktop.answer({id}, {okLiteral}, {literal})")).ConfigureAwait(true);
    }
}

/// <summary>One page request: <c>{"op":"clipboard.write","id":7,"text":"…"}</c> or <c>{"op":"clipboard.read","id":8}</c>.</summary>
/// <param name="Op">The operation.</param>
/// <param name="Id">The request id, from 1.</param>
/// <param name="Text">The text of a write.</param>
internal sealed record BridgeMessage(string Op, long Id, string? Text)
{
    /// <summary>Writes text to the clipboard.</summary>
    public const string WriteOp = "clipboard.write";

    /// <summary>Reads text from the clipboard.</summary>
    public const string ReadOp = "clipboard.read";

    /// <summary>Parses a page message strictly (unknown members, a missing id, an unknown op, or a write without text fail).</summary>
    /// <param name="body">The raw message; may be <see langword="null"/>.</param>
    /// <param name="message">The request when the method returns <see langword="true"/>.</param>
    /// <param name="id">The request id when it could be read, else 0 (the page ignores an answer to id 0).</param>
    /// <returns>Whether the message is a valid request.</returns>
    public static bool TryParse(string? body, [NotNullWhen(true)] out BridgeMessage? message, out long id)
    {
        message = null;
        id = 0;
        if (string.IsNullOrEmpty(body))
        {
            return false;
        }

        BridgeMessage? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize(body, BridgeJsonContext.Default.BridgeMessage);
        }
        catch (JsonException)
        {
            return false;
        }

        if (parsed is null || parsed.Id < 1)
        {
            return false;
        }

        id = parsed.Id;
        if (parsed.Op is not (WriteOp or ReadOp) || (parsed.Op == WriteOp && parsed.Text is null))
        {
            return false;
        }

        message = parsed;
        return true;
    }
}

/// <summary>Source-generated JSON for the bridge: strict members, no reflection.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(BridgeMessage))]
[JsonSerializable(typeof(string))]
internal sealed partial class BridgeJsonContext : JsonSerializerContext;
