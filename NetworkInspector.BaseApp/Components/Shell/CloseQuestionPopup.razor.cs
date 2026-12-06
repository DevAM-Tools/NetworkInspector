// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The view of <see cref="BasePopups.CloseQuestion"/>: one card per affected kind with its count in words,
/// what happens, and
/// the affected things by name; the section "would be lost" with one line per Settings tab and a review button each;
/// the list of
/// what is kept for the next start; then Keep open (it has the focus, so Enter alone never closes) and the destructive
/// Close. With
/// nothing affected and nothing lost it says so and still lists what is kept.</summary>
/// <remarks>Render mode: interactive server, as every popup view (the frame sets
/// <see cref="PopupView{TParameters, TResult}.Parameters"/>).
/// The parameters passed the type's parameters check before they reached the stack
/// (<c>BasePopups.CheckCloseQuestion</c>), so
/// every list and entry is present. Headings and labels come from the window's texts; the parameters' texts are shown
/// as text. Not
/// thread-safe: used on its circuit's dispatcher only.</remarks>
/// <seealso cref="CloseQuestionParameters"/>
public partial class CloseQuestionPopup
{
    #region Texts and ids

    /// <summary>The next instance number of this process; the element ids of one instance carry it, so two windows'
    /// views in one
    /// document never share an id.</summary>
    private static long _NextInstance;

    /// <summary>The number of this instance in its element ids.</summary>
    private readonly long _Instance = Interlocked.Increment(ref _NextInstance);

    /// <summary>The base texts in the window language.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The refusal of the last answer, or null.</summary>
    private string? _Refusal;

    /// <summary>The id of the destructive hint of Close.</summary>
    private string _HintId => Invariant($"ni-close-hint-{_Instance}");

    /// <summary>The id of the heading of the section "would be lost".</summary>
    private string _LostHeadId => Invariant($"ni-close-lost-{_Instance}");

    /// <summary>The id of the heading of the saved list.</summary>
    private string _SavedHeadId => Invariant($"ni-close-saved-{_Instance}");

    /// <summary>The id of one line of the section "would be lost"; its review button is described by it, so a screen
    /// reader hears
    /// which tab the button reviews.</summary>
    /// <param name="index">The line, from 0.</param>
    /// <returns>The id.</returns>
    private string _LostLineId(int index) => Invariant($"ni-close-lost-{_Instance}-{index}");

    #endregion

    #region Answers

    /// <summary>Close: the answer <see cref="BasePopups.CloseButton"/>; the close flow then ends the
    /// application.</summary>
    /// <returns>A task.</returns>
    private async Task _CloseAsync() => _Refusal = await AnswerAsync(BasePopups.CloseButton, new()).ConfigureAwait(
        true);

    /// <summary>Keep open: the answer <see cref="BasePopups.KeepButton"/>; the application keeps running.</summary>
    /// <returns>A task.</returns>
    private async Task _KeepAsync() => _Refusal = await AnswerAsync(BasePopups.KeepButton, new()).ConfigureAwait(true);

    /// <summary>Review: the answer <see cref="BasePopups.ReviewButton"/> with the tab; the close flow keeps the
    /// application and opens
    /// Settings on that tab in every window.</summary>
    /// <param name="tab">The tab of the line (<see cref="CloseQuestionLost.Tab"/>).</param>
    /// <returns>A task.</returns>
    private async Task _ReviewAsync(string tab) => _Refusal = await AnswerAsync(BasePopups.ReviewButton, new(tab))
        .ConfigureAwait(true);

    #endregion
}
