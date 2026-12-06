// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The fields of one entry's details as a list of label and value pairs (<c>dl.ni-details-fields</c>), one
/// field below the
/// other, each its label over its value, so the details scroll only up and down at every width: a short value wraps
/// anywhere (paths,
/// ids, JSON, one long word); a long value (<see cref="DetailsField.Long"/>) keeps its lines in a scroll area of its
/// own
/// (<c>pre.ni-details-pre</c>, up and down only) beside a Copy tool that writes the whole value to the clipboard and
/// confirms with a
/// toast. A name that does not explain itself (<see cref="DetailsField.Tip"/>) carries its tooltip and takes the
/// keyboard focus, so the
/// tooltip shows on hover, on focus, and on a long press.</summary>
/// <remarks>Texts render as text, never as markup, so an untrusted value (a message, an exception, command parameters)
/// cannot inject
/// HTML. Each field is keyed by its id, so a refresh of the same entry updates the values in place. Thread safety: a
/// component; every
/// member runs on the window's circuit. Render mode: the host's (interactive server); the prerender shows the fields,
/// the Copy tool
/// acts once the circuit runs.</remarks>
/// <example><code>
/// &lt;Details Context="entry"&gt;&lt;DetailsFields Fields="DetailsOf(entry, _T, _Zone.Zone)" /&gt;&lt;/Details&gt;
/// </code></example>
/// <seealso cref="DetailsField"/>
/// <seealso cref="DetailsPanel{TItem}"/>
public sealed partial class DetailsFields
{
    #region Parameters and services

    /// <summary>The fields in their shown order; ids unique within the list. Required.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<DetailsField> Fields { get; set; } = null!;

    /// <summary>The window's script calls (the clipboard write).</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>The window's toasts (the copy outcome).</summary>
    [Inject]
    private ToastService _Toasts { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The base texts in the window language now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>Checks the required parameter.</summary>
    /// <exception cref="ArgumentNullException"><see cref="Fields"/> is missing (a bug of the page).</exception>
    protected override void OnParametersSet() => ArgumentNullException.ThrowIfNull(Fields, nameof(Fields));

    #endregion

    #region Name tips

    /// <summary>The tooltip of a field's name, or null when the name explains itself: an empty
    /// <see cref="DetailsField.Tip"/> counts as
    /// none, so the name gets neither a tooltip nor a keyboard stop without a text to show.</summary>
    /// <param name="field">The field.</param>
    /// <returns>The tip, or null.</returns>
    private static string? _TipOf(DetailsField field) => string.IsNullOrEmpty(field.Tip)
        ? null
        : field.Tip;

    #endregion

    #region Copy

    /// <summary>Writes the whole value of a field to the clipboard and shows the outcome in this window: <c>Copied</c>
    /// as a Success
    /// toast, or the browser's refusal as a Warning toast (the MessagesPage copy pattern).</summary>
    /// <param name="field">The long field whose Copy tool was pressed.</param>
    /// <returns>A task.</returns>
    private async Task _CopyAsync(DetailsField field)
    {
        bool copied = await _Script.CopyTextAsync(field.Value).ConfigureAwait(true);
        _Toasts.Show(copied ? _T.Copied : _T.ClipboardWriteFailed, copied ? ToastKind.Success : ToastKind.Warning);
    }

    #endregion
}
