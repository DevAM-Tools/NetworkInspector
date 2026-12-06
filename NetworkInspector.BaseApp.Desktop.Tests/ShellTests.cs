// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop.Tests;

/// <summary>The desktop shell's windows on the headless platform: layout, navigation guard, further windows, close
/// hold, the end of
/// the run. No native window, no WebView process.</summary>
[NotInParallel("avalonia-headless")] // One headless UI thread for the process: one shell run at a time.
public sealed class ShellTests
{
    /// <summary>An own page of the start address.</summary>
    private static readonly Uri _OwnPage = new("http://127.0.0.1:5100/detached/1?host=desktop");

    [Test, Property("Card", "TEST-APP-DESKTOP-MAXIMIZED")]
    public async Task MainWindowIsMaximizedOnItsStartAddress()
    {
        await using HeadlessRun run = await HeadlessRun.StartAsync();

        (WindowState state, string? title) = await HeadlessDesktopPlatform.OnUiAsync(() => (run.Main.Window!
            .WindowState, run.Main.Window.Title));
        Uri first = await HeadlessDesktopPlatform.OnUiAsync(() => run.Main.Navigated[0]);

        await Assert.That(state).IsEqualTo(WindowState.Maximized);
        await Assert.That(title).IsEqualTo("Test Application");
        await Assert.That(first).IsEqualTo(HeadlessRun.StartAddress);
    }

    [Test, Property("Card", "TEST-APP-DESKTOP-MAXIMIZED")]
    public async Task FurtherWindowIsNormalAt480By640()
    {
        await using HeadlessRun run = await HeadlessRun.StartAsync();

        run.Shell.OpenWindow(_OwnPage, "Test Application - widget 1", static () => { });
        FakeShellWebView further = await run.Platform.NextWebViewAsync();
        (WindowState state, double width, double height) = await HeadlessDesktopPlatform.OnUiAsync(
            () => (further.Window!.WindowState, further.Window.Width, further.Window.Height));

        await Assert.That(state).IsEqualTo(WindowState.Normal);
        await Assert.That(width).IsEqualTo(480);
        await Assert.That(height).IsEqualTo(640);
    }

    [Test, Property("Card", "TEST-APP-DESKTOP-MAXIMIZED")]
    public async Task SecondRunStartsMaximizedAgain()
    {
        await using (HeadlessRun first = await HeadlessRun.StartAsync())
        {
            await HeadlessDesktopPlatform.OnUiAsync(() =>
            {
                first.Main.Window!.WindowState = WindowState.Normal;
                return true;
            });
        }

        await using HeadlessRun second = await HeadlessRun.StartAsync();

        await Assert.That(await HeadlessDesktopPlatform.OnUiAsync(() => second.Main.Window!.WindowState)).IsEqualTo(
            WindowState.Maximized);
    }

    [Test, Property("Card", "TEST-APP-DESKTOP")]
    public async Task OwnNavigationProceedsForeignLeavesForTheOpener()
    {
        await using HeadlessRun run = await HeadlessRun.StartAsync();

        bool ownCancelled = await HeadlessDesktopPlatform.OnUiAsync(() => run.Main.RaiseNavigation(new Uri("http://127.0.0.1:5100/settings")));
        bool blankCancelled = await HeadlessDesktopPlatform.OnUiAsync(() => run.Main.RaiseNavigation(new Uri("about:blank")));
        bool foreignCancelled = await HeadlessDesktopPlatform.OnUiAsync(() => run.Main.RaiseNavigation(new Uri("https://example.org/")));

        await Assert.That(ownCancelled).IsFalse();
        await Assert.That(blankCancelled).IsFalse();
        await Assert.That(foreignCancelled).IsTrue();
        await Assert.That(run.Opener.Opened.Select(static address => address.AbsoluteUri)).IsEquivalentTo(["https://example.org/"]);
    }

    [Test, Property("Card", "TEST-APP-DESKTOP")]
    public async Task FileAndScriptAddressesAreDroppedWithOneLineEach()
    {
        await using HeadlessRun run = await HeadlessRun.StartAsync();

        bool file = await HeadlessDesktopPlatform.OnUiAsync(() => run.Main.RaiseNavigation(new Uri("file:///C:/Windows/notepad.exe")));
        bool script = await HeadlessDesktopPlatform.OnUiAsync(() => run.Main.RaiseNavigation(new Uri("javascript:alert(1)")));
        int refused = run.Logger.Lines.Count(static line => line.Contains("was not opened", StringComparison.Ordinal));

        await Assert.That(file).IsTrue();
        await Assert.That(script).IsTrue();
        await Assert.That(run.Opener.Opened).IsEmpty();
        await Assert.That(refused).IsEqualTo(2).Because(string.Join(" | ", run.Logger.Lines));
    }

    [Test, Property("Card", "TEST-APP-DESKTOP")]
    public async Task NewWindowForOwnPageOpensFurtherWindowForeignLeaves()
    {
        await using HeadlessRun run = await HeadlessRun.StartAsync();

        await HeadlessDesktopPlatform.OnUiAsync(() =>
        {
            run.Main.RaiseNewWindow(_OwnPage);
            run.Main.RaiseNewWindow(new Uri("https://example.org/docs"));
            run.Main.RaiseNewWindow(null);
            return true;
        });
        FakeShellWebView further = await run.Platform.NextWebViewAsync();
        Uri shown = await HeadlessDesktopPlatform.OnUiAsync(() => further.Navigated[0]);

        await Assert.That(shown).IsEqualTo(_OwnPage);
        await Assert.That(run.Opener.Opened.Select(static address => address.AbsoluteUri)).IsEquivalentTo(["https://example.org/docs"]);
    }

    [Test]
    public async Task EndedContentProcessLoadsThePageAgain()
    {
        await using HeadlessRun run = await HeadlessRun.StartAsync();

        int loads = await HeadlessDesktopPlatform.OnUiAsync(() =>
        {
            run.Main.RaiseProcessEnded("crashed");
            return run.Main.Navigated.Count;
        });

        await Assert.That(loads).IsEqualTo(2);
        await Assert.That(run.Logger.Lines.Any(static line => line.Contains("crashed", StringComparison.Ordinal))).IsTrue();
    }

    [Test, Property("Card", "TEST-APP-CLOSE")]
    public async Task ClosingTheMainWindowAsksOnceAndKeepsIt()
    {
        await using HeadlessRun run = await HeadlessRun.StartAsync();

        bool open = await HeadlessDesktopPlatform.OnUiAsync(() =>
        {
            run.Main.Window!.Close();
            run.Main.Window.Close();
            return run.Main.Window.IsVisible;
        });
        await _WaitAsync(() => run.Questions >= 1);
        run.Answer(false);

        await Assert.That(open).IsTrue();
        await Assert.That(run.Questions).IsEqualTo(1);
        await Assert.That(run.Run.IsCompleted).IsFalse();
    }

    [Test, Property("Card", "TEST-APP-CLOSE-KEEPS")]
    public async Task ClosingAFurtherWindowReportsItOnceAndAsksNothing()
    {
        await using HeadlessRun run = await HeadlessRun.StartAsync();
        int reported = 0;
        run.Shell.OpenWindow(_OwnPage, "Test Application - widget 1", () => Interlocked.Increment(ref reported));
        FakeShellWebView further = await run.Platform.NextWebViewAsync();

        _ = await HeadlessDesktopPlatform.OnUiAsync(() =>
        {
            further.Window!.Close();
            return true;
        });
        await _WaitAsync(() => Volatile.Read(ref reported) >= 1);

        await Assert.That(Volatile.Read(ref reported)).IsEqualTo(1);
        await Assert.That(run.Questions).IsEqualTo(0);
        await Assert.That(run.Run.IsCompleted).IsFalse();
    }

    [Test, Property("Card", "TEST-APP-CLOSE")]
    public async Task StopEndsTheRunWithZeroAndOpensNoMoreWindows()
    {
        HeadlessRun run = await HeadlessRun.StartAsync();

        int code = await run.StopAsync();
        run.Shell.OpenWindow(_OwnPage, "late", static () => { });

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(run.Shell.Stopping).IsTrue();
        await run.DisposeAsync();
    }

    [Test]
    public async Task ForeignAddressForAFurtherWindowThrows()
    {
        await using HeadlessRun run = await HeadlessRun.StartAsync();

        await Assert.That(() => run.Shell.OpenWindow(new Uri("https://example.org/"), "x", static () => { })).Throws<ArgumentException>();
    }

    /// <summary>Waits until a condition holds that another thread makes true; bounded, 10 s.</summary>
    /// <param name="condition">The condition.</param>
    /// <returns>A task.</returns>
    /// <remarks>Polls: the shell runs the close question and the close callback on the pool and offers no event to
    /// await.</remarks>
    private static async Task _WaitAsync(Func<bool> condition)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > end)
            {
                throw new TimeoutException("The condition did not hold within 10 s.");
            }

            await Task.Delay(10);
        }
    }
}
