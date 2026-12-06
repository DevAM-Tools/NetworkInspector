// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The open and the maximized state of the details panels in one window: per page, ordinal, repeat-safe,
/// guarded, and silent
/// for the window's change event; the maximized state outlives a close.</summary>
public sealed class ShellSessionDetailsTests
{
    [Test]
    public async Task APageNeverOpenedIsClosed()
    {
        ShellSession session = new();

        await Assert.That(session.IsDetailsOpen("messages")).IsFalse();
    }

    [Test]
    public async Task OpenIsKeptPerPage()
    {
        ShellSession session = new();

        session.SetDetailsOpen("messages", true);

        await Assert.That(session.IsDetailsOpen("messages")).IsTrue();
        await Assert.That(session.IsDetailsOpen("jobs")).IsFalse();
        await Assert.That(session.IsDetailsOpen("Messages")).IsFalse();
    }

    [Test]
    public async Task CloseAfterTwoOpensClosesAndCloseOfAClosedPageStaysClosed()
    {
        ShellSession session = new();
        session.SetDetailsOpen("messages", true);
        session.SetDetailsOpen("messages", true);
        session.SetDetailsOpen("jobs", true);

        session.SetDetailsOpen("messages", false);
        session.SetDetailsOpen("plugins", false);

        await Assert.That(session.IsDetailsOpen("messages")).IsFalse();
        await Assert.That(session.IsDetailsOpen("plugins")).IsFalse();
        await Assert.That(session.IsDetailsOpen("jobs")).IsTrue();
    }

    [Test]
    public async Task RecordingRaisesNoChangeEvent()
    {
        ShellSession session = new();
        int changes = 0;
        session.Changed += () => changes++;

        session.SetDetailsOpen("messages", true);
        session.SetDetailsOpen("messages", false);

        await Assert.That(changes).IsEqualTo(0);
    }

    [Test]
    public async Task NullPageIsRefused()
    {
        ShellSession session = new();

        await Assert.That(() => session.IsDetailsOpen(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => session.SetDetailsOpen(null!, true)).Throws<ArgumentNullException>();
        await Assert.That(() => session.IsDetailsMaximized(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => session.SetDetailsMaximized(null!, true)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task APageNeverMaximizedIsNotMaximized()
    {
        ShellSession session = new();

        await Assert.That(session.IsDetailsMaximized("messages")).IsFalse();
    }

    [Test]
    public async Task MaximizedIsKeptPerPageOrdinalAndApartFromTheOpenState()
    {
        ShellSession session = new();

        session.SetDetailsMaximized("messages", true);

        await Assert.That(session.IsDetailsMaximized("messages")).IsTrue();
        await Assert.That(session.IsDetailsMaximized("jobs")).IsFalse();
        await Assert.That(session.IsDetailsMaximized("Messages")).IsFalse();
        await Assert.That(session.IsDetailsOpen("messages")).IsFalse();
    }

    [Test]
    public async Task MaximizedOutlivesACloseAndRestoreAfterTwoMaximizesRestores()
    {
        ShellSession session = new();
        session.SetDetailsOpen("messages", true);
        session.SetDetailsMaximized("messages", true);
        session.SetDetailsMaximized("messages", true);
        session.SetDetailsMaximized("jobs", true);

        session.SetDetailsOpen("messages", false);
        bool afterClose = session.IsDetailsMaximized("messages");
        session.SetDetailsMaximized("messages", false);
        session.SetDetailsMaximized("plugins", false);

        await Assert.That(afterClose).IsTrue();
        await Assert.That(session.IsDetailsMaximized("messages")).IsFalse();
        await Assert.That(session.IsDetailsMaximized("plugins")).IsFalse();
        await Assert.That(session.IsDetailsMaximized("jobs")).IsTrue();
    }

    [Test]
    public async Task RecordingTheMaximizedStateRaisesNoChangeEvent()
    {
        ShellSession session = new();
        int changes = 0;
        session.Changed += () => changes++;

        session.SetDetailsMaximized("messages", true);
        session.SetDetailsMaximized("messages", false);

        await Assert.That(changes).IsEqualTo(0);
    }
}
