// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>One entry of <c>messages.list</c>.</summary>
/// <param name="Type">The type, for example <c>error</c>.</param>
/// <param name="Source">The source.</param>
/// <param name="Text">The text.</param>
internal sealed record ListedMessage(string Type, string Source, string Text);

/// <summary>Shared steps of the shell journeys: start, commands, messages, and the shell's selectors.</summary>
/// <remarks>
/// Stateless; thread-safe. Sync: the class names and data-* hooks of Components/Shell and Components/Pages.
/// </remarks>
internal static class Shells
{
    /// <summary>The longest wait for a state of another process the tests cannot subscribe to.</summary>
    private static readonly TimeSpan _ProcessWait = TimeSpan.FromSeconds(20);

    /// <summary>Starts the sample in the test process with the arguments and accepts the licenses.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The running sample.</returns>
    internal static async Task<UiSample> StartAcceptedAsync(params string[] arguments)
    {
        UiSample sample = await UiSample.StartAsync(arguments);
        await sample.AcceptLicensesAsync();
        return sample;
    }

    /// <summary>Starts the sample as a process with the arguments and accepts the licenses: for tests whose subject is
    /// the
    /// process (its exit, its signals, its working directory).</summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The running process.</returns>
    internal static async Task<RunningSample> StartProcessAcceptedAsync(params string[] arguments)
    {
        RunningSample sample = await RunningSample.StartAsync(arguments);
        await sample.AcceptLicensesAsync();
        return sample;
    }

    /// <summary>Runs a command over REST and returns its result element as JSON text; throws with the answer unless
    /// ok.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The command.</param>
    /// <param name="json">The parameters.</param>
    /// <returns>The result JSON.</returns>
    internal static async Task<string> RunAsync(ISampleRun sample, string name, string json = "{}")
    {
        using JsonDocument answer = await sample.PostCommandAsync(name, json);
        RunningSample.ThrowUnlessOk(answer);
        return answer.RootElement.TryGetProperty("result", out JsonElement result)
            ? result.GetRawText()
            : "null";
    }

    /// <summary>The messages of <c>messages.list</c> (needs accepted licenses).</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The messages.</returns>
    internal static async Task<IReadOnlyList<ListedMessage>> MessagesAsync(ISampleRun sample)
    {
        using JsonDocument list = await sample.PostCommandAsync("messages.list", "{\"pageSize\":1000}");
        RunningSample.ThrowUnlessOk(list);
        return [.. list.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray().Select(static entry =>
            new ListedMessage(
            entry.GetProperty("type").GetString() ?? string.Empty, entry.GetProperty("source").GetString() ?? string.Empty,
            entry.GetProperty("text").GetString() ?? string.Empty))];
    }

    /// <summary>Waits until every plugin settled (<c>app.status</c> field <c>plugins.settled</c>); bounded, 20
    /// s.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    /// <remarks>Polls: the state lives in another process and has no event the test can subscribe to.</remarks>
    internal static async Task WaitSettledAsync(ISampleRun sample)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < _ProcessWait)
        {
            using JsonDocument status = JsonDocument.Parse(await RunAsync(sample, "app.status"));
            bool settled = status.RootElement.GetProperty("fields").EnumerateArray()
                .Any(static field => field.GetProperty("name").GetString() == "plugins.settled" && field.GetProperty("value").ValueKind
                    == JsonValueKind.True);
            if (settled)
            {
                return;
            }

            // A bounded wait for another process's state: no event crosses the process boundary.
            await Task.Delay(50);
        }

        throw new TimeoutException("The plugins did not settle within 20 s.");
    }

    /// <summary>Waits until the sample's own plugin (loaded by default from its application folder) finished its start:
    /// the plugins
    /// settled and no job runs any more (its warm-up job); bounded, 20 s each. Its effects are then fixed: one Info
    /// greeting, the
    /// ended job <c>Sample plugin warm-up</c>, and the counter raised by 5 through <c>sample.counter.add</c> (origin
    /// Plugin).</summary>
    /// <param name="sample">The sample, licenses accepted.</param>
    /// <returns>A task.</returns>
    /// <remarks>Polls the job list: a journey has no event of the run to subscribe to over REST.</remarks>
    internal static async Task WaitSamplePluginStartedAsync(ISampleRun sample)
    {
        await WaitSettledAsync(sample);
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < _ProcessWait)
        {
            using JsonDocument jobs = JsonDocument.Parse(await RunAsync(sample, "jobs.list", "{\"pageSize\":100}"));
            bool running = jobs.RootElement.GetProperty("entries").EnumerateArray()
                .Any(static job => job.GetProperty("state").GetString() is "pending" or "running");
            if (!running)
            {
                return;
            }

            // A bounded wait for the run's jobs: REST offers no change event.
            await Task.Delay(50);
        }

        throw new TimeoutException("A job of the start still ran after 20 s.");
    }

    /// <summary>The page rail entry of a page.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="id">The page id.</param>
    /// <returns>The locator.</returns>
    internal static ILocator Entry(IPage page, string id) => page.Locator(Invariant($".ni-rail .ni-menu-entry[data-page='{id}']"));

    /// <summary>The page ids of the page rail in order: the working pages, then the fixed lower block of the base
    /// pages.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The ids.</returns>
    internal static async Task<IReadOnlyList<string>> MenuIdsAsync(IPage page) =>
        await page.Locator(".ni-rail .ni-menu-entry").EvaluateAllAsync<string[]>("all => all.map(e => e.dataset.page)");

    /// <summary>The Exit control at the foot of the page rail (from 744 px).</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    /// <remarks>Sync: <c>data-test=rail-exit</c> of NetworkInspector.BaseApp/Components/Shell/RailExit.razor.</remarks>
    internal static ILocator RailExit(IPage page) => page.Locator(".ni-rail [data-test=rail-exit]");

    /// <summary>The shown controls of the page rail after the app menu, in document order: each page entry by its page
    /// id, every other
    /// control by its <c>data-test</c> (the collapse button <c>menu-collapse</c>, the Exit control
    /// <c>rail-exit</c>).</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The ids.</returns>
    internal static async Task<IReadOnlyList<string>> RailControlsAsync(IPage page) =>
        await page.Locator(".ni-rail").EvaluateAsync<string[]>("""
            rail => [...rail.querySelectorAll('a[href], button')].filter((e) => e.checkVisibility() && !e.closest('.ni-app-menu'))
              .map((e) => e.dataset.page ?? e.dataset.test ?? e.tagName)
            """);

    /// <summary>Expands the page rail with <c>ui.menuCollapsed.set</c> and waits until the window shows it expanded:
    /// the rail starts
    /// collapsed to icons, so a test that reads rail labels, widths, or group headings expands it first.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="page">The browser page whose shell must show the expanded rail.</param>
    /// <returns>A task.</returns>
    internal static async Task ExpandRailAsync(ISampleRun sample, IPage page)
    {
        _ = await RunAsync(sample, "ui.menuCollapsed.set", "{\"value\":false}");
        await Assertions.Expect(page.Locator(".ni-shell")).ToHaveAttributeAsync("data-menu-collapsed", "false");
    }

    /// <summary>The app-menu button of the current band: the rail's from 744 px, the phone button below (the CSS shows
    /// one).</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    internal static ILocator AppMenuButton(IPage page) => page.Locator("[data-test=app-menu]:visible");

    /// <summary>The shown node of the app menu with a key (<c>profiles/:manage</c>): in the rail's menu or the drawer's
    /// tree.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="key">The node key.</param>
    /// <returns>The locator.</returns>
    internal static ILocator AppMenuNode(IPage page, string key) => page.Locator(Invariant($"[data-menu='{key}']:visible"));

    /// <summary>The key of the drawer's one menu node, which holds the app menu's top level below 744 px.</summary>
    /// <remarks>Sync: <c>data-menu="menu"</c> of NetworkInspector.BaseApp/Components/Shell/AppMenu.razor.</remarks>
    internal const string DrawerMenuKey = "menu";

    /// <summary>Opens the drawer with the app-menu button and opens its Menu node, so the app menu's top level shows
    /// (the drawer opens
    /// with Menu closed); waits until Menu reads open.</summary>
    /// <param name="page">The browser page in the phone band.</param>
    /// <param name="tap">Whether to tap (a touch context) instead of clicking.</param>
    /// <returns>The drawer.</returns>
    internal static async Task<ILocator> OpenDrawerMenuAsync(IPage page, bool tap = false)
    {
        ILocator drawer = page.Locator("[data-test=drawer]");
        ILocator menu = drawer.Locator(Invariant($"[data-menu='{DrawerMenuKey}']"));
        if (tap)
        {
            await AppMenuButton(page).TapAsync();
            await menu.TapAsync();
        }
        else
        {
            await AppMenuButton(page).ClickAsync();
            await menu.ClickAsync();
        }

        await Assertions.Expect(menu).ToHaveAttributeAsync("aria-expanded", "true");
        return drawer;
    }

    /// <summary>Opens the app menu and picks the node at the end of <paramref name="keys"/>: each branch on the way is
    /// opened unless
    /// its next node shows already. In the phone band the app-menu button opens the drawer, and its Menu node opens
    /// first.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="keys">The node keys from the top level down, for example <c>profiles</c>,
    /// <c>profiles/work</c>.</param>
    /// <returns>A task.</returns>
    internal static async Task PickAppMenuAsync(IPage page, params string[] keys)
    {
        if (await page.Locator(".ni-rail").IsVisibleAsync())
        {
            await AppMenuButton(page).ClickAsync();
        }
        else
        {
            _ = await OpenDrawerMenuAsync(page);
        }

        for (int i = 0; i < keys.Length - 1; i++)
        {
            if (!await AppMenuNode(page, keys[i + 1]).IsVisibleAsync())
            {
                await AppMenuNode(page, keys[i]).ClickAsync();
            }
        }

        await AppMenuNode(page, keys[^1]).ClickAsync();
    }

    /// <summary>Opens a page with one click on its page rail entry and waits until the host shows it; in the phone band
    /// (no rail) the
    /// app-menu button opens the drawer first and the drawer's entry is clicked.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="id">The page id.</param>
    /// <returns>A task.</returns>
    /// <remarks>
    /// Works with the rail collapsed: a collapsed entry is its icon, still one click. Sync: the class names and
    /// data-page hooks
    /// of NetworkInspector.BaseApp/Components/Shell/PageRail.razor.</remarks>
    internal static async Task OpenFromRailAsync(IPage page, string id)
    {
        if (await page.Locator(".ni-rail").IsVisibleAsync())
        {
            await Entry(page, id).ClickAsync();
        }
        else
        {
            await AppMenuButton(page).ClickAsync();
            await page.Locator(Invariant($"[data-test=drawer] .ni-menu-entry[data-page='{id}']")).ClickAsync();
        }

        await ExpectShownAsync(page, id);
    }

    /// <summary>The page the host shows.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator of the page host.</returns>
    internal static ILocator Host(IPage page) => page.Locator(".ni-page-host");

    /// <summary>Waits until the host shows a page id.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="id">The page id.</param>
    /// <param name="timeout">The bound in milliseconds.</param>
    /// <returns>A task.</returns>
    internal static Task ExpectShownAsync(IPage page, string id, float timeout = 15_000) =>
        Assertions.Expect(Host(page)).ToHaveAttributeAsync("data-page", id, new() { Timeout = timeout });

    /// <summary>The <c>data-theme</c> of the document.</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>A locator of html.</returns>
    internal static ILocator Html(IPage page) => page.Locator("html");
}
