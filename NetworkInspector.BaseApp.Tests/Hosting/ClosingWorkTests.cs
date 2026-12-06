// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>Closing work runs first on every exit of the sample (Exit in the UI, <c>app.exit</c>, the close of the main
/// desktop window,
/// a stop request), while the demo job still runs and before the UI state is saved; a piece that hangs is left after
/// <c>app.closingWait</c>, a piece that throws is named, and the others still run.</summary>
/// <remarks>Host effect: contained. Every run is the sample in this process on a loopback port the system picks; the
/// desktop window
/// is a shell of this test that opens nothing.</remarks>
[Category("Slow")] // Slow by design: whole applications in process, one of them waits for the closing wait of 1 s.
public sealed class ClosingWorkTests
{
    #region Exit paths

    [Test, Property("Card", "TEST-APP-CLOSING-WORK")]
    public async Task ExitInTheUiRunsTheClosingWorkFirst()
    {
        UiStateProbe probe = new();
        await using InProcessSample sample = await InProcessSample.StartAsync(probe.AddTo);
        probe.Folder = sample.SettingsPath;
        await sample.AcceptLicensesAsync();
        await sample.WaitJobsEndedAsync();
        await _StartDemoAsync(sample.Composition);

        // The Exit control asks the close question; the person answers Close.
        DesktopCloseFlow flow = new(sample.Composition, sample.App.Services.GetRequiredService<WebRegistrations>(),
            sample.App.Services.GetRequiredService<ITexts<BaseTexts>>());
        Task<bool> answer = flow.ConfirmAsync().AsTask();
        OpenPopup popup = await _WaitForCloseQuestionAsync(sample.Composition);
        (_, JsonDocument answered) = await sample.PostCommandAsync("ui.popup.answer",
            Invariant($"{{\"id\":{popup.Id.Value},\"button\":\"Close\",\"values\":{{}}}}"));
        answered.Dispose();
        bool closed = await answer.WaitAsync(TimeSpan.FromSeconds(10));
        int code = await sample.Run.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(closed).IsTrue();
        await _AssertClosedInOrderAsync(sample.SettingsPath, sample.Composition, code, probe);
    }

    [Test, Property("Card", "TEST-APP-CLOSING-WORK")]
    public async Task AppExitRunsTheClosingWorkFirst()
    {
        UiStateProbe probe = new();
        await using InProcessSample sample = await InProcessSample.StartAsync(probe.AddTo);
        probe.Folder = sample.SettingsPath;
        await sample.AcceptLicensesAsync();
        await sample.WaitJobsEndedAsync();
        await _StartDemoAsync(sample.Composition);

        (int status, JsonDocument exit) = await sample.PostCommandAsync("app.exit", "{}", "confirm=true");
        exit.Dispose();
        int code = await sample.Run.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(status).IsEqualTo(200);
        await _AssertClosedInOrderAsync(sample.SettingsPath, sample.Composition, code, probe);
    }

    [Test, Property("Card", "TEST-APP-CLOSING-WORK")]
    public async Task ClosingTheDesktopWindowRunsTheClosingWorkFirst()
    {
        using TempFolder folder = new();
        using HeldShell shell = new();
        string settings = folder.Combine("s");
        UiStateProbe probe = new() { Folder = settings };
        BaseApp app = InProcessSample.Build(settings, builder =>
        {
            builder.Services.RemoveAll<IDesktopShell>();
            builder.Services.AddSingleton<IDesktopShell>(shell);
            probe.AddTo(builder);
        }, "--desktop");
        TaskCompletionSource<RunningApp> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        HostSeams seams = new(TextWriter.Null, TextWriter.Null, TextReader.Null, new NoBrowser(), TimeProvider.System,
            OwnsProcess: false,
            PortOverride: 0, IPAddress.Loopback, running => started.TrySetResult(running));

        // The desktop run blocks its calling thread inside the shell, as the window loop does.
        Task<int> run = Task.Run(() => app.RunAsync(seams, CancellationToken.None));
        RunningApp running = await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await _AcceptAsync(running);
        await _WaitJobsEndedAsync(running.Composition);
        await _StartDemoAsync(running.Composition);

        // The person closes the main window: the shell returns, and the run ends with it.
        shell.Close();
        int code = await run.WaitAsync(TimeSpan.FromSeconds(30));

        await _AssertClosedInOrderAsync(settings, running.Composition, code, probe);
    }

    [Test, Property("Card", "TEST-APP-CLOSING-WORK")]
    public async Task StopRequestRunsTheClosingWorkFirst()
    {
        UiStateProbe probe = new();
        await using InProcessSample sample = await InProcessSample.StartAsync(probe.AddTo);
        probe.Folder = sample.SettingsPath;
        await sample.AcceptLicensesAsync();
        await sample.WaitJobsEndedAsync();
        await _StartDemoAsync(sample.Composition);

        sample.App.Stop.Request();
        int code = await sample.Run.WaitAsync(TimeSpan.FromSeconds(30));

        await _AssertClosedInOrderAsync(sample.SettingsPath, sample.Composition, code, probe);
    }

    #endregion

    #region Overrun

    [Test, Property("Card", "TEST-APP-CLOSING-WORK-OVERRUN")]
    public async Task HangingClosingWorkIsLeftAfterTheLimitAndTheOthersStillRun()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(static builder => builder.Core.PluginKinds
            .AddBuiltIn<ClosingTestPlugin>(),
            arguments: ["--set", "app.closingWait=1 s"]);
        await sample.AcceptLicensesAsync();
        await sample.WaitJobsEndedAsync();

        Stopwatch watch = Stopwatch.StartNew();
        sample.App.Stop.Request();
        int code = await sample.Run.WaitAsync(TimeSpan.FromSeconds(30));
        TimeSpan took = watch.Elapsed;
        IReadOnlyList<string> lines = InProcessSample.LogLines(Path.Combine(sample.SettingsPath, "logs"));

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(took).IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(900));
        await Assert.That(took).IsLessThan(TimeSpan.FromSeconds(4));
        await Assert.That(lines.Any(static line => line.Contains(" Warning ", StringComparison.Ordinal)
            && line.Contains("Closing work test.closing.hang of Closing Test Plugin did not end", StringComparison.Ordinal)
            && line.Contains("Limit: 1 s (setting app.closingWait)", StringComparison.Ordinal))).IsTrue().Because(string.Join('\n', lines));
        await Assert.That(lines.Any(static line => line.Contains(" Error ", StringComparison.Ordinal)
            && line.Contains("Closing work test.closing.throw of Closing Test Plugin failed", StringComparison.Ordinal)
            && line.Contains(ClosingTestPlugin.Reason, StringComparison.Ordinal))).IsTrue().Because(string.Join('\n',
                lines));
        await Assert.That(lines.Any(static line => line.Contains(ClosingTestPlugin.OkLine, StringComparison.Ordinal)))
            .IsTrue();
        await Assert.That(File.Exists(Path.Combine(sample.SettingsPath, UiStateFile.FileName))).IsTrue();
    }

    [Test, Property("Card", "TEST-APP-CLOSING-WORK-OVERRUN")]
    public async Task ClosingWorkWithTheLimitOffEndsWhenNothingHangs()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(static builder =>
        {
            builder.Core.Closing.Add("test.throw", static _ => throw new InvalidOperationException(ClosingTestPlugin.Reason), "Test Owner");
            builder.Core.Closing.Add("test.ok", static _ => Task.CompletedTask, "Test Owner");
        }, arguments: ["--set", "app.closingWait=off"]);

        sample.App.Stop.Request();
        int code = await sample.Run.WaitAsync(TimeSpan.FromSeconds(30));
        IReadOnlyList<string> lines = InProcessSample.LogLines(Path.Combine(sample.SettingsPath, "logs"));

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(lines.Any(static line => line.Contains("Closing work test.throw of Test Owner failed", StringComparison.Ordinal)))
            .IsTrue().Because(string.Join('\n', lines));
        await Assert.That(lines.Any(static line => line.Contains("closed cleanly", StringComparison.Ordinal))).IsTrue();
    }

    #endregion

    #region Helpers

    /// <summary>Starts the sample's demo job, which counts until it is cancelled.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>A task.</returns>
    private static async Task _StartDemoAsync(CoreComposition core)
    {
        JsonCommandAnswer started = await core.Commands.RunJsonAsync("sample.demo.start", "{}"u8.ToArray(), CommandOrigin.Ui, new(),
            CancellationToken.None);
        if (!started.Ok)
        {
            throw new InvalidOperationException(started.Error?.Message);
        }
    }

    /// <summary>Accepts the licenses as the person on a running host and waits until the plugins settled.</summary>
    /// <param name="running">The running host.</param>
    /// <returns>A task.</returns>
    private static async Task _AcceptAsync(RunningApp running)
    {
        AgentCommandRunner runner = running.Services.GetRequiredService<AgentCommandRunner>();
        byte[] parameters = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["hash"] = running
            .Composition.Licenses.Hash });
        JsonCommandAnswer accepted = await runner.RunAsync("license.accept", parameters, CommandOrigin.Ui, new(), CancellationToken
            .None);
        if (!accepted.Ok)
        {
            throw new InvalidOperationException(accepted.Error?.Message);
        }
    }

    /// <summary>Waits (bounded, 20 s) until no job of the run is pending or running: the sample plugin's warm-up job
    /// ends first.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>A task.</returns>
    /// <exception cref="TimeoutException">A job still runs after 20 s.</exception>
    private static async Task _WaitJobsEndedAsync(CoreComposition core)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(20))
        {
            if (!core.Jobs.Read().Any(static job => job.State is JobState.Pending or JobState.Running))
            {
                return;
            }

            // A short bounded wait for the job's own thread.
            await Task.Delay(20);
        }

        throw new TimeoutException("A job of the run still ran after 20 s.");
    }

    /// <summary>Waits (bounded, 10 s) for the popup of the close question.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>The popup.</returns>
    /// <exception cref="TimeoutException">No question opened.</exception>
    private static async Task<OpenPopup> _WaitForCloseQuestionAsync(CoreComposition core)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(10))
        {
            if (core.Popups.Stack.Value.Stack.FirstOrDefault(static popup => popup.TypeId == "base.closeQuestion") is { } popup)
            {
                return popup;
            }

            // A bounded wait: the question reads the close report first, then opens the popup on the pool.
            await Task.Delay(10);
        }

        throw new TimeoutException("The close question opened no popup.");
    }

    /// <summary>Asserts exit code 0 and the two closing lines (the sample's and its plugin's) written while the demo
    /// job still ran,
    /// before the UI state was saved and before the job ended with the shutdown.</summary>
    /// <param name="settingsPath">The settings folder of the run.</param>
    /// <param name="core">The composition of the ended run.</param>
    /// <param name="code">The exit code.</param>
    /// <param name="probe">The closing work that removed the UI state file while the closing work ran.</param>
    /// <returns>A task.</returns>
    /// <remarks>The order is proven by sequence, never by comparing times: the log's clock and the file system's clock
    /// differ in
    /// precision (a file's write time can read a few milliseconds before a log line written earlier), so a time
    /// comparison failed
    /// now and then although the order was right.</remarks>
    private static async Task _AssertClosedInOrderAsync(string settingsPath, CoreComposition core, int code,
        UiStateProbe probe)
    {
        IReadOnlyList<string> lines = InProcessSample.LogLines(Path.Combine(settingsPath, "logs"));
        string all = string.Join('\n', lines);
        string[] sampleLines = [.. lines.Where(static line => line.Contains("Sample Application closed cleanly", StringComparison.Ordinal))];
        string[] pluginLines = [.. lines.Where(static line => line.Contains("Sample plugin closed cleanly", StringComparison.Ordinal))];
        JobSnapshot demo = core.Jobs.Read().Single(static job => job.Request.UiName == "Demo");
        bool savedAfter = File.Exists(Path.Combine(settingsPath, UiStateFile.FileName));

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(sampleLines.Length).IsEqualTo(1).Because(all);
        await Assert.That(pluginLines.Length).IsEqualTo(1).Because(all);

        // The sample's line counts the demo job as running, so the jobs were still usable and the job ended only after
        // the closing
        // work, by the shutdown; the plugin's names the theme of the UI state.
        await Assert.That(sampleLines[0]).Contains("1 running job");
        await Assert.That(pluginLines[0]).Contains("theme");
        await Assert.That(demo.EndReason).IsEqualTo(JobEndReason.Shutdown);

        // The probe removed the UI state file during the closing work; a file after the run was written after the
        // closing work ran.
        await Assert.That(probe.Ran).IsTrue();
        await Assert.That(savedAfter).IsTrue().Because("the UI state is saved after the closing work");
    }

    #endregion
}

/// <summary>A piece of closing work of a test: it removes the run's UI state file, so a file found after the run proves
/// that the UI state
/// was saved after the closing work ran.</summary>
/// <remarks>Thread safety: <see cref="Folder"/> is set on the test's thread before the stop and read on the closing
/// work's thread;
/// <see cref="Ran"/> the other way round; both go through <see cref="Volatile"/>.</remarks>
internal sealed class UiStateProbe
{
    /// <summary>The settings folder of the run, or null until the test knows it.</summary>
    private string? _Folder;

    /// <summary>1 once the probe ran with a folder.</summary>
    private int _Ran;

    /// <summary>The settings folder of the run, set before the run stops.</summary>
    public string? Folder
    {
        get => Volatile.Read(ref _Folder);
        set => Volatile.Write(ref _Folder, value);
    }

    /// <summary>Whether the probe ran during the closing work and removed the file (or found none).</summary>
    public bool Ran => Volatile.Read(ref _Ran) == 1;

    /// <summary>Adds the probe as closing work of the application.</summary>
    /// <param name="builder">The application's builder.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    public void AddTo(BaseApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Core.Closing.Add("test.uiStateProbe", _ => _RunAsync(), "Closing work tests");
    }

    /// <summary>Removes the UI state file of <see cref="Folder"/>; without a folder it records nothing, so the
    /// assertion fails.</summary>
    /// <returns>A completed task.</returns>
    private Task _RunAsync()
    {
        if (Folder is { } folder)
        {
            File.Delete(Path.Combine(folder, UiStateFile.FileName));
            Volatile.Write(ref _Ran, 1);
        }

        return Task.CompletedTask;
    }
}

/// <summary>A desktop shell whose window stays open until the test closes it; it opens nothing.</summary>
/// <remarks>Thread safety: <see cref="Run"/> blocks the run's calling thread on an event that <see cref="Close"/> sets
/// from the test.</remarks>
internal sealed class HeldShell : IDesktopShell, IDisposable
{
    /// <summary>Set when the person closes the main window.</summary>
    private readonly ManualResetEventSlim _Closed = new(false);

    /// <summary>Closes the main window: <see cref="Run"/> returns.</summary>
    public void Close() => _Closed.Set();

    /// <inheritdoc/>
    public bool TryCheckWebView([System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? missing)
    {
        missing = null;
        return true;
    }

    /// <inheritdoc/>
    /// <remarks>Bounded at 60 s, so a failed test never leaves the run's thread blocked.</remarks>
    public int Run(Uri startAddress, Func<ValueTask<bool>> confirmClose, CancellationToken stop)
    {
        _ = _Closed.Wait(TimeSpan.FromSeconds(60), CancellationToken.None);
        return 0;
    }

    /// <inheritdoc/>
    public void OpenWindow(Uri address, string title, Action closed)
    {
    }

    /// <inheritdoc/>
    public void Dispose() => _Closed.Dispose();
}

/// <summary>A built-in test plugin with three pieces of closing work: one never returns, one throws, one writes a
/// line.</summary>
[PluginEntry("test.closing", "Closing Test Plugin", "Closing work that hangs, throws, and succeeds.")]
public sealed class ClosingTestPlugin : ISamplePlugin
{
    /// <summary>The reason of the piece that throws.</summary>
    internal const string Reason = "the closing work failed on purpose";

    /// <summary>The line of the piece that succeeds.</summary>
    internal const string OkLine = "test closing work ran";

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        IMessageSink messages = builder.Messages;

        // Never returns and ignores its token: the shutdown must leave it after app.closingWait. The task holds no
        // thread.
        builder.AddClosingWork("test.closing.hang", static _ => new TaskCompletionSource().Task);
        builder.AddClosingWork("test.closing.throw", static _ => throw new InvalidOperationException(Reason));
        builder.AddClosingWork("test.closing.ok", _ =>
        {
            messages.Emit(MessageType.Info, string.Empty, OkLine);
            return Task.CompletedTask;
        });
    }
}
