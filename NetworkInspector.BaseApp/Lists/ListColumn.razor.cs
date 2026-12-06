// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>
/// One column of a <see cref="VirtualList{TItem}"/>; declared inside its <c>Columns</c> fragment and renders nothing
/// itself. The
/// list renders the header and one cell per row from <see cref="Text"/> or <see cref="Cell"/>.
/// </summary>
/// <typeparam name="TItem">The row type.</typeparam>
/// <remarks>Registers with the list through a cascading <see cref="ListColumnSet{TItem}"/> in <c>OnParametersSet</c>
/// (an upsert
/// keyed by this component instance) and leaves it in <see cref="Dispose"/>; the list renders once more after the first
/// collection (columns are known only after their own parameters are set), and again only when a column's scalars
/// change: the
/// delegates (<see cref="Text"/>, <see cref="Cell"/>) change on every parent render and are never compared.</remarks>
/// <example><code>
/// &lt;ListColumn TItem="SampleRow" Id="size" Title="Size" Text="row =&gt; Invariant($&quot;{row.Size}&quot;)"
///             Align="ListAlign.End" Sortable="true" Sort="_SizeSort" WidthRem="6" MinWidthRem="4" /&gt;
/// </code></example>
public sealed partial class ListColumn<TItem> : IDisposable
{
    /// <summary>The widest starting width in rem.</summary>
    private const double _MaxWidthRem = 100;

    /// <summary>The longest id.</summary>
    private const int _MaxIdLength = 64;

    /// <summary>The id, unique in the list, 1 to 64 characters. Required.</summary>
    [Parameter, EditorRequired]
    public string Id { get; set; } = string.Empty;

    /// <summary>The header text and the card label. Required.</summary>
    [Parameter, EditorRequired]
    public string Title { get; set; } = string.Empty;

    /// <summary>The cell text, the card value, and the copy fallback. Required.</summary>
    [Parameter, EditorRequired]
    public Func<TItem, string> Text { get; set; } = null!;

    /// <summary>Replaces <see cref="Text"/> in the cell; null renders the text.</summary>
    [Parameter]
    public RenderFragment<TItem>? Cell { get; set; }

    /// <summary>The starting width in rem, at most 100 (default 10).</summary>
    [Parameter]
    public double WidthRem { get; set; } = 10;

    /// <summary>The minimum width in rem, 1 to <see cref="WidthRem"/> (default 4).</summary>
    [Parameter]
    public double MinWidthRem { get; set; } = 4;

    /// <summary>The cells' alignment.</summary>
    [Parameter]
    public ListAlign Align { get; set; }

    /// <summary>Whether a header click asks the owner to sort.</summary>
    [Parameter]
    public bool Sortable { get; set; }

    /// <summary>The owner's sort of this column, shown as <c>aria-sort</c>; null when the list is not sorted by
    /// it.</summary>
    [Parameter]
    public ListSortDirection? Sort { get; set; }

    /// <summary>The list's column set.</summary>
    [CascadingParameter]
    private ListColumnSet<TItem>? _Set { get; set; }

    /// <summary>Leaves the list.</summary>
    public void Dispose() => _Set?.Remove(this);

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        // Caller bugs: the list cannot render a column without these.
        ArgumentException.ThrowIfNullOrWhiteSpace(Id, nameof(Id));
        if (Id.Length > _MaxIdLength)
        {
            throw new ArgumentException(Invariant($"A column id has 1 to {_MaxIdLength} characters: {Id[.._MaxIdLength]}…"), nameof(Id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(Title, nameof(Title));
        ArgumentNullException.ThrowIfNull(Text, nameof(Text));
        if (!double.IsFinite(WidthRem) || WidthRem > _MaxWidthRem || !double.IsFinite(MinWidthRem) || MinWidthRem < 1
            || MinWidthRem > WidthRem)
        {
            throw new ArgumentException(Invariant($"Column {Id}: MinWidthRem must be 1 to WidthRem, and WidthRem at most {_MaxWidthRem}."));
        }

        if (_Set is null)
        {
            throw new InvalidOperationException(Invariant($"Column {Id} must be declared inside the Columns of a VirtualList."));
        }

        _Set.Set(this, new ListColumnFacts(Id, Title, WidthRem, MinWidthRem, Align, Sortable, Sort));
    }
}
