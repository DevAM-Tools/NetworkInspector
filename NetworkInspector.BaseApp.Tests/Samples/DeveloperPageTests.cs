// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using DeveloperPage = Sample.Application.Pages.Demo.DeveloperPage;
using PluginFault = Sample.Application.Pages.Demo.PluginFault;

namespace NetworkInspector.BaseApp.Tests.Samples;

/// <summary>The parts of the sample's developer page that need no browser: the replay rule, the log file lookup and the
/// status field
/// <c>sampleLogFile</c> built on it, the link to the debugging guide, and the journal it writes for
/// <c>journal.replay</c>.</summary>
public sealed class DeveloperPageCodeTests
{
    [Test]
    public async Task ReplayIsDisabledWithAReasonOnlyWithoutListedCommands()
    {
        SampleTexts texts = new();

        string? none = DeveloperPage.ReplayDisabledReason(0, texts);
        string? one = DeveloperPage.ReplayDisabledReason(1, texts);

        await Assert.That(none).IsEqualTo("The command log holds no changing command to replay.");
        await Assert.That(one).IsNull();
        await Assert.That(() => DeveloperPage.ReplayDisabledReason(1, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task PluginFaultsNameCountedFaultsAndThePluginsBehindErrorsOnce()
    {
        PluginItem[] plugins =
        [
            _Plugin("Healthy", PluginState.Loaded, 0, null),
            _Plugin("Counted", PluginState.Loaded, 2, null),
            _Plugin("Broken", PluginState.Failed, 0, "start threw"),
            _Plugin("Paged", PluginState.Loaded, 0, null),
            _Plugin("Emitting", PluginState.Loaded, 0, null),
            _Plugin("Emitting", PluginState.Skipped, 0, "the same version was found first at x"),
        ];
        MessageItem[] errors = [_Error("Paged", "Page paged failed to show: boom"), _Error("plugin Emitting: worker", "newest"),
            _Error("plugin Emitting", "older"), _Error("plugin Counted", "ignored: counted faults win")];

        IReadOnlyList<PluginFault> faults = DeveloperPage.FaultsOf(plugins, errors, new());

        await Assert.That(faults.Select(static fault => fault.UiName)).IsEquivalentTo(["Counted", "Broken", "Paged", "Emitting"],
            CollectionOrdering.Matching);
        await Assert.That(faults[0].Line).IsEqualTo("Counted · Loaded · 2 faults");
        await Assert.That(faults[1].Line).IsEqualTo("Broken · Failed · 0 faults · start threw");
        await Assert.That(faults[2].Line).IsEqualTo("Paged · Page paged failed to show: boom");
        await Assert.That(faults[3].Line).IsEqualTo("Emitting · newest");
        await Assert.That(DeveloperPage.FaultsOf([], [], new()).Count).IsEqualTo(0);
    }

    [Test]
    [Arguments("Sample plugin", true)]
    [Arguments("plugin Sample plugin", true)]
    [Arguments("plugin Sample plugin: worker", true)]
    [Arguments("plugin Sample plugins", false)]
    [Arguments("Sample Application", false)]
    public async Task ASourceNamesAPluginByItsUiName(string source, bool expected) =>
        await Assert.That(DeveloperPage.NamesPlugin(source, "Sample plugin")).IsEqualTo(expected);

    [Test]
    public async Task AnEmptyUiNameNamesNoPlugin() => await Assert.That(DeveloperPage.NamesPlugin("plugin ", string.Empty))
        .IsFalse();

    /// <summary>A row of <c>plugins.list</c>.</summary>
    /// <param name="uiName">The UI name.</param>
    /// <param name="state">The state.</param>
    /// <param name="faults">The fault count.</param>
    /// <param name="reason">The reason, or null.</param>
    /// <returns>The row.</returns>
    private static PluginItem _Plugin(string uiName, PluginState state, int faults, string? reason) =>
        new(uiName, "test." + uiName.ToLowerInvariant(), "1.0.0", string.Empty, ["sample"], @"C:\plugins\" + uiName + ".dll", state, reason, "MIT", [],
            null,
            faults, PluginOrigin.Setting, []);

    /// <summary>An Error of <c>messages.list</c>.</summary>
    /// <param name="source">The source.</param>
    /// <param name="text">The text.</param>
    /// <returns>The entry.</returns>
    private static MessageItem _Error(string source, string text) =>
        new(1, MessageType.Error, source, text, false, null, 1, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch,
            null, null, false, null);

    [Test]
    public async Task NewestLogIsTheLatestWrittenLogFile()
    {
        DirectoryInfo folder = TestRunTemp.CreateFolder("ni-devpage-logs-");
        string missing = Path.Combine(folder.FullName, "missing");
        string? beforeAny = DeveloperPage.NewestLog(folder.FullName);
        string older = Path.Combine(folder.FullName, "a.log");
        string newer = Path.Combine(folder.FullName, "b.log");
        await File.WriteAllTextAsync(older, "old");
        await File.WriteAllTextAsync(newer, "new");
        await File.WriteAllTextAsync(Path.Combine(folder.FullName, "c.txt"), "not a log");
        File.SetLastWriteTimeUtc(older, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(newer, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));

        string? newest = DeveloperPage.NewestLog(folder.FullName);

        await Assert.That(DeveloperPage.NewestLog(missing)).IsNull();
        await Assert.That(beforeAny).IsNull();
        await Assert.That(newest).IsEqualTo(newer);
    }

    [Test]
    public async Task GuideLinkIsTheRepositoryAddressOfTheDebuggingGuide()
    {
        await Assert.That(DeveloperPage.GuideLink).IsEqualTo("https://github.com/DevAM-Tools/NetworkInspector/blob/main/docs/guides/debugging.md");
        await Assert.That(DeveloperPage.GuideLink).StartsWith(SampleApplication.RepositoryLink + "/blob/main/");
    }

    [Test]
    public async Task LogFileFieldIsEmptyBeforeTheComposition() => await Assert.That(new SampleLogFile().Read())
        .IsEqualTo(string.Empty);

    [Test]
    [Category("Slow")] // Slow by design: a whole application in process.
    public async Task LogFileFieldNamesTheNewestLogOfTheRun()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        _ = await sample.FlushedLogLinesAsync();

        (int status, JsonDocument answer) = await sample.PostCommandAsync("app.status", "{}");
        string? field;
        using (answer)
        {
            field = answer.RootElement.GetProperty("result").GetProperty("fields").EnumerateArray()
                .Single(static row => row.GetProperty("name").GetString() == "sampleLogFile").GetProperty("value").GetString();
        }

        await Assert.That(status).IsEqualTo(200);
        await Assert.That(field).IsEqualTo(DeveloperPage.NewestLog(Path.Combine(sample.SettingsPath, DeveloperPage
            .LogFolder)));
        await Assert.That(field).StartsWith(Path.Combine(sample.SettingsPath, "logs", "SampleApplication-"));
    }

    [Test]
    public async Task JournalLinesCarryNameTargetAndRawParameters()
    {
        string path = Path.Combine(TestRunTemp.CreateFolder("ni-devpage-journal-").FullName, "replay.jsonl");
        CommandLogItem[] entries =
        [
            new(1, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), CommandOrigin.Rest, null, "sample.counter.add", CommandOutcome
                .Ok, null, 1,
                "{\"amount\":2}", false, 12),
            new(2, new DateTimeOffset(2026, 1, 1, 0, 0, 1, TimeSpan.Zero), CommandOrigin.Ui, "counter:1", "sample.instance.end", CommandOutcome.Ok,
                null, 1,
                "{\"instance\":\"1\"}", false, 16),
        ];

        await DeveloperPage.WriteJournalAsync(path, entries);

        string[] lines = await File.ReadAllLinesAsync(path);
        using JsonDocument first = JsonDocument.Parse(lines[0]);
        using JsonDocument second = JsonDocument.Parse(lines[1]);
        await Assert.That(lines.Length).IsEqualTo(2);
        await Assert.That(first.RootElement.GetProperty("name").GetString()).IsEqualTo("sample.counter.add");
        await Assert.That(first.RootElement.GetProperty("origin").GetString()).IsEqualTo("ui");
        await Assert.That(first.RootElement.GetProperty("confirm").GetBoolean()).IsFalse();
        await Assert.That(first.RootElement.GetProperty("target").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(first.RootElement.GetProperty("parameters").GetProperty("amount").GetInt32()).IsEqualTo(2);
        await Assert.That(second.RootElement.GetProperty("target").GetString()).IsEqualTo("counter:1");
        await Assert.That(async () => await DeveloperPage.WriteJournalAsync(string.Empty, entries))
            .Throws<ArgumentException>();
        await Assert.That(async () => await DeveloperPage.WriteJournalAsync(path, null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    [Category("Slow")] // Slow by design: a whole application in process.
    public async Task JournalReplayRunsTheWrittenLines()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        (_, JsonDocument reset) = await sample.PostCommandAsync("sample.counter.reset", "{}");
        reset.Dispose();
        string path = Path.Combine(TestRunTemp.CreateFolder("ni-devpage-replay-").FullName, "replay.jsonl");
        CommandLogItem add = new(1, DateTimeOffset.UnixEpoch, CommandOrigin.Ui, null, "sample.counter.add", CommandOutcome.Ok, null, 1,
            "{\"amount\":3}", false, 12);
        await DeveloperPage.WriteJournalAsync(path, [add, add]);

        (int status, JsonDocument answer) = await sample.PostCommandAsync("journal.replay", JsonSerializer.Serialize(
            new Dictionary<string, string> { ["path"] = path }));
        int replayed;
        using (answer)
        {
            replayed = answer.RootElement.GetProperty("result").GetProperty("replayed").GetInt32();
        }

        await Assert.That(status).IsEqualTo(200);
        await Assert.That(replayed).IsEqualTo(2);
        await Assert.That(sample.App.Services.GetRequiredService<SampleCounter>().Read()).IsEqualTo(6);
    }
}
