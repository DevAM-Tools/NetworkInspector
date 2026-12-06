// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>A list of 100,000,000 rows growing by 1,000,000 per second: wheel, thumb, and touch fling never show an
/// empty frame,
/// and every input is answered within 200 ms.</summary>
/// <remarks>Not in parallel: measures time in the page; other sample processes break the budget.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and 100,000,000 rows.
[NotInParallel]
public sealed class ListFluidJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-LIST-FLUID")]
    public async Task WheelThumbAndFlingStayCoveredAndAnswered()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Context.AddInitScriptAsync(ListProbes.Script);
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListJourneys.OpenAsync(Page, sample);
        _ = await Page.Locator("[data-test=list-kind]").SelectOptionAsync("growing");
        _ = await Page.Locator("[data-test=list-prefill]").SelectOptionAsync("100000000");
        _ = await Page.WaitForFunctionAsync("() => Number(document.querySelector('.ni-list').dataset.count) >= 100000000", null,
            new() { Timeout = 60_000 });
        _ = await Page.Locator("[data-test=list-rate]").SelectOptionAsync("1000000");
        await ListJourneys.GoToAsync(Page, "50,000,000");
        await ListProbes.ResetAsync(Page);

        // Desktop: 20 wheel events per second for 3 s, then a thumb drag with one move per frame for 1 s.
        await ListProbes.WheelAsync(Page, ListJourneys.List(Page), 60, 120);
        LocatorBoundingBoxResult track = (await Page.Locator(".ni-list-track").BoundingBoxAsync())!;
        LocatorBoundingBoxResult thumb = (await Page.Locator(".ni-list-thumb").BoundingBoxAsync())!;
        float x = thumb.X + (thumb.Width / 2);
        float y = thumb.Y + 2;
        await Page.Mouse.MoveAsync(x, y);
        await Page.Mouse.DownAsync();
        for (int frame = 0; frame < 60; frame++)
        {
            await Page.Mouse.MoveAsync(x, y + ((track.Height - thumb.Height) * frame / 120));

            // Real-time pacing the card demands: one move per frame (16 ms) for 1 s.
            await Task.Delay(16);
        }

        await Page.Mouse.UpAsync();
        await ListJourneys.SettledAsync(Page);
        (int desktopAcks, double desktopSlowest) = await ListProbes.AcksAsync(Page);
        (int desktopFrames, int desktopBad, string desktopProblem) = await ListProbes.FramesAsync(Page);

        // 320 × 568 with touch: a fling with explicit time stamps.
        await using IBrowserContext touch = await Browser.NewContextAsync(new() { HasTouch = true, ViewportSize =
            new() { Width = 320, Height = 568 } });
        await touch.AddInitScriptAsync(ListProbes.Script);
        IPage phone = await touch.NewPageAsync();
        await ListJourneys.OpenAsync(phone, sample);
        _ = await phone.Locator("[data-test=list-kind]").SelectOptionAsync("growing");
        await Assertions.Expect(ListJourneys.List(phone)).Not.ToHaveAttributeAsync("data-count", "0");
        await ListJourneys.GoToAsync(phone, "50,000,000");
        await ListProbes.ResetAsync(phone);
        LocatorBoundingBoxResult box = (await ListJourneys.List(phone).BoundingBoxAsync())!;
        ICDPSession cdp = await touch.NewCDPSessionAsync(phone);
        // Each event carries the time it is sent: a CDP dispatch takes longer than the 8 ms between the moves on a
        // loaded machine, and a
        // planned time stamp would fall ever further into the past and count that delay as the list's answer time.
        double touchX = box.X + (box.Width / 2);
        double touchY = box.Y + (box.Height * 0.8);
        await _TouchAsync(cdp, "touchStart", touchX, touchY, _Now());
        for (int move = 1; move <= 30; move++)
        {
            await _TouchAsync(cdp, "touchMove", touchX, touchY - (move * 8), _Now());
        }

        await _TouchAsync(cdp, "touchEnd", touchX, touchY - 240, _Now());

        // Real-time wait the card demands: the momentum of the fling runs out (about 1.5 s).
        await Task.Delay(1_500);
        await ListJourneys.SettledAsync(phone);
        (int phoneAcks, double phoneSlowest) = await ListProbes.AcksAsync(phone);
        (int phoneFrames, int phoneBad, string phoneProblem) = await ListProbes.FramesAsync(phone);

        await Assert.That(desktopAcks).IsGreaterThan(10);
        await Assert.That(desktopSlowest).IsLessThanOrEqualTo(200);
        await Assert.That(desktopFrames).IsGreaterThan(30);
        await Assert.That(desktopBad).IsEqualTo(0).Because(desktopProblem);
        await Assert.That(phoneAcks).IsGreaterThan(3);
        await Assert.That(phoneSlowest).IsLessThanOrEqualTo(200);
        await Assert.That(phoneFrames).IsGreaterThan(30);
        await Assert.That(phoneBad).IsEqualTo(0).Because(phoneProblem);
    }

    /// <summary>Sends one touch event with an explicit time stamp.</summary>
    /// <param name="cdp">The session.</param>
    /// <param name="type">The event type.</param>
    /// <param name="x">Client x.</param>
    /// <param name="y">Client y.</param>
    /// <param name="timestamp">Seconds since the epoch.</param>
    /// <returns>A task.</returns>
    /// <summary>The time now in seconds since the Unix epoch, the unit of CDP input time stamps.</summary>
    /// <returns>The seconds.</returns>
    private static double _Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

    private static async Task _TouchAsync(ICDPSession cdp, string type, double x, double y, double timestamp)
    {
        object[] points = type == "touchEnd"
            ? []
            : [new Dictionary<string, object> { ["x"] = x, ["y"] = y }];
        _ = await cdp.SendAsync("Input.dispatchTouchEvent",
            new Dictionary<string, object> { ["type"] = type, ["touchPoints"] = points, ["timestamp"] = timestamp });
    }
}

/// <summary>Ten growing lists on one page each answer every input within 200 ms.</summary>
/// <remarks>Not in parallel: measures time in the page; other sample processes break the budget.</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and ten writers.
[NotInParallel]
public sealed class ListManyJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-LIST-MANY")]
    public async Task TenGrowingListsAnswerEachInput()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Context.AddInitScriptAsync(ListProbes.Script);
        await Page.SetViewportSizeAsync(1920, 1080);
        await JourneyTest.OpenInteractiveAsync(Page, new Uri(sample.Root, "ten-lists").AbsoluteUri);
        ILocator lists = Page.Locator("[data-test=ten-list] .ni-list");
        await Assertions.Expect(lists).ToHaveCountAsync(10);
        _ = await Page.Locator("[data-test=ten-rate]").SelectOptionAsync("1000000");
        _ = await Page.WaitForFunctionAsync(
            "() => [...document.querySelectorAll('[data-test=ten-list] .ni-list')].every((list) => Number(list.dataset.count) > 100000)");
        await ListProbes.ResetAsync(Page);

        // Each list: five wheel notches and five Page Down presses.
        for (int index = 0; index < 10; index++)
        {
            ILocator list = lists.Nth(index);
            await ListProbes.WheelAsync(Page, list, 5, 100);
            await list.FocusAsync();
            for (int press = 0; press < 5; press++)
            {
                await Page.Keyboard.PressAsync("PageDown");
            }
        }

        _ = await Page.WaitForFunctionAsync(
            "() => [...document.querySelectorAll('[data-test=ten-list] .ni-list')].every((list) => (list.dataset.pending ?? '0') === '0')");
        (int acks, double slowest) = await ListProbes.AcksAsync(Page);
        _ = await Page.Locator("[data-test=ten-rate]").SelectOptionAsync("0");
        await ShotAsync(Page, "list-1920-ten-lists");

        await Assert.That(acks).IsGreaterThanOrEqualTo(10);
        await Assert.That(slowest).IsLessThanOrEqualTo(200);
    }
}
