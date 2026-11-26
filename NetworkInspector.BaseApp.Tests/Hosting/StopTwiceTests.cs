// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>The first stop signal ends the sample in order and says that it is stopping; when the shutdown still waits a second later,
/// one more line names the step and says that a second signal ends it at once; a second signal during the shutdown ends it within one
/// second with exit code 130 and a line naming the step it interrupted; files the shutdown was writing stay whole, and the next start
/// reads them without a Warning.</summary>
/// <remarks>Host effect: contained. Every run is the sample in this process; the signals go through the stop seam of the host
/// (<see cref="AppStop.Signal"/>), never as a console event, and the forced end completes the run's result instead of ending the
/// test process. The signal tests run on <see cref="ManualTimers"/>, so the one second of the waiting line passes only when the test
/// moves the clock, never by a slow shutdown on a loaded machine.</remarks>
[Category("Slow")] // Slow by design: whole applications in process.
public sealed class StopTwiceTests
{
    #region Texts

    /// <summary>The line of the first signal.</summary>
    private const string _FirstLine = "Sample Application is stopping.";

    /// <summary>The delay of the waiting line.</summary>
    private static readonly TimeSpan _WaitingDelay = TimeSpan.FromSeconds(1);

    /// <summary>The start of the line of a forced end.</summary>
    private const string _ForcedStart = "Sample Application ended at once while ";

    #endregion

    #region Signals

    [Test, Property("Card", "TEST-APP-STOP-TWICE")]
    public async Task SecondSignalEndsAtOnceWithCodeOneHundredThirtyAndNamesTheJob()
    {
        ManualTimers time = new();
        await using InProcessSample sample = await InProcessSample.StartAsync(time: time);
        using ManualResetEventSlim release = new(false);

        // A job that ignores its cancellation: the orderly shutdown would wait jobs.stopWait (30 s) for it.
        bool started = sample.Composition.Jobs.TryStartBlocking(new JobRequest("Stubborn", "Ignores its cancellation.", "test", "Test Owner"),
            _ => release.Wait(TimeSpan.FromSeconds(60)), out JobHandle? job, out _);
        int code;
        TimeSpan took;
        bool endedAfterFirst;
        try
        {
            sample.App.Stop.Signal();
            await _WaitForStepAsync(sample.Composition, "waiting for jobs");
            endedAfterFirst = sample.Run.IsCompleted;

            // One second later the shutdown still waits for the job: the waiting line names it.
            time.Advance(_WaitingDelay);

            Stopwatch watch = Stopwatch.StartNew();
            sample.App.Stop.Signal();
            code = await sample.Run.WaitAsync(TimeSpan.FromSeconds(10));
            took = watch.Elapsed;
        }
        finally
        {
            // The threads of the shutdown end once the job does; the folder is deleted after them.
            release.Set();
            await sample.App.Stop.RunEnded.WaitAsync(TimeSpan.FromSeconds(60));
        }

        string[] lines = _Lines(sample.Error);
        IReadOnlyList<string> log = InProcessSample.LogLines(Path.Combine(sample.SettingsPath, "logs"));
        long id = job!.Id.Value; // Non-null: started is asserted below.
        string waiting = Invariant($"Sample Application is still stopping while waiting for jobs: Stubborn (job {id}). Press Ctrl+C again to end it at once.");
        string forced = Invariant($"{_ForcedStart}waiting for jobs: Stubborn (job {id}).");

        await Assert.That(started).IsTrue();
        await Assert.That(endedAfterFirst).IsFalse();
        await Assert.That(code).IsEqualTo(ExitCodes.Interrupted);
        await Assert.That(code).IsEqualTo(130);
        await Assert.That(took).IsLessThan(TimeSpan.FromSeconds(1));
        await Assert.That(lines).IsEquivalentTo([_FirstLine, waiting, forced], CollectionOrdering.Matching);
        await Assert.That(log.Any(line => line.EndsWith(forced, StringComparison.Ordinal))).IsTrue().Because(string.Join('\n', log));
        await Assert.That(log.Any(static line => line.Contains(" Info ", StringComparison.Ordinal) && line.EndsWith(_FirstLine, StringComparison.Ordinal)))
            .IsTrue();
        await Assert.That(log.Any(line => line.Contains(" Info ", StringComparison.Ordinal) && line.EndsWith(waiting, StringComparison.Ordinal)))
            .IsTrue().Because(string.Join('\n', log));
    }

    [Test, Property("Card", "TEST-APP-STOP-TWICE")]
    public async Task OneSignalEndsInOrderWithCodeZeroAndTheFirstLineOnly()
    {
        ManualTimers time = new();
        await using InProcessSample sample = await InProcessSample.StartAsync(time: time);

        sample.App.Stop.Signal();
        int code = await sample.Run.WaitAsync(TimeSpan.FromSeconds(30));

        // The second after the end passes: a stop that already ended has nothing to wait for and says so with no line.
        time.Advance(_WaitingDelay);

        await Assert.That(code).IsEqualTo(ExitCodes.Done);
        await Assert.That(_Lines(sample.Error)).IsEquivalentTo([_FirstLine], CollectionOrdering.Matching);
    }

    [Test, Property("Card", "TEST-APP-STOP-TWICE")]
    public async Task SignalWhilePluginsStartEndsInOrderWithCodeZero()
    {
        HeldStartPlugin.Reset();
        await using InProcessSample sample = await InProcessSample.StartAsync(static builder => builder.Core.PluginKinds.AddBuiltIn<HeldStartPlugin>(),
            new ManualTimers());

        // The licenses are accepted, so the plugins load and start; the held plugin's start runs until its token is cancelled.
        CommandResult<LicenseAcceptResult> accepted = await sample.Composition.Licenses.AcceptAsync(sample.Composition.Licenses.Hash, CommandOrigin.Ui);
        await HeldStartPlugin.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
        bool settled = sample.Composition.Plugins.AllSettled;
        sample.App.Stop.Signal();
        int code = await sample.Run.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(accepted.IsOk).IsTrue();
        await Assert.That(settled).IsFalse();
        await Assert.That(code).IsEqualTo(ExitCodes.Done);
        await Assert.That(_Lines(sample.Error)).IsEquivalentTo([_FirstLine], CollectionOrdering.Matching);
    }

    #endregion

    #region Files

    [Test, Property("Card", "TEST-APP-STOP-TWICE-FILES")]
    public async Task ForcedEndDuringTheUiStateSaveLeavesWholeFilesTheNextStartReads()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        string statePath = Path.Combine(sample.SettingsPath, UiStateFile.FileName);
        await sample.AcceptLicensesAsync();
        await sample.WaitJobsEndedAsync();

        // A settings file written before the end: applied and saved.
        await sample.SetSettingAsPersonAsync("commands.logEntries", "2000");

        // A UI state file written before the end: one change, saved a second later by the timer.
        (_, JsonDocument moved) = await sample.PostCommandAsync("dashboard.move", "{\"widget\":1,\"index\":2}");
        moved.Dispose();
        await _WaitForFileAsync(statePath);
        string oldState = await File.ReadAllTextAsync(statePath);

        // The shutdown's save is held after its temporary file is complete and before it replaces the file.
        UiStateFile file = sample.Composition.Parts.Runtime.Ui.File;
        using ManualResetEventSlim entered = new(false);
        using ManualResetEventSlim release = new(false);
        file.BeforeMove = () =>
        {
            entered.Set();
            _ = release.Wait(TimeSpan.FromSeconds(60));
        };
        string copy = TestRunTemp.CreateFolder("ni-stop-files-").FullName;
        int code;
        bool held;
        try
        {
            sample.App.Stop.Signal();
            held = await Task.Run(() => entered.Wait(TimeSpan.FromSeconds(30)));
            sample.App.Stop.Signal();
            code = await sample.Run.WaitAsync(TimeSpan.FromSeconds(10));

            // The folder as a process that ended at this moment leaves it (files a running writer locks are left out, as the
            // operating system releases their locks with the process).
            _CopyFolder(sample.SettingsPath, copy);
        }
        finally
        {
            release.Set();
            await sample.App.Stop.RunEnded.WaitAsync(TimeSpan.FromSeconds(60));
        }

        try
        {
            string copiedState = await File.ReadAllTextAsync(Path.Combine(copy, UiStateFile.FileName));
            bool staleBefore = Directory.EnumerateFiles(copy, UiStateFile.FileName + ".*.tmp").Any();
            (MessageEntry[] problems, long logEntries, bool staleAfter) = await _StartAgainAsync(copy);

            await Assert.That(held).IsTrue();
            await Assert.That(code).IsEqualTo(ExitCodes.Interrupted);
            await Assert.That(_Lines(sample.Error)).Contains(Invariant($"{_ForcedStart}saving the UI state."));
            await Assert.That(copiedState).IsEqualTo(oldState);
            await Assert.That(staleBefore).IsTrue();
            await Assert.That(problems.Select(static entry => entry.Source + ": " + entry.Text)).IsEmpty();
            await Assert.That(logEntries).IsEqualTo(2000);
            await Assert.That(staleAfter).IsFalse();
            await Assert.That(File.Exists(Path.Combine(copy, UiStateFile.DamagedName))).IsFalse();
        }
        finally
        {
            Directory.Delete(copy, recursive: true);
        }
    }

    #endregion

    #region Helpers

    /// <summary>The non-empty lines of a writer.</summary>
    /// <param name="writer">The writer.</param>
    /// <returns>The lines.</returns>
    private static string[] _Lines(StringWriter writer) =>
        [.. writer.ToString().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>Waits (bounded, 10 s) until the shutdown's step starts with <paramref name="prefix"/>.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="prefix">The start of the step.</param>
    /// <returns>A task.</returns>
    /// <exception cref="TimeoutException">The step did not come.</exception>
    private static async Task _WaitForStepAsync(CoreComposition core, string prefix)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(10))
        {
            if (core.Shutdown.Current is { } step && step.StartsWith(prefix, StringComparison.Ordinal))
            {
                return;
            }

            // A short bounded wait for the shutdown's own thread.
            await Task.Delay(10);
        }

        throw new TimeoutException(Invariant($"The shutdown did not reach '{prefix}'; it is at '{core.Shutdown.Current}'."));
    }

    /// <summary>Waits (bounded, 10 s) until a file exists.</summary>
    /// <param name="path">The file.</param>
    /// <returns>A task.</returns>
    /// <exception cref="TimeoutException">The file did not appear.</exception>
    private static async Task _WaitForFileAsync(string path)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(10))
        {
            if (File.Exists(path))
            {
                return;
            }

            // The save timer writes a second after the change.
            await Task.Delay(20);
        }

        throw new TimeoutException(Invariant($"{path} was not written."));
    }

    /// <summary>Copies every file of a folder that can be read now; a file another handle holds exclusively is left out.</summary>
    /// <param name="source">The folder.</param>
    /// <param name="target">The copy.</param>
    private static void _CopyFolder(string source, string target)
    {
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(target, Path.GetRelativePath(source, file));
            _ = Directory.CreateDirectory(Path.GetDirectoryName(to)!); // Non-null: a file below the copy.
            try
            {
                using FileStream from = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using FileStream into = new(to, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                from.CopyTo(into);
            }
            catch (IOException)
            {
                // A lock file held by the running writer: a process that ended no longer holds it.
            }
        }
    }

    /// <summary>Starts the sample again on a folder, reads its Warnings and Errors, <c>commands.logEntries</c>, and whether a stale
    /// temporary UI state file is left, then ends it.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <returns>The Warnings and Errors, the limit's value, and whether a temporary file is left.</returns>
    private static async Task<(MessageEntry[] Problems, long LogEntries, bool StaleLeft)> _StartAgainAsync(string folder)
    {
        BaseApp app = InProcessSample.Build(folder, null);
        TaskCompletionSource<RunningApp> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        HostSeams seams = new(TextWriter.Null, TextWriter.Null, TextReader.Null, new NoBrowser(), TimeProvider.System, OwnsProcess: false,
            PortOverride: 0, IPAddress.Loopback, running => started.TrySetResult(running));
        Task<int> run = app.RunAsync(seams, CancellationToken.None);
        RunningApp running = await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        MessageEntry[] problems = [.. MessageReads.ReadAll(running.Composition.Messages)
            .Where(static entry => entry.Type is MessageType.Warning or MessageType.Error)];
        long logEntries = running.Composition.Parts.LimitOf(BaseAppLimits.CommandsLogEntries).Value.Value;
        bool stale = Directory.EnumerateFiles(folder, UiStateFile.FileName + ".*.tmp").Any();
        running.Stop.Request();
        _ = await run.WaitAsync(TimeSpan.FromSeconds(30));
        return (problems, logEntries, stale);
    }

    #endregion
}

/// <summary>A built-in test plugin whose start runs until its token is cancelled, so a test can stop the application while the
/// plugins are still starting.</summary>
/// <remarks>Static state: only <see cref="StopTwiceTests.SignalWhilePluginsStartEndsInOrderWithCodeZero"/> loads it.</remarks>
[PluginEntry("test.heldstart", "Held Start Plugin", "Its start runs until the application stops.")]
public sealed class HeldStartPlugin : ISamplePlugin
{
    /// <summary>Completes when the start began.</summary>
    internal static TaskCompletionSource Entered { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Starts a fresh signal before a run.</summary>
    internal static void Reset() => Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder) => ArgumentNullException.ThrowIfNull(builder);

    /// <inheritdoc/>
    public async ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        _ = Entered.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
    }
}
