// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>The window counter: the number of open windows, and the end of the stop that waits for exactly the windows
/// that were
/// connected when it began.</summary>
public sealed class WindowCounterTests
{
    [Test]
    public async Task WithoutAConnectedWindowTheEndIsCompleteAtOnce()
    {
        WindowCounter windows = new();
        windows.Opened();
        windows.ConnectionUp("a");
        windows.ConnectionDown("a");

        Task ended = windows.EndConnectedAsync();

        await Assert.That(ended.IsCompletedSuccessfully).IsTrue();
        await Assert.That(windows.Count).IsEqualTo(1);
    }

    [Test]
    public async Task TheEndWaitsForEachWindowConnectedAtTheStopUntilItCloses()
    {
        WindowCounter windows = new();
        foreach (string circuit in (string[])["a", "b"])
        {
            windows.Opened();
            windows.ConnectionUp(circuit);
        }

        // The stop aborts the connections first; the windows close after that.
        Task ended = windows.EndConnectedAsync();
        windows.ConnectionDown("a");
        windows.ConnectionDown("b");
        windows.Closed("a");
        bool afterFirst = ended.IsCompleted;
        windows.Closed("b");

        await Assert.That(afterFirst).IsFalse();
        await ended.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.That(windows.Count).IsEqualTo(0);
    }

    [Test]
    public async Task AWindowDisconnectedBeforeTheStopIsNotWaitedFor()
    {
        WindowCounter windows = new();
        foreach (string circuit in (string[])["kept", "live"])
        {
            windows.Opened();
            windows.ConnectionUp(circuit);
        }

        windows.ConnectionDown("kept");
        Task ended = windows.EndConnectedAsync();
        windows.Closed("live");

        await ended.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.That(windows.Count).IsEqualTo(1);
    }

    [Test]
    public async Task AReconnectedWindowIsWaitedForAndAnUnknownCloseChangesNothing()
    {
        WindowCounter windows = new();
        windows.Opened();
        windows.ConnectionUp("a");
        windows.ConnectionDown("a");
        windows.ConnectionUp("a");

        Task ended = windows.EndConnectedAsync();
        windows.Closed("other");
        bool afterUnknown = ended.IsCompleted;
        windows.Closed("a");

        await Assert.That(afterUnknown).IsFalse();
        await ended.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task ASecondEndReturnsTheFirstOne()
    {
        WindowCounter windows = new();
        windows.Opened();
        windows.ConnectionUp("a");

        Task first = windows.EndConnectedAsync();
        windows.ConnectionUp("b");
        Task second = windows.EndConnectedAsync();
        windows.Closed("a");

        await Assert.That(ReferenceEquals(first, second)).IsTrue();
        await first.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task ANullCircuitIsRefused()
    {
        WindowCounter windows = new();

        await Assert.That(() => windows.ConnectionUp(null!))
            .Throws<ArgumentNullException>(); // Null on purpose: the guard is the subject.
        await Assert.That(() => windows.ConnectionDown(null!))
            .Throws<ArgumentNullException>(); // Null on purpose: the guard is the subject.
        await Assert.That(() => windows.Closed(null!))
            .Throws<ArgumentNullException>(); // Null on purpose: the guard is the subject.
        await Assert.That(windows.Count).IsEqualTo(0);
    }

    [Test]
    public async Task WindowsClosingOnManyThreadsCompleteTheEndOnce()
    {
        // The circuits of many windows close on their own threads while the stop waits: the end completes once, after
        // the last.
        const int Circuits = 400;
        WindowCounter windows = new();
        string[] ids = [.. Enumerable.Range(0, Circuits).Select(static index => index.ToString(CultureInfo
            .InvariantCulture))];
        foreach (string id in ids)
        {
            windows.Opened();
            windows.ConnectionUp(id);
        }

        Task ended = windows.EndConnectedAsync();
        using Barrier start = new(4);
        Task[] closers = [.. Enumerable.Range(0, 4).Select(part => Task.Run(() =>
        {
            start.SignalAndWait();
            for (int index = part; index < Circuits; index += 4)
            {
                windows.ConnectionDown(ids[index]);
                windows.Closed(ids[index]);
            }
        }))];
        await Task.WhenAll(closers).WaitAsync(TimeSpan.FromSeconds(5));

        await ended.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.That(windows.Count).IsEqualTo(0);
    }
}
