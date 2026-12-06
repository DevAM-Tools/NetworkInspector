// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>One field of the details of an entry: a label and its value, the value as preformatted text with a Copy
/// tool when it is
/// long (a message, an exception, parameters). <see cref="DetailsFields"/> renders a list of them inside a
/// <see cref="DetailsPanel{TItem}"/>.</summary>
/// <param name="Id">The field id (<c>data-field</c> of the value and of its Copy tool), for example <c>exception</c>;
/// unique within
/// one list.</param>
/// <param name="Label">The shown label.</param>
/// <param name="Value">The shown value; <see cref="Absent"/> when the entry has none. Rendered as text, never as
/// markup.</param>
/// <param name="Long">Whether the value renders as preformatted text that keeps its line breaks, with a Copy
/// tool.</param>
/// <param name="Tip">What the value means, as the tooltip of the label, for a label that does not explain itself
/// (<c>Count</c>,
/// <c>Instance</c>); null or empty for a label that does (<c>Text</c>). A label with a tip takes the keyboard focus, so
/// the tooltip
/// shows on hover, on focus, and on a long press. Rendered as text, never as markup.</param>
/// <example><code>
/// new DetailsField("exception", t.Column("exception"), DetailsField.Text(entry.ExceptionText), Long: true,
///     Tip: t.FieldTip(BasePages.MessagesId, "exception"))
/// </code></example>
/// <seealso cref="DetailsFields"/>
public sealed record DetailsField(string Id, string Label, string Value, bool Long = false, string? Tip = null)
{
    /// <summary>The value of an absent field. A display rule shared with the licenses on About
    /// (<see cref="LicenseEntries"/>: an absent
    /// value shows a dash).</summary>
    public const string Absent = "—";

    /// <summary>A shown value: the text, or <see cref="Absent"/> when it is null or empty.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The shown text.</returns>
    public static string Text(string? value) => string.IsNullOrEmpty(value)
        ? Absent
        : value;
}
