// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>The first stop signal ends the sample in order and says that it is stopping; when the shutdown still waits
/// a second later,
/// one more line names the step and says that a second signal ends it at once; a second signal during the shutdown ends
/// it within one
/// second with exit code 130 and a line naming the step it interrupted; files the shutdown was writing stay whole, and
/// the next start
/// reads them without a Warning.</summary>
/// <remarks>Host effect: contained. Every run is the sample in this process; the signals go through the stop seam of
/// the host
/// (<see cref="AppStop.Signal"/>), never as a console event, and the forced end completes the run's result instead of
/// ending the
/// test process. The signal tests run on <see cref="ManualTimers"/>, so the one second of the waiting line passes only
/// when the test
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
        await Assert.That(log.Any(line => line.EndsWith(forced, StringComparison.Ordinal))).IsTrue().Because(string
            .Join('\n', log));
        await Assert.That(log.Any(static line => line.Contains(" Info ", StringComparison.Ordinal) && line.EndsWith(
            _FirstLine, StringComparison.Ordinal)))
            .IsTrue();
        await Assert.That(log.Any(line => line.Contains(" Info ", StringComparison.Ordinal) && line.EndsWith(waiting,
            StringComparison.Ordinal)))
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
        await using InProcessSample sample = await InProcessSample.StartAsync(static builder => builder.Core.PluginKinds
            .AddBuiltIn<HeldStartPlugin>(),
            new ManualTimers());

        // The licenses are accepted, so the plugins load and start; the held plugin's start runs until its token is
        // cancelled.
        CommandResult<LicenseAcceptResult> accepted = await sample.Composition.Licenses.AcceptAsync(sample.Composition
            .Licenses.Hash, CommandOrigin.Ui);
        await HeldStartPlugin.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
        bool settled = sample.Composition.Plugins.AllSettled;
        sample.App.Stop.Signal();
        int code = await sample.Run.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(accepted.IsOk).IsTrue();
        await Assert.That(settled).IsFalse();
        await Assert.That(code).IsEqualTo(ExitCodes.Done);
        await Assert.That(_Lines(sample.Error)).IsEquivalentTo([_FirstLine], CollectionOrdering.Matching);
    }

    [Test, Property("Card", "TEST-APP-VERB-STOP-SIGNAL")]
    public async Task VerbRunObeysTwoStageStopInStandaloneAndAttachedModes()
    {
        CommandDefinition<AppExitParameters, Done> waitCommand = new(
            "test.verb.wait",
            "Waits on its cancellation token.",
            CommandKind.Read,
            reachableBeforeAcceptance: true);
        CommandDefinition<AppExitParameters, Done> stubbornCommand = new(
            "test.verb.stubborn",
            "Ignores its cancellation token.",
            CommandKind.Read,
            reachableBeforeAcceptance: true);

        // 1. Standalone verb: one signal stops cleanly (0), runs closing work, writes no waiting line, and leaves no
        // temp files.
        string standaloneFolder = TestRunTemp.CreateFolder("ni-verb-stop-standalone-").FullName;
        using CancellationTokenSource standaloneFallback = new();
        Task<int>? standaloneRun = null;
        try
        {
            ManualTimers standaloneTime = new();
            TaskCompletionSource standaloneEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            int closingCalls = 0;
            BaseApplicationBuilder standaloneBuilder = BaseApplication.CreateBuilder(
                ["run", "test.verb.wait", "--standalone", "--settings-path", standaloneFolder],
                SampleApplication.CreateIdentity());
            SampleApplication.Configure(standaloneBuilder);
            standaloneBuilder.Core.ApplicationInventory = static () =>
                typeof(SampleApplication).Assembly.GetManifestResourceStream(LicenseInventory.ResourceName);
            standaloneBuilder.Core.Commands.Add(waitCommand, async (parameters, context) =>
            {
                _ = parameters;
                _ = standaloneEntered.TrySetResult();
                await Task.Delay(TimeSpan.FromSeconds(30), context.Cancellation);
                return CommandResult.Ok<Done>(new());
            }, "Test Owner");
            standaloneBuilder.Core.Closing.Add("test.verb.closing", cancel =>
            {
                _ = cancel;
                _ = Interlocked.Increment(ref closingCalls);
                return Task.CompletedTask;
            }, "Test Owner");
            BaseApp standaloneApp = standaloneBuilder.Build();
            StringWriter standaloneOut = new();
            StringWriter standaloneErr = new();
            HostSeams standaloneSeams = new(standaloneOut, standaloneErr, TextReader.Null, new NoBrowser(),
                standaloneTime,
                OwnsProcess: false, PortOverride: 0, IPAddress.Loopback, Started: null);

            standaloneRun = standaloneApp.RunAsync(standaloneSeams, standaloneFallback.Token);
            await standaloneEntered.Task.WaitAsync(TimeSpan.FromSeconds(30));
            AppStop? standaloneStop = standaloneBuilder.Web.Stop;
            await Assert.That(standaloneStop).IsNotNull();
            standaloneStop!.Signal();
            int standaloneCode = await standaloneRun.WaitAsync(TimeSpan.FromSeconds(30));
            standaloneTime.Advance(_WaitingDelay);

            await Assert.That(standaloneCode).IsEqualTo(ExitCodes.Done);
            await Assert.That(Volatile.Read(ref closingCalls)).IsEqualTo(1);
            await Assert.That(_Lines(standaloneErr)).IsEquivalentTo([_FirstLine], CollectionOrdering.Matching);
            await Assert.That(Directory.EnumerateFiles(standaloneFolder, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
            await Assert.That(Directory.EnumerateFiles(standaloneFolder, "*.damaged", SearchOption.AllDirectories)).IsEmpty();
        }
        finally
        {
            standaloneFallback.Cancel();
            if (standaloneRun is not null)
            {
                try
                {
                    _ = await standaloneRun.WaitAsync(TimeSpan.FromSeconds(10));
                }
                catch (OperationCanceledException)
                {
                    // Fallback teardown cancelled an unstopped run when an earlier assertion failed.
                }
            }

            Directory.Delete(standaloneFolder, recursive: true);
        }

        // 2. Attached verb: one signal cancels the client call (0) while the attached server stays running and answers
        // app.status.
        TaskCompletionSource attachedEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using ManualResetEventSlim releaseServerCall = new(false);
        await using (InProcessSample server = await InProcessSample.StartAsync(builder =>
            builder.Core.Commands.Add(waitCommand, async (parameters, context) =>
            {
                _ = parameters;
                _ = attachedEntered.TrySetResult();
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), context.Cancellation);
                }
                finally
                {
                    releaseServerCall.Set();
                }

                return CommandResult.Ok<Done>(new());
            }, "Test Owner")))
        {
            ManualTimers attachedTime = new();
            BaseApplicationBuilder attachedBuilder = BaseApplication.CreateBuilder(
                ["run", "test.verb.wait", "--attach", "--settings-path", server.SettingsPath],
                SampleApplication.CreateIdentity());
            SampleApplication.Configure(attachedBuilder);
            attachedBuilder.Core.ApplicationInventory = static () =>
                typeof(SampleApplication).Assembly.GetManifestResourceStream(LicenseInventory.ResourceName);
            BaseApp attachedApp = attachedBuilder.Build();
            StringWriter attachedOut = new();
            StringWriter attachedErr = new();
            HostSeams attachedSeams = new(attachedOut, attachedErr, TextReader.Null, new NoBrowser(), attachedTime,
                OwnsProcess: false, PortOverride: 0, IPAddress.Loopback, Started: null);

            Task<int> attachedRun = attachedApp.RunAsync(attachedSeams, CancellationToken.None);
            await attachedEntered.Task.WaitAsync(TimeSpan.FromSeconds(30));
            AppStop? attachedStop = attachedBuilder.Web.Stop;
            await Assert.That(attachedStop).IsNotNull();
            attachedStop!.Signal();
            int attachedCode = await attachedRun.WaitAsync(TimeSpan.FromSeconds(30));

            await Assert.That(attachedCode).IsEqualTo(ExitCodes.Done);
            await Assert.That(_Lines(attachedErr)).IsEquivalentTo([_FirstLine], CollectionOrdering.Matching);
            await Assert.That(server.Run.IsCompleted).IsFalse();
            (int statusHttp, JsonDocument statusDoc) = await server.PostCommandAsync("app.status", "{}");
            using (statusDoc)
            {
                await Assert.That(statusHttp).IsEqualTo(200);
                await Assert.That(statusDoc.RootElement.GetProperty("ok").GetBoolean()).IsTrue();
            }

            _ = await Task.Run(() => releaseServerCall.Wait(TimeSpan.FromSeconds(10)));
        }

        // 3. Standalone verb with stubborn command: 1 s waiting line names the step, and second signal ends within
        // 1 s with code 130.
        string stubbornFolder = TestRunTemp.CreateFolder("ni-verb-stop-stubborn-").FullName;
        using ManualResetEventSlim releaseStubborn = new(false);
        AppStop? stubbornStop = null;
        try
        {
            ManualTimers stubbornTime = new();
            TaskCompletionSource stubbornEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            BaseApplicationBuilder stubbornBuilder = BaseApplication.CreateBuilder(
                ["run", "test.verb.stubborn", "--standalone", "--settings-path", stubbornFolder],
                SampleApplication.CreateIdentity());
            SampleApplication.Configure(stubbornBuilder);
            stubbornBuilder.Core.ApplicationInventory = static () =>
                typeof(SampleApplication).Assembly.GetManifestResourceStream(LicenseInventory.ResourceName);
            stubbornBuilder.Core.Commands.Add(stubbornCommand, (_, _) =>
            {
                _ = stubbornEntered.TrySetResult();
                return new ValueTask<CommandResult<Done>>(Task.Run(() =>
                {
                    _ = releaseStubborn.Wait(TimeSpan.FromSeconds(60));
                    return CommandResult.Ok<Done>(new());
                }));
            }, "Test Owner");
            BaseApp stubbornApp = stubbornBuilder.Build();
            StringWriter stubbornOut = new();
            StringWriter stubbornErr = new();
            HostSeams stubbornSeams = new(stubbornOut, stubbornErr, TextReader.Null, new NoBrowser(), stubbornTime,
                OwnsProcess: false, PortOverride: 0, IPAddress.Loopback, Started: null);

            Task<int> stubbornRun = stubbornApp.RunAsync(stubbornSeams, CancellationToken.None);
            await stubbornEntered.Task.WaitAsync(TimeSpan.FromSeconds(30));
            stubbornStop = stubbornBuilder.Web.Stop;
            await Assert.That(stubbornStop).IsNotNull();

            stubbornStop!.Signal();
            stubbornTime.Advance(_WaitingDelay);

            Stopwatch watch = Stopwatch.StartNew();
            stubbornStop.Signal();
            int stubbornCode = await stubbornRun.WaitAsync(TimeSpan.FromSeconds(10));
            TimeSpan took = watch.Elapsed;

            string expectedWaiting = "Sample Application is still stopping while running test.verb.stubborn. Press Ctrl+C again to end it at once.";
            string expectedForced = "Sample Application ended at once while running test.verb.stubborn.";
            await Assert.That(stubbornCode).IsEqualTo(ExitCodes.Interrupted);
            await Assert.That(stubbornCode).IsEqualTo(130);
            await Assert.That(took).IsLessThan(TimeSpan.FromSeconds(1));
            await Assert.That(_Lines(stubbornErr)).IsEquivalentTo([_FirstLine, expectedWaiting, expectedForced],
                CollectionOrdering.Matching);
        }
        finally
        {
            releaseStubborn.Set();
            if (stubbornStop is not null)
            {
                await stubbornStop.RunEnded.WaitAsync(TimeSpan.FromSeconds(60));
            }

            Directory.Delete(stubbornFolder, recursive: true);
        }
    }

    /// <summary>
    /// Code tests for <see cref="VerbRunner"/> and <see cref="AppStop.SetActivity"/>: parameter guards,
    /// <c>--token-stdin</c>
    /// read cancellation and step naming, pre-build cancellation, and non-cancelled command failure preservation.
    /// </summary>
    [Test]
    public async Task VerbRunnerCoversParameterGuardsTokenCancelStartupCancelAndVerbStepNames()
    {
        ApplicationIdentity identity = SampleApplication.CreateIdentity();
        string folder = TestRunTemp.CreateFolder("ni-verb-code-tests-").FullName;
        try
        {
            // 1. Parameter guards on VerbRunner.RunAsync and ReadTokenAsync.
            BaseApplicationBuilder guardBuilder = BaseApplication.CreateBuilder(["help", "--settings-path", folder], identity);
            HostSeams guardSeams = new(StringWriter.Null, StringWriter.Null, TextReader.Null, new NoBrowser(),
                new ManualTimers(),
                OwnsProcess: false, PortOverride: 0, IPAddress.Loopback, Started: null);
            CommandLine parsedHelp = CommandLineParser.Parse(["help", "--settings-path", folder]);
            await Assert.That(async () => await VerbRunner.RunAsync(null!, parsedHelp, guardBuilder.Core, guardBuilder
                .Web, guardSeams, CancellationToken.None))
                .Throws<ArgumentNullException>();
            await Assert.That(async () => await VerbRunner.RunAsync(identity, null!, guardBuilder.Core, guardBuilder
                .Web, guardSeams, CancellationToken.None))
                .Throws<ArgumentNullException>();
            await Assert.That(async () => await VerbRunner.RunAsync(identity, parsedHelp, null!, guardBuilder.Web,
                guardSeams, CancellationToken.None))
                .Throws<ArgumentNullException>();
            await Assert.That(async () => await VerbRunner.RunAsync(identity, parsedHelp, guardBuilder.Core, null!,
                guardSeams, CancellationToken.None))
                .Throws<ArgumentNullException>();
            await Assert.That(async () => await VerbRunner.RunAsync(identity, parsedHelp, guardBuilder.Core,
                guardBuilder.Web, null!, CancellationToken.None))
                .Throws<ArgumentNullException>();
            await Assert.That(async () => await VerbRunner.ReadTokenAsync(null!)).Throws<ArgumentNullException>();

            // 2. Pre-cancelled caller token before standalone build finishes -> returns 0 cleanly without error output.
            using (CancellationTokenSource preCancelled = new())
            {
                preCancelled.Cancel();
                BaseApplicationBuilder preBuilder = BaseApplication.CreateBuilder(["license", "show", "--settings-path", folder], identity);
                SampleApplication.Configure(preBuilder);
                preBuilder.Core.ApplicationInventory = static () =>
                    typeof(SampleApplication).Assembly.GetManifestResourceStream(LicenseInventory.ResourceName);
                BaseApp preApp = preBuilder.Build();
                StringWriter preErr = new();
                HostSeams preSeams = new(StringWriter.Null, preErr, TextReader.Null, new NoBrowser(),
                    new ManualTimers(),
                    OwnsProcess: false, PortOverride: 0, IPAddress.Loopback, Started: null);
                int preCode = await preApp.RunAsync(preSeams, preCancelled.Token);
                await Assert.That(preCode).IsEqualTo(ExitCodes.Done);
                await Assert.That(_Lines(preErr)).IsEmpty();
            }

            // 3. Attached --token-stdin blocked on stdin: 1st signal cancels stdin read cleanly (0), and 1 s waiting
            // hint names 'reading the access token'.
            await using (InProcessSample server = await InProcessSample.StartAsync())
            {
                ManualTimers tokenTime = new();
                using BlockingTextReader blockingInput = new();
                BaseApplicationBuilder attachTokenBuilder = BaseApplication.CreateBuilder(
                    ["help", "--token-stdin", "--settings-path", server.SettingsPath],
                    identity);
                SampleApplication.Configure(attachTokenBuilder);
                attachTokenBuilder.Core.ApplicationInventory = static () =>
                    typeof(SampleApplication).Assembly.GetManifestResourceStream(LicenseInventory.ResourceName);
                BaseApp attachTokenApp = attachTokenBuilder.Build();
                StringWriter attachErr = new();
                HostSeams attachSeams = new(StringWriter.Null, attachErr, blockingInput, new NoBrowser(), tokenTime,
                    OwnsProcess: false, PortOverride: 0, IPAddress.Loopback, Started: null);

                Task<int> tokenRun = attachTokenApp.RunAsync(attachSeams, CancellationToken.None);
                await blockingInput.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                AppStop tokenStop = attachTokenBuilder.Web.Stop!;
                tokenStop.Signal();
                int tokenCode = await tokenRun.WaitAsync(TimeSpan.FromSeconds(10));
                await Assert.That(tokenCode).IsEqualTo(ExitCodes.Done);
                await Assert.That(_Lines(attachErr)).IsEquivalentTo([_FirstLine], CollectionOrdering.Matching);
            }

            // 4. Control characters in an untrusted CLI run target are scrubbed in waiting and forced-end stderr lines.
            TaskCompletionSource slotHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
            using ManualResetEventSlim releaseSlot = new(false);
            await using (InProcessSample busyServer = await InProcessSample.StartAsync(builder =>
            {
                builder.Core.Commands.Add(
                    new CommandDefinition<AppExitParameters, Done>(
                        "test.verb.hold",
                        "Holds the agent slot.",
                        CommandKind.Read,
                        reachableBeforeAcceptance: true),
                    (p, ctx) =>
                    {
                        _ = p;
                        _ = ctx;
                        _ = slotHeld.TrySetResult();
                        return new ValueTask<CommandResult<Done>>(Task.Run(() =>
                        {
                            _ = releaseSlot.Wait(TimeSpan.FromSeconds(30));
                            return CommandResult.Ok<Done>(new());
                        }));
                    },
                    "Test Owner");
            }, arguments: ["--set", "agent.connections=1"]))
            {
                Task<(int Status, JsonDocument Body)> blocker = busyServer.PostCommandAsync("test.verb.hold", "{}");
                await slotHeld.Task.WaitAsync(TimeSpan.FromSeconds(10));
                try
                {
                    ManualTimers ctrlTime = new();
                    BaseApplicationBuilder ctrlBuilder = BaseApplication.CreateBuilder(
                        ["run", "bad\r\n\u001b[31mname", "--attach", "--settings-path", busyServer.SettingsPath],
                        identity);
                    SampleApplication.Configure(ctrlBuilder);
                    ctrlBuilder.Core.ApplicationInventory = static () =>
                        typeof(SampleApplication).Assembly.GetManifestResourceStream(LicenseInventory.ResourceName);
                    BaseApp ctrlApp = ctrlBuilder.Build();
                    StringWriter ctrlErr = new();
                    HostSeams ctrlSeams = new(StringWriter.Null, ctrlErr, TextReader.Null, new NoBrowser(), ctrlTime,
                        OwnsProcess: false, PortOverride: 0, IPAddress.Loopback, Started: null);

                    Task<int> ctrlRun = ctrlApp.RunAsync(ctrlSeams, CancellationToken.None);
                    // Poll briefly until VerbRunner assigned Web.Stop and entered _DispatchAsync.
                    while (ctrlBuilder.Web.Stop is null)
                    {
                        await Task.Delay(5);
                    }

                    AppStop ctrlStop = ctrlBuilder.Web.Stop;
                    ctrlStop.Signal();
                    ctrlTime.Advance(_WaitingDelay);
                    ctrlStop.Signal();
                    int ctrlCode = await ctrlRun.WaitAsync(TimeSpan.FromSeconds(10));
                    await ctrlStop.RunEnded.WaitAsync(TimeSpan.FromSeconds(10));

                    await Assert.That(ctrlCode).IsEqualTo(ExitCodes.Interrupted);
                    string errText = ctrlErr.ToString();
                    await Assert.That(errText.Contains('\u001b')).IsFalse();
                }
                finally
                {
                    releaseSlot.Set();
                    (_, JsonDocument doc) = await blocker;
                    doc.Dispose();
                }
            }

            // 5. Non-cancelled unknown command still fails with exit 1 and writes UnknownCommand error line.
            BaseApplicationBuilder failBuilder = BaseApplication.CreateBuilder(["run", "nope.missing", "--standalone", "--settings-path", folder], identity);
            SampleApplication.Configure(failBuilder);
            failBuilder.Core.ApplicationInventory = static () =>
                typeof(SampleApplication).Assembly.GetManifestResourceStream(LicenseInventory.ResourceName);
            BaseApp failApp = failBuilder.Build();
            StringWriter failErr = new();
            HostSeams failSeams = new(StringWriter.Null, failErr, TextReader.Null, new NoBrowser(), new ManualTimers(),
                OwnsProcess: false, PortOverride: 0, IPAddress.Loopback, Started: null);
            int failCode = await failApp.RunAsync(failSeams, CancellationToken.None);
            await Assert.That(failCode).IsEqualTo(ExitCodes.Failed);
            await Assert.That(failErr.ToString()).Contains("UnknownCommand");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A <see cref="TextReader"/> whose async read waits on the caller's
    /// <see cref="CancellationToken"/>.</summary>
    private sealed class BlockingTextReader : TextReader
    {
        /// <summary>Completes once <see cref="ReadAsync(Memory{char}, CancellationToken)"/> has been entered.</summary>
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken =
            default)
        {
            _ = Entered.TrySetResult();
            await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
            return 0;
        }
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

            // The folder as a process that ended at this moment leaves it (files a running writer locks are left out,
            // as the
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

    /// <summary>Copies every file of a folder that can be read now; a file another handle holds exclusively is left
    /// out.</summary>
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
                using FileStream from = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare
                    .Delete);
                using FileStream into = new(to, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                from.CopyTo(into);
            }
            catch (IOException)
            {
                // A lock file held by the running writer: a process that ended no longer holds it.
            }
        }
    }

    /// <summary>Starts the sample again on a folder, reads its Warnings and Errors, <c>commands.logEntries</c>, and
    /// whether a stale
    /// temporary UI state file is left, then ends it.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <returns>The Warnings and Errors, the limit's value, and whether a temporary file is left.</returns>
    private static async Task<(MessageEntry[] Problems, long LogEntries, bool StaleLeft)> _StartAgainAsync(
        string folder)
    {
        BaseApp app = InProcessSample.Build(folder, null);
        TaskCompletionSource<RunningApp> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        HostSeams seams = new(TextWriter.Null, TextWriter.Null, TextReader.Null, new NoBrowser(), TimeProvider.System,
            OwnsProcess: false,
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

/// <summary>A built-in test plugin whose start runs until its token is cancelled, so a test can stop the application
/// while the
/// plugins are still starting.</summary>
/// <remarks>Static state: only <see cref="StopTwiceTests.SignalWhilePluginsStartEndsInOrderWithCodeZero"/> loads
/// it.</remarks>
[PluginEntry("test.heldstart", "Held Start Plugin", "Its start runs until the application stops.")]
public sealed class HeldStartPlugin : ISamplePlugin
{
    /// <summary>Completes when the start began.</summary>
    internal static TaskCompletionSource Entered { get; private set; } = new(TaskCreationOptions
        .RunContinuationsAsynchronously);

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
