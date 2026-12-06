// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages.Settings;

/// <summary>The access-token row of the Settings page, shown only while the check is on: the token masked, the note
/// that it exists
/// only while the application runs, and Show, Copy, and Rotate.</summary>
/// <remarks>Security: threat — the token on screen or in the DOM leaks to a screenshot or another extension. Mitigation
/// — masked
/// by default, revealed only on an explicit Show in this window, never put in an attribute, a file, or a log, dropped
/// from
/// component state on leave and on rotation; Rotate runs through <see cref="WindowSession.RunKeepingSessionAsync{T}"/>,
/// so the
/// rotation ends every session except this window's own. Rejected — showing it always, and a token file the page could
/// read.
/// Residual risk — a revealed token is visible while shown, and standard output may be captured by whoever started the
/// process.</remarks>
public partial class TokenRow : IDisposable
{
    /// <summary>Runs commands with origin Ui.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The window's session (kept through a rotation).</summary>
    [Inject]
    private WindowSession _Window { get; set; } = null!;

    /// <summary>The window's popups (the rotate confirmation).</summary>
    [Inject]
    private PopupLauncher _Popups { get; set; } = null!;

    /// <summary>The window's script calls (copy).</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>The window's toasts.</summary>
    [Inject]
    private ToastService _Toasts { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The revealed token while shown, else null (never read before Show).</summary>
    private string? _Revealed;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>Drops the revealed token.</summary>
    public void Dispose()
    {
        _Revealed = null;
        GC.SuppressFinalize(this);
    }

    /// <summary>Reveals the token in this window.</summary>
    /// <returns>A task.</returns>
    private async Task _ShowAsync() => _Revealed = await _RevealAsync().ConfigureAwait(true);

    /// <summary>Copies the token through the one clipboard module.</summary>
    /// <returns>A task.</returns>
    private async Task _CopyAsync()
    {
        string? token = await _RevealAsync().ConfigureAwait(true);
        if (token is null)
        {
            return;
        }

        bool copied = await _Script.CopyTextAsync(token).ConfigureAwait(true);
        _Toasts.Show(copied ? _T.Copied : _T.ClipboardWriteFailed, copied ? ToastKind.Success : ToastKind.Warning);
    }

    /// <summary>Rotates the token after a confirmation; this window's session is kept.</summary>
    /// <returns>A task.</returns>
    private async Task _RotateAsync()
    {
        BaseTexts t = _T;
        PopupOutcome<ConfirmResult> outcome = await _Popups.OpenAsync(BasePopups.Confirm,
            new ConfirmParameters(t.RotateTokenTitle, t.RotateStatement, t.RotateToken, t.Cancel, Destructive: true),
                CancellationToken.None)
            .ConfigureAwait(true);
        if (outcome is not { Answered: true, Value.Confirmed: true })
        {
            return;
        }

        _ = await _Window.RunKeepingSessionAsync(async () => await _Commands.RunAsync("access.token.rotate").ConfigureAwait(true))
            .ConfigureAwait(true);
        _Revealed = null;
    }

    /// <summary>Runs <c>access.token.show</c> with reveal and reads the token of the answer.</summary>
    /// <returns>The token, or null after a refusal.</returns>
    private async Task<string?> _RevealAsync()
    {
        JsonCommandAnswer answer = await _Commands.RunAsync("access.token.show", "{\"reveal\":true}").ConfigureAwait(true);
        if (!answer.Ok || answer.ResultJson is not { } json)
        {
            return null;
        }

        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("token", out JsonElement token)
            ? token.GetString()
            : null;
    }
}
