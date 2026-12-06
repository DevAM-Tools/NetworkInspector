// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>Copying selected rows puts their copy texts on the clipboard in row order, bounded by
/// <c>ui.copyRows</c>.</summary>
[Category("Slow")] // Slow by design: a browser and in-process samples.
[NotInParallel("clipboard")] // The browser clipboard is the system clipboard: one test at a time.
public sealed class ListCopyJourneyTests : JourneyTest
{
    [Test, Property("Card", "TEST-LIST-COPY")]
    public async Task FiveRowsPasteAsFiveLinesAndAllRowsShowTheHitSentence()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        await Page.SetViewportSizeAsync(1280, 900);
        await ListJourneys.OpenAsync(Page, sample);
        await ListJourneys.SetCountAsync(Page, 10_000_000_000);

        await _SelectAsync(Page, 5, 9);
        await ListJourneys.PressAsync(Page, "Control+C");
        await Assertions.Expect(Page.Locator(".ni-toast")).ToHaveTextAsync("Copied 5 rows.");
        string five = await _ClipboardAsync(Page);

        await ListJourneys.PressAsync(Page, "Control+A");
        await ListJourneys.PressAsync(Page, "Control+C");
        await Assertions.Expect(Page.Locator(".ni-toast")).ToContainTextAsync("ui.copyRows");
        string? hit = await Page.Locator(".ni-toast").TextContentAsync();
        string after = await _ClipboardAsync(Page);

        await Assert.That(five).IsEqualTo(string.Join('\n', Enumerable.Range(5, 5).Select(static n => CopyLine(n))))
            .Because(Invariant(
                $"[{five.Length}] "
                + $"{five.Replace("\t", " | ", StringComparison.Ordinal)
                    .Replace("\n", " NL ", StringComparison.Ordinal)}"));
        await Assert.That(hit).Contains("Copying 10,000,000,000 rows");
        await Assert.That(hit).Contains("Limit: 10000 (setting ui.copyRows)");
        await Assert.That(after).IsEqualTo(five);
    }

    [Test, Property("Card", "TEST-LIST-LIMIT-COPY")]
    public async Task AtOverAndOffOfTheLimit()
    {
        await Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        await Page.SetViewportSizeAsync(1280, 900);
        string atFive;
        string? overFive;
        string afterOver;
        await using (UiSample five = await Shells.StartAcceptedAsync("--set", "ui.copyRows=5"))
        {
            await ListJourneys.OpenAsync(Page, five);
            await _SelectAsync(Page, 0, 4);
            await ListJourneys.PressAsync(Page, "Control+C");
            await Assertions.Expect(Page.Locator(".ni-toast")).ToHaveTextAsync("Copied 5 rows.");
            atFive = await _ClipboardAsync(Page);
            await _SelectAsync(Page, 0, 5);
            await ListJourneys.PressAsync(Page, "Control+C");
            await Assertions.Expect(Page.Locator(".ni-toast")).ToContainTextAsync("ui.copyRows");
            overFive = await Page.Locator(".ni-toast").TextContentAsync();
            afterOver = await _ClipboardAsync(Page);
        }

        string off;
        await using (UiSample unbounded = await Shells.StartAcceptedAsync("--set", "ui.copyRows=off"))
        {
            await ListJourneys.OpenAsync(Page, unbounded);
            await ListJourneys.SetCountAsync(Page, 1_000_000);

            // 20,000 rows (above the default 10,000): go to row 20,000, then Shift+Home.
            await ListJourneys.GoToAsync(Page, "20000");
            await ListJourneys.PressAsync(Page, "Shift+Home");
            await ListJourneys.PressAsync(Page, "Control+C");
            await Assertions.Expect(Page.Locator(".ni-toast")).ToHaveTextAsync("Copied 20,000 rows.", new() { Timeout = 15_000 });
            off = await _ClipboardAsync(Page);
        }

        await Assert.That(atFive.Split('\n').Length).IsEqualTo(5);
        await Assert.That(overFive).Contains("Copying 6 rows");
        await Assert.That(overFive).Contains("Limit: 5");
        await Assert.That(afterOver).IsEqualTo(atFive);
        await Assert.That(off.Split('\n').Length).IsEqualTo(20_000);
        await Assert.That(off.Split('\n')[^1]).IsEqualTo(CopyLine(19_999));
    }

    /// <summary>The copy text of a synthetic row. Sync: <c>SampleRow.CopyLine</c> of the sample.</summary>
    /// <param name="number">The 0-based number.</param>
    /// <returns>The line.</returns>
    internal static string CopyLine(long number) => Invariant(
        $"{number + 1}\t"
        + $"{DateTime.UnixEpoch.AddMilliseconds(number).ToString("O", CultureInfo.InvariantCulture)}\t"
        + $"{40 + (number % 1460)}\tItem {number + 1:N0}");

    /// <summary>Selects rows <paramref name="first"/> to <paramref name="last"/> by click and Shift-click, then focuses
    /// the list.</summary>
    /// <param name="page">The page.</param>
    /// <param name="first">The first row.</param>
    /// <param name="last">The last row.</param>
    /// <returns>A task.</returns>
    private static async Task _SelectAsync(IPage page, long first, long last)
    {
        await ListJourneys.Row(page, first).ClickAsync();
        await ListJourneys.Row(page, last).ClickAsync(new() { Modifiers = [KeyboardModifier.Shift] });
        await ListJourneys.SettledAsync(page);
        await ListJourneys.FocusAsync(page);
    }

    /// <summary>Reads the clipboard of the page; line endings become a line feed (the Windows clipboard stores CR
    /// LF).</summary>
    /// <param name="page">The page.</param>
    /// <returns>The text.</returns>
    private static async Task<string> _ClipboardAsync(IPage page) =>
        (await page.EvaluateAsync<string>("() => navigator.clipboard.readText()")).ReplaceLineEndings("\n");
}
