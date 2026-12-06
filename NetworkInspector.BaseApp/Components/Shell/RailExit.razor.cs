// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The one Exit control of the shell, at the foot of the page rail (below the collapse button) and of the
/// drawer (below the
/// pages): a power icon and the label <c>Exit {display name}</c>, which becomes the tooltip while the rail is
/// collapsed. A press asks
/// the close question (<see cref="DesktopCloseFlow.ConfirmAsync"/>) in every mode, also when closing affects nothing,
/// and the
/// application ends only on Close. Not meant for direct use: the shell renders it.</summary>
/// <remarks>Render mode Interactive Server, as the shell that renders it. The label follows the window language through
/// the cascading
/// <see cref="ShellView"/>, as the app menu's labels do. Thread safety: one instance per window, used on its circuit's
/// dispatcher only.</remarks>
/// <seealso cref="DesktopCloseFlow"/>
public partial class RailExit
{
    /// <summary>The composition (the display name of the application).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The close question, the same flow as the close of the desktop main window.</summary>
    [Inject]
    private DesktopCloseFlow _Close { get; set; } = null!;

    /// <summary>The window's appearance: a change of the language re-renders the label.</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The base texts in the window language.</summary>
    private BaseTexts _T => _Composition.Texts.Get<BaseTexts>(_View is { } view ? view.Language : "en");

    /// <summary>The label and accessible name in the window language: for example <c>Exit Sample Application</c>;
    /// English before the first cascade.</summary>
    private string _Label => _T.ExitApplication(_Composition.Identity.DisplayName);

    /// <summary>The short description of what Exit does.</summary>
    private string _Description => _T.ExitDescription;

    /// <summary>The tooltip shown in every rail state and in the drawer: title followed by description.</summary>
    private string _Tip => _Label + "\n" + _Description;

    /// <summary>Asks the close question and ends the application when the person chooses Close; Keep open, Escape, and
    /// Review leave
    /// it running. The answer itself needs nothing here: Close ends the run through <c>app.exit</c>, the others change
    /// nothing.</summary>
    /// <returns>A task that completes when the question is answered.</returns>
    /// <remarks>The flow waits for the person's answer and reads the close report (plugin providers included, bounded
    /// there), so it
    /// runs on the pool, as the desktop window's close does: the circuit's dispatcher stays free to render the question
    /// it shows.</remarks>
    private async Task _ExitAsync() =>
        _ = await Task.Run(async () => await _Close.ConfirmAsync().ConfigureAwait(false)).ConfigureAwait(true);
}
