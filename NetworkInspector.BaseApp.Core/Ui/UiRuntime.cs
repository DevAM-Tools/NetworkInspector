// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Ui;

/// <summary>The UI parts of one composition, for the command handlers and the composition. Immutable.</summary>
/// <param name="Store">The shared UI state.</param>
/// <param name="Pages">The pages and the open page.</param>
/// <param name="Popups">The popup stack.</param>
/// <param name="Dashboard">The dashboard.</param>
/// <param name="File">The UI state file.</param>
/// <param name="Details">The details shares per page (<c>ui.detailsShares</c>), changed by
/// <c>ui.details.resize</c>.</param>
internal sealed record UiRuntime(UiStateStore Store, PageRegistry Pages, PopupService Popups, DashboardState Dashboard,
    UiStateFile File,
    DetailsSharesState Details)
{
    /// <summary>Schedules a save of the UI state file after a change of a saved part.</summary>
    internal void ScheduleSave() => File.ScheduleSave();
}
