// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Dashboard;

/// <summary>Shared steps of the dashboard journeys: open the dashboard, read the shown columns, find a frame, read the
/// layout.</summary>
/// <remarks>
/// Stateless; thread-safe. Sync: the class names and data-* hooks of Dashboard/DashboardPage.razor and
/// WidgetFrame.razor.
/// </remarks>
internal static class DashboardJourneys
{
    /// <summary>The sample's default widgets A, B, C, D by id.</summary>
    internal const long A = 1, B = 2, C = 3, D = 4;

    /// <summary>Opens the dashboard and waits until it was measured.</summary>
    /// <param name="page">The page.</param>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    internal static async Task OpenAsync(IPage page, ISampleRun sample)
    {
        await JourneyTest.OpenInteractiveAsync(page, new Uri(sample.Root, "dashboard").AbsoluteUri);
        await page.Locator(".ni-dash[data-measured='true']").WaitForAsync();
    }

    /// <summary>The ids of the shown columns, left to right.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The ids.</returns>
    internal static async Task<long[]> ColumnsAsync(IPage page)
    {
        IReadOnlyList<string> ids = await page.Locator(".ni-dash-cols > .ni-widget").EvaluateAllAsync<string[]>("cols => cols.map(c => c.dataset.widgetId)");
        return [.. ids.Select(static id => long.Parse(id, CultureInfo.InvariantCulture))];
    }

    /// <summary>Waits until the shown columns are <paramref name="ids"/>; polls on an interval, since animation frames
    /// do not run in a
    /// background tab.</summary>
    /// <param name="page">The page.</param>
    /// <param name="ids">The ids, left to right.</param>
    /// <returns>A task.</returns>
    internal static Task ExpectColumnsAsync(IPage page, params long[] ids) =>
        page.WaitForFunctionAsync("(ids) => [...document.querySelectorAll('.ni-dash-cols > .ni-widget')].map(c => c.dataset.widgetId).join(',') === ids",
            string.Join(',', ids), new() { Timeout = 5_000, PollingInterval = 100 });

    /// <summary>The frame of a widget.</summary>
    /// <param name="page">The page.</param>
    /// <param name="widget">The widget id.</param>
    /// <returns>The locator.</returns>
    internal static ILocator Frame(IPage page, long widget) => page.Locator(Invariant($".ni-widget[data-widget-id='{widget}']"));

    /// <summary>The frame of the first widget of a type.</summary>
    /// <param name="page">The page.</param>
    /// <param name="type">The type id.</param>
    /// <returns>The locator.</returns>
    internal static ILocator FrameOfType(IPage page, string type) => page.Locator(Invariant($".ni-widget[data-type='{type}']"));

    /// <summary>Reads <c>dashboard.read</c> over REST.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The widgets (id, type, share, state JSON), in column order.</returns>
    internal static async Task<IReadOnlyList<(long Id, string Type, double Share, string State)>> ReadAsync(
        ISampleRun sample)
    {
        using JsonDocument read = JsonDocument.Parse(await Shells.RunAsync(sample, "dashboard.read"));
        return [.. read.RootElement.GetProperty("widgets").EnumerateArray().Select(static item => (item.GetProperty("widget")
            .GetInt64(),
            item.GetProperty("type").GetString()!, item.GetProperty("widthShare").GetDouble(), item.GetProperty("state").GetRawText()))];
    }

    /// <summary>Closes every widget over REST (an empty dashboard).</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    internal static async Task CloseAllAsync(ISampleRun sample)
    {
        foreach ((long id, _, _, _) in await ReadAsync(sample))
        {
            using JsonDocument closed = await sample.PostCommandAsync("widget.close", Invariant($"{{\"widget\":{id}}}"), "confirm=true");
            RunningSample.ThrowUnlessOk(closed);
        }
    }
}
