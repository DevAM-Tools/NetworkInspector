// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using BaseApplicationBuilder = NetworkInspector.BaseApp.BaseApplicationBuilder;
using StatusState = NetworkInspector.BaseApp.Components.Shell.StatusState;
using WidgetId = NetworkInspector.BaseApp.Core.Ui.WidgetId;
using WidgetStatus = NetworkInspector.BaseApp.Widgets.WidgetStatus;
using WidgetStatuses = NetworkInspector.BaseApp.Widgets.WidgetStatuses;
using WidgetStatusPart = NetworkInspector.BaseApp.Widgets.WidgetStatusPart;

namespace NetworkInspector.BaseApp.UiTest.Dashboard;

/// <summary>The status line of a widget: a state (dot and word) and parts with tooltips, set by the view and by the
/// application by
/// widget id, followed by every window, repainted alone, never a control; a type may declare none; markup and long or
/// many parts stay
/// text in one row.</summary>
/// <remarks>
/// Sync: the class names and data-* hooks of NetworkInspector.BaseApp/Dashboard/WidgetStatusLine.razor
/// (data-test=widget-status,
/// data-status-state, .ni-status-dot, .ni-widget-status-word, .ni-widget-status-parts, .ni-widget-status-part); the
/// sample's clock and
/// counter widgets and <c>sample.widget.count</c>; the test plugin types <c>testplugins.nostatus</c> and
/// <c>testplugins.hostilestatus</c> (samples/Sample.Application.TestPlugins/GaugePlugin.cs); the counter view's
/// <c>data-renders</c>.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and two windows.
public sealed class WidgetStatusLineTests : JourneyTest
{
    #region Cards

    [Test, Property("Card", "TEST-WIDGET-STATUS-LINE")]
    [NotInParallel] // Measures a one-second bound: tests beside it would stretch the measured time.
    public async Task ClockAndCounterLinesFollowTheViewAndTheServiceInBothWindows()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "widget.setState", "{\"widget\":1,\"state\":{\"value\":5}}");
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        IPage other = await OpenWindowAsync(new Uri(sample.Root, "dashboard").AbsoluteUri);
        await other.SetViewportSizeAsync(1920, 1080);
        ILocator clock = _Line(Page, DashboardJourneys.B);
        ILocator counter = _Line(Page, DashboardJourneys.A);
        ILocator otherCounter = _Line(other, DashboardJourneys.A);

        // The clock: a dot, live, and the time, which moves each second.
        await Assertions.Expect(clock.Locator(".ni-widget-status-word")).ToHaveTextAsync("live");
        int clockDots = await clock.Locator(".ni-status-dot").CountAsync();
        string firstTime = await clock.Locator(".ni-widget-status-parts").InnerTextAsync();
        await Assertions.Expect(clock.Locator(".ni-widget-status-parts")).Not.ToHaveTextAsync(firstTime, new() { Timeout = 3_000 });

        // The counter: idle and 5 counts, set by its view.
        await Assertions.Expect(counter.Locator(".ni-widget-status-word")).ToHaveTextAsync("idle");
        await Assertions.Expect(counter.Locator(".ni-widget-status-parts")).ToHaveTextAsync("5 counts");

        // The sample's counting service sets the line by widget id: both windows show busy, counting · 3 of 10 within
        // one second.
        _ = await Shells.RunAsync(sample, "sample.widget.count", "{\"widget\":1,\"to\":10,\"stepMilliseconds\":1500}");
        await Assertions.Expect(counter.Locator(".ni-widget-status-parts")).ToHaveTextAsync("counting · 3 of 10", new() { Timeout = 15_000 });
        await Assertions.Expect(otherCounter.Locator(".ni-widget-status-parts")).ToHaveTextAsync("counting · 3 of 10", new() { Timeout = 1_000 });
        await Assertions.Expect(otherCounter.Locator(".ni-widget-status-word")).ToHaveTextAsync("busy");
        string? state = await otherCounter.GetAttributeAsync("data-status-state");
        int busyDots = await otherCounter.Locator(".ni-status-dot").CountAsync();

        // The second part's tooltip on hover and on keyboard focus.
        ILocator second = counter.Locator(".ni-widget-status-part").Nth(1);
        ILocator tip = Page.Locator("#ni-tip");
        await second.HoverAsync();
        await Assertions.Expect(tip).ToHaveTextAsync("Steps counted so far");
        await Page.Mouse.MoveAsync(1, 1);
        await Page.Keyboard.PressAsync("Escape");
        await second.FocusAsync();
        await Assertions.Expect(tip).ToHaveTextAsync("Steps counted so far");

        // A click and Enter on the line run no command and move no focus into a control.
        int uiBefore = await _UiCommandCountAsync(sample);
        await counter.ClickAsync();
        await Page.Keyboard.PressAsync("Enter");
        string focusedTag = await Page.EvaluateAsync<string>("() => document.activeElement ? document.activeElement.tagName : ''");
        int uiAfter = await _UiCommandCountAsync(sample);
        await _CancelJobsAsync(sample);
        await Assertions.Expect(counter.Locator(".ni-widget-status-parts")).ToHaveTextAsync("5 counts");

        // In a 300 px column the line is one row with an ellipsis, and its tooltip holds the whole line. The line is
        // set once the
        // narrow window shows the counter (its view sets its own line when it first renders).
        await Page.SetViewportSizeAsync(320, 568);
        await DashboardJourneys.OpenAsync(Page, sample);
        ILocator narrow = _Line(Page, DashboardJourneys.A);
        ILocator parts = narrow.Locator(".ni-widget-status-parts");
        await Assertions.Expect(parts).ToHaveTextAsync("5 counts");
        string longPart = string.Concat(Enumerable.Repeat("a long status part ", 6)).TrimEnd();
        _ = await Shells.RunAsync(sample, "widget.setStatus",
            JsonSerializer.Serialize(new { widget = 1, state = "idle", parts = new[] { new { text = longPart }, new { text =
                "the end" } } }));
        await Assertions.Expect(parts).ToHaveTextAsync(longPart + " · the end");
        double width = (await narrow.BoundingBoxAsync())!.Width;
        double height = (await narrow.BoundingBoxAsync())!.Height;
        bool ellipsis = await parts.EvaluateAsync<bool>("e => e.scrollWidth > e.clientWidth && getComputedStyle(e).textOverflow === 'ellipsis'");
        await parts.HoverAsync(new() { Position = new() { X = 20, Y = 5 } });
        await Assertions.Expect(tip).ToHaveTextAsync(longPart + " · the end");

        await Assert.That(clockDots).IsEqualTo(1);
        await Assert.That(state).IsEqualTo("busy");
        await Assert.That(busyDots).IsEqualTo(1);
        await Assert.That(uiAfter).IsEqualTo(uiBefore);
        await Assert.That(focusedTag).IsNotEqualTo("BUTTON").And.IsNotEqualTo("INPUT");
        await Assert.That(width).IsLessThanOrEqualTo(300);
        await Assert.That(height).IsLessThan(30);
        await Assert.That(ellipsis).IsTrue();
    }

    [Test, Property("Card", "TEST-WIDGET-STATUS-LINE-NONE")]
    public async Task TypeWithoutLineGivesItsBodyTheSpaceAndRefusesASet()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await DashboardJourneys.CloseAllAsync(sample);
        long counterId = await _CreateAsync(sample, "sample.counter");
        long noneId = await _CreateAsync(sample, "testplugins.nostatus");
        long gaugeId = await _CreateAsync(sample, "testplugins.gauge");
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        await Assertions.Expect(Page.Locator(".ni-dash-cols > .ni-widget")).ToHaveCountAsync(3);
        ILocator counterFrame = DashboardJourneys.Frame(Page, counterId);
        ILocator noneFrame = DashboardJourneys.Frame(Page, noneId);
        ILocator gaugeLine = _Line(Page, gaugeId);
        await Assertions.Expect(counterFrame.Locator("[data-test=widget-status] .ni-widget-status-word")).ToHaveTextAsync("idle");

        // No line on the type that declares none: its body ends at the frame's lower edge, the line's height lower than
        // the counter's.
        int noneLines = await noneFrame.Locator("[data-test=widget-status]").CountAsync();
        double counterBodyBottom = await _BottomAsync(counterFrame.Locator(".ni-widget-body"));
        double noneBodyBottom = await _BottomAsync(noneFrame.Locator(".ni-widget-body"));
        double counterLine = (await counterFrame.Locator("[data-test=widget-status]").BoundingBoxAsync())!.Height;
        double statusbar = await Page.EvaluateAsync<double>(
            "() => { const e = document.createElement('div'); e.style.height = 'var(--statusbar)'; document.body.append(e); "
            + "const h = e.getBoundingClientRect().height; e.remove(); return h; }");
        double frameInnerBottom = await noneFrame.EvaluateAsync<double>(
            "f => { const r = f.getBoundingClientRect(); return r.bottom - parseFloat(getComputedStyle(f).borderBottomWidth) - parseFloat(getComputedStyle(f).paddingBottom); }");

        // A set by id on it is refused with a sentence and changes nothing.
        using JsonDocument refused = await sample.PostCommandAsync("widget.setStatus",
            Invariant($"{{\"widget\":{noneId},\"state\":\"busy\",\"parts\":[{{\"text\":\"x\"}}]}}"));
        string? message = refused.RootElement.GetProperty("error").GetProperty("message").GetString();
        int noneLinesAfter = await noneFrame.Locator("[data-test=widget-status]").CountAsync();

        // A widget that never set a status: an empty line of normal height, no dot, no word.
        double gaugeHeight = (await gaugeLine.BoundingBoxAsync())!.Height;
        int gaugeMarks = await gaugeLine.Locator(".ni-status-dot, .ni-widget-status-word").CountAsync();
        string gaugeText = await gaugeLine.InnerTextAsync();

        await Assert.That(noneLines).IsEqualTo(0);
        await Assert.That(noneLinesAfter).IsEqualTo(0);
        await Assert.That(Math.Abs(noneBodyBottom - frameInnerBottom)).IsLessThanOrEqualTo(1);
        await Assert.That(Math.Abs(noneBodyBottom - counterBodyBottom - counterLine)).IsLessThanOrEqualTo(1);
        await Assert.That(Math.Abs(counterLine - statusbar)).IsLessThanOrEqualTo(1).Because(Invariant(
            $"the line is {counterLine} px"));
        await Assert.That(refused.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
        await Assert.That(message).IsEqualTo(Invariant($"The widget {noneId} of type testplugins.nostatus has no status line."));
        await Assert.That(Math.Abs(gaugeHeight - counterLine)).IsLessThanOrEqualTo(1);
        await Assert.That(gaugeMarks).IsEqualTo(0);
        await Assert.That(gaugeText.Trim()).IsEmpty();
    }

    [Test, Property("Card", "TEST-WIDGET-STATUS-LINE-RATE")]
    // Eight threads set the status as fast as they can: tests beside it would compete for the processors.
    [NotInParallel]
    public async Task HundredThousandSetsRepaintTheLineOnlyAndShowTheLastValue()
    {
        StatusesHolder holder = new();
        await using UiSample sample = await UiSample.StartAsync(holder.Capture);
        await sample.AcceptLicensesAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);

        // Window B gets its size before it loads and is waited for until its dashboard measured: a resize after the
        // load would
        // measure again and render every frame, the body included, while the statuses flood.
        IPage other = await Context.NewPageAsync();
        await other.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(other, sample);
        IPage[] windows = [Page, other];
        foreach (IPage window in windows)
        {
            await Assertions.Expect(_Line(window, DashboardJourneys.A).Locator(".ni-widget-status-word")).ToHaveTextAsync("idle");
            await window.EvaluateAsync(_CountRepaints, DashboardJourneys.A);
        }

        string[] rendersBefore = [.. await Task.WhenAll(windows.Select(static window => _RendersAsync(window)))];

        // Eight threads, 100,000 sets: thread t sets the ranges of t, t + 8, …, each a rising row range as the last
        // part.
        WidgetStatuses statuses = holder.Statuses;
        using Barrier start = new(8);
        Task[] threads = [.. Enumerable.Range(0, 8).Select(thread => Task.Factory.StartNew(() =>
        {
            start.SignalAndWait();
            for (long number = thread; number < 100_000; number += 8)
            {
                long first = number * 100;
                _ = statuses.TrySet(new WidgetId(DashboardJourneys.A),
                    new WidgetStatus(StatusState.Busy, [new WidgetStatusPart("rows"), new WidgetStatusPart(Invariant(
                        $"{first} to {first + 99}"))]), out _);
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))];
        await Task.WhenAll(threads);

        // The last value set, as the dashboard read answers it, shows in both windows.
        using JsonDocument read = JsonDocument.Parse(await Shells.RunAsync(sample, "dashboard.read"));
        JsonElement status = read.RootElement.GetProperty("widgets").EnumerateArray().First(static item => item.GetProperty("widget")
            .GetInt64() == 1)
            .GetProperty("status");
        string last = string.Join(" · ", status.GetProperty("parts").EnumerateArray().Select(static part => part.GetProperty("text")
            .GetString()));
        foreach (IPage window in windows)
        {
            await Assertions.Expect(_Line(window, DashboardJourneys.A).Locator(".ni-widget-status-parts")).ToHaveTextAsync(last);
        }

        int[] repaints = [.. await Task.WhenAll(windows.Select(static window => window.EvaluateAsync<int>("() => window.__niLineRepaints")))];
        string[] rendersAfter = [.. await Task.WhenAll(windows.Select(static window => _RendersAsync(window)))];

        // A set on a widget closed meanwhile is refused without an exception.
        using (JsonDocument closed = await sample.PostCommandAsync("widget.close", "{\"widget\":3}", "confirm=true"))
        {
            UiSample.ThrowUnlessOk(closed);
        }

        bool closedSet = statuses.TrySet(new WidgetId(DashboardJourneys.C), new WidgetStatus(StatusState.Idle, []),
            out string? problem);

        await Assert.That(status.GetProperty("state").GetString()).IsEqualTo("busy");
        await Assert.That(repaints.All(static count => count is > 0 and < 100)).IsTrue().Because(string.Join(", ",
            repaints));
        await Assert.That(closedSet).IsFalse();
        await Assert.That(problem).IsEqualTo("The widget 3 does not exist: it was closed or never created.");
    }

    [Test, Property("Card", "TEST-WIDGET-STATUS-LINE-HOSTILE")]
    public async Task MarkupLongAndManyPartsStayTextInOneRow()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSettledAsync(sample);
        await DashboardJourneys.CloseAllAsync(sample);
        long counterId = await _CreateAsync(sample, "sample.counter");
        long hostileId = await _CreateAsync(sample, "testplugins.hostileStatus");
        int dialogs = 0;
        Page.Dialog += (_, dialog) =>
        {
            dialogs++;
            _ = dialog.DismissAsync();
        };
        await Page.SetViewportSizeAsync(1280, 900);
        await DashboardJourneys.OpenAsync(Page, sample);
        ILocator line = _Line(Page, hostileId);
        ILocator parts = line.Locator(".ni-widget-status-part");
        await Assertions.Expect(parts).ToHaveCountAsync(2);

        // The markup is text, the 5,000 characters stay in one row with an ellipsis, the tooltip is bounded.
        string markup = await parts.Nth(0).InnerTextAsync();
        int images = await line.Locator("img").CountAsync();
        double counterHeight = (await _Line(Page, counterId).BoundingBoxAsync())!.Height;
        double height = (await line.BoundingBoxAsync())!.Height;
        bool ellipsis = await line.Locator(".ni-widget-status-parts").EvaluateAsync<bool>(
            "e => e.scrollWidth > e.clientWidth && getComputedStyle(e).textOverflow === 'ellipsis'");
        await line.Locator(".ni-widget-status-parts").HoverAsync(new() { Position = new() { X = 10, Y = 5 } });
        ILocator tip = Page.Locator("#ni-tip");
        await Assertions.Expect(tip).ToBeVisibleAsync();
        string tipText = await tip.InnerTextAsync();

        // 200 parts: the first parts and an ellipsis in one row.
        _ = await Shells.RunAsync(sample, "widget.setState", Invariant($"{{\"widget\":{hostileId},\"state\":{{\"parts\":200}}}}"));
        await Assertions.Expect(parts).ToHaveCountAsync(200);
        string many = await line.Locator(".ni-widget-status-parts").InnerTextAsync();
        double manyHeight = (await line.BoundingBoxAsync())!.Height;
        bool manyEllipsis = await line.Locator(".ni-widget-status-parts").EvaluateAsync<bool>(
            "e => e.scrollWidth > e.clientWidth && getComputedStyle(e).textOverflow === 'ellipsis'");

        await Assert.That(markup).IsEqualTo("<img src=x onerror=alert(1)>");
        await Assert.That(images).IsEqualTo(0);
        await Assert.That(dialogs).IsEqualTo(0);
        await Assert.That(Math.Abs(height - counterHeight)).IsLessThanOrEqualTo(1);
        await Assert.That(ellipsis).IsTrue();
        await Assert.That(tipText.Length).IsLessThanOrEqualTo(700);
        await Assert.That(tipText).Contains("… the text continues.");
        await Assert.That(many).StartsWith("part 1 · part 2 · part 3");
        await Assert.That(Math.Abs(manyHeight - counterHeight)).IsLessThanOrEqualTo(1);
        await Assert.That(manyEllipsis).IsTrue();
    }

    #endregion

    #region Steps

    /// <summary>Counts the repaints of a widget's status line: one MutationObserver callback is one rendered
    /// batch.</summary>
    private const string _CountRepaints = """
        (widget) => {
          window.__niLineRepaints = 0;
          const line = document.querySelector(`.ni-widget[data-widget-id='${widget}'] [data-test=widget-status]`);
          new MutationObserver(() => { window.__niLineRepaints++; })
            .observe(line, { childList: true, subtree: true, characterData: true, attributes: true });
        }
        """;

    /// <summary>The status line of a widget.</summary>
    /// <param name="page">The page.</param>
    /// <param name="widget">The widget id.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Line(IPage page, long widget) => DashboardJourneys.Frame(page, widget).Locator("[data-test=widget-status]");

    /// <summary>The body render count of the counter widget A (its view's <c>data-renders</c>).</summary>
    /// <param name="page">The page.</param>
    /// <returns>The count as text.</returns>
    private static async Task<string> _RendersAsync(IPage page) =>
        await DashboardJourneys.Frame(page, DashboardJourneys.A).Locator("[data-test=counter-widget]").GetAttributeAsync("data-renders")
            ?? string.Empty;

    /// <summary>The bottom edge of an element.</summary>
    /// <param name="locator">The element.</param>
    /// <returns>The bottom in CSS pixels.</returns>
    private static async Task<double> _BottomAsync(ILocator locator) => await locator.EvaluateAsync<double>("e => e.getBoundingClientRect().bottom");

    /// <summary>Creates a widget of a type and returns its id.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="type">The type id.</param>
    /// <returns>The id.</returns>
    private static async Task<long> _CreateAsync(UiSample sample, string type)
    {
        using JsonDocument created = JsonDocument.Parse(await Shells.RunAsync(sample, "widget.create", Invariant($"{{\"type\":\"{type}\"}}")));
        return created.RootElement.GetProperty("widget").GetInt64();
    }

    /// <summary>Cancels every pending or running job (the counting job of the sample).</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    private static async Task _CancelJobsAsync(UiSample sample)
    {
        using JsonDocument jobs = JsonDocument.Parse(await Shells.RunAsync(sample, "jobs.list", "{\"pageSize\":100}"));
        foreach (JsonElement job in jobs.RootElement.GetProperty("entries").EnumerateArray()
            .Where(static job => job.GetProperty("state").GetString() is "pending" or "running"))
        {
            _ = await Shells.RunAsync(sample, "jobs.cancel", Invariant($"{{\"id\":{job.GetProperty("id").GetInt64()}}}"));
        }
    }

    /// <summary>The commands of origin <c>ui</c> in the command log.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The count.</returns>
    private static async Task<int> _UiCommandCountAsync(UiSample sample)
    {
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}"));
        return log.RootElement.GetProperty("entries").EnumerateArray().Count(static entry => entry.GetProperty("origin").GetString()
            == "ui");
    }

    /// <summary>Keeps the run's <see cref="WidgetStatuses"/>, the application's by-id set, from the builder.</summary>
    private sealed class StatusesHolder
    {
        /// <summary>The statuses of the run, after <see cref="Capture"/>.</summary>
        internal WidgetStatuses Statuses { get; private set; } = null!;

        /// <summary>Takes the statuses of a builder.</summary>
        /// <param name="builder">The builder after the sample's configuration.</param>
        internal void Capture(BaseApplicationBuilder builder) => Statuses = builder.Widgets.Statuses;
    }

    #endregion
}
