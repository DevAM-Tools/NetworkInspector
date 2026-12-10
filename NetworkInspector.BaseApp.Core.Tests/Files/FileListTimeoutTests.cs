// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Files;

/// <summary>Boundary and cancellation tests for <c>ui.fileListTimeout</c> across <c>files.drives</c>,
/// <c>files.list</c>, and <c>ui.popup.answer</c>.</summary>
/// <remarks>Host effect: Contained (deterministic <see cref="ManualTimeProvider"/> and blocking fake
/// <see cref="IFileProbe"/>; zero wall-clock sleeps).</remarks>
[Category("Slow")]
public sealed class FileListTimeoutTests
{
    [Test, Property("Card", "TEST-POPUP-LIMIT-LIST-TIMEOUT")]
    public async Task LimitDeclarationTimeoutEnforcementOffModeAndCancellationWorkDeterministically()
    {
        // 1. Limit declaration: default 30 s, range 1 s to 5 min, off allowed; rejects 500ms and 10min.
        LimitDefinition def = BaseAppLimits.UiFileListTimeout;
        await Assert.That(def.Key).IsEqualTo("ui.fileListTimeout");
        await Assert.That(def.Default).IsEqualTo(30_000);
        await Assert.That(def.Minimum).IsEqualTo(1_000);
        await Assert.That(def.Maximum).IsEqualTo(300_000);
        await Assert.That(def.AllowOff).IsTrue();
        await Assert.That(def.TryParse("1s", out _, out _)).IsTrue();
        await Assert.That(def.TryParse("5min", out _, out _)).IsTrue();
        await Assert.That(def.TryParse("off", out LimitValue offVal, out _)).IsTrue();
        await Assert.That(offVal.IsOff).IsTrue();
        await Assert.That(def.TryParse("500ms", out _, out string? lowProblem)).IsFalse();
        await Assert.That(lowProblem).Contains("1 s");
        await Assert.That(lowProblem).Contains("5 min");
        await Assert.That(def.TryParse("10min", out _, out string? highProblem)).IsFalse();
        await Assert.That(highProblem).Contains("1 s");
        await Assert.That(highProblem).Contains("5 min");

        // 2. Deterministic timeout on files.drives, files.list, and ui.popup.answer while app.status stays responsive.
        ManualTimeProvider clock = new();
        using BlockingProbe probe = new();
        using TempFolder settings = new();
        await using (CoreComposition core = await TestComposition.BuildAsync(settings.Path,
            configure: builder =>
            {
                builder.Time = clock;
                builder.FileProbe = probe;
                _ = builder.Popups.TryAdd(BasePopups.FileBrowser, out _);
            },
            overrides: [new RunOverride("ui.fileListTimeout", "1s")]))
        {
            await TestComposition.AcceptAndLoadAsync(core);

            // 2a. files.drives times out at 1 s with LimitExceeded naming ui.fileListTimeout, measured duration,
            // and 1 s; app.status still answers concurrently while blocked.
            probe.ResetBlock();
            Task<JsonCommandAnswer> drivesTask = core.Commands.RunJsonAsync(
                "files.drives", Encoding.UTF8.GetBytes("{}"), CommandOrigin.Ui, new(), CancellationToken.None).AsTask();
            await probe.Entered.WaitAsync(TimeSpan.FromSeconds(5));

            JsonCommandAnswer statusDuringDrives = await core.Commands.Run("app.status", "{}");
            await Assert.That(statusDuringDrives.Ok).IsTrue();

            clock.Advance(TimeSpan.FromMilliseconds(1_001));
            JsonCommandAnswer drivesTimedOut = await drivesTask.WaitAsync(TimeSpan.FromSeconds(5));
            probe.Release();
            await Assert.That(drivesTimedOut.Ok).IsFalse();
            await Assert.That(drivesTimedOut.Error!.Value.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
            await Assert.That(drivesTimedOut.Error.Value.Message).Contains("ui.fileListTimeout");
            await Assert.That(drivesTimedOut.Error.Value.Message).Contains("1 s");

            // 2b. files.list times out at 1 s when FolderWrittenUtc/List stalls.
            probe.ResetBlock();
            string listJson = JsonSerializer.Serialize(new { path = @"C:\slow" });
            Task<JsonCommandAnswer> listTask = core.Commands.RunJsonAsync(
                "files.list", Encoding.UTF8.GetBytes(listJson), CommandOrigin.Ui, new(), CancellationToken.None).AsTask();
            await probe.Entered.WaitAsync(TimeSpan.FromSeconds(5));
            clock.Advance(TimeSpan.FromMilliseconds(1_001));
            JsonCommandAnswer listTimedOut = await listTask.WaitAsync(TimeSpan.FromSeconds(5));
            probe.Release();
            await Assert.That(listTimedOut.Ok).IsFalse();
            await Assert.That(listTimedOut.Error!.Value.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
            await Assert.That(listTimedOut.Error.Value.Message).Contains("ui.fileListTimeout");
            await Assert.That(listTimedOut.Error.Value.Message).Contains("1 s");

            // 2c. ui.popup.answer (FileBrowserRules.CheckAsync) times out at 1 s without freezing app.status.
            JsonCommandAnswer opened = await core.Commands.Run("ui.popup.open",
                JsonSerializer.Serialize(new { type = BasePopups.FileBrowser.Id, parameters = new { mode = "open" } }));
            await Assert.That(opened.Ok).IsTrue();
            using JsonDocument openDoc = JsonDocument.Parse(Expect.NotNull(opened.ResultJson));
            long popupId = openDoc.RootElement.GetProperty("id").GetInt64();

            probe.ResetBlock();
            string answerJson = JsonSerializer.Serialize(new
            {
                id = popupId,
                button = BasePopups.ChooseButton,
                values = new { paths = _SlowAnswerPaths },
            });
            Task<JsonCommandAnswer> answerTask = core.Commands.RunJsonAsync(
                "ui.popup.answer", Encoding.UTF8.GetBytes(answerJson), CommandOrigin.Ui, new(), CancellationToken.None).AsTask();
            await probe.Entered.WaitAsync(TimeSpan.FromSeconds(5));
            JsonCommandAnswer statusDuringAnswer = await core.Commands.Run("app.status", "{}");
            await Assert.That(statusDuringAnswer.Ok).IsTrue();

            clock.Advance(TimeSpan.FromMilliseconds(1_001));
            JsonCommandAnswer answerTimedOut = await answerTask.WaitAsync(TimeSpan.FromSeconds(5));
            probe.Release();
            await Assert.That(answerTimedOut.Ok).IsFalse();
            await Assert.That(answerTimedOut.Error!.Value.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
            await Assert.That(answerTimedOut.Error.Value.Message).Contains("ui.fileListTimeout");
            await Assert.That(answerTimedOut.Error.Value.Message).Contains("1 s");

            // 2d. At-limit success: completing before timeout expires (at 999 ms under 1 s limit) succeeds.
            probe.ResetBlock();
            Task<JsonCommandAnswer> atLimitTask = core.Commands.RunJsonAsync(
                "files.list", Encoding.UTF8.GetBytes(listJson), CommandOrigin.Ui, new(), CancellationToken.None).AsTask();
            await probe.Entered.WaitAsync(TimeSpan.FromSeconds(5));
            clock.Advance(TimeSpan.FromMilliseconds(999));
            probe.Release();
            JsonCommandAnswer atLimitOk = await atLimitTask.WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.That(atLimitOk.Ok).IsTrue();

            // 2e. Timeout inside FolderWrittenUtc and inside AgentFileAccess.CheckNetworkAsync (Deny).
            probe.ResetBlock(blockInFolderWritten: true);
            Task<JsonCommandAnswer> writtenTask = core.Commands.RunJsonAsync(
                "files.list", Encoding.UTF8.GetBytes(listJson), CommandOrigin.Ui, new(), CancellationToken.None).AsTask();
            await probe.Entered.WaitAsync(TimeSpan.FromSeconds(5));
            clock.Advance(TimeSpan.FromMilliseconds(1_001));
            JsonCommandAnswer writtenTimedOut = await writtenTask.WaitAsync(TimeSpan.FromSeconds(5));
            probe.Release();
            await Assert.That(writtenTimedOut.Ok).IsFalse();
            await Assert.That(writtenTimedOut.Error!.Value.Code).IsEqualTo(CommandErrorCode.LimitExceeded);

            probe.ResetBlock(blockInRead: true);
            Task<CommandError?> netCheckTask = core.Files.CheckNetworkAsync(
                @"C:\slow\file.txt", NetworkPermission.Deny, CancellationToken.None).AsTask();
            await probe.Entered.WaitAsync(TimeSpan.FromSeconds(5));
            clock.Advance(TimeSpan.FromMilliseconds(1_001));
            CommandError? netCheckError = await netCheckTask.WaitAsync(TimeSpan.FromSeconds(5));
            probe.Release();
            await Assert.That(netCheckError).IsNotNull();
            await Assert.That(netCheckError!.Value.Code).IsEqualTo(CommandErrorCode.LimitExceeded);

            // 2f. Caller cancellation returns Cancelled cleanly.
            probe.ResetBlock();
            using CancellationTokenSource cancelCts = new();
            Task<JsonCommandAnswer> cancelTask = core.Commands.RunJsonAsync(
                "files.list", Encoding.UTF8.GetBytes(listJson), CommandOrigin.Ui, new(), cancelCts.Token).AsTask();
            await probe.Entered.WaitAsync(TimeSpan.FromSeconds(5));
            await cancelCts.CancelAsync();
            JsonCommandAnswer cancelled = await cancelTask.WaitAsync(TimeSpan.FromSeconds(5));
            probe.Release();
            await Assert.That(cancelled.Ok).IsFalse();
            await Assert.That(cancelled.Error!.Value.Code).IsEqualTo(CommandErrorCode.Cancelled);
        }

        // 2g. BoundedFileAccess rejects non-positive worker counts, saturates its pool cleanly, and observes faults.
        Limit liveTimeout = TestLimits.Live(BaseAppLimits.UiFileListTimeout, "1s");
        await Assert.That(() => new BoundedFileAccess(liveTimeout, clock, maxConcurrentWorkers: 0))
            .Throws<ArgumentOutOfRangeException>();

        ManualTimeProvider poolClock = new();
        BoundedFileAccess pool = new(liveTimeout, poolClock, maxConcurrentWorkers: 2);
        using ManualResetEventSlim holdGate = new(false);
        TaskCompletionSource slot1 = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource slot2 = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<CommandResult<Done>> first = pool.RunAsync<Done>("op1", ct =>
        {
            _ = slot1.TrySetResult();
            _ = holdGate.Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
            throw new InvalidOperationException("Abandoned fault must be observed.");
        }, CancellationToken.None).AsTask();
        Task<CommandResult<Done>> second = pool.RunAsync("op2", ct =>
        {
            _ = slot2.TrySetResult();
            _ = holdGate.Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
            return CommandResult.Ok<Done>(new());
        }, CancellationToken.None).AsTask();
        await Task.WhenAll(slot1.Task, slot2.Task).WaitAsync(TimeSpan.FromSeconds(5));

        Task<CommandResult<Done>> third = pool.RunAsync("op3", static _ => CommandResult.Ok<Done>(new()),
            CancellationToken.None).AsTask();
        poolClock.Advance(TimeSpan.FromMilliseconds(1_001));
        CommandResult<Done>[] poolResults = await Task.WhenAll(first, second, third).WaitAsync(TimeSpan.FromSeconds(5));
        holdGate.Set();
        foreach (CommandResult<Done> res in poolResults)
        {
            await Assert.That(res.IsOk).IsFalse();
            await Assert.That(res.Error.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
        }

        // 3. With ui.fileListTimeout=off, a listing exceeding 1 s completes once unblocked.
        ManualTimeProvider offClock = new();
        using BlockingProbe offProbe = new();
        using TempFolder offSettings = new();
        await using (CoreComposition offCore = await TestComposition.BuildAsync(offSettings.Path,
            configure: builder =>
            {
                builder.Time = offClock;
                builder.FileProbe = offProbe;
            },
            overrides: [new RunOverride("ui.fileListTimeout", "off")]))
        {
            await TestComposition.AcceptAndLoadAsync(offCore);
            offProbe.ResetBlock();
            string listJson = JsonSerializer.Serialize(new { path = @"C:\slow" });
            Task<JsonCommandAnswer> offTask = offCore.Commands.RunJsonAsync(
                "files.list", Encoding.UTF8.GetBytes(listJson), CommandOrigin.Ui, new(), CancellationToken.None).AsTask();
            await offProbe.Entered.WaitAsync(TimeSpan.FromSeconds(5));
            offClock.Advance(TimeSpan.FromSeconds(5));
            await Assert.That(offTask.IsCompleted).IsFalse();
            offProbe.Release();
            JsonCommandAnswer ok = await offTask.WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.That(ok.Ok).IsTrue();
        }
    }

    /// <summary>Answer paths used for the slow answer check.</summary>
    private static readonly string[] _SlowAnswerPaths = [@"C:\slow\a.txt"];

    /// <summary>Blocking fake probe whose operations pause on a gate until released.</summary>
    private sealed class BlockingProbe : IFileProbe, IDisposable
    {
        private readonly ManualResetEventSlim _Gate = new(initialState: false);
        private TaskCompletionSource _Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _BlockInFolderWritten;
        private bool _BlockInRead;

        public bool IsWindows => true;

        internal Task Entered => _Entered.Task;

        internal void ResetBlock(bool blockInFolderWritten = false, bool blockInRead = false)
        {
            _BlockInFolderWritten = blockInFolderWritten;
            _BlockInRead = blockInRead;
            _Gate.Reset();
            _Entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        internal void Release() => _Gate.Set();

        public IReadOnlyList<ProbeDrive> ListDrives()
        {
            _Wait();
            return [new ProbeDrive(@"C:\", DriveType.Fixed, "System")];
        }

        public DriveType DriveTypeOf(string driveRoot) => DriveType.Fixed;

        public PathFact Read(string path)
        {
            if (_BlockInRead)
            {
                _Wait();
            }

            return new PathFact(PathFactKind.Plain);
        }

        public bool FileExists(string path)
        {
            _Wait();
            return true;
        }

        public bool FolderExists(string path) => true;

        public IEnumerable<ProbeEntry> List(string folder)
        {
            if (!_BlockInFolderWritten && !_BlockInRead)
            {
                _Wait();
            }

            return [new ProbeEntry("a.txt", false, 4, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero))];
        }

        public DateTime FolderWrittenUtc(string folder)
        {
            if (_BlockInFolderWritten)
            {
                _Wait();
            }

            return new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        }

        public void Dispose()
        {
            _Gate.Set();
            _Gate.Dispose();
        }

        private void _Wait()
        {
            _ = _Entered.TrySetResult();
            _Gate.Wait(TimeSpan.FromSeconds(10));
        }
    }
}
