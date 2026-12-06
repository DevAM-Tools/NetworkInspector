// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Ui;

/// <summary>
/// The value of the base UI state part <c>ui.detailsShares</c>: per page id, the share of the page height the details
/// panel of
/// that page takes (from <see cref="DetailsShareRules.Min"/> to <see cref="DetailsShareRules.Max"/>). Every window
/// shows the
/// same share; it changes only through <c>ui.details.resize</c> and is saved in <c>ui-state.json</c> as
/// <c>"detailsShares":{"messages":0.4}</c>. Immutable.
/// </summary>
/// <param name="ByPage">The stored share per page id (ordinal keys); a page without an entry uses
/// <see cref="DetailsShareRules.Default"/>.</param>
/// <remarks>Equality is the record's: by reference of <see cref="ByPage"/>. The store counts versions, so a change is
/// never
/// missed because two values look alike.</remarks>
/// <seealso cref="DetailsShareRules"/>
public sealed record DetailsShares(IReadOnlyDictionary<string, double> ByPage)
{
    /// <summary>The stored share per page id; never null. Only valid shares enter it through the command and the state
    /// file;
    /// <see cref="ShareOf"/> still checks each value, because an application may build a value of its own.</summary>
    /// <exception cref="ArgumentNullException">The dictionary given to the constructor is null.</exception>
    public IReadOnlyDictionary<string, double> ByPage { get; } = ByPage ?? throw new ArgumentNullException(nameof(
        ByPage));

    /// <summary>No stored share: every page uses <see cref="DetailsShareRules.Default"/>. The initial value of the
    /// part.</summary>
    public static DetailsShares Empty { get; } = new(FrozenDictionary<string, double>.Empty);

    /// <summary>The share the details panel of a page takes.</summary>
    /// <param name="page">The page id.</param>
    /// <returns>The stored share when present and valid (<see cref="DetailsShareRules.IsValid"/>), else
    /// <see cref="DetailsShareRules.Default"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is null.</exception>
    public double ShareOf(string page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return ByPage.TryGetValue(page, out double share) && DetailsShareRules.IsValid(share)
            ? share
            : DetailsShareRules.Default;
    }
}

/// <summary>The bounds of a details share: the panel never hides the list, and the list never hides the panel's close
/// tool.</summary>
/// <remarks>The bounds are a display rule, not a limit: they protect the layout, not the host, and no setting changes
/// them.
/// Sync: <see cref="UiCommands.ResizeDetails"/> (its description names 0.15 to 0.85).</remarks>
/// <seealso cref="DetailsShares"/>
public static class DetailsShareRules
{
    /// <summary>The smallest share: the panel keeps its header and one line of the details.</summary>
    public const double Min = 0.15;

    /// <summary>The largest share: the list keeps about three rows above the panel.</summary>
    public const double Max = 0.85;

    /// <summary>The share of a page without a stored one: the panel takes half the page height at first, so the list
    /// above it and
    /// the details below it get the same room at every width.</summary>
    /// <remarks>
    /// Sync: <c>DEFAULT</c> in NetworkInspector.BaseApp/Components/Shared/DetailsPanel.razor.js and the fallback of
    /// <c>--details-share</c> in NetworkInspector.BaseApp/Styles/listpages.css.</remarks>
    public const double Default = 0.5;

    /// <summary>The valid range in words, <c>a number from 0.15 to 0.85</c>, for the refusal of the command and the
    /// Warning of the
    /// state file: one text from the constants, so neither sentence can name other bounds than <see cref="IsValid"/>
    /// checks.</summary>
    internal static string RangeText { get; } = Invariant($"a number from {Min} to {Max}");

    /// <summary>Whether a share may be stored and shown.</summary>
    /// <param name="share">The share of the page height.</param>
    /// <returns><see langword="true"/> for a finite number from <see cref="Min"/> to <see cref="Max"/>, both included;
    /// <see langword="false"/> for NaN and the infinities.</returns>
    public static bool IsValid(double share) => double.IsFinite(share) && share >= Min && share <= Max;
}

/// <summary>
/// The details shares of one composition: the base part <c>ui.detailsShares</c> and its change. Thread-safe: the store
/// is;
/// <see cref="Set"/> runs only inside a command handler (the store's rule).
/// </summary>
/// <remarks>The read-modify-write of <see cref="Set"/> needs no lock: <c>ui.details.resize</c> is an untargeted
/// changing command,
/// so the pipeline runs every call one at a time on queue <c>app</c>.</remarks>
/// <seealso cref="DetailsShares"/>
internal sealed class DetailsSharesState
{
    /// <summary>The name of the part; the state file restores it by this name.</summary>
    internal const string PartName = "ui.detailsShares";

    /// <summary>Adds the part with <see cref="DetailsShares.Empty"/> to the store; called before the store
    /// freezes.</summary>
    /// <param name="store">The store of the composition.</param>
    /// <exception cref="InvalidOperationException">The store is frozen already.</exception>
    internal DetailsSharesState(UiStateStore store) => Part = store.AddBasePart(PartName, DetailsShares.Empty);

    /// <summary>The part; every window reads and watches it.</summary>
    internal UiStatePart<DetailsShares> Part { get; }

    /// <summary>Called after every change: schedules a save of the UI state file. Set once by the build after the file
    /// exists.</summary>
    internal Action ScheduleSave { get; set; } = static () => { };

    /// <summary>Stores the share of a page and schedules a save. Every window hears of the change through the part's
    /// watches.</summary>
    /// <param name="store">The store that owns <see cref="Part"/>.</param>
    /// <param name="page">The page id.</param>
    /// <param name="share">The share.</param>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> or <paramref name="page"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Called outside a changing command handler.</exception>
    /// <remarks>Omitted validation: the page and the share are not checked here; the caller (the handler of
    /// <c>ui.details.resize</c>) refused an unknown page and a share outside <see cref="DetailsShareRules"/>.</remarks>
    internal void Set(UiStateStore store, string page, double share)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(page);

        // A new dictionary per change: the published value stays immutable for every reader that holds it.
        Dictionary<string, double> next = new(Part.Value.ByPage, StringComparer.Ordinal) { [page] = share };
        store.Set(Part, new DetailsShares(next));
        ScheduleSave();
    }
}
