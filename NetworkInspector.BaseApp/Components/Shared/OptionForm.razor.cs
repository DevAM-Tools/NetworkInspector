// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The view of an option form: one <see cref="SettingEditor"/> per declared field, the Settings page's problem
/// sentences,
/// OK disabled while a problem stands, and a discard confirmation when Cancel would lose edits.</summary>
/// <typeparam name="TResult">The result record.</typeparam>
/// <remarks>Not meant for direct use: the popup frame renders it for every option form type.</remarks>
public partial class OptionForm<TResult> : IDisposable
{
    /// <summary>The form type (set by the frame from the registration).</summary>
    [Parameter, EditorRequired]
    public OptionFormType<TResult> Form { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The working state.</summary>
    private OptionFormSession? _Session;

    /// <summary>The rows.</summary>
    private IReadOnlyList<SettingRow> _Rows = [];

    /// <summary>The refusal of the last answer, or null.</summary>
    private string? _Refusal;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>Why OK does nothing now (the first problem), or null.</summary>
    private string? _Blocked => _Rows.FirstOrDefault(static row => row.Problem is not null)?.Problem;

    /// <summary>Opens the session once.</summary>
    /// <exception cref="ArgumentNullException">No form.</exception>
    protected override void OnParametersSet()
    {
        ArgumentNullException.ThrowIfNull(Form);
        if (_Session is null)
        {
            _Session = OptionFormSession.Open(Form, Parameters);
            _Rows = _Session.Rows();
        }
    }

    /// <summary>Takes a committed text.</summary>
    /// <param name="key">The field.</param>
    /// <param name="text">The text.</param>
    private void _Commit(string key, string text)
    {
        _ = _Session!.TrySet(key, text, out _);
        _Rows = _Session.Rows();
        _Refusal = null;
    }

    /// <summary>Answers with the result while no problem stands.</summary>
    /// <returns>A task.</returns>
    private async Task _OkAsync()
    {
        if (_Blocked is not null || _Session is null)
        {
            return;
        }

        TResult value = JsonSerializer.Deserialize<TResult>(_Session.ResultJson(), BaseJson.Options)!;
        _Refusal = await AnswerAsync("OK", value).ConfigureAwait(true);
    }

    /// <summary>Cancel and Escape: without edits it cancels; with edits a confirmation decides.</summary>
    /// <returns>A task.</returns>
    protected internal override async Task OnCancelRequestedAsync()
    {
        if (_Session is not { HasEdits: true })
        {
            await CancelAsync().ConfigureAwait(true);
            return;
        }

        BaseTexts t = _T;
        PopupOutcome<ConfirmResult> outcome = await OpenAsync(BasePopups.Confirm,
            new ConfirmParameters(t.DiscardChanges, t.DiscardStatement, t.Discard, t.KeepEditing, Destructive: true))
                .ConfigureAwait(true);
        if (outcome is { Answered: true, Value.Confirmed: true })
        {
            await CancelAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Releases the session.</summary>
    public void Dispose()
    {
        _Session?.Dispose();
        GC.SuppressFinalize(this);
    }
}
