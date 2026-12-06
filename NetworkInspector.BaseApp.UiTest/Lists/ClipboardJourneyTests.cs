// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>The clipboard is read only from a click on the paste button and only up to <c>ui.clipboardReadSize</c>; no
/// command
/// reads it. The browser's clipboard is the in-page stand-in (<see cref="PageClipboard"/>), so the person's clipboard
/// stays untouched.</summary>
[Category("Slow")] // Slow by design: a browser and in-process samples.
public sealed class ClipboardJourneyTests : JourneyTest
{
    /// <summary>Replaces the browser clipboard before the first page loads.</summary>
    /// <returns>A task.</returns>
    [Before(Test)]
    public Task UseThePageClipboardAsync() => PageClipboard.InstallAsync(Context);

    [Test, Property("Card", "TEST-UI-CLIPBOARD-USER-ONLY")]
    public async Task ATimerCannotReadTheClipboardAndNoCommandReadsIt()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await ListJourneys.OpenAsync(Page, sample);
        await PageClipboard.WriteAsync(Page, "secret text");

        // A click() from a timer is not a user action: refused, nothing reaches the server. The listener must be
        // attached first,
        // or the click does nothing and the refusal never shows.
        await Page.Locator("[data-test=paste][data-paste-ready=true]").WaitForAsync();
        _ = await Page.EvaluateAsync("() => setTimeout(() => document.querySelector('[data-test=paste]').click(), 10)");
        await Assertions.Expect(Page.Locator("[data-test=paste-problem]")).ToHaveTextAsync("The clipboard is read only when you click Paste.");
        string? bytesAfterTimer = await Page.Locator("[data-test=pasted-bytes]").GetAttributeAsync("data-pasted-bytes");

        // An agent finds no command that reads the clipboard.
        string found = await Shells.RunAsync(sample, "commands.search", "{\"text\":\"clipboard\"}");

        // The same read from a click on the paste button returns the text.
        await Page.Locator("[data-test=paste][data-paste-ready=true]").ClickAsync();
        await Assertions.Expect(Page.Locator("[data-test=pasted-bytes]")).ToHaveAttributeAsync("data-pasted-bytes", "11");

        await Assert.That(bytesAfterTimer).IsNull();
        await Assert.That(found).DoesNotContain("readText");
        await Assert.That(Regex.IsMatch(found, "\"name\":\"[^\"]*clipboard[^\"]*\"", RegexOptions.IgnoreCase)).IsFalse().Because(found);
    }

    [Test, Property("Card", "TEST-UI-LIMIT-CLIPBOARD")]
    public async Task OneKibibyteOffAndDefault()
    {
        await Page.SetViewportSizeAsync(1280, 900);
        string? atLimit;
        string? aboveLimitProblem;
        string? aboveLimitBytes;
        await using (UiSample small = await Shells.StartAcceptedAsync("--set", "ui.clipboardReadSize=1KiB"))
        {
            await ListJourneys.OpenAsync(Page, small);
            atLimit = await _PasteAsync(Page, 1024);
            await PageClipboard.WriteAsync(Page, new string('a', 1025));
            await Page.Locator("[data-test=paste][data-paste-ready=true]").ClickAsync();
            await Assertions.Expect(Page.Locator("[data-test=paste-problem]")).ToContainTextAsync("ui.clipboardReadSize");
            aboveLimitProblem = await Page.Locator("[data-test=paste-problem]").TextContentAsync();
            aboveLimitBytes = await Page.Locator("[data-test=pasted-bytes]").GetAttributeAsync("data-pasted-bytes");
        }

        string? off;
        await using (UiSample unbounded = await Shells.StartAcceptedAsync("--set", "ui.clipboardReadSize=off"))
        {
            await ListJourneys.OpenAsync(Page, unbounded);
            off = await _PasteAsync(Page, 2 * 1024 * 1024);
        }

        string? atDefault;
        string? aboveDefault;
        await using (UiSample standard = await Shells.StartAcceptedAsync())
        {
            await ListJourneys.OpenAsync(Page, standard);
            atDefault = await _PasteAsync(Page, 1024 * 1024);
            await PageClipboard.WriteAsync(Page, new string('a', (1024 * 1024) + 1));
            await Page.Locator("[data-test=paste][data-paste-ready=true]").ClickAsync();
            await Assertions.Expect(Page.Locator("[data-test=paste-problem]")).ToContainTextAsync("ui.clipboardReadSize");
            aboveDefault = await Page.Locator("[data-test=pasted-bytes]").GetAttributeAsync("data-pasted-bytes");
        }

        await Assert.That(atLimit).IsEqualTo("1024");
        await Assert.That(aboveLimitProblem).Contains("Pasting 1,025 bytes");
        await Assert.That(aboveLimitProblem).Contains("1 KiB");
        await Assert.That(aboveLimitBytes).IsEqualTo("1024");
        await Assert.That(off).IsEqualTo("2097152");
        await Assert.That(atDefault).IsEqualTo("1048576");
        await Assert.That(aboveDefault).IsEqualTo("1048576");
    }

    /// <summary>
    /// A second click while the first click's clipboard read still runs is ignored: one read, and the first paste
    /// arrives whole.
    /// A second in-page stand-in (it replaces the frozen one of <see cref="PageClipboard"/>) holds its read open until
    /// the test
    /// releases it. Catches a button that claims itself only after the read
    /// (two reads overwrite each other's bytes, and the length check then refuses the first paste).
    /// </summary>
    [Test]
    public async Task AClickDuringARunningReadIsIgnored()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await ListJourneys.OpenAsync(Page, sample);
        _ = await Page.EvaluateAsync("""
            () => {
              window.__reads = 0;
              window.__release = null;
              const held = Object.freeze({
                writeText: async () => {},
                readText: () => {
                  window.__reads++;
                  return new Promise((done) => { window.__release = done; });
                },
              });
              Object.defineProperty(Navigator.prototype, 'clipboard', { get: () => held, configurable: true });
            }
            """);

        await Page.Locator("[data-test=paste][data-paste-ready=true]").ClickAsync();
        _ = await Page.WaitForFunctionAsync("() => window.__release !== null");
        await Page.Locator("[data-test=paste][data-paste-ready=true]").ClickAsync();
        int reads = await Page.EvaluateAsync<int>("() => window.__reads");
        _ = await Page.EvaluateAsync("() => window.__release('abc')");
        await Assertions.Expect(Page.Locator("[data-test=pasted-bytes]")).ToHaveAttributeAsync("data-pasted-bytes", "3");

        await Assert.That(reads).IsEqualTo(1);
        await Assert.That(await Page.Locator("[data-test=paste-problem]").IsVisibleAsync()).IsFalse();
    }

    /// <summary>Puts <paramref name="bytes"/> ASCII bytes on the clipboard, clicks Paste, and reads the pasted byte
    /// count.</summary>
    /// <param name="page">The page.</param>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The count the page shows.</returns>
    private static async Task<string?> _PasteAsync(IPage page, int bytes)
    {
        await PageClipboard.WriteAsync(page, new string('a', bytes));
        await page.Locator("[data-test=paste][data-paste-ready=true]").ClickAsync();
        await Assertions.Expect(page.Locator("[data-test=pasted-bytes]"))
            .ToHaveAttributeAsync("data-pasted-bytes", bytes.ToString(CultureInfo.InvariantCulture), new() { Timeout = 15_000 });
        return await page.Locator("[data-test=pasted-bytes]").GetAttributeAsync("data-pasted-bytes");
    }
}
