// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>The command journal: masked lines, rotation, the file limit, and the replay through the pipeline.</summary>
internal sealed class CommandJournalTests
{
    #region Helpers

    /// <summary>The default call options.</summary>
    private static readonly CommandCallOptions _Default = new();

    /// <summary>A command whose parameters hold a secret.</summary>
    private static readonly CommandDefinition<LoginParameters, Done> _SecretSet = new("test.secret.set", "Stores a secret.", CommandKind.Change);

    /// <summary>A command a replay must not run.</summary>
    private static readonly CommandDefinition<NoParameters, Done> _ReplayDenied = new("test.replay.denied", "Is not replayed.", CommandKind.Change,
        deniedOrigins: CommandOrigins.Replay, deniedHint: "the application window");

    /// <summary>A pipeline with the base fixture commands, the base command families, and the two journal
    /// fixtures.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="commands">The fixture commands.</param>
    /// <param name="deniedRuns">Counts the runs of <c>test.replay.denied</c>.</param>
    /// <returns>The pipeline.</returns>
    private static CommandPipeline _Pipeline(CoreHarness harness, TestCommands commands, StrongBox<int>? deniedRuns =
        null)
    {
        commands.RegisterBase(harness.Commands);
        harness.RegisterBaseCommands();
        harness.Commands.Add(_SecretSet, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())), "Test Owner");
        harness.Commands.Add(_ReplayDenied, (_, _) =>
        {
            if (deniedRuns is not null)
            {
                _ = Interlocked.Increment(ref deniedRuns.Value);
            }

            return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
        }, "Test Owner");
        return harness.BuildPipeline();
    }

    /// <summary>Runs a command from JSON with origin Mcp.</summary>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="name">The name.</param>
    /// <param name="json">The parameters.</param>
    /// <param name="options">The options, or the default.</param>
    /// <returns>The answer.</returns>
    private static ValueTask<JsonCommandAnswer> _Run(CommandPipeline pipeline, string name, string json = "{}",
        CommandCallOptions? options = null) =>
        pipeline.RunJsonAsync(name, Encoding.UTF8.GetBytes(json), CommandOrigin.Mcp, options ?? _Default,
            CancellationToken.None);

    /// <summary>Writes a journal file of the given lines into the harness folder.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="lines">The lines.</param>
    /// <returns>The path.</returns>
    private static string _JournalFile(CoreHarness harness, params string[] lines)
    {
        string path = Path.Combine(harness.Folder, Invariant($"replay-{Guid.NewGuid():N}.jsonl"));
        File.WriteAllText(path, string.Join('\n', lines) + "\n");
        return path;
    }

    /// <summary>A line of exactly <paramref name="bytes"/> bytes including its line end.</summary>
    /// <param name="bytes">The size.</param>
    /// <returns>The line.</returns>
    private static byte[] _Line(int bytes)
    {
        byte[] line = new byte[bytes];
        line.AsSpan().Fill((byte)'x');
        line[^1] = (byte)'\n';
        return line;
    }

    /// <summary>Writes lines straight into the journal writer and waits until they are on disk.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="count">How many lines.</param>
    /// <param name="bytes">The size of each line.</param>
    /// <returns>A task that completes after the flush.</returns>
    private static async Task _WriteLines(CoreHarness harness, int count, int bytes)
    {
        for (int index = 0; index < count; index++)
        {
            await harness.Journal.WriteAsync(_Line(bytes));
        }

        await harness.Journal.FlushAsync();
    }

    /// <summary>Reads a journal file that the writer still holds open for writing.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The text.</returns>
    private static string _ReadShared(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>The journal files of the harness, sorted by name.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The paths.</returns>
    private static string[] _Files(CoreHarness harness) => [.. Directory.GetFiles(harness.JournalFolder, "*.jsonl").Order(
        StringComparer.Ordinal)];

    /// <summary>The messages of one type and source.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="type">The type.</param>
    /// <returns>The entries.</returns>
    private static MessageEntry[] _Of(CoreHarness harness, MessageType type) =>
        [.. harness.Messages.Read().Where(entry => entry.Type == type && entry.Source == "commands")];

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-CMD-SECRETS")]
    public async Task SecretsAreMaskedInLogAndJournal()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());
        harness.Set(BaseSettings.CommandsJournalEnabled, "true");

        JsonCommandAnswer answer = await _Run(pipeline, "test.secret.set", "{\"user\":\"ann\",\"password\":\"Hunter2!x\"}");
        await harness.Journal.FlushAsync();

        await Assert.That(answer.Ok).IsTrue();
        CommandLogEntry entry = pipeline.Log.Read()[0];
        await Assert.That(entry.ParametersJson).IsEqualTo("{\"user\":\"ann\",\"password\":\"***\"}");
        string journal = _ReadShared(Expect.NotNull(harness.Journal.CurrentFile));
        await Assert.That(journal).Contains("\"parameters\":{\"user\":\"ann\",\"password\":\"***\"}");
        await Assert.That(journal).DoesNotContain("Hunter2!x");
        await Assert.That(pipeline.Log.Read().Any(static item => item.ParametersJson.Contains("Hunter2!x", StringComparison
            .Ordinal))).IsFalse();
    }

    [Test, Property("Card", "TEST-CMD-LIMIT-JOURNAL-BYTES")]
    [Category("Slow")] // Slow by design: writes about 330 KiB of journal lines to disk.
    public async Task FileSizeRotatesWithOneInfo()
    {
        await using (CoreHarness harness = new())
        {
            harness.SetLimit(BaseAppLimits.CommandsJournalFileSize, "64 KiB");

            // 64 lines of 1 KiB fill the first file exactly; the next line opens the second file.
            await _WriteLines(harness, 64, 1_024);
            string first = Expect.NotNull(harness.Journal.CurrentFile);
            await _WriteLines(harness, 1, 1_024);

            await Assert.That(new FileInfo(first).Length).IsEqualTo(65_536);
            await Assert.That(harness.Journal.CurrentFile).IsNotEqualTo(first);
            await Assert.That(new FileInfo(Expect.NotNull(harness.Journal.CurrentFile)).Length).IsEqualTo(1_024);

            // A second rotation of the run adds no second Info.
            await _WriteLines(harness, 64, 1_024);
            MessageEntry info = _Of(harness, MessageType.Info).Single();
            await Assert.That(info.Text).Contains("(setting commands.journalFileSize)");
        }

        await using (CoreHarness off = new())
        {
            off.SetLimit(BaseAppLimits.CommandsJournalFileSize, "off");

            await _WriteLines(off, 200, 1_024);

            await Assert.That(_Files(off).Length).IsEqualTo(1);
            await Assert.That(new FileInfo(_Files(off)[0]).Length).IsEqualTo(204_800);
        }
    }

    [Test, Property("Card", "TEST-CMD-LIMIT-JOURNAL-FILES")]
    [Category("Slow")] // Slow by design: writes about 500 KiB of journal lines to disk across rotations.
    public async Task FilesLimitDeletesOldestOwnFile()
    {
        await using (CoreHarness harness = new())
        {
            harness.SetLimit(BaseAppLimits.CommandsJournalFiles, "2");
            harness.SetLimit(BaseAppLimits.CommandsJournalFileSize, "64 KiB");
            string foreign = Path.Combine(harness.JournalFolder, "journal-20200101-000000-1.jsonl");
            _ = Directory.CreateDirectory(harness.JournalFolder);
            await File.WriteAllTextAsync(foreign, "{}\n");

            // Two files: 64 full lines, then one more.
            await _WriteLines(harness, 64, 1_024);
            string firstOwn = Expect.NotNull(harness.Journal.CurrentFile);
            await _WriteLines(harness, 1, 1_024);
            int ownAfterTwo = _Files(harness).Length - 1;
            bool warnedBefore = _Of(harness, MessageType.Warning).Length > 0;

            // One more rotation deletes the oldest own file.
            await _WriteLines(harness, 64, 1_024);

            await Assert.That(ownAfterTwo).IsEqualTo(2);
            await Assert.That(warnedBefore).IsFalse();
            await Assert.That(_Files(harness).Length - 1).IsEqualTo(2);
            await Assert.That(File.Exists(firstOwn)).IsFalse();
            await Assert.That(File.Exists(foreign)).IsTrue();
            await Assert.That(File.Exists(Expect.NotNull(harness.Journal.CurrentFile))).IsTrue();
            MessageEntry warning = _Of(harness, MessageType.Warning).Single();
            await Assert.That(warning.Text).Contains("Limit: 2 (setting commands.journalFiles)");
        }

        await using (CoreHarness off = new())
        {
            off.SetLimit(BaseAppLimits.CommandsJournalFiles, "off");
            off.SetLimit(BaseAppLimits.CommandsJournalFileSize, "64 KiB");

            // Five rotations: 6 × 64 lines.
            await _WriteLines(off, 6 * 64, 1_024);

            await Assert.That(_Files(off).Length).IsEqualTo(6);
        }
    }

    [Test, Property("Card", "TEST-CMD-REPLAY")]
    public async Task ReplayRunsLinesInOrderWithOriginReplay()
    {
        await using CoreHarness recorder = new();
        CommandPipeline recording = _Pipeline(recorder, new());
        recorder.Set(BaseSettings.CommandsJournalEnabled, "true");
        _ = await _Run(recording, "sample.counter.add", "{\"amount\":1}");
        _ = await _Run(recording, "sample.counter.add", "{\"amount\":1}");
        await recorder.Journal.FlushAsync();
        string path = Expect.NotNull(recorder.Journal.CurrentFile);

        // A fresh pipeline on a new folder replays the file.
        await using CoreHarness fresh = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(fresh, commands);
        CommandResult<ReplayResult> result = await pipeline.RunAsync(JournalCommands.Replay,
            new JournalReplayParameters(path), CommandOrigin.Mcp,
            _Default, CancellationToken.None);

        await Assert.That(result.IsOk).IsTrue();
        await Assert.That(result.Value!.Replayed).IsEqualTo(2);
        await Assert.That(result.Value.Total).IsEqualTo(2);
        await Assert.That(result.Value.Summary).IsEqualTo("2 of 2 commands replayed");
        await Assert.That(commands.Counter).IsEqualTo(2);
        CommandLogEntry[] added = [.. pipeline.Log.Read().Where(static entry => entry.Name == "sample.counter.add").Reverse()];
        await Assert.That(added.Length).IsEqualTo(2);
        await Assert.That(added.All(static entry => entry.Origin == CommandOrigin.Replay)).IsTrue();
        await Assert.That(added[0].Sequence).IsLessThan(added[1].Sequence);
    }

    [Test, Property("Card", "TEST-CMD-REPLAY-STOP")]
    public async Task ReplayStopsAtFirstRefusedLine()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands);
        string path = _JournalFile(harness,
            "{\"name\":\"sample.counter.add\",\"parameters\":{\"amount\":1}}",
            "{\"name\":\"sample.counter.add\",\"parameters\":{\"amount\":\"x\"}}",
            "{\"name\":\"sample.counter.add\",\"parameters\":{\"amount\":5}}");

        ReplayResult result = await pipeline.Journal.ReplayAsync(path, CancellationToken.None);

        await Assert.That(commands.Counter).IsEqualTo(1);
        await Assert.That(result.Replayed).IsEqualTo(1);
        await Assert.That(result.Total).IsEqualTo(3);
        await Assert.That(result.StoppedAtLine).IsEqualTo(2);
        await Assert.That(result.StoppedCommand).IsEqualTo("sample.counter.add");
        await Assert.That(result.StoppedError!.Value.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(result.StoppedError.Value.Parameter).IsEqualTo("amount");
        await Assert.That(result.Summary).StartsWith("1 of 3 commands replayed, stopped at line 2: ");
    }

    [Test, Property("Card", "TEST-CMD-REPLAY-HOSTILE")]
    public async Task ForeignJournalPassesGateOriginAndParsing()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        StrongBox<int> deniedRuns = new();
        CommandPipeline pipeline = _Pipeline(harness, commands, deniedRuns);
        string add = _JournalFile(harness, "{\"name\":\"sample.counter.add\",\"parameters\":{\"amount\":1}}");
        string broken = _JournalFile(harness, "{\"name\":");
        string denied = _JournalFile(harness, "{\"name\":\"test.replay.denied\",\"parameters\":{}}");

        harness.Gate.Set(false);
        ReplayResult closed = await pipeline.Journal.ReplayAsync(add, CancellationToken.None);
        harness.Gate.Set(true);
        ReplayResult malformed = await pipeline.Journal.ReplayAsync(broken, CancellationToken.None);
        ReplayResult notAllowed = await pipeline.Journal.ReplayAsync(denied, CancellationToken.None);

        await Assert.That(closed.StoppedAtLine).IsEqualTo(1);
        await Assert.That(closed.StoppedError!.Value.Code).IsEqualTo(CommandErrorCode.LicenseNotAccepted);
        await Assert.That(commands.Counter).IsEqualTo(0);
        await Assert.That(malformed.StoppedAtLine).IsEqualTo(1);
        await Assert.That(malformed.StoppedError!.Value.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(notAllowed.StoppedError!.Value.Code).IsEqualTo(CommandErrorCode.NotAllowed);
        await Assert.That(deniedRuns.Value).IsEqualTo(0);
    }

    #endregion

    #region Code tests

    [Test]
    public async Task SecondDeletionOfTheRunEmitsNoWarning()
    {
        await using CoreHarness harness = new();
        harness.SetLimit(BaseAppLimits.CommandsJournalFiles, "1");
        harness.SetLimit(BaseAppLimits.CommandsJournalFileSize, "64 KiB");

        // Four files with the limit at one: three deletions.
        await _WriteLines(harness, 3 * 64 + 1, 1_024);

        await Assert.That(_Files(harness).Length).IsEqualTo(1);
        MessageEntry warning = _Of(harness, MessageType.Warning).Single();
        await Assert.That(warning.Text).Contains("(setting commands.journalFiles)");
    }

    [Test]
    public async Task ReadAndDryRunNotJournaledAndReplayedLinesJournaled()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());
        string replayed = _JournalFile(harness, "{\"name\":\"sample.counter.add\",\"parameters\":{\"amount\":3}}");

        // Off: nothing is written.
        _ = await _Run(pipeline, "sample.counter.add", "{\"amount\":1}");
        await harness.Journal.FlushAsync();
        string? whileOff = harness.Journal.CurrentFile;

        harness.Set(BaseSettings.CommandsJournalEnabled, "true");
        _ = await _Run(pipeline, "sample.counter.add", "{\"amount\":2}");
        _ = await _Run(pipeline, "sample.counter.read");
        _ = await _Run(pipeline, "test.items.clean", options: new CommandCallOptions(DryRun: true));
        _ = await _Run(pipeline, "sample.counter.fail");
        _ = await pipeline.Journal.ReplayAsync(replayed, CancellationToken.None);
        await harness.Journal.FlushAsync();

        await Assert.That(whileOff).IsNull();
        string[] lines = _ReadShared(Expect.NotNull(harness.Journal.CurrentFile)).Split((char)0x0A, StringSplitOptions
            .RemoveEmptyEntries);
        await Assert.That(lines.Length).IsEqualTo(2);
        await Assert.That(lines[0]).Contains("\"origin\":\"mcp\",\"target\":null,\"name\":\"sample.counter.add\",\"confirm\":false,\"parameters\":{\"amount\":2}}");
        await Assert.That(lines[1]).Contains("\"origin\":\"replay\",\"target\":null,\"name\":\"sample.counter.add\",\"confirm\":false,\"parameters\":{\"amount\":3}}");
    }

    [Test, Property("Card", "TEST-CMD-JOURNAL-REPLAY")]
    public async Task ReplayOfTheCurrentJournalRunsOnlyTheCountedLinesAndIsNotJournaledItself()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());
        harness.Set(BaseSettings.CommandsJournalEnabled, "true");
        _ = await _Run(pipeline, "sample.counter.add", "{\"amount\":1}");
        _ = await _Run(pipeline, "sample.counter.add", "{\"amount\":1}");
        await harness.Journal.FlushAsync();
        string current = Expect.NotNull(harness.Journal.CurrentFile);

        // The replay command through the pipeline: its two lines are journaled again, the replay itself is not.
        JsonCommandAnswer answer = await _Run(pipeline, "journal.replay", JsonSerializer.Serialize(new { path = current }));
        await harness.Journal.FlushAsync();

        await Assert.That(answer.Ok).IsTrue();
        await Assert.That(answer.ResultJson).Contains("\"replayed\":2,\"total\":2");
        string[] lines = _ReadShared(current).Split((char)0x0A, StringSplitOptions.RemoveEmptyEntries);
        await Assert.That(lines.Length).IsEqualTo(4);
        await Assert.That(lines.Count(static line => line.Contains("\"name\":\"journal.replay\"", StringComparison.Ordinal))).IsEqualTo(0);
        await Assert.That(lines[2]).Contains("\"origin\":\"replay\",\"target\":null,\"name\":\"sample.counter.add\"");
        await Assert.That(lines[3]).Contains("\"origin\":\"replay\",\"target\":null,\"name\":\"sample.counter.add\"");
    }

    [Test]
    public async Task AReplayLineWithAMaskedSecretStopsTheReplay()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());
        string masked = _JournalFile(harness,
            "{\"name\":\"test.app.login\",\"parameters\":{\"user\":\"ann\",\"password\":\"real\"}}",
            "{\"name\":\"test.app.login\",\"parameters\":{\"user\":\"ann\",\"password\":\"***\"}}");

        ReplayResult result = await pipeline.Journal.ReplayAsync(masked, CancellationToken.None);

        await Assert.That(result.Replayed).IsEqualTo(1);
        await Assert.That(result.StoppedAtLine).IsEqualTo(2);
        await Assert.That(result.StoppedError?.Code).IsEqualTo(CommandErrorCode.InvalidState);
        await Assert.That(result.StoppedError?.Message)
            .IsEqualTo("Line 2 holds the masked secret password of test.app.login; run that command again by hand.");
    }

    [Test]
    public async Task ReplayStartedByAnAgentRunsNoCommandDeniedToAgents()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        int runs = 0;
        CommandDefinition<NoParameters, Done> agentDenied = new("test.agent.denied", "Not for agents.", CommandKind.Change,
            deniedOrigins: CommandOrigins.Mcp | CommandOrigins.Rest, deniedHint: "the application window");
        harness.Commands.Add(agentDenied, (_, _) =>
        {
            _ = Interlocked.Increment(ref runs);
            return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
        }, "Test Owner");
        CommandPipeline pipeline = _Pipeline(harness, commands);
        string path = _JournalFile(harness, "{\"name\":\"test.agent.denied\",\"parameters\":{}}");
        JournalReplayParameters replay = new(path);

        CommandResult<ReplayResult> byAgent = await pipeline.RunAsync(JournalCommands.Replay, replay, CommandOrigin.Mcp,
            _Default, CancellationToken.None);
        CommandResult<ReplayResult> byPerson = await pipeline.RunAsync(JournalCommands.Replay, replay, CommandOrigin.Ui,
            _Default, CancellationToken.None);

        await Assert.That(byAgent.Value!.StoppedError).IsEqualTo(new CommandError(CommandErrorCode.NotAllowed,
            "test.agent.denied is not allowed in a replay started from Mcp; use the application window."));
        await Assert.That(byPerson.Value!.Summary).IsEqualTo("1 of 1 commands replayed");
        await Assert.That(Volatile.Read(ref runs)).IsEqualTo(1);
    }

    [Test]
    public async Task WriteFailureTurnsTheJournalOffAndTheQueueKeepsDraining()
    {
        await using CoreHarness harness = new();

        // A file where the journal folder should be: the first line cannot open its file.
        await File.WriteAllTextAsync(harness.JournalFolder, "not a folder");
        await _WriteLines(harness, 2_000, 16).WaitAsync(TimeSpan.FromSeconds(30));
        harness.Set(BaseSettings.CommandsJournalEnabled, "true");

        await Assert.That(harness.Journal.Enabled).IsFalse();
        await Assert.That(harness.Journal.CurrentFile).IsNull();
        MessageEntry warning = _Of(harness, MessageType.Warning).Single();
        await Assert.That(warning.Text).EndsWith("the journal is off for this run.");
    }

    [Test]
    public async Task RelativePathRefused()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());

        JsonCommandAnswer answer = await _Run(pipeline, "journal.replay", "{\"path\":\"journal.jsonl\"}");
        ReplayResult direct = await pipeline.Journal.ReplayAsync("journal.jsonl", CancellationToken.None);

        await Assert.That(Expect.Error(answer)).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "The journal path must be fully qualified: journal.jsonl.", "path"));
        await Assert.That(direct.StoppedAtLine).IsEqualTo(0);
        await Assert.That(direct.StoppedError!.Value.Parameter).IsEqualTo("path");
    }

    [Test]
    public async Task MissingFileStopsAtLineZero()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = _Pipeline(harness, new());
        string path = Path.Combine(harness.Folder, "missing.jsonl");

        CommandResult<ReplayResult> result = await pipeline.RunAsync(JournalCommands.Replay,
            new JournalReplayParameters(path), CommandOrigin.Mcp,
            _Default, CancellationToken.None);

        await Assert.That(result.IsOk).IsTrue();
        await Assert.That(result.Value!.StoppedAtLine).IsEqualTo(0);
        await Assert.That(result.Value.StoppedError!.Value.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(result.Value.StoppedError.Value.Message).StartsWith(Invariant($"The journal {path} cannot be read: "));
    }

    [Test]
    public async Task MalformedLineStops()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands);
        string path = _JournalFile(harness, "{\"name\":\"sample.counter.add\",\"parameters\":{\"amount\":1}}", "not json",
            "{\"name\":\"sample.counter.add\",\"parameters\":{\"amount\":1}}");

        ReplayResult result = await pipeline.Journal.ReplayAsync(path, CancellationToken.None);

        await Assert.That(result.Replayed).IsEqualTo(1);
        await Assert.That(result.StoppedAtLine).IsEqualTo(2);
        await Assert.That(result.StoppedError).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters, "Line 2 is not a journal line."));
        await Assert.That(commands.Counter).IsEqualTo(1);
    }

    [Test]
    public async Task ReplayDoesNotWaitForItsOwnQueue()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        CommandPipeline pipeline = _Pipeline(harness, commands);
        string path = _JournalFile(harness, "{\"name\":\"sample.counter.add\",\"parameters\":{\"amount\":4}}", "",
            "{\"name\":\"sample.counter.add\",\"target\":null,\"confirm\":false,\"parameters\":{\"amount\":5}}");

        // journal.replay runs on its own queue; its lines run on queue app and would be refused if the replay held it.
        JsonCommandAnswer answer = await _Run(pipeline, "journal.replay", JsonSerializer.Serialize(new { path })).AsTask().WaitAsync(
            TimeSpan.FromSeconds(30));

        await Assert.That(answer.ResultJson).Contains("\"replayed\":2,\"total\":2");
        await Assert.That(commands.Counter).IsEqualTo(9);
    }

    [Test]
    public async Task ReplayEnforcesAgentFileAccessPathLengthAndClippedErrorPath()
    {
        using TempFolder temp = new();
        string allowed = Directory.CreateDirectory(Path.Combine(temp.Path, "allowed")).FullName;
        string outside = Directory.CreateDirectory(Path.Combine(temp.Path, "outside")).FullName;
        string allowedFile = Path.Combine(allowed, "in.jsonl");
        string outsideFile = Path.Combine(outside, "out.jsonl");
        await File.WriteAllTextAsync(allowedFile, "{\"name\":\"sample.counter.add\",\"parameters\":{\"amount\":1}}\n");
        await File.WriteAllTextAsync(outsideFile, "{\"name\":\"sample.counter.add\",\"parameters\":{\"amount\":10}}\n");

        using TempFolder settings = new();
        await using CoreComposition core = await TestComposition.BuildAsync(settings.Path,
            configure: static builder => new TestCommands().RegisterBase(builder.Commands),
            overrides:
            [
                new RunOverride("access.restrictAgentFiles", "true"),
                new RunOverride("access.agentReadFolders", JsonSerializer.Serialize(new[] { allowed })),
            ]);
        await TestComposition.AcceptAndLoadAsync(core);

        foreach (CommandOrigin origin in (CommandOrigin[])[CommandOrigin.Rest, CommandOrigin.Mcp, CommandOrigin.Cli,
            CommandOrigin.Replay])
        {
            CommandResult<ReplayResult> denied = await core.Commands.RunAsync(JournalCommands.Replay,
                new JournalReplayParameters(outsideFile), origin,
                _Default, CancellationToken.None);
            await Assert.That(denied.IsOk).IsFalse().Because(origin.ToString());
            await Assert.That(denied.Error.Code).IsEqualTo(CommandErrorCode.NotAllowed);
            await Assert.That(denied.Error.Parameter).IsEqualTo("path");
            await Assert.That(denied.Error.Message).Contains("access.agentReadFolders");
        }

        CommandResult<ReplayResult> allowedCall = await core.Commands.RunAsync(JournalCommands.Replay,
            new JournalReplayParameters(allowedFile),
            CommandOrigin.Mcp, _Default, CancellationToken.None);
        CommandResult<ReplayResult> uiCall = await core.Commands.RunAsync(JournalCommands.Replay,
            new JournalReplayParameters(outsideFile),
            CommandOrigin.Ui, _Default, CancellationToken.None);
        string tooLong = Path.Combine(allowed, new string('a', 4_100) + ".jsonl");
        CommandResult<ReplayResult> overLimit = await core.Commands.RunAsync(JournalCommands.Replay,
            new JournalReplayParameters(tooLong),
            CommandOrigin.Ui, _Default, CancellationToken.None);
        string longMissing = Path.Combine(allowed, new string('b', 1_200) + ".jsonl");
        ReplayResult missingDirect = await core.Commands.Journal.ReplayAsync(longMissing, CancellationToken.None);

        await Assert.That(allowedCall.IsOk).IsTrue();
        await Assert.That(allowedCall.Value!.Replayed).IsEqualTo(1);
        await Assert.That(uiCall.IsOk).IsTrue();
        await Assert.That(uiCall.Value!.Replayed).IsEqualTo(1);
        await Assert.That(overLimit.IsOk).IsFalse();
        await Assert.That(overLimit.Error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(overLimit.Error.Parameter).IsEqualTo("path");
        await Assert.That(missingDirect.StoppedError!.Value.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(missingDirect.StoppedError.Value.Message).Contains("… cannot be read:");
        await Assert.That(missingDirect.StoppedError.Value.Message).DoesNotContain(longMissing);
    }

    #endregion
}
