// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>The stop of a run: the first signal, the waiting line a second later, a signal while stopping, a third
/// signal, a request,
/// the caller's cancel, the step a forced end names, the in-process forced end, and the run's result.</summary>
/// <remarks>Host effect: contained. No stop here owns the process, so no console handler is registered and no forced
/// end ends the
/// test process; the forced end is recorded through its seam. The waiting line's second passes only when a test moves
/// its
/// <see cref="ManualTimers"/>.</remarks>
public sealed class AppStopTests
{
    #region Helpers

    /// <summary>The first line of a stop named Tool.</summary>
    private const string _FirstLine = "Tool is stopping.";

    /// <summary>The waiting line of a stop named Tool before the shutdown named a step.</summary>
    private const string _WaitingLine = "Tool is still stopping. Press Ctrl+C again to end it at once.";

    /// <summary>Seams of a run in process with <paramref name="error"/> as standard error.</summary>
    /// <param name="error">Standard error.</param>
    /// <param name="time">The clock and timers; the system clock when null.</param>
    /// <returns>The seams.</returns>
    private static HostSeams _Seams(TextWriter error, TimeProvider? time = null) => new(TextWriter.Null, error,
        TextReader.Null, new NoBrowser(),
        time ?? TimeProvider.System, OwnsProcess: false, PortOverride: 0, IPAddress.Loopback, Started: null);

    /// <summary>The non-empty lines of a writer.</summary>
    /// <param name="writer">The writer.</param>
    /// <returns>The lines.</returns>
    private static string[] _Lines(StringWriter writer) =>
        [.. writer.ToString().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];

    #endregion

    #region Signals

    [Test]
    public async Task ThirdSignalDoesNothingMore()
    {
        StringWriter error = new();
        using AppStop stop = AppStop.Create(_Seams(error), "Tool", CancellationToken.None);
        List<int> codes = [];
        stop.ForcedEnd = codes.Add;

        stop.Signal();
        stop.Signal();
        stop.Signal();

        await Assert.That(codes).IsEquivalentTo([ExitCodes.Interrupted], CollectionOrdering.Matching);
        await Assert.That(_Lines(error)).IsEquivalentTo([_FirstLine, "Tool ended at once while starting."],
            CollectionOrdering.Matching);
        await Assert.That(stop.Token.IsCancellationRequested).IsTrue();
    }

    [Test]
    public async Task WaitingLineComesOneSecondAfterTheFirstSignalAndOnlyOnce()
    {
        StringWriter error = new();
        ManualTimers time = new();
        using AppStop stop = AppStop.Create(_Seams(error, time), "Tool", CancellationToken.None);

        stop.Signal();
        string[] atOnce = _Lines(error);
        time.Advance(TimeSpan.FromMilliseconds(999));
        string[] justBefore = _Lines(error);
        time.Advance(TimeSpan.FromMilliseconds(1));
        string[] atOneSecond = _Lines(error);
        time.Advance(TimeSpan.FromSeconds(10));

        await Assert.That(atOnce).IsEquivalentTo([_FirstLine], CollectionOrdering.Matching);
        await Assert.That(justBefore).IsEquivalentTo([_FirstLine], CollectionOrdering.Matching);
        await Assert.That(atOneSecond).IsEquivalentTo([_FirstLine, _WaitingLine], CollectionOrdering.Matching);
        await Assert.That(_Lines(error)).IsEquivalentTo([_FirstLine, _WaitingLine], CollectionOrdering.Matching);
        await Assert.That(time.Armed).IsEqualTo(0);
    }

    [Test]
    public async Task SecondSignalBeforeTheSecondDisarmsTheWaitingLine()
    {
        StringWriter error = new();
        ManualTimers time = new();
        using AppStop stop = AppStop.Create(_Seams(error, time), "Tool", CancellationToken.None);
        List<int> codes = [];
        stop.ForcedEnd = codes.Add;

        stop.Signal();
        stop.Signal();
        int armedAfterForcedEnd = time.Armed;
        time.Advance(TimeSpan.FromSeconds(1));

        await Assert.That(armedAfterForcedEnd).IsEqualTo(0);
        await Assert.That(codes).IsEquivalentTo([ExitCodes.Interrupted], CollectionOrdering.Matching);
        await Assert.That(_Lines(error)).IsEquivalentTo([_FirstLine, "Tool ended at once while starting."], CollectionOrdering.Matching);
    }

    [Test]
    public async Task StopReleasedBeforeTheSecondWritesNoWaitingLine()
    {
        StringWriter error = new();
        ManualTimers time = new();
        AppStop stop = AppStop.Create(_Seams(error, time), "Tool", CancellationToken.None);

        stop.Signal();
        stop.Dispose();
        int armedAfterRelease = time.Armed;
        time.Advance(TimeSpan.FromSeconds(1));

        await Assert.That(armedAfterRelease).IsEqualTo(0);
        await Assert.That(_Lines(error)).IsEquivalentTo([_FirstLine], CollectionOrdering.Matching);
    }

    [Test]
    public async Task RequestArmsNoWaitingLine()
    {
        StringWriter error = new();
        ManualTimers time = new();
        using AppStop stop = AppStop.Create(_Seams(error, time), "Tool", CancellationToken.None);

        stop.Request();
        int armed = time.Armed;
        time.Advance(TimeSpan.FromSeconds(1));

        await Assert.That(armed).IsEqualTo(0);
        await Assert.That(error.ToString()).IsEmpty();
    }

    [Test]
    public async Task SignalAfterARequestEndsAtOnce()
    {
        StringWriter error = new();
        using AppStop stop = AppStop.Create(_Seams(error), "Tool", CancellationToken.None);
        List<int> codes = [];
        stop.ForcedEnd = codes.Add;

        stop.Request();
        stop.Signal();

        await Assert.That(codes).IsEquivalentTo([ExitCodes.Interrupted], CollectionOrdering.Matching);
        await Assert.That(_Lines(error)).IsEquivalentTo(["Tool ended at once while starting."], CollectionOrdering.Matching);
    }

    [Test]
    public async Task SignalAfterTheCallersCancelEndsAtOnce()
    {
        StringWriter error = new();
        using CancellationTokenSource caller = new();
        using AppStop stop = AppStop.Create(_Seams(error), "Tool", caller.Token);
        List<int> codes = [];
        stop.ForcedEnd = codes.Add;

        await caller.CancelAsync();
        stop.Signal();

        await Assert.That(stop.WaitAsync().IsCompleted).IsTrue();
        await Assert.That(codes).IsEquivalentTo([ExitCodes.Interrupted], CollectionOrdering.Matching);
    }

    [Test]
    public async Task RequestStopsWithoutALineAndNeverEndsAtOnce()
    {
        StringWriter error = new();
        using AppStop stop = AppStop.Create(_Seams(error), "Tool", CancellationToken.None);
        List<int> codes = [];
        stop.ForcedEnd = codes.Add;

        stop.Request();
        stop.Request();

        await Assert.That(stop.WaitAsync().IsCompleted).IsTrue();
        await Assert.That(codes).IsEmpty();
        await Assert.That(error.ToString()).IsEmpty();
    }

    [Test]
    public async Task ClosedStandardErrorDoesNotStopTheSignals()
    {
        StringWriter error = new();
        error.Dispose();
        using AppStop stop = AppStop.Create(_Seams(error), "Tool", CancellationToken.None);
        List<int> codes = [];
        stop.ForcedEnd = codes.Add;

        stop.Signal();
        stop.Signal();

        await Assert.That(stop.Token.IsCancellationRequested).IsTrue();
        await Assert.That(codes).IsEquivalentTo([ExitCodes.Interrupted], CollectionOrdering.Matching);
    }

    [Test]
    public async Task CreateRefusesNull()
    {
        await Assert.That(() => AppStop.Create(null!, "Tool", CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => AppStop.Create(_Seams(TextWriter.Null), null!, CancellationToken.None))
            .Throws<ArgumentNullException>();
    }

    #endregion

    #region Forced end and the run's result

    [Test]
    public async Task ForcedEndInProcessCompletesTheForcedResultWithOneHundredThirty()
    {
        using AppStop stop = AppStop.Create(_Seams(TextWriter.Null), "Tool", CancellationToken.None);
        bool before = stop.Forced.IsCompleted;

        stop.Signal();
        stop.Signal();

        await Assert.That(before).IsFalse();
        await Assert.That(await stop.Forced.WaitAsync(TimeSpan.FromSeconds(5))).IsEqualTo(130);
    }

    [Test]
    public async Task UntilEndAnswersTheRunsCodeWhenItEndsFirst()
    {
        using AppStop stop = AppStop.Create(_Seams(TextWriter.Null), "Tool", CancellationToken.None);
        TaskCompletionSource<int> run = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<int> code = stop.UntilEndAsync(run.Task);

        run.SetResult(ExitCodes.Failed);

        await Assert.That(await code.WaitAsync(TimeSpan.FromSeconds(5))).IsEqualTo(ExitCodes.Failed);
    }

    [Test]
    public async Task UntilEndAnswersOneHundredThirtyWhileTheRunStillShutsDown()
    {
        using AppStop stop = AppStop.Create(_Seams(TextWriter.Null), "Tool", CancellationToken.None);
        TaskCompletionSource<int> run = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<int> code = stop.UntilEndAsync(run.Task);

        stop.Signal();
        stop.Signal();
        int answered = await code.WaitAsync(TimeSpan.FromSeconds(5));
        bool runEnded = run.Task.IsCompleted;
        run.SetException(new InvalidOperationException("a fault after the forced end is observed, never raised"));

        await Assert.That(answered).IsEqualTo(ExitCodes.Interrupted);
        await Assert.That(runEnded).IsFalse();
        await Assert.That(() => stop.UntilEndAsync(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task RunEndedCompletesWhenTheRunReleasesTheStop()
    {
        AppStop stop = AppStop.Create(_Seams(TextWriter.Null), "Tool", CancellationToken.None);
        bool before = stop.RunEnded.IsCompleted;

        stop.Dispose();

        await Assert.That(before).IsFalse();
        await Assert.That(stop.RunEnded.IsCompleted).IsTrue();
    }

    #endregion

    #region Attached composition

    [Test]
    [Category("Slow")] // Slow by design: a whole application in process.
    public async Task AttachedStopWritesTheFirstLineToTheMessagesAndTheForcedLineToTheLog()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        StringWriter error = new();
        ManualTimers time = new();
        using AppStop stop = AppStop.Create(_Seams(error, time), "Tool", CancellationToken.None);
        List<int> codes = [];
        stop.ForcedEnd = codes.Add;
        stop.Attach(sample.Composition);

        // The sample itself keeps running: this stop is not the sample's; its shutdown has no step yet, so the waiting line names none.
        stop.Signal();
        time.Advance(TimeSpan.FromSeconds(1));
        stop.Signal();
        IReadOnlyList<string> log = await sample.FlushedLogLinesAsync();
        MessageEntry[] infos = [.. MessageReads.ReadAll(sample.Composition.Messages).Where(static entry => entry.Source
            == "app")];

        await Assert.That(_Lines(error)).IsEquivalentTo([_FirstLine, _WaitingLine,
            "Tool ended at once while beginning the shutdown."], CollectionOrdering.Matching);
        await Assert.That(infos.Select(static entry => entry.Type + " " + entry.Text))
            .Contains("Info " + _FirstLine).And.Contains("Info " + _WaitingLine);
        await Assert.That(log.Any(static line => line.Contains(" Warning app: Tool ended at once while beginning the shutdown.", StringComparison.Ordinal)))
            .IsTrue().Because(string.Join('\n', log));
        await Assert.That(codes).IsEquivalentTo([ExitCodes.Interrupted], CollectionOrdering.Matching);
    }

    #endregion
}
