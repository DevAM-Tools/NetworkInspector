// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>A list of 10^10 rows scrolls first to last by keys, thumb, and wheel; empty and tiny lists
/// behave.</summary>
/// <remarks>Not in parallel: measures the wheel step against the native list in the page; other sample processes break
/// the budget.</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
[NotInParallel]
public sealed class ListScaleJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-LIST-SCALE")]
    public async Task TenToTheTenRowsScrollFirstToLastByKeysThumbAndWheel()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1920, 1080);
        await ListJourneys.OpenAsync(Page, sample);
        await ListJourneys.SetCountAsync(Page, 10_000_000_000);

        // Keys: End shows the last row last, Home the first row first.
        await ListJourneys.FocusAsync(Page);
        await ListJourneys.PressAsync(Page, "End");
        (string _, string lastAfterEnd, double overhangAfterEnd) = await ListJourneys.VisibleAsync(Page);
        string stateAfterEnd = await ListJourneys.StateAsync(Page);
        await ListJourneys.PressAsync(Page, "Home");
        (string firstAfterHome, string _, double _) = await ListJourneys.VisibleAsync(Page);

        // Thumb: dragged to the bottom and back to the top.
        ILocator thumb = Page.Locator(".ni-list-thumb");
        ILocator track = Page.Locator(".ni-list-track");
        LocatorBoundingBoxResult trackBox = (await track.BoundingBoxAsync())!;
        LocatorBoundingBoxResult thumbBox = (await thumb.BoundingBoxAsync())!;
        float x = thumbBox.X + (thumbBox.Width / 2);
        await Page.Mouse.MoveAsync(x, thumbBox.Y + 2);
        await Page.Mouse.DownAsync();
        await Page.Mouse.MoveAsync(x, trackBox.Y + trackBox.Height + 50, new() { Steps = 10 });
        await Page.Mouse.UpAsync();
        await ListJourneys.SettledAsync(Page);
        (string _, string lastAfterThumb, double overhangAfterThumb) = await ListJourneys.VisibleAsync(Page);
        thumbBox = (await thumb.BoundingBoxAsync())!;
        await Page.Mouse.MoveAsync(x, thumbBox.Y + 2);
        await Page.Mouse.DownAsync();
        await Page.Mouse.MoveAsync(x, trackBox.Y - 50, new() { Steps = 10 });
        await Page.Mouse.UpAsync();
        await ListJourneys.SettledAsync(Page);
        (string firstAfterThumb, string _, double _) = await ListJourneys.VisibleAsync(Page);

        // Wheel: one notch moves the first visible row by the native list's count (± 1).
        LocatorBoundingBoxResult listBox = (await ListJourneys.List(Page).BoundingBoxAsync())!;
        await Page.Mouse.MoveAsync(listBox.X + 40, listBox.Y + 40);
        await Page.Mouse.WheelAsync(0, 100);
        await ListJourneys.SettledAsync(Page);
        (string firstAfterWheel, string _, double _) = await ListJourneys.VisibleAsync(Page);
        long nativeStep = await _NativeWheelStepAsync(Page);
        double tallest = await ListJourneys.TallestElementAsync(Page);
        await JourneyTest.ShotAsync(Page, "list-1920-ten-to-the-ten");

        await Assert.That(lastAfterEnd).IsEqualTo("9999999999").Because(stateAfterEnd);
        await Assert.That(overhangAfterEnd).IsLessThanOrEqualTo(0.5);
        await Assert.That(firstAfterHome).IsEqualTo("0");
        await Assert.That(lastAfterThumb).IsEqualTo("9999999999");
        await Assert.That(overhangAfterThumb).IsLessThanOrEqualTo(0.5);
        await Assert.That(firstAfterThumb).IsEqualTo("0");
        await Assert.That(Math.Abs(long.Parse(firstAfterWheel, CultureInfo.InvariantCulture) - nativeStep))
            .IsLessThanOrEqualTo(1);
        await Assert.That(tallest).IsLessThanOrEqualTo(10_000);
    }

    [Test, Property("Card", "TEST-LIST-SCALE-EMPTY")]
    public async Task ZeroOneAndTwoRows()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await ListJourneys.OpenAsync(Page, sample);

        // Zero rows: the empty text, no row, no thumb; keys and the wheel change nothing.
        await ListJourneys.SetCountAsync(Page, 0);
        await ListJourneys.FocusAsync(Page);
        string seqBefore = (await ListJourneys.List(Page).GetAttributeAsync("data-anchor"))!;
        await ListJourneys.PressAsync(Page, "End");
        await ListJourneys.PressAsync(Page, "PageDown");
        LocatorBoundingBoxResult listBox = (await ListJourneys.List(Page).BoundingBoxAsync())!;
        await Page.Mouse.MoveAsync(listBox.X + 40, listBox.Y + 40);
        await Page.Mouse.WheelAsync(0, 100);
        await ListJourneys.SettledAsync(Page);
        int rowsAtZero = await Page.Locator(".ni-list-row").CountAsync();
        bool thumbVisible = await Page.Locator(".ni-list-thumb").IsVisibleAsync();
        string? emptyText = await Page.Locator(".ni-list-empty").TextContentAsync();
        string anchorAtZero = (await ListJourneys.List(Page).GetAttributeAsync("data-anchor"))!;

        // One row: End and Home both show row 1.
        await ListJourneys.SetCountAsync(Page, 1);
        await ListJourneys.FocusAsync(Page);
        await ListJourneys.PressAsync(Page, "End");
        (string oneEndFirst, string oneEndLast, double _) = await ListJourneys.VisibleAsync(Page);
        await ListJourneys.PressAsync(Page, "Home");
        (string oneHomeFirst, string _, double _) = await ListJourneys.VisibleAsync(Page);

        // Two rows: End shows row 2 last with no blank row below it.
        await ListJourneys.SetCountAsync(Page, 2);
        await ListJourneys.FocusAsync(Page);
        await ListJourneys.PressAsync(Page, "End");
        (string _, string twoLast, double _) = await ListJourneys.VisibleAsync(Page);
        int twoRows = await Page.Locator(".ni-list-row").CountAsync();

        await Assert.That(rowsAtZero).IsEqualTo(0);
        await Assert.That(thumbVisible).IsFalse();
        await Assert.That(emptyText).IsEqualTo("No rows");
        await Assert.That(anchorAtZero).IsEqualTo(seqBefore);
        await Assert.That(oneEndFirst).IsEqualTo("0");
        await Assert.That(oneEndLast).IsEqualTo("0");
        await Assert.That(oneHomeFirst).IsEqualTo("0");
        await Assert.That(twoLast).IsEqualTo("1");
        await Assert.That(twoRows).IsEqualTo(2);
    }

    /// <summary>Turns the wheel one notch over the native reference list and reads its first visible row.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The rows one notch moved.</returns>
    private static async Task<long> _NativeWheelStepAsync(IPage page)
    {
        await page.Locator("[data-test=native-reference] summary").ClickAsync();
        ILocator native = page.Locator("[data-test=native-list]");
        await native.ScrollIntoViewIfNeededAsync();
        LocatorBoundingBoxResult box = (await native.BoundingBoxAsync())!;
        await page.Mouse.MoveAsync(box.X + 40, box.Y + 40);
        await page.Mouse.WheelAsync(0, 100);
        // The browser may animate the native scroll: read the first row once scrollTop stopped changing.
        return await native.EvaluateAsync<long>("""
            (box) => new Promise((resolve) => {
              let last = -1;
              const read = () => {
                const now = box.scrollTop;
                if (now > 0 && now === last) {
                  const top = box.getBoundingClientRect().top;
                  const row = [...box.children].find((r) => r.getBoundingClientRect().bottom > top + 0.5);
                  resolve(Number(row.dataset.index));
                  return;
                }

                last = now;
                requestAnimationFrame(() => requestAnimationFrame(read));
              };
              read();
            })
            """);
    }
}
