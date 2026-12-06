// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>The desktop branch of a run with a recording shell: no shell, a shell that returns, an early failure, the
/// browser fallback.</summary>
[Category("Slow")] // Slow by design: whole applications in process.
public sealed class DesktopRunTests
{
    /// <summary>Seams for a run in process.</summary>
    /// <param name="output">The output.</param>
    /// <param name="error">The error.</param>
    /// <param name="browser">The browser seam.</param>
    /// <param name="started">The start notification.</param>
    /// <returns>The seams.</returns>
    private static HostSeams _Seams(StringWriter output, StringWriter error, NoBrowser browser,
        Action<RunningApp>? started = null) =>
        new(TextWriter.Synchronized(output), TextWriter.Synchronized(error), TextReader.Null, browser, TimeProvider
            .System, OwnsProcess: false,
            PortOverride: 0, IPAddress.Loopback, started);

    /// <summary>Replaces the sample's real desktop shell (it would open a native window in the test process) by a
    /// recording one.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="shell">The recording shell.</param>
    private static void _Replace(BaseApplicationBuilder builder, RecordingShell shell)
    {
        builder.Services.RemoveAll<IDesktopShell>();
        builder.Services.AddSingleton<IDesktopShell>(shell);
    }

    [Test]
    public async Task MissingShellExitsTwo()
    {
        using TempFolder folder = new();
        BaseApp app = InProcessSample.Build(folder.Combine("s"), static builder => builder.Services
            .RemoveAll<IDesktopShell>(), "--desktop");
        StringWriter error = new();
        int code = await Task.Run(() => app.RunAsync(_Seams(new(), error, new()), CancellationToken.None));

        await Assert.That(code).IsEqualTo(ExitCodes.Usage);
        await Assert.That(error.ToString()).Contains("builder.UseDesktop()");
    }

    [Test]
    public async Task ShellRunReturnStopsApplication()
    {
        using TempFolder folder = new();
        RecordingShell shell = new();
        BaseApp app = InProcessSample.Build(folder.Combine("s"), builder => _Replace(builder, shell), "--desktop");
        int code = await Task.Run(() => app.RunAsync(_Seams(new(), new(), new()), CancellationToken.None))
            .WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(code).IsEqualTo(ExitCodes.Done);
        await Assert.That(shell.Runs).IsEqualTo(1);
    }

    [Test]
    public async Task EarlyStartFailureDoesNotHang()
    {
        using TempFolder folder = new();
        string file = folder.Combine("not-a-folder.txt");
        await File.WriteAllTextAsync(file, "x");
        RecordingShell shell = new();
        BaseApp app = InProcessSample.Build(file, builder => _Replace(builder, shell), "--desktop");
        int code = await Task.Run(() => app.RunAsync(_Seams(new(), new(), new()), CancellationToken.None))
            .WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(code).IsEqualTo(ExitCodes.Failed);
        await Assert.That(shell.Runs).IsEqualTo(0);
    }

    [Test, Property("Card", "TEST-APP-DESKTOP")]
    public async Task MissingWebViewOpensBrowserWithOneWarning()
    {
        using TempFolder folder = new();
        RecordingShell shell = new(hasWebView: false);
        NoBrowser browser = new();
        TaskCompletionSource<RunningApp> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        BaseApp app = InProcessSample.Build(folder.Combine("s"), builder => _Replace(builder, shell), "--desktop");
        Task<int> run = Task.Run(() => app.RunAsync(_Seams(new(), new(), browser, running => started.TrySetResult(
            running)),
            CancellationToken.None));
        RunningApp running = await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        string[] warnings = [.. MessageReads.ReadAll(running.Composition.Messages)
            .Where(static entry => entry.Type == MessageType.Warning && entry.Text.StartsWith("No usable WebView", StringComparison
                .Ordinal))
            .Select(static entry => entry.Text)];
        running.Stop.Request();
        int code = await run.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(warnings).IsEquivalentTo(new[] { DesktopRun.WebViewMissingText("Microsoft Edge WebView2 Runtime", "Sample Application") });
        await Assert.That(browser.Opened).IsNotNull();
        await Assert.That(shell.Runs).IsEqualTo(0);
        await Assert.That(code).IsEqualTo(ExitCodes.Done);
    }
}

/// <summary>The page's close question of the desktop main window, against a running application.</summary>
[Category("Slow")] // Slow by design: a whole application in process.
public sealed class DesktopCloseFlowTests
{
    /// <summary>Starts the question and waits for its popup.</summary>
    /// <param name="sample">The application.</param>
    /// <returns>The pending answer and the popup.</returns>
    private static async Task<(Task<bool> Answer, OpenPopup Popup)> _AskAsync(InProcessSample sample)
    {
        DesktopCloseFlow flow = new(sample.Composition, sample.App.Services.GetRequiredService<WebRegistrations>(),
            sample.App.Services.GetRequiredService<ITexts<BaseTexts>>());
        Task<bool> answer = flow.ConfirmAsync().AsTask();
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(10))
        {
            if (sample.Composition.Popups.Stack.Value.Stack.FirstOrDefault(static popup => popup.TypeId
                == "base.closeQuestion") is { } popup)
            {
                return (answer, popup);
            }

            // A bounded wait: the question runs a command first, then opens the popup on the pool.
            await Task.Delay(10);
        }

        throw new TimeoutException("The close question opened no popup.");
    }

    [Test]
    public async Task ConfirmRunsAppExitWithUiOrigin()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        (Task<bool> answer, OpenPopup popup) = await _AskAsync(sample);
        (int status, JsonDocument body) = await sample.PostCommandAsync("ui.popup.answer",
            Invariant($"{{\"id\":{popup.Id.Value},\"button\":\"Close\",\"values\":{{}}}}"));
        body.Dispose();
        bool confirmed = await answer.WaitAsync(TimeSpan.FromSeconds(10));
        int code = await sample.Run.WaitAsync(TimeSpan.FromSeconds(30));
        CommandLogEntry exit = sample.Composition.Commands.Log.Read().First(static entry => entry.Name == "app.exit" && !entry
            .ParametersJson.Contains("dryRun"));

        await Assert.That(status).IsEqualTo(200);
        await Assert.That(confirmed).IsTrue();
        await Assert.That(code).IsEqualTo(ExitCodes.Done);
        await Assert.That(exit.Origin).IsEqualTo(CommandOrigin.Ui);
    }

    [Test]
    public async Task KeepOpenReturnsFalse()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        (Task<bool> answer, OpenPopup popup) = await _AskAsync(sample);
        (int status, JsonDocument body) = await sample.PostCommandAsync("ui.popup.cancel", Invariant($"{{\"id\":{popup.Id.Value}}}"));
        body.Dispose();
        bool confirmed = await answer.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(status).IsEqualTo(200);
        await Assert.That(confirmed).IsFalse();
        await Assert.That(sample.Run.IsCompleted).IsFalse();
    }

    [Test]
    public async Task QuestionListsRunningJob()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        (int started, JsonDocument job) = await sample.PostCommandAsync("sample.job.count", "{\"to\":0,\"stepMilliseconds\":100}");
        job.Dispose();
        (Task<bool> answer, OpenPopup popup) = await _AskAsync(sample);
        (_, JsonDocument cancel) = await sample.PostCommandAsync("ui.popup.cancel", Invariant($"{{\"id\":{popup.Id.Value}}}"));
        cancel.Dispose();
        _ = await answer.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(started).IsEqualTo(200);
        await Assert.That(popup.ParametersJson).Contains("1 running job");
        await Assert.That(popup.ParametersJson).Contains("Close Sample Application?");
    }

    [Test]
    public async Task SectionsListEachGroupOnce()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        // The sample's own plugin raised the counter and ran a warm-up job during its start: both are over before the
        // question. The
        // counter is set to 1 (reset, then add), so the sample's own close line, which shows only above 0, names a
        // known value.
        await sample.WaitJobsEndedAsync();
        (_, JsonDocument reset) = await sample.PostCommandAsync("sample.counter.reset", "{}");
        reset.Dispose();
        (_, JsonDocument added) = await sample.PostCommandAsync("sample.counter.add", "{\"amount\":1}");
        added.Dispose();
        (Task<bool> answer, OpenPopup popup) = await _AskAsync(sample);
        (_, JsonDocument cancel) = await sample.PostCommandAsync("ui.popup.cancel", Invariant($"{{\"id\":{popup.Id.Value}}}"));
        cancel.Dispose();
        _ = await answer.WaitAsync(TimeSpan.FromSeconds(10));
        using JsonDocument parameters = JsonDocument.Parse(popup.ParametersJson);
        static string Text(JsonElement section, string member) => section.GetProperty(member).ToString();
        string[] sections = [.. parameters.RootElement.GetProperty("sections").EnumerateArray()
            .Where(static section => Text(section, "kind") != "agents")
            .Select(static section => Invariant(
                $"{Text(section, "kind")}: {Text(section, "title")}: {Text(section, "consequence")}"))];

        // The harness's REST client is an agent and has its own section; besides it only the sample's own close line,
        // once: no job runs
        // and no other window is open, so neither has a section.
        await Assert.That(sections).IsEquivalentTo(["closeLine: Sample Application: The counter value 1 is not kept"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task QuestionIsTheApplicationWidePopupOfNoPage()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        (Task<bool> answer, OpenPopup popup) = await _AskAsync(sample);
        CommandLogEntry[] opens = [.. sample.Composition.Commands.Log.Read().Where(static entry => entry.Name == "ui.popup.open")];
        (_, JsonDocument cancel) = await sample.PostCommandAsync("ui.popup.cancel", Invariant($"{{\"id\":{popup.Id.Value}}}"));
        cancel.Dispose();

        await Assert.That(popup.Page).IsNull();
        await Assert.That(opens).IsEmpty();
        await Assert.That(await answer.WaitAsync(TimeSpan.FromSeconds(10))).IsFalse();
    }

    [Test]
    public async Task PopupLimitClosesWithWarning()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: ["--set", "ui.popupsOpen=1"]);
        await sample.AcceptLicensesAsync();
        (int opened, JsonDocument open) = await sample.PostCommandAsync("ui.popup.open",
            "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Alpha\"}}");
        open.Dispose();
        DesktopCloseFlow flow = new(sample.Composition, sample.App.Services.GetRequiredService<WebRegistrations>(),
            sample.App.Services.GetRequiredService<ITexts<BaseTexts>>());
        bool closed = await flow.ConfirmAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        int code = await sample.Run.WaitAsync(TimeSpan.FromSeconds(30));
        bool warned = MessageReads.ReadAll(sample.Composition.Messages)
            .Any(static entry => entry.Type == MessageType.Warning && entry.Text.StartsWith("Closed without the question", StringComparison
                .Ordinal));

        await Assert.That(opened).IsEqualTo(200);
        await Assert.That(closed).IsTrue();
        await Assert.That(warned).IsTrue();
        await Assert.That(code).IsEqualTo(ExitCodes.Done);
    }

    #region Answers Keep and Review

    /// <summary>Answers the open close question over REST and waits for the flow's answer.</summary>
    /// <param name="sample">The application.</param>
    /// <param name="answer">The flow's pending answer.</param>
    /// <param name="popup">The question.</param>
    /// <param name="button">The button, for example <c>Review</c>.</param>
    /// <param name="values">The values as JSON.</param>
    /// <returns>The HTTP status of the answer and the flow's answer.</returns>
    private static async Task<(int Status, bool Closed)> _AnswerAsync(InProcessSample sample, Task<bool> answer,
        OpenPopup popup, string button,
        string values)
    {
        (int status, JsonDocument body) = await sample.PostCommandAsync("ui.popup.answer",
            Invariant($"{{\"id\":{popup.Id.Value},\"button\":\"{button}\",\"values\":{values}}}"));
        body.Dispose();
        return (status, await answer.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    /// <summary>The members of the open page's parameters as <c>name=value</c>, in their order; empty without
    /// parameters.</summary>
    /// <param name="sample">The application.</param>
    /// <returns>The members.</returns>
    private static string[] _OpenParameters(InProcessSample sample)
    {
        if (sample.Composition.Pages.OpenPage.Value.ParametersJson is not { } json)
        {
            return [];
        }

        using JsonDocument parameters = JsonDocument.Parse(json);
        return [.. parameters.RootElement.EnumerateObject().Where(static member => member.Value.ValueKind
            != JsonValueKind.Null)
            .Select(static member => member.Name + "=" + member.Value.ToString())];
    }

    /// <summary>The texts of the Warnings of the source <c>Desktop</c>.</summary>
    /// <param name="sample">The application.</param>
    /// <returns>The texts, oldest first.</returns>
    private static string[] _DesktopWarnings(InProcessSample sample) => [.. MessageReads.ReadAll(sample.Composition
        .Messages)
        .Where(static entry => entry.Type == MessageType.Warning && entry.Source == "Desktop").Select(static entry => entry
            .Text)];

    [Test]
    public async Task KeepAnswerReturnsFalseAndKeepsThePage()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        PageRef before = sample.Composition.Pages.OpenPage.Value;
        (Task<bool> answer, OpenPopup popup) = await _AskAsync(sample);

        (int status, bool closed) = await _AnswerAsync(sample, answer, popup, BasePopups.KeepButton, "{}");

        await Assert.That(status).IsEqualTo(200);
        await Assert.That(closed).IsFalse();
        await Assert.That(sample.Run.IsCompleted).IsFalse();
        await Assert.That(sample.Composition.Pages.OpenPage.Value).IsEqualTo(before);
    }

    [Test]
    public async Task ReviewOpensSettingsOnTheTabWithItsFirstEditedKey()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        (_, JsonDocument set) = await sample.PostCommandAsync("settings.set", "{\"scope\":\"profile\",\"key\":\"ui.theme\",\"value\":\"light\"}");
        set.Dispose();
        (Task<bool> answer, OpenPopup popup) = await _AskAsync(sample);

        (int status, bool closed) = await _AnswerAsync(sample, answer, popup, BasePopups.ReviewButton, "{\"tab\":\"profile\"}");

        await Assert.That(status).IsEqualTo(200);
        await Assert.That(closed).IsFalse();
        await Assert.That(sample.Run.IsCompleted).IsFalse();
        await Assert.That(popup.ParametersJson).Contains("\"firstKey\":\"ui.theme\"");
        await Assert.That(sample.Composition.Pages.OpenPage.Value.Id).IsEqualTo("settings");
        await Assert.That(_OpenParameters(sample)).IsEquivalentTo(["tab=profile", "search=ui.theme"]);
    }

    [Test]
    public async Task ReviewOfATabTheQuestionDidNotListOpensItWithoutSearch()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        (Task<bool> answer, OpenPopup popup) = await _AskAsync(sample);

        (_, bool closed) = await _AnswerAsync(sample, answer, popup, BasePopups.ReviewButton, "{\"tab\":\"profile\"}");

        await Assert.That(closed).IsFalse();
        await Assert.That(sample.Composition.Pages.OpenPage.Value.Id).IsEqualTo("settings");
        await Assert.That(_OpenParameters(sample)).IsEquivalentTo(["tab=profile"]);
        await Assert.That(_DesktopWarnings(sample)).IsEmpty();
    }

    [Test]
    public async Task ReviewWithoutATabOpensSettingsOnItsFirstTab()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        (Task<bool> answer, OpenPopup popup) = await _AskAsync(sample);

        (_, bool closed) = await _AnswerAsync(sample, answer, popup, BasePopups.ReviewButton, "{}");

        await Assert.That(closed).IsFalse();
        await Assert.That(sample.Composition.Pages.OpenPage.Value.Id).IsEqualTo("settings");
        await Assert.That(_OpenParameters(sample)).IsEmpty();
    }

    [Test]
    public async Task ReviewOfAGoneTabOpensTheFirstTabWithItsSentence()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        (Task<bool> answer, OpenPopup popup) = await _AskAsync(sample);

        (_, bool closed) = await _AnswerAsync(sample, answer, popup, BasePopups.ReviewButton, "{\"tab\":\"counter:99\"}");

        await Assert.That(closed).IsFalse();
        await Assert.That(sample.Composition.Pages.OpenPage.Value.Id).IsEqualTo("settings");
        await Assert.That(_OpenParameters(sample)).IsEmpty();
        await Assert.That(_DesktopWarnings(sample)).IsEquivalentTo(["There is no settings tab \"counter:99\"."]);
    }

    [Test]
    public async Task ReviewWithSettingsHiddenWarnsAndKeepsTheRun()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(static builder => builder.Pages.Hide("settings"));
        await sample.AcceptLicensesAsync();
        PageRef before = sample.Composition.Pages.OpenPage.Value;
        (Task<bool> answer, OpenPopup popup) = await _AskAsync(sample);

        (_, bool closed) = await _AnswerAsync(sample, answer, popup, BasePopups.ReviewButton, "{\"tab\":\"profile\"}");
        string[] warnings = _DesktopWarnings(sample);

        await Assert.That(closed).IsFalse();
        await Assert.That(sample.Run.IsCompleted).IsFalse();
        await Assert.That(sample.Composition.Pages.OpenPage.Value).IsEqualTo(before);
        await Assert.That(warnings.Length).IsEqualTo(1);
        await Assert.That(warnings[0]).StartsWith("The review could not open Settings: ");
    }

    [Test]
    public async Task AgentOpenOfAnUnshowableQuestionIsRefused()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        (int status, JsonDocument body) = await sample.PostCommandAsync("ui.popup.open", "{\"type\":\"base.closeQuestion\",\"parameters\":{\"title\":\"Close?\","
            + "\"sections\":[],\"lost\":[{\"tab\":\"profile\",\"tabName\":\"Profile\",\"count\":0,\"firstKey\":\"ui.theme\"}],\"saved\":[]}}");
        using JsonDocument answer = body;
        JsonElement error = answer.RootElement.GetProperty("error");

        await Assert.That(status).IsEqualTo(400);
        await Assert.That(error.GetProperty("parameter").GetString()).IsEqualTo("lost");
        await Assert.That(sample.Composition.Popups.Stack.Value.Stack.Count).IsEqualTo(0);
    }

    #endregion
}

/// <summary>The copy of a close report into the parameters of the close question
/// (<see cref="DesktopCloseFlow.ToQuestion"/>).</summary>
public sealed class DesktopCloseFlowCodeTests
{
    [Test]
    public async Task EveryMemberIsCopiedInOrder()
    {
        CloseReport report = new(2, [new CloseImpactLine("Sample Application", "The counter value 3 is not kept")],
            [new CloseSection("jobs", 2, "2 running jobs", "Cancelled.", ["a", "b"]), new CloseSection("windows", 1, "1 other window", "Closed.", [])],
            [new CloseLost("profile", "Profile", 2, "ui.theme"), new CloseLost("counter:1", "1 Front door", 1, "sample.counter.step")], ["The open page"]);

        CloseQuestionParameters question = DesktopCloseFlow.ToQuestion("Close Sample?", report);

        await Assert.That(question.Title).IsEqualTo("Close Sample?");
        await Assert.That(question.Sections).IsEquivalentTo(
            [new CloseQuestionSection("jobs", 2, "2 running jobs", "Cancelled.", report.Sections[0].Items),
                new CloseQuestionSection("windows", 1, "1 other window", "Closed.", report.Sections[1].Items)], CollectionOrdering.Matching);
        await Assert.That(question.Lost).IsEquivalentTo(
            [new CloseQuestionLost("profile", "Profile", 2, "ui.theme"), new CloseQuestionLost("counter:1", "1 Front door", 1, "sample.counter.step")],
            CollectionOrdering.Matching);
        await Assert.That(question.Saved).IsEquivalentTo(["The open page"]);
    }

    [Test]
    public async Task EmptyReportGivesEmptyLists()
    {
        CloseQuestionParameters question = DesktopCloseFlow.ToQuestion("Close Sample?", new CloseReport(0, [], [], [], []));

        await Assert.That(question.Sections).IsEmpty();
        await Assert.That(question.Lost).IsEmpty();
        await Assert.That(question.Saved).IsEmpty();
    }

    [Test]
    public async Task NullArgumentsThrow()
    {
        CloseReport report = new(0, [], [], [], []);

        await Assert.That(() => DesktopCloseFlow.ToQuestion(null!, report))
            .Throws<ArgumentNullException>(); // Null: the case under test.
        await Assert.That(() => DesktopCloseFlow.ToQuestion("Close?", null!))
            .Throws<ArgumentNullException>(); // Null: the case under test.
    }
}
