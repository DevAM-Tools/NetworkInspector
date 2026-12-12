// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Dashboard;

/// <summary>Arranging: a header drag and a divider key press are one command each and show in every window; the minimum
/// holds.</summary>
[Category("Slow")] // Slow by design: a browser with two windows and an in-process sample.
[NotInParallel] // It counts the commands of its sample's log after each gesture.
public sealed class DashboardArrangeJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-WIDGET-ARRANGE")]
    public async Task DragKeysAndMoveButtonArrangeEveryWindow()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        IPage other = await Context.NewPageAsync();
        await other.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(other, sample);
        await DashboardJourneys.ExpectColumnsAsync(other, DashboardJourneys.A, DashboardJourneys.B, DashboardJourneys.C,
            DashboardJourneys.D);

        // Drag C's header before A: many pointer moves, one command.
        LocatorBoundingBoxResult from = (await DashboardJourneys.Frame(Page, DashboardJourneys.C).Locator(".ni-widget-title")
            .BoundingBoxAsync())!;
        LocatorBoundingBoxResult to = (await DashboardJourneys.Frame(Page, DashboardJourneys.A).BoundingBoxAsync())!;
        await Page.Mouse.MoveAsync(from.X + 4, from.Y + (from.Height / 2));
        await Page.Mouse.DownAsync();
        await Page.Mouse.MoveAsync(to.X + (to.Width / 4), to.Y + 40, new() { Steps = 20 });
        await Page.Mouse.UpAsync();
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.C, DashboardJourneys.A, DashboardJourneys.B,
            DashboardJourneys.D);
        await DashboardJourneys.ExpectColumnsAsync(other, DashboardJourneys.C, DashboardJourneys.A, DashboardJourneys.B,
            DashboardJourneys.D);

        // One ArrowLeft on the divider right of B: B narrower in both windows.
        ILocator divider = Page.Locator(Invariant($".ni-divider[data-left='{DashboardJourneys.B}']"));
        float widthBefore = await _WidthAsync(other, DashboardJourneys.B);
        await divider.FocusAsync();
        await Page.Keyboard.PressAsync("ArrowLeft");

        // The other window is a background tab: animation frames do not run there, so the wait polls on an interval.
        // The width goes as a
        // double: Playwright passes a float as an object.
        _ = await other.WaitForFunctionAsync("([id, before]) => document.querySelector(`.ni-widget[data-widget-id='${id}']`).getBoundingClientRect().width < before - 1",
            new object[] { DashboardJourneys.B.ToString(CultureInfo.InvariantCulture), (double)widthBefore },
                new() { PollingInterval = 100 });
        float widthAfterOne = await _WidthAsync(Page, DashboardJourneys.B);
        (int moves, int resizes) = await _CountAsync(sample);

        // Hold ArrowLeft until B stops shrinking: never below its minimum.
        float last = widthAfterOne;
        int still = 0;
        for (int press = 0; press < 80 && still < 3; press++)
        {
            await Page.Keyboard.PressAsync("ArrowLeft");
            await Page.WaitForFunctionAsync("() => new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(() => resolve(true))))");
            float now = await _WidthAsync(Page, DashboardJourneys.B);
            still = Math.Abs(now - last) < 0.5f ? still + 1 : 0;
            last = now;
        }

        float minimum = await DashboardJourneys.Frame(Page, DashboardJourneys.B).EvaluateAsync<float>("e => parseFloat(getComputedStyle(e).minWidth)");

        // A's move-right button puts A after B.
        await DashboardJourneys.Frame(Page, DashboardJourneys.A).Locator("[data-test=widget-move-right]").ClickAsync();
        await DashboardJourneys.ExpectColumnsAsync(other, DashboardJourneys.C, DashboardJourneys.B, DashboardJourneys.A,
            DashboardJourneys.D);

        await Assert.That(widthAfterOne).IsLessThan(widthBefore);
        await Assert.That(moves).IsEqualTo(1);
        await Assert.That(resizes).IsEqualTo(1);
        await Assert.That(last).IsGreaterThanOrEqualTo(minimum - 0.5f).Because(Invariant($"{last} px against the minimum {minimum} px"));
        await Assert.That(still).IsEqualTo(3);
    }

    [Test, Property("Card", "TEST-WIDGET-ARRANGE")]
    public async Task CanceledDividerDragRestoresSharesAndLogsNoResize()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);

        string[] sharesBefore = await _SharesAsync(Page, DashboardJourneys.A, DashboardJourneys.B);
        ILocator divider = Page.Locator(Invariant($".ni-divider[data-left='{DashboardJourneys.A}']"));
        LocatorBoundingBoxResult box = (await divider.BoundingBoxAsync())!;

        // Start a real divider drag, move past SPLIT_START to mutate --share, then cancel the pointer.
        _ = await Page.EvaluateAsync("""
            ([leftId, startX, startY]) => {
              const divider = document.querySelector(`.ni-divider[data-left='${leftId}']`);
              const init = { bubbles: true, cancelable: true, button: 0, pointerId: 7, clientX: startX, clientY: startY };
              divider.dispatchEvent(new PointerEvent("pointerdown", init));
              divider.dispatchEvent(new PointerEvent("pointermove", { ...init, clientX: startX + 80 }));
              divider.dispatchEvent(new PointerEvent("pointercancel", { ...init, clientX: startX + 80 }));
            }
            """, new object[]
            {
                DashboardJourneys.A.ToString(CultureInfo.InvariantCulture),
                (double)(box.X + (box.Width / 2)),
                (double)(box.Y + (box.Height / 2)),
            });

        string[] sharesAfterCancel = await _SharesAsync(Page, DashboardJourneys.A, DashboardJourneys.B);
        (_, int resizesAfterCancel) = await _CountAsync(sample);

        // A subsequent completed resize still reaches the command log.
        await divider.FocusAsync();
        await Page.Keyboard.PressAsync("ArrowRight");
        _ = await Page.WaitForFunctionAsync("([id, before]) => getComputedStyle(document.querySelector(`.ni-widget[data-widget-id='${id}']`)).getPropertyValue('--share').trim() !== before",
            new object[] { DashboardJourneys.A.ToString(CultureInfo.InvariantCulture), sharesBefore[0] });
        (_, int resizesAfterKeyboard) = await _CountAsync(sample);

        await Assert.That(sharesAfterCancel).IsEquivalentTo(sharesBefore, CollectionOrdering.Matching);
        await Assert.That(resizesAfterCancel).IsEqualTo(0);
        await Assert.That(resizesAfterKeyboard).IsEqualTo(1);
    }

    /// <summary>The CSS <c>--share</c> custom property of two frames.</summary>
    /// <param name="page">The page.</param>
    /// <param name="left">The left widget.</param>
    /// <param name="right">The right widget.</param>
    /// <returns>The two share strings.</returns>
    private static Task<string[]> _SharesAsync(IPage page, long left, long right) =>
        page.EvaluateAsync<string[]>("""
            ([a, b]) => [a, b].map(id =>
              getComputedStyle(document.querySelector(`.ni-widget[data-widget-id='${id}']`)).getPropertyValue('--share').trim())
            """, new object[] { left.ToString(CultureInfo.InvariantCulture), right.ToString(CultureInfo.InvariantCulture) });

    /// <summary>The width of a frame.</summary>
    /// <param name="page">The page.</param>
    /// <param name="widget">The widget.</param>
    /// <returns>The width in px.</returns>
    private static async Task<float> _WidthAsync(IPage page, long widget) => (await DashboardJourneys.Frame(page,
        widget).BoundingBoxAsync())!.Width;

    /// <summary>Counts <c>dashboard.move</c> and <c>dashboard.resize</c> in the command log.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The counts.</returns>
    private static async Task<(int Moves, int Resizes)> _CountAsync(UiSample sample)
    {
        using JsonDocument log = JsonDocument.Parse(await Shells.RunAsync(sample, "commands.log", "{\"pageSize\":1000}"));
        string[] names = [.. log.RootElement.GetProperty("entries").EnumerateArray().Select(static entry => entry.GetProperty(
            "name").GetString()!)];
        return (names.Count(static name => name == "dashboard.move"), names.Count(static name => name == "dashboard.resize"));
    }
}
