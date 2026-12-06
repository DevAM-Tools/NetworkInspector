// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>The list's browser entry points; every argument is untrusted and goes through
/// <see cref="ListInput"/>.</summary>
/// <remarks>Implemented explicitly by <see cref="VirtualList{TItem}"/>; called on the circuit's synchronization
/// context.</remarks>
internal interface IListInput
{
    /// <summary>Scrolls by pixels and reports sizes.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="pixels">The step.</param>
    /// <param name="viewport">The visible height.</param>
    /// <param name="rowPx">The measured fixed row height, or 0.</param>
    /// <param name="remPx">The root font size.</param>
    /// <returns>A task.</returns>
    Task ScrollAsync(int sequence, double pixels, double viewport, double rowPx, double remPx);

    /// <summary>Jumps to a thumb share and reports sizes.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="share">The share.</param>
    /// <param name="viewport">The visible height.</param>
    /// <param name="rowPx">The measured fixed row height, or 0.</param>
    /// <param name="remPx">The root font size.</param>
    /// <returns>A task.</returns>
    Task JumpAsync(int sequence, double share, double viewport, double rowPx, double remPx);

    /// <summary>Handles a key.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="key">The key name.</param>
    /// <param name="times">The merged presses.</param>
    /// <param name="modifiers">The modifier bits.</param>
    /// <returns>A task.</returns>
    Task PressAsync(int sequence, string? key, int times, int modifiers);

    /// <summary>Handles a click or tap on a row.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="row">The row index text.</param>
    /// <param name="modifiers">The modifier bits.</param>
    /// <returns>A task.</returns>
    Task PickAsync(int sequence, string? row, int modifiers);

    /// <summary>Opens the row menu.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="row">The row index text, or empty for the keyboard row.</param>
    /// <param name="x">Client x.</param>
    /// <param name="y">Client y.</param>
    /// <returns>A task.</returns>
    Task MenuAsync(int sequence, string? row, double x, double y);

    /// <summary>Reports measured heights of a run of rendered rows.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="firstRow">The first row as index text.</param>
    /// <param name="heights">The heights in px.</param>
    /// <returns>A task.</returns>
    Task MeasureAsync(int sequence, string? firstRow, double[]? heights);

    /// <summary>Sets a column width.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="column">The column index.</param>
    /// <param name="widthPx">The width in px.</param>
    /// <returns>A task.</returns>
    Task ResizeColumnAsync(int sequence, int column, double widthPx);

    /// <summary>The tooltip of a row, computed now.</summary>
    /// <param name="row">The row index text.</param>
    /// <returns>The text, or null for no tooltip.</returns>
    string? RowTip(string? row);
}

/// <summary>Forwards module calls to one list. Not meant for direct use: public because the JavaScript interop invokes
/// only public
/// types; the constructor is internal. Sync: method names and argument order ↔ <c>VirtualList.razor.js</c>.</summary>
/// <remarks>Thread safety: stateless; the interop calls it on the circuit's synchronization context.</remarks>
public sealed class ListBridge
{
    /// <summary>The list.</summary>
    private readonly IListInput _Target;

    /// <summary>Creates the bridge of one list.</summary>
    /// <param name="target">The list.</param>
    internal ListBridge(IListInput target)
    {
        ArgumentNullException.ThrowIfNull(target);
        _Target = target;
    }

    /// <summary>A scroll step (wheel, pan, momentum) or a size report (step 0).</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="pixels">The step.</param>
    /// <param name="viewport">The visible height.</param>
    /// <param name="rowPx">The measured fixed row height, or 0.</param>
    /// <param name="remPx">The root font size.</param>
    /// <returns>A task.</returns>
    [JSInvokable]
    public Task Scroll(int sequence, double pixels, double viewport, double rowPx, double remPx) =>
        _Target.ScrollAsync(sequence, pixels, viewport, rowPx, remPx);

    /// <summary>A thumb drag or a press in the track.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="share">The share.</param>
    /// <param name="viewport">The visible height.</param>
    /// <param name="rowPx">The measured fixed row height, or 0.</param>
    /// <param name="remPx">The root font size.</param>
    /// <returns>A task.</returns>
    [JSInvokable]
    public Task Jump(int sequence, double share, double viewport, double rowPx, double remPx) =>
        _Target.JumpAsync(sequence, share, viewport, rowPx, remPx);

    /// <summary>A key on the focused list.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="key">The key name.</param>
    /// <param name="times">The merged presses.</param>
    /// <param name="modifiers">The modifier bits.</param>
    /// <returns>A task.</returns>
    [JSInvokable]
    public Task Press(int sequence, string? key, int times, int modifiers) => _Target.PressAsync(sequence, key, times,
        modifiers);

    /// <summary>A click or tap on a row.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="row">The row index text.</param>
    /// <param name="modifiers">The modifier bits.</param>
    /// <returns>A task.</returns>
    [JSInvokable]
    public Task Pick(int sequence, string? row, int modifiers) => _Target.PickAsync(sequence, row, modifiers);

    /// <summary>A right click, long press, Shift+F10, or the context menu key.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="row">The row index text, or empty.</param>
    /// <param name="x">Client x.</param>
    /// <param name="y">Client y.</param>
    /// <returns>A task.</returns>
    [JSInvokable]
    public Task Menu(int sequence, string? row, double x, double y) => _Target.MenuAsync(sequence, row, x, y);

    /// <summary>Measured heights of a run of rendered rows (measured mode).</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="firstRow">The first row as index text.</param>
    /// <param name="heights">The heights in px.</param>
    /// <returns>A task.</returns>
    [JSInvokable]
    public Task Measure(int sequence, string? firstRow, double[]? heights) => _Target.MeasureAsync(sequence, firstRow,
        heights);

    /// <summary>A column resize by drag or keys.</summary>
    /// <param name="sequence">The call's sequence.</param>
    /// <param name="column">The column index.</param>
    /// <param name="widthPx">The width in px.</param>
    /// <returns>A task.</returns>
    [JSInvokable]
    public Task ResizeColumn(int sequence, int column, double widthPx) => _Target.ResizeColumnAsync(sequence, column,
        widthPx);

    /// <summary>The tooltip of a row when it shows (the tooltip layer of <c>shell.js</c> asks through the list
    /// element). It carries
    /// no sequence: it reads, it changes nothing.</summary>
    /// <param name="row">The row index text.</param>
    /// <returns>The text, or null for no tooltip.</returns>
    [JSInvokable]
    public string? RowTip(string? row) => _Target.RowTip(row);
}
