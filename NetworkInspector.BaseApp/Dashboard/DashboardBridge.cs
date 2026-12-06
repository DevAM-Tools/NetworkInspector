// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Dashboard;

/// <summary>What the dashboard page does with the module's calls.</summary>
internal interface IDashboardInput
{
    /// <summary>The dashboard was measured.</summary>
    /// <param name="widthPx">The dashboard's width.</param>
    /// <param name="remPx">The root font size.</param>
    /// <param name="phone">Below the tablet band (744 layout px).</param>
    /// <returns>A task.</returns>
    Task MeasureAsync(double widthPx, double remPx, bool phone);

    /// <summary>A header drag ended over another column.</summary>
    /// <param name="widget">The dragged widget.</param>
    /// <param name="target">The column it was dropped at.</param>
    /// <param name="after">Dropped after the target (its right half).</param>
    /// <returns>A task.</returns>
    Task MoveAsync(WidgetId widget, WidgetId target, bool after);

    /// <summary>A divider drag, key press, or double click (left part 0.5) ended with a new split.</summary>
    /// <param name="left">The left widget.</param>
    /// <param name="right">The right widget.</param>
    /// <param name="leftShare">The left column's part of the pair, between 0 and 1.</param>
    /// <returns>A task.</returns>
    Task ResizeAsync(WidgetId left, WidgetId right, double leftShare);
}

/// <summary>The checks of the module's values before the page acts on them.</summary>
/// <remarks>Security: threat — page script can forge sizes and ids (a tampered module or a console call on the bridge).
/// Mitigation — every number must be finite and inside its range, every id must be 1 to 19 decimal digits, and the page
/// looks the
/// ids up in the current layout before it runs a command. Rejected — trusting the module (it runs in the browser).
/// Residual — a
/// forged share inside the range passes the command's own check and only changes the person's own layout. Stateless;
/// thread-safe.
/// Sync: the argument order and kinds of <c>DashboardPage.razor.js</c>.</remarks>
internal static class DashboardInput
{
    /// <summary>The widest dashboard the page accepts in px.</summary>
    internal const double MaxWidthPx = 100_000;

    /// <summary>The smallest root font size in px.</summary>
    internal const double MinRemPx = 4;

    /// <summary>The largest root font size in px.</summary>
    internal const double MaxRemPx = 64;

    /// <summary>Checks a measurement.</summary>
    /// <param name="widthPx">The width.</param>
    /// <param name="remPx">The root font size.</param>
    /// <returns><see langword="true"/> when both are finite and inside their ranges.</returns>
    internal static bool IsMeasure(double widthPx, double remPx) =>
        double.IsFinite(widthPx) && widthPx is >= 0 and <= MaxWidthPx && double.IsFinite(remPx)
            && remPx is >= MinRemPx and <= MaxRemPx;

    /// <summary>Reads a widget id sent as decimal text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="widget">The id when valid.</param>
    /// <returns><see langword="true"/> for 1 to 19 ASCII digits giving an id of at least 1.</returns>
    internal static bool TryReadId(string? text, out WidgetId widget)
    {
        widget = default;
        if (text is not { Length: >= 1 and <= 19 } || !text.All(char.IsAsciiDigit))
        {
            return false;
        }

        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long value) || value < 1)
        {
            return false;
        }

        widget = new WidgetId(value);
        return true;
    }

    /// <summary>Checks a share.</summary>
    /// <param name="share">The left column's part of the pair.</param>
    /// <returns><see langword="true"/> when finite and strictly between 0 and 1.</returns>
    internal static bool IsShare(double share) => double.IsFinite(share) && share is > 0 and < 1;
}

/// <summary>The module's entry into the page: every call is checked by <see cref="DashboardInput"/> first.</summary>
/// <remarks>Public because <c>[JSInvokable]</c> needs a public type; the constructor is internal, so only the page
/// creates one. Not
/// meant for direct use. Calls arrive on the circuit's dispatcher.</remarks>
public sealed class DashboardBridge
{
    /// <summary>The page.</summary>
    private readonly IDashboardInput _Input;

    /// <summary>Creates the bridge of one page.</summary>
    /// <param name="input">The page.</param>
    internal DashboardBridge(IDashboardInput input) => _Input = input;

    /// <summary>The dashboard was measured.</summary>
    /// <param name="widthPx">The width.</param>
    /// <param name="remPx">The root font size.</param>
    /// <param name="phone">Below the tablet band (744 layout px).</param>
    /// <returns>A task.</returns>
    [JSInvokable]
    public Task Measure(double widthPx, double remPx, bool phone) => DashboardInput.IsMeasure(widthPx, remPx)
        ? _Input.MeasureAsync(widthPx, remPx, phone)
        : Task.CompletedTask;

    /// <summary>A header drag ended.</summary>
    /// <param name="widget">The dragged widget id as text.</param>
    /// <param name="target">The target widget id as text.</param>
    /// <param name="after">Dropped after the target.</param>
    /// <returns>A task.</returns>
    [JSInvokable]
    public Task Move(string widget, string target, bool after) =>
        DashboardInput.TryReadId(widget, out WidgetId moved) && DashboardInput.TryReadId(target, out WidgetId at)
            ? _Input.MoveAsync(moved, at, after)
            : Task.CompletedTask;

    /// <summary>A divider changed.</summary>
    /// <param name="left">The left widget id as text.</param>
    /// <param name="right">The right widget id as text.</param>
    /// <param name="leftShare">The left column's part of the pair.</param>
    /// <returns>A task.</returns>
    [JSInvokable]
    public Task Resize(string left, string right, double leftShare) =>
        DashboardInput.TryReadId(left, out WidgetId l) && DashboardInput.TryReadId(right, out WidgetId r)
            && DashboardInput.IsShare(leftShare)
            ? _Input.ResizeAsync(l, r, leftShare)
            : Task.CompletedTask;
}
