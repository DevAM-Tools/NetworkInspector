// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The view of <see cref="BasePopups.Confirm"/>: the statement and two buttons, Cancel first (it has the
/// focus, so Enter
/// alone never confirms); a destructive confirm is marked and described as such.</summary>
public partial class ConfirmPopup
{
    /// <summary>The next hint id of this process.</summary>
    private static long _NextId;

    /// <summary>The id of the destructive hint.</summary>
    private readonly string _HintId = Invariant($"ni-confirm-hint-{Interlocked.Increment(ref _NextId)}");

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The refusal of the last answer, or null.</summary>
    private string? _Refusal;

    /// <summary>Confirms.</summary>
    /// <returns>A task.</returns>
    private async Task _ConfirmAsync() => _Refusal = await AnswerAsync(BasePopups.ConfirmButton, new ConfirmResult(
        true)).ConfigureAwait(true);
}
